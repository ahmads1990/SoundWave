using Microsoft.EntityFrameworkCore;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Common;

namespace SoundWave.Catalog.Data.Repository;

/// <summary>
/// Executes atomic conditional updates and stuck-track queries against <see cref="CatalogDbContext"/> for <see cref="TrackFile"/>.
/// </summary>
internal sealed class TrackFileRepository(CatalogDbContext dbContext) : ITrackFileRepository
{
    #region Public Methods

    /// <inheritdoc />
    public async Task<TrackFile?> TryClaimAsync(Guid fileId, bool isQuickRetry, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var attemptsToAdd = isQuickRetry ? 0 : 1;

        var claimed = await dbContext.TrackFiles
            .Where(tf => tf.FileId == fileId
                && !tf.Track.IsDeleted
                && (tf.Status == FileStatus.PendingUpload || tf.Status == FileStatus.PendingValidation))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Processing)
                .SetProperty(tf => tf.ProcessingStartedAt, now)
                .SetProperty(tf => tf.ProcessingAttempts, tf => tf.ProcessingAttempts + attemptsToAdd)
                .SetProperty(tf => tf.UpdatedDate, now),
                cancellationToken);

        if (claimed == 0)
            return null;

        return await dbContext.TrackFiles
            .AsNoTracking()
            .SingleOrDefaultAsync(tf => tf.FileId == fileId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> TryMarkAvailableAsync(
        Guid trackId,
        Guid fileId,
        string playlistPath,
        string previewPath,
        int durationSeconds,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        // Save duration before marking the file Available so a published album never sees duration 0
        var trackUpdated = await dbContext.Tracks
            .Where(t => t.Id == trackId
                && t.TrackFile != null
                && t.TrackFile.FileId == fileId
                && t.TrackFile.Status == FileStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.DurationSeconds, durationSeconds)
                .SetProperty(t => t.UpdatedDate, now),
                cancellationToken);

        if (trackUpdated == 0)
            return false;

        var fileUpdated = await dbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId
                && tf.FileId == fileId
                && tf.Status == FileStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Available)
                .SetProperty(tf => tf.HlsPlaylistPath, playlistPath)
                .SetProperty(tf => tf.PreviewPlaylistPath, previewPath)
                .SetProperty(tf => tf.UpdatedDate, now),
                cancellationToken);

        return fileUpdated > 0;
    }

    /// <inheritdoc />
    public async Task<bool> TryMarkFailedAsync(
        Guid trackId,
        Guid fileId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var updated = await dbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId
                && tf.FileId == fileId
                && tf.Status == FileStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Failed)
                .SetProperty(tf => tf.FailureReason, reason)
                .SetProperty(tf => tf.UpdatedDate, now),
                cancellationToken);

        return updated > 0;
    }

    /// <inheritdoc />
    public async Task<bool> TryReturnToQueueAsync(
        Guid trackId,
        Guid fileId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var updated = await dbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId
                && tf.FileId == fileId
                && tf.Status == FileStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.PendingValidation)
                .SetProperty(tf => tf.UpdatedDate, now),
                cancellationToken);

        return updated > 0;
    }

    /// <inheritdoc />
    public Task<List<TrackFile>> GetStuckAsync(
        DateTime startedBefore,
        int maxCount,
        CancellationToken cancellationToken = default)
        => dbContext.TrackFiles
            .AsNoTracking()
            .Where(tf => tf.Status == FileStatus.Processing
                && tf.FileId != null
                && tf.ProcessingStartedAt <= startedBefore)
            .OrderBy(tf => tf.ProcessingStartedAt)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

    #endregion
}
