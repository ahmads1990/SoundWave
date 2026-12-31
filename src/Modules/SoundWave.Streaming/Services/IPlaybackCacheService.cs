using SoundWave.Streaming.Models;

namespace SoundWave.Streaming.Services;

/// <summary>
/// Stores and retrieves active playback entries in Redis.
/// </summary>
internal interface IPlaybackCacheService
{
    /// <summary>
    /// Saves a playback entry until it expires.
    /// </summary>
    /// <param name="playbackId">The playback identifier.</param>
    /// <param name="playback">The playback entry to save.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A task that completes when the playback entry is saved.</returns>
    Task SaveAsync(Guid playbackId, CachedPlaybackEntry playback, CancellationToken cancellationToken);

    /// <summary>
    /// Finds a playback entry.
    /// </summary>
    /// <param name="playbackId">The playback identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The playback entry, or null when it expired or never existed.</returns>
    Task<CachedPlaybackEntry?> GetAsync(Guid playbackId, CancellationToken cancellationToken);
}
