namespace SoundWave.Streaming.Services;

/// <summary>
/// Rewrites an in-memory HLS playlist so every segment file name becomes a temporary storage download link.
/// </summary>
internal interface IHlsPlaylistSigningService
{
    /// <summary>
    /// Replaces each segment file name with a temporary download URL. Tag lines stay unchanged.
    /// </summary>
    /// <param name="playlist">The stored playlist text.</param>
    /// <param name="playlistKey">Storage key of the playlist. Its segments live in the same folder.</param>
    /// <param name="linkLifetime">How long each link works.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The playlist text with temporary links.</returns>
    /// <exception cref="InvalidDataException">A line is neither a tag nor a plain segment name.</exception>
    Task<string> SignSegmentsAsync(
        string playlist,
        string playlistKey,
        TimeSpan linkLifetime,
        CancellationToken cancellationToken);
}
