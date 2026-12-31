namespace SoundWave.Streaming.Features.StartPlayback;

/// <summary>
/// Result of starting a playback, before the playlist address is added.
/// </summary>
/// <param name="PlaybackId">The random playback identifier.</param>
/// <param name="IsPreview">Whether only the preview will play.</param>
/// <param name="CountAfterSeconds">Seconds of listening that count as a play, or null when it never counts.</param>
internal sealed record StartedPlayback(Guid PlaybackId, bool IsPreview, int? CountAfterSeconds);
