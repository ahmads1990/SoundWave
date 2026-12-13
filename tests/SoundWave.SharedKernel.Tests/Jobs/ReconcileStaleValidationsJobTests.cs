using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Configs;
using SoundWave.SharedKernel.Entities;
using SoundWave.SharedKernel.Interfaces;
using SoundWave.SharedKernel.Jobs;
using SoundWave.SharedKernel.Storage.Events;

namespace SoundWave.SharedKernel.Tests.Jobs;

public class ReconcileStaleValidationsJobTests
{
    private readonly Mock<IFileMetadataRepository> _repoMock = new();
    private readonly Mock<IBus> _busMock = new();

    private ReconcileStaleValidationsJob BuildJob(ReconcileStaleValidationsConfig? config = null)
        => new(
            _repoMock.Object,
            _busMock.Object,
            Options.Create(config ?? new ReconcileStaleValidationsConfig()),
            Mock.Of<ILogger<ReconcileStaleValidationsJob>>());

    private static FileMetadata CreateStuck(FileType type, string key, DateTime? createdUtc = null)
    {
        var metadata = FileMetadata.CreatePendingUpload(Guid.NewGuid(), key, "file.bin", type, "application/octet-stream", 1024);
        metadata.MarkPendingValidation();
        metadata.CreatedDate = createdUtc ?? DateTime.UtcNow.AddHours(-1);
        return metadata;
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnEarly_WhenNoStaleValidationsFound()
    {
        _repoMock.Setup(r => r.GetStaleValidationsAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await BuildJob().ExecuteAsync();

        _busMock.VerifyNoOtherCalls();
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<FileMetadata>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPublishTypedEvent_ForEachSupportedFileType()
    {
        var records = new List<FileMetadata>
        {
            CreateStuck(FileType.Track, "audio/raw/1.mp3"),
            CreateStuck(FileType.ProfilePic, "images/avatars/1.webp"),
            CreateStuck(FileType.AlbumCover, "images/albums/1.webp"),
            CreateStuck(FileType.ProfileBanner, "images/banners/1.webp"),
            CreateStuck(FileType.PlaylistCover, "images/playlists/1.webp"),
            CreateStuck(FileType.Video, "video/1.mp4")
        };

        _repoMock.Setup(r => r.GetStaleValidationsAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(records);

        await BuildJob().ExecuteAsync();

        _busMock.Verify(b => b.Publish(It.Is<TrackReadyForValidationEvent>(e => e.FileId == records[0].Id), It.IsAny<CancellationToken>()), Times.Once);
        _busMock.Verify(b => b.Publish(It.Is<ProfilePicReadyForValidationEvent>(e => e.FileId == records[1].Id), It.IsAny<CancellationToken>()), Times.Once);
        _busMock.Verify(b => b.Publish(It.Is<AlbumCoverReadyForValidationEvent>(e => e.FileId == records[2].Id), It.IsAny<CancellationToken>()), Times.Once);
        _busMock.Verify(b => b.Publish(It.Is<ProfileBannerReadyForValidationEvent>(e => e.FileId == records[3].Id), It.IsAny<CancellationToken>()), Times.Once);
        _busMock.Verify(b => b.Publish(It.Is<PlaylistCoverReadyForValidationEvent>(e => e.FileId == records[4].Id), It.IsAny<CancellationToken>()), Times.Once);
        _busMock.Verify(b => b.Publish(It.Is<VideoReadyForValidationEvent>(e => e.FileId == records[5].Id), It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<FileMetadata>(), It.IsAny<CancellationToken>()), Times.Exactly(6));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldMarkFailedWithoutPublishing_WhenMaxAgeExceeded()
    {
        var expired = CreateStuck(FileType.Track, "audio/raw/old.mp3", DateTime.UtcNow.AddHours(-30));
        _repoMock.Setup(r => r.GetStaleValidationsAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([expired]);

        await BuildJob(new ReconcileStaleValidationsConfig { MaxValidationAgeHours = 24 }).ExecuteAsync();

        expired.Status.Should().Be(FileStatus.Failed);
        _busMock.VerifyNoOtherCalls();
        _repoMock.Verify(r => r.UpdateAsync(expired, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStopEarly_WhenCancellationRequestedMidLoop()
    {
        using var cts = new CancellationTokenSource();
        var first = CreateStuck(FileType.Track, "audio/raw/1.mp3");
        var second = CreateStuck(FileType.AlbumCover, "images/albums/2.webp");

        _repoMock.Setup(r => r.GetStaleValidationsAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([first, second]);

        _busMock.Setup(b => b.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()))
            .Callback(cts.Cancel)
            .Returns(Task.CompletedTask);

        await BuildJob().ExecuteAsync(cts.Token);

        _busMock.Verify(b => b.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()), Times.Once);
        _busMock.Verify(b => b.Publish(It.IsAny<AlbumCoverReadyForValidationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIsolateBusFailures_AndContinueRemainingRecords()
    {
        var first = CreateStuck(FileType.Track, "audio/raw/1.mp3");
        var second = CreateStuck(FileType.AlbumCover, "images/albums/2.webp");

        _repoMock.Setup(r => r.GetStaleValidationsAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([first, second]);

        _busMock.Setup(b => b.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Broker unavailable"));

        await BuildJob().ExecuteAsync();

        _busMock.Verify(b => b.Publish(It.Is<AlbumCoverReadyForValidationEvent>(e => e.FileId == second.Id), It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.UpdateAsync(second, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(2, 15, 120)]
    [InlineData(0, 45, 45)]
    [InlineData(null, 0, 30)]
    public void GetCutoffTimeSpan_ShouldApplyPrecedenceAndFallbackDefaults(int? hours, int minutes, int expectedMinutes)
    {
        var config = new ReconcileStaleValidationsConfig
        {
            StaleTimeoutHours = hours,
            StaleTimeoutMinutes = minutes
        };

        config.GetCutoffTimeSpan().Should().Be(TimeSpan.FromMinutes(expectedMinutes));
    }
}
