using SoundWave.Catalog.Data.Entities;

namespace SoundWave.Catalog.Data.IRepository;

/// <summary>
/// Atomic status transitions and stuck-track queries for <see cref="TrackFile"/>.
/// </summary>
internal interface ITrackFileRepository
{
    #region Public Methods

    /// <summary>
    /// Moves a waiting track file to Processing and counts the attempt, unless <paramref name="isQuickRetry"/> is true.
    /// Returns null when the file is not waiting or the parent track is deleted.
    /// </summary>
    Task<TrackFile?> TryClaimAsync(Guid fileId, bool isQuickRetry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the track duration and moves a processing track file to Available.
    /// Returns false without modifying anything when the upload was replaced or is no longer processing.
    /// </summary>
    Task<bool> TryMarkAvailableAsync(
        Guid trackId,
        Guid fileId,
        string playlistPath,
        string previewPath,
        int durationSeconds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a processing track file to Failed with a user-readable reason.
    /// Returns false when the upload was replaced or is no longer processing.
    /// </summary>
    Task<bool> TryMarkFailedAsync(
        Guid trackId,
        Guid fileId,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a processing track file back to PendingValidation so it can be retried.
    /// Returns false when the upload was replaced or is no longer processing.
    /// </summary>
    Task<bool> TryReturnToQueueAsync(
        Guid trackId,
        Guid fileId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns track files that have been processing since <paramref name="startedBefore"/> or earlier,
    /// oldest first, without EF change tracking.
    /// </summary>
    Task<List<TrackFile>> GetStuckAsync(
        DateTime startedBefore,
        int maxCount,
        CancellationToken cancellationToken = default);

    #endregion
}
