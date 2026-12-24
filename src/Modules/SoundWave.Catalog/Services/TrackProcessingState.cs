using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Data;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Catalog.Services;

/// <summary>
/// Moves an uploaded track between processing statuses, keeping its TrackFile and FileMetadata rows in step.
/// </summary>
internal sealed class TrackProcessingState(
    CatalogDbContext catalogDbContext,
    IFileMetadataRepository fileMetadataRepository,
    ILogger<TrackProcessingState> logger)
{
    #region Constants

    /// <summary>
    /// Longest failure reason the FileMetadata column can hold.
    /// </summary>
    private const int MaxFailureReasonLength = 1024;

    #endregion

    #region Public Methods

    /// <summary>
    /// Atomically moves the track to Processing so only one consumer works on it.
    /// Returns the track id, or null when there is nothing to do: the file was already handled,
    /// or no track uses it any more (it is then marked Failed).
    /// </summary>
    public async Task<Guid?> TryClaimAsync(FileMetadata fileMetadata, CancellationToken ct)
    {
        var fileId = fileMetadata.Id;
        var now = DateTime.UtcNow;
        var claimedRows = await catalogDbContext.TrackFiles
            .Where(tf => tf.FileId == fileId
                && !tf.IsDeleted
                && (tf.Status == FileStatus.PendingUpload || tf.Status == FileStatus.PendingValidation))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Processing)
                .SetProperty(tf => tf.ProcessingStartedAt, now)
                .SetProperty(tf => tf.FailureReason, (string?)null)
                .SetProperty(tf => tf.UpdatedDate, now),
                ct);

        var trackId = await catalogDbContext.TrackFiles
            .AsNoTracking()
            .Where(tf => tf.FileId == fileId && !tf.IsDeleted)
            .Select(tf => (Guid?)tf.TrackId)
            .SingleOrDefaultAsync(ct);

        if (trackId is null)
        {
            fileMetadata.MarkFailed("No track uses this file any more.");
            await fileMetadataRepository.UpdateAsync(fileMetadata, ct);
            logger.LogWarning("Marked FileMetadata '{FileId}' Failed — no track uses it any more.", fileId);
            return null;
        }

        if (claimedRows == 0)
        {
            logger.LogInformation("Skipping FileId '{FileId}' — Track '{TrackId}' was already handled.", fileId, trackId);
            return null;
        }

        fileMetadata.MarkProcessing();
        await fileMetadataRepository.UpdateAsync(fileMetadata, ct);
        return trackId;
    }

    /// <summary>
    /// Marks the track Available with its playlist paths and duration.
    /// Does nothing if the artist uploaded a newer file while this one was transcoding.
    /// </summary>
    public async Task MarkAvailableAsync(Guid trackId, FileMetadata fileMetadata, long sizeBytes, int durationSeconds, CancellationToken ct)
    {
        var fileId = fileMetadata.Id;
        var hlsPlaylistPath = StorageKeyGenerator.HlsPlaylist(trackId);
        var previewPlaylistPath = StorageKeyGenerator.PreviewPlaylist(trackId);
        var completedAt = DateTime.UtcNow;

        var promoted = await catalogDbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId && tf.FileId == fileId && !tf.IsDeleted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Available)
                .SetProperty(tf => tf.HlsPlaylistPath, hlsPlaylistPath)
                .SetProperty(tf => tf.PreviewPlaylistPath, previewPlaylistPath)
                .SetProperty(tf => tf.FailureReason, (string?)null)
                .SetProperty(tf => tf.UpdatedDate, completedAt),
                ct);

        if (promoted == 0)
        {
            logger.LogInformation("TrackFile for Track '{TrackId}' was superseded during transcode of FileId '{FileId}'; skipping promotion.", trackId, fileId);
            return;
        }

        await catalogDbContext.Tracks
            .Where(t => t.Id == trackId && !t.IsDeleted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.DurationSeconds, durationSeconds)
                .SetProperty(t => t.UpdatedDate, completedAt),
                ct);

        fileMetadata.MarkAvailable(sizeBytes);
        await fileMetadataRepository.UpdateAsync(fileMetadata, ct);

        logger.LogInformation("Track '{TrackId}' (FileId '{FileId}') transcoded and marked Available ({Duration}s).", trackId, fileId, durationSeconds);
    }

    /// <summary>
    /// Marks a Processing track Failed with a reason. Used when retrying cannot help.
    /// Returns false and changes nothing if the track is no longer Processing this file,
    /// or if it started after <paramref name="startedBefore"/>.
    /// </summary>
    public async Task<bool> MarkFailedAsync(Guid trackId, Guid? fileId, string reason, CancellationToken ct, DateTime? startedBefore = null)
    {
        var storedReason = reason.Length <= MaxFailureReasonLength ? reason : reason[..MaxFailureReasonLength];
        var failedAt = DateTime.UtcNow;

        var updated = await catalogDbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId
                && tf.FileId == fileId
                && !tf.IsDeleted
                && tf.Status == FileStatus.Processing
                && (startedBefore == null || tf.ProcessingStartedAt <= startedBefore))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Failed)
                .SetProperty(tf => tf.FailureReason, storedReason)
                .SetProperty(tf => tf.UpdatedDate, failedAt),
                ct);

        if (updated == 0)
        {
            logger.LogInformation("Track '{TrackId}' (FileId '{FileId}') not marked Failed because its state changed meanwhile.", trackId, fileId);
            return false;
        }

        if (fileId.HasValue)
        {
            var fileMetadata = await fileMetadataRepository.GetByIdAsync(fileId.Value, ct);
            if (fileMetadata is { IsDeleted: false, Status: FileStatus.Processing })
            {
                fileMetadata.MarkFailed(storedReason);
                await fileMetadataRepository.UpdateAsync(fileMetadata, ct);
            }
        }

        logger.LogWarning("Track '{TrackId}' (FileId '{FileId}') marked Failed: {Reason}", trackId, fileId, storedReason);
        return true;
    }

    /// <summary>
    /// Puts the track back to PendingValidation so the retry can claim it.
    /// Logs instead of throwing, so the original error is not hidden.
    /// </summary>
    public async Task ResetForRetryAsync(Guid trackId, FileMetadata fileMetadata)
    {
        var fileId = fileMetadata.Id;
        try
        {
            var resetAt = DateTime.UtcNow;
            await catalogDbContext.TrackFiles
                .Where(tf => tf.TrackId == trackId && tf.FileId == fileId && !tf.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(tf => tf.Status, FileStatus.PendingValidation)
                    .SetProperty(tf => tf.UpdatedDate, resetAt),
                    CancellationToken.None);

            fileMetadata.MarkPendingValidation();
            await fileMetadataRepository.UpdateAsync(fileMetadata, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to reset Track '{TrackId}' / FileId '{FileId}' back to PendingValidation.", trackId, fileId);
        }
    }

    #endregion
}
