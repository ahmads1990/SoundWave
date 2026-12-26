using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage.Consumers;
using SoundWave.SharedKernel.Storage.Events;
using SoundWave.SharedKernel.Storage;
using System.Text.Json;

namespace SoundWave.SharedKernel.Tests.Storage;

/// <summary>
/// Unit tests for <see cref="BucketNotificationConsumer"/> ObjectCreated status transitions.
/// Lives here because there is no SharedKernel test project; the track upload flow depends on it.
/// </summary>
public class BucketNotificationConsumerTests
{
    private const string StorageKey = "audio/raw/track/file.mp3";

    private readonly Mock<IFileMetadataRepository> _fileMetadataRepositoryMock = new();
    private readonly Mock<ConsumeContext<BucketNotification>> _contextMock = new();

    private BucketNotificationConsumer BuildConsumer()
        => new(_fileMetadataRepositoryMock.Object, Mock.Of<ILogger<BucketNotificationConsumer>>());

    private void SetupObjectCreatedMessage()
    {
        var message = new BucketNotification
        {
            Records =
            [
                new BucketNotificationRecord
                {
                    EventName = "s3:ObjectCreated:Put",
                    Storage = new BucketNotificationEntity
                    {
                        Object = new BucketNotificationObject { Key = StorageKey, Size = 2048, ETag = "etag-1" }
                    }
                }
            ]
        };

        _contextMock.Setup(c => c.Message).Returns(message);
        _contextMock.Setup(c => c.CancellationToken).Returns(CancellationToken.None);
    }

    private FileMetadata SetupExistingMetadata(FileStatus status)
    {
        var metadata = FileMetadata.CreatePendingUpload(Guid.NewGuid(), StorageKey, "file.mp3", FileType.Track, "audio/mpeg", 1024);
        metadata.Status = status;

        _fileMetadataRepositoryMock
            .Setup(r => r.GetByStorageKeyAsync(StorageKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata);
        _fileMetadataRepositoryMock
            .Setup(r => r.TryTransitionToPendingValidationAsync(metadata.Id, It.IsAny<long?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        return metadata;
    }

    /// <summary>
    /// RustFS puts the S3 record inside <c>data</c>, unlike AWS. Payload trimmed from a real RustFS 1.0.0 event.
    /// </summary>
    [Fact]
    public async Task Consume_ShouldReadRecordNestedInData_WhenSentByRustFs()
    {
        const string json = """
            {"EventName":"s3:ObjectCreated:Put","Records":[{"event_name":"s3:ObjectCreated:Put","data":{
              "eventName":"s3:ObjectCreated:Put",
              "s3":{"object":{"key":"audio%2Fraw%2Ftrack%2Ffile.mp3","size":2048,"eTag":"etag-1"}}}}]}
            """;
        _contextMock.Setup(c => c.Message).Returns(JsonSerializer.Deserialize<BucketNotification>(json)!);
        var metadata = SetupExistingMetadata(FileStatus.PendingUpload);

        await BuildConsumer().Consume(_contextMock.Object);

        metadata.Status.Should().Be(FileStatus.PendingValidation);
    }

    [Fact]
    public async Task Consume_ShouldMarkPendingValidationAndDispatch_WhenPendingUpload()
    {
        SetupObjectCreatedMessage();
        var metadata = SetupExistingMetadata(FileStatus.PendingUpload);

        await BuildConsumer().Consume(_contextMock.Object);

        metadata.Status.Should().Be(FileStatus.PendingValidation);
        metadata.SizeBytes.Should().Be(2048);
        _fileMetadataRepositoryMock.Verify(
            r => r.TryTransitionToPendingValidationAsync(metadata.Id, 2048, "etag-1", It.IsAny<CancellationToken>()),
            Times.Once);
        _contextMock.Verify(c => c.Publish(
            It.Is<TrackReadyForValidationEvent>(e => e.FileId == metadata.Id && e.StorageKey == StorageKey),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Consume_ShouldNotPublishEvent_WhenConcurrentNotificationAlreadyTransitionedMetadata()
    {
        SetupObjectCreatedMessage();
        var metadata = SetupExistingMetadata(FileStatus.PendingUpload);
        _fileMetadataRepositoryMock
            .Setup(r => r.TryTransitionToPendingValidationAsync(metadata.Id, It.IsAny<long?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await BuildConsumer().Consume(_contextMock.Object);

        _contextMock.Verify(c => c.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Consume_ShouldIgnoreGeneratedHlsArtifacts_WithoutDatabaseLookup()
    {
        _contextMock.Setup(c => c.Message).Returns(new BucketNotification
        {
            Records =
            [
                new BucketNotificationRecord
                {
                    EventName = "s3:ObjectCreated:Put",
                    Storage = new BucketNotificationEntity
                    {
                        Object = new BucketNotificationObject { Key = "audio/hls/track1/playlist.m3u8", Size = 256 }
                    }
                }
            ]
        });
        _contextMock.Setup(c => c.CancellationToken).Returns(CancellationToken.None);

        await BuildConsumer().Consume(_contextMock.Object);

        _fileMetadataRepositoryMock.Verify(r => r.GetByStorageKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _contextMock.Verify(c => c.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// The status is saved before the event is sent, so a retry after a failed send finds PendingValidation.
    /// </summary>
    [Fact]
    public async Task Consume_ShouldSendEventAgain_WhenAlreadyPendingValidation()
    {
        SetupObjectCreatedMessage();
        var metadata = SetupExistingMetadata(FileStatus.PendingValidation);

        await BuildConsumer().Consume(_contextMock.Object);

        metadata.Status.Should().Be(FileStatus.PendingValidation);
        _contextMock.Verify(c => c.Publish(
            It.Is<TrackReadyForValidationEvent>(e => e.FileId == metadata.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(FileStatus.Available)]         // direct upload, validated server-side before the PUT
    [InlineData(FileStatus.Processing)]
    [InlineData(FileStatus.Failed)]
    public async Task Consume_ShouldSkipWithoutStatusChange_WhenNotPendingUpload(FileStatus status)
    {
        SetupObjectCreatedMessage();
        var metadata = SetupExistingMetadata(status);

        await BuildConsumer().Consume(_contextMock.Object);

        metadata.Status.Should().Be(status);
        _fileMetadataRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<FileMetadata>(), It.IsAny<CancellationToken>()), Times.Never);
        _contextMock.Verify(c => c.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
