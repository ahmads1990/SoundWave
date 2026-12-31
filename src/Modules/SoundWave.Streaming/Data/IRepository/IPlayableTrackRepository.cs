using SoundWave.Streaming.Models;

namespace SoundWave.Streaming.Data.IRepository;

/// <summary>
/// Reads the tracks that can be played.
/// </summary>
internal interface IPlayableTrackRepository
{
    #region Public Methods

    /// <summary>
    /// Finds a track whose audio is ready. Does not decide whether the user may hear it.
    /// </summary>
    /// <param name="trackId">The track identifier.</param>
    /// <param name="userId">The user to check for ownership, or null for a guest.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The track, or null when it is missing, deleted or not ready.</returns>
    Task<PlayableTrack?> GetAsync(Guid trackId, Guid? userId, CancellationToken cancellationToken);

    #endregion
}
