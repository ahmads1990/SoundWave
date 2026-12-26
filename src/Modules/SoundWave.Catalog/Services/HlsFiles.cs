namespace SoundWave.Catalog.Services;

/// <summary>
/// The HLS files made from one track, on the local disk.
/// </summary>
/// <param name="DurationSeconds">Real length of the track.</param>
/// <param name="PlaylistPath">Playlist of the full track.</param>
/// <param name="SegmentPaths">Segments of the full track, in playback order.</param>
/// <param name="PreviewPlaylistPath">Playlist of the preview.</param>
/// <param name="PreviewSegmentPaths">Segments of the preview, in playback order.</param>
internal sealed record HlsFiles(
    int DurationSeconds,
    string PlaylistPath,
    IReadOnlyList<string> SegmentPaths,
    string PreviewPlaylistPath,
    IReadOnlyList<string> PreviewSegmentPaths);
