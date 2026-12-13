using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Configs;
using SoundWave.SharedKernel.Entities;
using SoundWave.SharedKernel.Interfaces;
using SoundWave.SharedKernel.Jobs;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Catalog.Tests.Storage;

/// <summary>
/// Unit tests for <see cref="CleanupStaleUploadsJob"/>.
/// Lives here because there is no SharedKernel test project; the track upload flow depends on it.
/// </summary>
public class CleanupStaleUploadsJobTests
{
    private readonly Mock<IFileMetadataRepository> _fileMetadataRepositoryMock = new();
    private readonly Mock<IObjectStorageService> _storageServiceMock = new();

    private CleanupStaleUploadsJob BuildJob()
        => new(
            _fileMetadataRepositoryMock.Object,
            _storageServiceMock.Object,
            Options.Create(new CleanupStaleUploadsConfig()),
            Mock.Of<ILogger<CleanupStaleUploadsJob>>());

    private FileMetadata SetupStaleUpload(string storageKey)
    {
        var metadata = FileMetadata.CreatePendingUpload(Guid.NewGuid(), storageKey, "file.mp3", FileType.Track, "audio/mpeg", 1024);

        _fileMetadataRepositoryMock
            .Setup(r => r.GetStaleUploadsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([metadata]);

        return metadata;
    }

    [Fact]
    public async Task ExecuteAsync_ShouldScavenge_WhenObjectWasNeverUploaded()
    {
        var metadata = SetupStaleUpload("audio/raw/track/abandoned.mp3");
        _storageServiceMock.Setup(s => s.ExistsAsync(metadata.StorageKey, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await BuildJob().ExecuteAsync();

        metadata.Status.Should().Be(FileStatus.Failed);
        metadata.IsDeleted.Should().BeTrue();
        _storageServiceMock.Verify(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _fileMetadataRepositoryMock.Verify(r => r.UpdateAsync(metadata, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRescueToPendingValidation_WhenObjectExistsButNotificationWasMissed()
    {
        var metadata = SetupStaleUpload("audio/raw/track/uploaded.mp3");
        _storageServiceMock.Setup(s => s.ExistsAsync(metadata.StorageKey, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await BuildJob().ExecuteAsync();

        metadata.Status.Should().Be(FileStatus.PendingValidation);
        metadata.IsDeleted.Should().BeFalse();
        _storageServiceMock.Verify(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _fileMetadataRepositoryMock.Verify(r => r.UpdateAsync(metadata, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldLeaveRecordUntouched_WhenStorageCheckFails()
    {
        var metadata = SetupStaleUpload("audio/raw/track/unknown.mp3");
        _storageServiceMock
            .Setup(s => s.ExistsAsync(metadata.StorageKey, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("storage unreachable"));

        await BuildJob().ExecuteAsync();

        metadata.Status.Should().Be(FileStatus.PendingUpload);
        metadata.IsDeleted.Should().BeFalse();
        _storageServiceMock.Verify(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _fileMetadataRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<FileMetadata>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnEarly_WhenNoStaleUploadsFound()
    {
        _fileMetadataRepositoryMock
            .Setup(r => r.GetStaleUploadsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await BuildJob().ExecuteAsync();

        _storageServiceMock.Verify(s => s.ExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _fileMetadataRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<FileMetadata>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStopEarly_WhenCancellationRequested()
    {
        using var cts = new CancellationTokenSource();
        var first = FileMetadata.CreatePendingUpload(Guid.NewGuid(), "audio/raw/1.mp3", "1.mp3", FileType.Track, "audio/mpeg", 1024);
        var second = FileMetadata.CreatePendingUpload(Guid.NewGuid(), "audio/raw/2.mp3", "2.mp3", FileType.Track, "audio/mpeg", 1024);

        _fileMetadataRepositoryMock
            .Setup(r => r.GetStaleUploadsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([first, second]);

        _storageServiceMock
            .Setup(s => s.ExistsAsync(first.StorageKey, It.IsAny<CancellationToken>()))
            .Callback(cts.Cancel)
            .ReturnsAsync(true);

        await BuildJob().ExecuteAsync(cts.Token);

        _storageServiceMock.Verify(s => s.ExistsAsync(first.StorageKey, It.IsAny<CancellationToken>()), Times.Once);
        _storageServiceMock.Verify(s => s.ExistsAsync(second.StorageKey, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIsolateErrors_WhenFirstRecordThrowsAndSecondSucceeds()
    {
        var first = FileMetadata.CreatePendingUpload(Guid.NewGuid(), "audio/raw/1.mp3", "1.mp3", FileType.Track, "audio/mpeg", 1024);
        var second = FileMetadata.CreatePendingUpload(Guid.NewGuid(), "audio/raw/2.mp3", "2.mp3", FileType.Track, "audio/mpeg", 1024);

        _fileMetadataRepositoryMock
            .Setup(r => r.GetStaleUploadsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([first, second]);

        _storageServiceMock.Setup(s => s.ExistsAsync(first.StorageKey, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("transient"));
        _storageServiceMock.Setup(s => s.ExistsAsync(second.StorageKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await BuildJob().ExecuteAsync();

        first.Status.Should().Be(FileStatus.PendingUpload);
        second.Status.Should().Be(FileStatus.PendingValidation);
        _fileMetadataRepositoryMock.Verify(r => r.UpdateAsync(second, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(3, 12, 72)]
    [InlineData(0, 12, 12)]
    [InlineData(null, -5, 24)]
    public void GetCutoffTimeSpan_ShouldApplyPrecedenceAndFallbackDefaults(int? cutoffDays, int cutoffHours, int expectedHours)
    {
        var config = new CleanupStaleUploadsConfig
        {
            CutoffDays = cutoffDays,
            CutoffHours = cutoffHours
        };

        config.GetCutoffTimeSpan().Should().Be(TimeSpan.FromHours(expectedHours));
    }
}
