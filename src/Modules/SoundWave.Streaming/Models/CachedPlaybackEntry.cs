namespace SoundWave.Streaming.Models;

/// <summary>
/// Redis JSON payload for one started listen of a track, kept until it expires.
/// </summary>
/// <param name="TrackId">The track being played.</param>
/// <param name="FileId">The audio file it started with. A replaced file ends the playback.</param>
/// <param name="UserId">The listener, or null for a guest.</param>
/// <param name="IsPreview">Whether only the preview may be played.</param>
/// <param name="StartedAt">When it started, in UTC.</param>
/// <param name="CountAfterSeconds">Seconds of listening that count as a play, or null when it never counts.</param>
internal sealed record CachedPlaybackEntry(
    Guid TrackId,
    Guid FileId,
    Guid? UserId,
    bool IsPreview,
    DateTime StartedAt,
    int? CountAfterSeconds);
