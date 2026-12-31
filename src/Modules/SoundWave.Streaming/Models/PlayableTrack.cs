namespace SoundWave.Streaming.Models;

/// <summary>
/// What Streaming needs to know about a track that is ready to play.
/// </summary>
/// <param name="FileId">The current audio file.</param>
/// <param name="DurationSeconds">Real length of the audio.</param>
/// <param name="HlsPlaylistPath">Storage key of the full playlist.</param>
/// <param name="PreviewPlaylistPath">Storage key of the preview playlist.</param>
/// <param name="IsPublished">Whether everyone can see the album.</param>
/// <param name="IsOwnedByUser">Whether the given user is an artist on the album. Always false for a guest.</param>
internal sealed record PlayableTrack(
    Guid FileId,
    int DurationSeconds,
    string HlsPlaylistPath,
    string PreviewPlaylistPath,
    bool IsPublished,
    bool IsOwnedByUser);
