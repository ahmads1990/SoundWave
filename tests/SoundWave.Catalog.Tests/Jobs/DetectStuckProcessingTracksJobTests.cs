using FluentAssertions;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.Repository;
using SoundWave.Catalog.Jobs;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;

namespace SoundWave.Catalog.Tests.Jobs;

[Collection(TrackFileTestCollection.Name)]
public class DetectStuckProcessingTracksJobTests : CatalogIntegrationTestBase
{
    private const int MaxAttempts = 3;

    private readonly Mock<IFileMetadataRepository> _fileMetadataRepositoryMock = new();
    private readonly Mock<IBus> _busMock = new();

    [Fact]
    public async Task ExecuteAsync_ShouldQueueStuckTrackAgain()
    {
        var stuck = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 45);
        var file = FileMetadata.CreatePendingUpload(stuck.FileId!.Value, stuck.RawFilePath!, "song.mp3", FileType.Track, "audio/mpeg");
        file.MarkProcessing();
        _fileMetadataRepositoryMock.Setup(r => r.GetByIdAsync(file.Id, It.IsAny<CancellationToken>())).ReturnsAsync(file);

        await BuildJob().ExecuteAsync();

        (await GetStatusAsync(stuck)).Should().Be(FileStatus.PendingValidation);
        file.Status.Should().Be(FileStatus.PendingValidation);
        _busMock.Verify(b => b.Publish(
            new TrackReadyForValidationEvent(file.Id, file.StorageKey),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFailStuckTrack_WhenAllAttemptsAreUsed()
    {
        var stuck = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 45, attempts: MaxAttempts);

        await BuildJob().ExecuteAsync();

        (await GetStatusAsync(stuck)).Should().Be(FileStatus.Failed);
        VerifyPublished(Times.Never());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIgnoreTrackThatStartedRecently()
    {
        var recent = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 10);

        await BuildJob().ExecuteAsync();

        (await GetStatusAsync(recent)).Should().Be(FileStatus.Processing);
        VerifyPublished(Times.Never());
    }

    [Theory]
    [InlineData(FileStatus.PendingUpload)]
    [InlineData(FileStatus.PendingValidation)]
    [InlineData(FileStatus.Available)]
    [InlineData(FileStatus.Failed)]
    public async Task ExecuteAsync_ShouldIgnoreTracksThatAreNotProcessing(FileStatus status)
    {
        var trackFile = await SeedTrackFileAsync(status, minutesAgo: 120);

        await BuildJob().ExecuteAsync();

        (await GetStatusAsync(trackFile)).Should().Be(status);
        VerifyPublished(Times.Never());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIgnoreDeletedTrackFiles()
    {
        var deleted = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 60, isDeleted: true);

        await BuildJob().ExecuteAsync();

        (await GetStatusAsync(deleted)).Should().Be(FileStatus.Processing);
        VerifyPublished(Times.Never());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldTakeOldestTracksFirst_WhenBatchIsFull()
    {
        var newest = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 40);
        var oldest = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 90);

        await BuildJob(batchSize: 1).ExecuteAsync();

        (await GetStatusAsync(oldest)).Should().Be(FileStatus.PendingValidation);
        (await GetStatusAsync(newest)).Should().Be(FileStatus.Processing);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldContinueWithOtherTracks_WhenOneThrows()
    {
        var first = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 60);
        var second = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 45);
        _fileMetadataRepositoryMock
            .Setup(r => r.GetByIdAsync(first.FileId!.Value, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Database error"));

        await BuildJob().ExecuteAsync();

        (await GetStatusAsync(first)).Should().Be(FileStatus.Processing);
        (await GetStatusAsync(second)).Should().Be(FileStatus.PendingValidation);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldNotPublishEvent_WhenTrackUploadWasReplaced()
    {
        var stuck = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 45);
        var oldFileId = stuck.FileId!.Value;
        var newFileId = Guid.CreateVersion7();

        _fileMetadataRepositoryMock
            .Setup(r => r.GetByIdAsync(oldFileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((FileMetadata?)null)
            .Callback(() => DbContext.TrackFiles
                .Where(tf => tf.TrackId == stuck.TrackId)
                .ExecuteUpdate(setters => setters
                    .SetProperty(tf => tf.FileId, newFileId)
                    .SetProperty(tf => tf.Status, FileStatus.PendingUpload)));

        await BuildJob().ExecuteAsync();

        var saved = await DbContext.TrackFiles.AsNoTracking().SingleAsync(tf => tf.TrackId == stuck.TrackId);
        saved.FileId.Should().Be(newFileId);
        saved.Status.Should().Be(FileStatus.PendingUpload);
        VerifyPublished(Times.Never());
    }

    #region Private Methods

    private DetectStuckProcessingTracksJob BuildJob(int batchSize = 100)
        => new(
            new TrackFileRepository(DbContext),
            _fileMetadataRepositoryMock.Object,
            _busMock.Object,
            Options.Create(new DetectStuckProcessingTracksConfig { StuckTimeoutMinutes = 30, BatchSize = batchSize }),
            Options.Create(new AudioProcessingConfig { MaxAttempts = MaxAttempts }),
            Mock.Of<ILogger<DetectStuckProcessingTracksJob>>());

    private async Task<TrackFile> SeedTrackFileAsync(FileStatus status, int minutesAgo, int attempts = 1, bool isDeleted = false)
    {
        var album = new Album { Title = "Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var track = new Track { Id = Guid.CreateVersion7(), AlbumId = album.Id, Title = "Song", TrackNumber = 1 };
        var fileId = Guid.CreateVersion7();
        track.SetPendingUpload(fileId, StorageKeyGenerator.RawAudio(track.Id, fileId, ".mp3"), 1024);
        track.TrackFile!.Status = status;
        track.TrackFile.ProcessingStartedAt = DateTime.UtcNow.AddMinutes(-minutesAgo);
        track.TrackFile.ProcessingAttempts = attempts;
        track.TrackFile.IsDeleted = isDeleted;
        await SeedAsync(track);
        DbContext.ChangeTracker.Clear();

        return track.TrackFile;
    }

    private Task<FileStatus> GetStatusAsync(TrackFile trackFile)
        => DbContext.TrackFiles.IgnoreQueryFilters()
            .Where(tf => tf.TrackId == trackFile.TrackId)
            .Select(tf => tf.Status)
            .SingleAsync();

    private void VerifyPublished(Times times)
        => _busMock.Verify(b => b.Publish(It.IsAny<TrackReadyForValidationEvent>(), It.IsAny<CancellationToken>()), times);

    #endregion
}
