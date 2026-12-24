using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Jobs;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Catalog.Tests.Jobs;

public class DetectStuckProcessingTracksJobTests : CatalogIntegrationTestBase
{
    private readonly Mock<IFileMetadataRepository> _fileMetadataRepoMock = new();

    private DetectStuckProcessingTracksJob BuildJob(int stuckTimeoutMinutes = 30, int batchSize = 100)
    {
        var config = Options.Create(new DetectStuckProcessingTracksConfig
        {
            StuckTimeoutMinutes = stuckTimeoutMinutes,
            BatchSize = batchSize
        });

        return new DetectStuckProcessingTracksJob(
            DbContext,
            new TrackProcessingState(DbContext, _fileMetadataRepoMock.Object, Mock.Of<ILogger<TrackProcessingState>>()),
            config,
            Mock.Of<ILogger<DetectStuckProcessingTracksJob>>());
    }

    private async Task<TrackFile> SeedTrackFileAsync(
        Album album,
        int trackNumber,
        FileStatus status,
        DateTime? processingStartedAt,
        Guid? fileId = null,
        bool isDeleted = false)
    {
        var resolvedFileId = fileId ?? Guid.CreateVersion7();
        var trackId = Guid.CreateVersion7();
        var trackFile = new TrackFile
        {
            TrackId = trackId,
            FileId = resolvedFileId,
            RawFilePath = StorageKeyGenerator.RawAudio(trackId, resolvedFileId, ".mp3"),
            Status = status,
            ProcessingStartedAt = processingStartedAt,
            IsDeleted = isDeleted
        };

        var track = new Track
        {
            Id = trackId,
            AlbumId = album.Id,
            Title = $"Track {trackNumber}",
            TrackNumber = trackNumber,
            TrackFile = trackFile
        };

        await SeedAsync(track);
        DbContext.ChangeTracker.Clear();
        return trackFile;
    }

