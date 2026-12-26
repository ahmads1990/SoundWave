using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Configs;
using SoundWave.SharedKernel.Common;
using System.Diagnostics;
using System.Globalization;

namespace SoundWave.Catalog.Services;

/// <summary>
/// Converts audio with the ffmpeg and ffprobe command-line tools.
/// </summary>
internal sealed class FFmpegAudioTranscodingService(
    IOptions<AudioProcessingConfig> options,
    ILogger<FFmpegAudioTranscodingService> logger)
    : IAudioTranscodingService
{
    #region Constants

    /// <summary>File name of the full-length HLS playlist.</summary>
    private const string FullPlaylistFileName = "playlist.m3u8";

    /// <summary>File name of the preview HLS playlist.</summary>
    private const string PreviewPlaylistFileName = "preview.m3u8";

    /// <summary>File name prefix for full-length HLS segments.</summary>
    private const string FullSegmentPrefix = "seg_";

    /// <summary>File name prefix for preview HLS segments.</summary>
    private const string PreviewSegmentPrefix = "preview_seg_";

    /// <summary>File extension for HLS transport stream segments.</summary>
    private const string SegmentExtension = ".ts";

    /// <summary>Target audio sample rate in Hz.</summary>
    private const string AudioSampleRate = "44100";

    /// <summary>Target audio channel count.</summary>
    private const string AudioChannels = "2";

    #endregion

    #region Fields

    /// <summary>Tool paths and encoding settings.</summary>
    private readonly AudioProcessingConfig _config = options.Value;

    #endregion

    #region Public Methods

    /// <inheritdoc />
    public async Task<Result<CatalogError, HlsFiles>> TranscodeAsync(
        string inputPath,
        string outputDirectory,
        CancellationToken cancellationToken)
    {
        if (await GetDurationAsync(inputPath, cancellationToken) is null)
            return Result<CatalogError, HlsFiles>.Failure(CatalogError.FileValidationFailed, "The file is not a playable audio file.");

        var playlistPath = Path.Combine(outputDirectory, FullPlaylistFileName);
        var previewPlaylistPath = Path.Combine(outputDirectory, PreviewPlaylistFileName);
        await ConvertAsync(inputPath, playlistPath, previewPlaylistPath, cancellationToken);

        // ffmpeg reports success on some corrupt files and writes an empty stream, so check what it produced
        var duration = await GetDurationAsync(playlistPath, cancellationToken);
        if (duration is null)
            return Result<CatalogError, HlsFiles>.Failure(CatalogError.FileValidationFailed, "The audio file is corrupt and cannot be played.");

        return Result<CatalogError, HlsFiles>.Success(new HlsFiles(
            Math.Max(1, (int)Math.Round(duration.Value)),
            playlistPath,
            GetSegments(outputDirectory, FullSegmentPrefix),
            previewPlaylistPath,
            GetSegments(outputDirectory, PreviewSegmentPrefix)));
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Returns the length of the first audio stream in seconds, or null when the file has no readable audio.
    /// </summary>
    private async Task<double?> GetDurationAsync(string path, CancellationToken cancellationToken)
    {
        string[] arguments =
        [
            "-v", "error",
            "-protocol_whitelist", "file",
            "-select_streams", "a:0",
            "-show_entries", "stream=codec_type:format=duration",
            "-of", "default=noprint_wrappers=1",
            path
        ];

        var (exitCode, output, _) = await RunAsync(_config.FfprobePath, arguments, cancellationToken);
        var lines = output.Split('\n', StringSplitOptions.TrimEntries);
        if (exitCode != 0 || !lines.Contains("codec_type=audio"))
            return null;

        var duration = lines.FirstOrDefault(line => line.StartsWith("duration="))?["duration=".Length..];
        return double.TryParse(duration, CultureInfo.InvariantCulture, out var seconds) && seconds > 0 ? seconds : null;
    }

    /// <summary>
    /// Creates the full stream and the preview in one ffmpeg run, so the input is decoded only once.
    /// </summary>
    private async Task ConvertAsync(
        string inputPath,
        string playlistPath,
        string previewPlaylistPath,
        CancellationToken cancellationToken)
    {
        string[] arguments =
        [
            "-nostdin", "-v", "error",
            "-protocol_whitelist", "file",
            "-i", inputPath,
            .. HlsOutput(playlistPath, $"{FullSegmentPrefix}%d{SegmentExtension}"),
            "-t", _config.PreviewSeconds.ToString(),
            .. HlsOutput(previewPlaylistPath, $"{PreviewSegmentPrefix}%d{SegmentExtension}")
        ];

        var (exitCode, _, errors) = await RunAsync(_config.FfmpegPath, arguments, cancellationToken);
        if (exitCode != 0)
            throw new InvalidOperationException($"ffmpeg exited with code {exitCode}: {errors}");

        if (errors.Length > 0)
            logger.LogWarning("ffmpeg converted '{InputPath}' with errors: {Errors}", inputPath, errors);
    }

    /// <summary>
    /// Builds the ffmpeg arguments for one AAC stream, with its segments next to the playlist.
    /// Only audio is mapped, because cover art inside the file would be treated as video.
    /// </summary>
    private string[] HlsOutput(string playlistPath, string segmentName) =>
    [
        "-map", "0:a:0",
        "-c:a", "aac",
        "-b:a", $"{_config.BitrateKbps}k",
        "-ar", AudioSampleRate,
        "-ac", AudioChannels,
        "-f", "hls",
        "-hls_time", _config.SegmentSeconds.ToString(),
        "-hls_list_size", "0",
        "-hls_segment_filename", Path.Combine(Path.GetDirectoryName(playlistPath)!, segmentName),
        playlistPath
    ];

    /// <summary>
    /// Lists segments by number, because sorting by name would put seg_10 before seg_2.
    /// </summary>
    private static List<string> GetSegments(string directory, string prefix)
    {
        var count = Directory.GetFiles(directory, $"{prefix}*{SegmentExtension}").Length;
        return [.. Enumerable.Range(0, count).Select(index => Path.Combine(directory, $"{prefix}{index}{SegmentExtension}"))];
    }

    /// <summary>
    /// Runs a tool to the end and returns its exit code and output. Cancelling kills the tool.
    /// </summary>
    private static async Task<(int ExitCode, string Output, string Errors)> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        process.Start();

        try
        {
            // Read both while the tool runs: it blocks when either one fills up
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            return (process.ExitCode, await output, (await errors).Trim());
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
    }

    #endregion
}
