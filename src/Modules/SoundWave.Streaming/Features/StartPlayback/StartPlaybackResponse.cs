namespace SoundWave.Streaming.Features.StartPlayback;

/// <summary>
/// Everything the player needs to start a track.
/// </summary>
/// <param name="PlaybackId">The playback identifier. Anyone who has it can load the playlist.</param>
/// <param name="PlaylistUrl">Address of the playlist. Load it again to get fresh links.</param>
/// <param name="IsPreview">Whether only the preview will play.</param>
/// <param name="CountAfterSeconds">Seconds of listening after which to report a play, or null when it never counts.</param>
internal sealed record StartPlaybackResponse(
    Guid PlaybackId,
    string PlaylistUrl,
    bool IsPreview,
    int? CountAfterSeconds);