    [Fact]
    public async Task ExecuteAsync_ShouldMarkStuckTrackFileAndProcessingFileMetadataFailed()
    {
        var album = new Album { Title = "Stuck Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var fileId = Guid.CreateVersion7();
        var startedAt = DateTime.UtcNow.AddMinutes(-45);
        var seeded = await SeedTrackFileAsync(album, 1, FileStatus.Processing, startedAt, fileId);

        var metadata = FileMetadata.CreatePendingUpload(fileId, seeded.RawFilePath!, "song.mp3", FileType.Track, "audio/mpeg", 1024);
        metadata.MarkProcessing();

        _fileMetadataRepoMock
            .Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata);

        await BuildJob(stuckTimeoutMinutes: 30).ExecuteAsync();

        var updated = await DbContext.TrackFiles.AsNoTracking()
            .SingleAsync(tf => tf.TrackId == seeded.TrackId);

        updated.Status.Should().Be(FileStatus.Failed);
        updated.FailureReason.Should().Be("Audio processing timed out after 30 minutes.");

        metadata.Status.Should().Be(FileStatus.Failed);
        metadata.FailureReason.Should().Be("Audio processing timed out after 30 minutes.");
        _fileMetadataRepoMock.Verify(r => r.UpdateAsync(metadata, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldLeaveRecentlyStartedProcessingTrackUntouched()
    {
        var album = new Album { Title = "Recent Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var fileId = Guid.CreateVersion7();
        var seeded = await SeedTrackFileAsync(album, 1, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-10), fileId);

        await BuildJob(stuckTimeoutMinutes: 30).ExecuteAsync();

        var current = await DbContext.TrackFiles.AsNoTracking()
            .SingleAsync(tf => tf.TrackId == seeded.TrackId);

        current.Status.Should().Be(FileStatus.Processing);
        current.FailureReason.Should().BeNull();
        _fileMetadataRepoMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(FileStatus.PendingUpload)]
    [InlineData(FileStatus.PendingValidation)]
    [InlineData(FileStatus.Available)]
    [InlineData(FileStatus.Failed)]
    public async Task ExecuteAsync_ShouldIgnoreNonProcessingTrackFiles(FileStatus status)
    {
        var album = new Album { Title = "NonProcessing Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var seeded = await SeedTrackFileAsync(album, 1, status, DateTime.UtcNow.AddHours(-2));

        await BuildJob(stuckTimeoutMinutes: 30).ExecuteAsync();

        var current = await DbContext.TrackFiles.AsNoTracking()
            .SingleAsync(tf => tf.TrackId == seeded.TrackId);

        current.Status.Should().Be(status);
        _fileMetadataRepoMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIgnoreSoftDeletedTrackFiles()
    {
        var album = new Album { Title = "Deleted Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var seeded = await SeedTrackFileAsync(album, 1, FileStatus.Processing, DateTime.UtcNow.AddHours(-1), isDeleted: true);

        await BuildJob(stuckTimeoutMinutes: 30).ExecuteAsync();

        var current = await DbContext.TrackFiles.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(tf => tf.TrackId == seeded.TrackId);

        current.Status.Should().Be(FileStatus.Processing);
        _fileMetadataRepoMock.Verify(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldNotOverwriteFileMetadata_WhenFileMetadataIsAlreadyAvailable()
    {
        var album = new Album { Title = "Available Metadata Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var fileId = Guid.CreateVersion7();
        var seeded = await SeedTrackFileAsync(album, 1, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-45), fileId);

        var metadata = FileMetadata.CreateAvailable(fileId, seeded.RawFilePath!, "song.mp3", FileType.Track, "audio/mpeg", 1024);
        _fileMetadataRepoMock
            .Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata);

        await BuildJob(stuckTimeoutMinutes: 30).ExecuteAsync();

        var updated = await DbContext.TrackFiles.AsNoTracking()
            .SingleAsync(tf => tf.TrackId == seeded.TrackId);

        updated.Status.Should().Be(FileStatus.Failed);
        metadata.Status.Should().Be(FileStatus.Available);
        _fileMetadataRepoMock.Verify(r => r.UpdateAsync(It.IsAny<FileMetadata>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRespectBatchSize_ProcessingOldestFirst()
    {
        var album = new Album { Title = "Batch Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var oldest = await SeedTrackFileAsync(album, 1, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-90));
        var middle = await SeedTrackFileAsync(album, 2, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-60));
        var newest = await SeedTrackFileAsync(album, 3, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-40));

        await BuildJob(stuckTimeoutMinutes: 30, batchSize: 2).ExecuteAsync();

        var results = await DbContext.TrackFiles.AsNoTracking()
            .Where(tf => tf.TrackId == oldest.TrackId || tf.TrackId == middle.TrackId || tf.TrackId == newest.TrackId)
            .ToDictionaryAsync(tf => tf.TrackId, tf => tf.Status);

        results[oldest.TrackId].Should().Be(FileStatus.Failed);
        results[middle.TrackId].Should().Be(FileStatus.Failed);
        results[newest.TrackId].Should().Be(FileStatus.Processing);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldContinueProcessingRemainingTracks_WhenOneThrows()
    {
        var album = new Album { Title = "Resilient Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var firstFileId = Guid.CreateVersion7();
        var secondFileId = Guid.CreateVersion7();
        var first = await SeedTrackFileAsync(album, 1, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-60), firstFileId);
        var second = await SeedTrackFileAsync(album, 2, FileStatus.Processing, DateTime.UtcNow.AddMinutes(-45), secondFileId);

        var secondMetadata = FileMetadata.CreatePendingUpload(secondFileId, second.RawFilePath!, "second.mp3", FileType.Track, "audio/mpeg", 2048);
        secondMetadata.MarkProcessing();

        _fileMetadataRepoMock
            .Setup(r => r.GetByIdAsync(firstFileId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Simulated repository failure"));
        _fileMetadataRepoMock
            .Setup(r => r.GetByIdAsync(secondFileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(secondMetadata);

        await BuildJob(stuckTimeoutMinutes: 30).ExecuteAsync();

        var secondUpdated = await DbContext.TrackFiles.AsNoTracking()
            .SingleAsync(tf => tf.TrackId == second.TrackId);

        secondUpdated.Status.Should().Be(FileStatus.Failed);
        secondMetadata.Status.Should().Be(FileStatus.Failed);
        _fileMetadataRepoMock.Verify(r => r.UpdateAsync(secondMetadata, It.IsAny<CancellationToken>()), Times.Once);
    }
}
