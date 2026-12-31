using SoundWave.SharedKernel.Storage;
using System.Text;
using System.Text.RegularExpressions;

namespace SoundWave.Streaming.Services;

/// <summary>
/// Turns a stored HLS playlist into one the player can use, by replacing each segment name with a temporary download link.
/// </summary>
/// <remarks>
/// Input stored in RustFS (<c>audio/hls/{trackId}/{fileId}/playlist.m3u8</c>):
/// <code>
/// #EXTM3U
/// #EXTINF:6.000,
/// seg_0.ts
/// </code>
/// Output returned to <c>hls.js</c> (audio chunks download straight from RustFS, never through the API):
/// <code>
/// #EXTM3U
/// #EXTINF:6.000,
/// http://localhost:9000/soundwave-storage/audio/hls/{trackId}/{fileId}/seg_0.ts?X-Amz-Signature=...
/// </code>
/// </remarks>
/// <param name="storageService">Creates the temporary links.</param>
internal sealed partial class HlsPlaylistSigningService(IObjectStorageService storageService) : IHlsPlaylistSigningService
{
    #region Public Methods

    /// <inheritdoc />
    public async Task<string> SignSegmentsAsync(
        string playlist,
        string playlistKey,
        TimeSpan linkLifetime,
        CancellationToken cancellationToken)
    {
        var folder = playlistKey[..(playlistKey.LastIndexOf('/') + 1)];
        var result = new StringBuilder();

        foreach (var line in playlist.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // Tag lines (#EXTM3U, #EXTINF, #EXT-X-ENDLIST, etc.) stay unchanged
            if (line.StartsWith('#'))
            {
                result.Append(line).Append('\n');
                continue;
            }

            // Plain .ts filename in the same folder only — rejects traversal (../other/seg_0.ts) or external URLs so we never sign another file
            if (!SegmentName().IsMatch(line))
                throw new InvalidDataException($"Playlist '{playlistKey}' has an unexpected line: '{line}'.");

            result.Append(await storageService.GenerateDownloadUrlAsync(folder + line, linkLifetime, cancellationToken)).Append('\n');
        }

        return result.ToString();
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Matches a plain segment file name, without folders.
    /// </summary>
    /// <returns>The compiled expression.</returns>
    [GeneratedRegex(@"\A[A-Za-z0-9_]+\.ts\z")]
    private static partial Regex SegmentName();

    #endregion
}
