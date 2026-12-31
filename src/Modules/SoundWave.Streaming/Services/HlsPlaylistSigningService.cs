using SoundWave.SharedKernel.Storage;
using System.Text;
using System.Text.RegularExpressions;

namespace SoundWave.Streaming.Services;

/// <summary>
/// Turns a stored HLS playlist into one the player can use, by replacing each segment name with a temporary download link.
/// </summary>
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
            if (line.StartsWith('#'))
            {
                result.Append(line).Append('\n');
                continue;
            }

            // Anything else could sign a file outside this folder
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
