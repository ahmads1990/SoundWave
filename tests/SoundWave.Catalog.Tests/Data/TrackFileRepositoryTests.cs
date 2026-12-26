using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.Repository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Catalog.Tests.Data;

/// <summary>
/// Integration tests for <see cref="TrackFileRepository"/> covering atomic status transitions and replacement guards.
/// </summary>
[Collection(TrackFileTestCollection.Name)]
public class TrackFileRepositoryTests : CatalogIntegrationTestBase
{
    #region Public Methods

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryClaimAsync"/> moves a waiting file to Processing and increments attempts.
    /// </summary>
    [Theory]
    [InlineData(FileStatus.PendingUpload)]
    [InlineData(FileStatus.PendingValidation)]
    public async Task TryClaimAsync_ShouldClaimTrack_WhenWaiting(FileStatus initialStatus)
    {
        var (track, fileId) = await SeedTrackFileAsync(initialStatus);
        var repository = new TrackFileRepository(DbContext);

        var claimed = await repository.TryClaimAsync(fileId, isQuickRetry: false);

        claimed.Should().NotBeNull();
        claimed!.TrackId.Should().Be(track.Id);
        claimed.Status.Should().Be(FileStatus.Processing);
        claimed.ProcessingAttempts.Should().Be(1);
        claimed.ProcessingStartedAt.Should().NotBeNull();
        claimed.UpdatedDate.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryClaimAsync"/> returns null and changes nothing when the file id was replaced.
    /// </summary>
    [Fact]
    public async Task TryClaimAsync_ShouldReturnNullAndChangeNothing_WhenFileIdWasReplaced()
    {
        var (track, oldFileId) = await SeedTrackFileAsync(FileStatus.PendingValidation);
        var newFileId = await ReplaceFileIdAsync(track.Id, FileStatus.PendingUpload);
        var repository = new TrackFileRepository(DbContext);

        var claimed = await repository.TryClaimAsync(oldFileId, isQuickRetry: false);

        claimed.Should().BeNull();
        var saved = await GetTrackAsync(track.Id);
        saved.TrackFile!.FileId.Should().Be(newFileId);
        saved.TrackFile.Status.Should().Be(FileStatus.PendingUpload);
        saved.TrackFile.ProcessingAttempts.Should().Be(0);
    }

    /// <summary>
    /// Verifies that a quick retry claims the file without using up an attempt.
    /// </summary>
    [Fact]
    public async Task TryClaimAsync_ShouldNotCountAttempt_WhenQuickRetry()
    {
        var (_, fileId) = await SeedTrackFileAsync(FileStatus.PendingValidation);
        var repository = new TrackFileRepository(DbContext);

        var claimed = await repository.TryClaimAsync(fileId, isQuickRetry: true);

        claimed!.Status.Should().Be(FileStatus.Processing);
        claimed.ProcessingAttempts.Should().Be(0);
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryMarkAvailableAsync"/> saves duration and HLS paths when processing.
    /// </summary>
    [Fact]
    public async Task TryMarkAvailableAsync_ShouldMarkAvailableAndSaveDuration_WhenProcessing()
    {
        var (track, fileId) = await SeedTrackFileAsync(FileStatus.Processing);
        var playlistPath = StorageKeyGenerator.HlsPlaylist(track.Id, fileId);
        var previewPath = StorageKeyGenerator.PreviewPlaylist(track.Id, fileId);
        var repository = new TrackFileRepository(DbContext);

        var saved = await repository.TryMarkAvailableAsync(track.Id, fileId, playlistPath, previewPath, 215);

        saved.Should().BeTrue();
        var updated = await GetTrackAsync(track.Id);
        updated.DurationSeconds.Should().Be(215);
        updated.UpdatedDate.Should().NotBeNull();
        updated.TrackFile!.Status.Should().Be(FileStatus.Available);
        updated.TrackFile.HlsPlaylistPath.Should().Be(playlistPath);
        updated.TrackFile.PreviewPlaylistPath.Should().Be(previewPath);
        updated.TrackFile.UpdatedDate.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryMarkAvailableAsync"/> returns false and changes nothing when the file id was replaced.
    /// </summary>
    [Fact]
    public async Task TryMarkAvailableAsync_ShouldReturnFalseAndChangeNothing_WhenFileIdWasReplaced()
    {
        var (track, oldFileId) = await SeedTrackFileAsync(FileStatus.Processing);
        var newFileId = await ReplaceFileIdAsync(track.Id, FileStatus.PendingUpload);
        var repository = new TrackFileRepository(DbContext);

        var saved = await repository.TryMarkAvailableAsync(
            track.Id,
            oldFileId,
            StorageKeyGenerator.HlsPlaylist(track.Id, oldFileId),
            StorageKeyGenerator.PreviewPlaylist(track.Id, oldFileId),
            215);

        saved.Should().BeFalse();
        var current = await GetTrackAsync(track.Id);
        current.DurationSeconds.Should().Be(0);
        current.TrackFile!.FileId.Should().Be(newFileId);
        current.TrackFile.Status.Should().Be(FileStatus.PendingUpload);
        current.TrackFile.HlsPlaylistPath.Should().BeNull();
        current.TrackFile.PreviewPlaylistPath.Should().BeNull();
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryMarkFailedAsync"/> sets Failed and stores the reason when processing.
    /// </summary>
    [Fact]
    public async Task TryMarkFailedAsync_ShouldMarkFailed_WhenProcessing()
    {
        var (track, fileId) = await SeedTrackFileAsync(FileStatus.Processing);
        var repository = new TrackFileRepository(DbContext);

        var saved = await repository.TryMarkFailedAsync(track.Id, fileId, "Corrupt audio.");

        saved.Should().BeTrue();
        var updated = await GetTrackAsync(track.Id);
        updated.TrackFile!.Status.Should().Be(FileStatus.Failed);
        updated.TrackFile.FailureReason.Should().Be("Corrupt audio.");
        updated.TrackFile.UpdatedDate.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryMarkFailedAsync"/> returns false and changes nothing when the file id was replaced.
    /// </summary>
    [Fact]
    public async Task TryMarkFailedAsync_ShouldReturnFalseAndChangeNothing_WhenFileIdWasReplaced()
    {
        var (track, oldFileId) = await SeedTrackFileAsync(FileStatus.Processing);
        var newFileId = await ReplaceFileIdAsync(track.Id, FileStatus.PendingUpload);
        var repository = new TrackFileRepository(DbContext);

        var saved = await repository.TryMarkFailedAsync(track.Id, oldFileId, "Corrupt audio.");

        saved.Should().BeFalse();
        var current = await GetTrackAsync(track.Id);
        current.TrackFile!.FileId.Should().Be(newFileId);
        current.TrackFile.Status.Should().Be(FileStatus.PendingUpload);
        current.TrackFile.FailureReason.Should().BeNull();
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryReturnToQueueAsync"/> moves a processing file back to PendingValidation.
    /// </summary>
    [Fact]
    public async Task TryReturnToQueueAsync_ShouldReturnToPendingValidation_WhenProcessing()
    {
        var (track, fileId) = await SeedTrackFileAsync(FileStatus.Processing);
        var repository = new TrackFileRepository(DbContext);

        var returned = await repository.TryReturnToQueueAsync(track.Id, fileId);

        returned.Should().BeTrue();
        var updated = await GetTrackAsync(track.Id);
        updated.TrackFile!.Status.Should().Be(FileStatus.PendingValidation);
        updated.TrackFile.UpdatedDate.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.TryReturnToQueueAsync"/> returns false and changes nothing when the file id was replaced.
    /// </summary>
    [Fact]
    public async Task TryReturnToQueueAsync_ShouldReturnFalseAndChangeNothing_WhenFileIdWasReplaced()
    {
        var (track, oldFileId) = await SeedTrackFileAsync(FileStatus.Processing);
        var newFileId = await ReplaceFileIdAsync(track.Id, FileStatus.PendingUpload);
        var repository = new TrackFileRepository(DbContext);

        var returned = await repository.TryReturnToQueueAsync(track.Id, oldFileId);

        returned.Should().BeFalse();
        var current = await GetTrackAsync(track.Id);
        current.TrackFile!.FileId.Should().Be(newFileId);
        current.TrackFile.Status.Should().Be(FileStatus.PendingUpload);
    }

    /// <summary>
    /// Verifies that <see cref="TrackFileRepository.GetStuckAsync"/> returns stuck files oldest first without EF tracking.
    /// </summary>
    [Fact]
    public async Task GetStuckAsync_ShouldReturnOldestFirstWithoutTracking()
    {
        var (newer, _) = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 40);
        var (older, _) = await SeedTrackFileAsync(FileStatus.Processing, minutesAgo: 90);
        var repository = new TrackFileRepository(DbContext);

        var stuck = await repository.GetStuckAsync(DateTime.UtcNow.AddMinutes(-30), maxCount: 10);

        stuck.Select(tf => tf.TrackId).Should().ContainInOrder(older.Id, newer.Id);
        DbContext.ChangeTracker.Entries<TrackFile>().Should().BeEmpty();
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Seeds a track and track file in the requested status and clears the change tracker.
    /// </summary>
    private async Task<(Track Track, Guid FileId)> SeedTrackFileAsync(FileStatus status, int minutesAgo = 5)
    {
        var album = new Album { Title = "Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var track = new Track { Id = Guid.CreateVersion7(), AlbumId = album.Id, Title = "Song", TrackNumber = 1 };
        var fileId = Guid.CreateVersion7();
        track.SetPendingUpload(fileId, StorageKeyGenerator.RawAudio(track.Id, fileId, ".mp3"), 1024);
        track.TrackFile!.Status = status;
        track.TrackFile.ProcessingStartedAt = status == FileStatus.Processing ? DateTime.UtcNow.AddMinutes(-minutesAgo) : null;
        await SeedAsync(track);
        DbContext.ChangeTracker.Clear();

        return (track, fileId);
    }

    /// <summary>
    /// Simulates the artist requesting a new upload link by replacing the file id and status directly in SQL.
    /// </summary>
    private async Task<Guid> ReplaceFileIdAsync(Guid trackId, FileStatus newStatus)
    {
        var newFileId = Guid.CreateVersion7();
        await DbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.FileId, newFileId)
                .SetProperty(tf => tf.Status, newStatus));
        return newFileId;
    }

    /// <summary>
    /// Reads the track and its track file directly from the database without tracking.
    /// </summary>
    private Task<Track> GetTrackAsync(Guid trackId)
        => DbContext.Tracks.AsNoTracking().Include(t => t.TrackFile).SingleAsync(t => t.Id == trackId);

    #endregion
}
