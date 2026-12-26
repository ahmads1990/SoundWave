using SoundWave.Catalog.Common;
using SoundWave.SharedKernel.Common;

namespace SoundWave.Catalog.Services;

/// <summary>
/// Converts an audio file into HLS streams a browser can play.
/// </summary>
internal interface IAudioTranscodingService
{
    #region Public Methods

    /// <summary>
    /// Writes the full stream and the preview into <paramref name="outputDirectory"/> and returns the files.
    /// Fails when the file has no playable audio, and throws when the conversion itself breaks and may work on a retry.
    /// </summary>
    Task<Result<CatalogError, HlsFiles>> TranscodeAsync(string inputPath, string outputDirectory, CancellationToken cancellationToken);

    #endregion
}
