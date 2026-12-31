namespace SoundWave.Streaming.Common;

/// <summary>
/// Reasons a Streaming operation can be refused.
/// </summary>
internal enum StreamingError
{
    /// <summary>
    /// No error.
    /// </summary>
    None = 0,

    /// <summary>
    /// The track is missing, not ready, or not visible to this listener. The caller is not told which.
    /// </summary>
    TrackNotFound = 1,

    /// <summary>
    /// The playback expired, never existed, or its audio was replaced.
    /// </summary>
    PlaybackNotFound = 2
}
