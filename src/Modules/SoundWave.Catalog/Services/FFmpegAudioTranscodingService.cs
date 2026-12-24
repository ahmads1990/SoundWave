using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;

namespace SoundWave.Catalog.Services;

/// <summary>
/// Executes ffprobe and ffmpeg CLI processes to inspect audio streams and produce HLS playlists/segments.
/// </summary>
internal sealed class FFmpegAudioTranscodingService(IOptions<AudioProcessingConfig> options) : IAudioTranscodingService
{
    /// <summary>
    /// Accepted input codecs. PCM (WAV) variants are also accepted, by their <c>pcm_</c> prefix.
    /// </summary>
    private static readonly HashSet<string> AllowedCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp3", "flac", "aac", "alac"
    };

    /// <summary>
    /// Tool paths, encoding settings and the process timeout.
    /// </summary>
    private readonly AudioProcessingConfig _config = options.Value;

    /// <inheritdoc />
    public async Task<AudioProbeResult> ProbeAsync(string inputFilePath, CancellationToken cancellationToken = default)
    {
        var args = new[]
        {
            "-v", "error",
            "-select_streams", "a:0",
            "-show_entries", "stream=codec_name,codec_type,sample_rate,channels",
            "-show_entries", "format=duration",
            "-of", "json",
            inputFilePath
        };

        var (exitCode, stdout, stderr) = await RunProcessAsync(_config.FfprobePath, args, cancellationToken);
        if (exitCode != 0)
        {
            throw new AudioTranscodingException($"ffprobe failed with exit code {exitCode}: {Truncate(stderr, 1000)}");
        }

        return ParseProbeJson(stdout);
    }

    /// <inheritdoc />
    public async Task<HlsPackageResult> TranscodeToHlsAsync(
        string inputFilePath,
        string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(outputDirectory);
        var probe = await ProbeAsync(inputFilePath, cancellationToken);

        var fullPlaylist = Path.Combine(outputDirectory, "playlist.m3u8");
        var fullSegPattern = Path.Combine(outputDirectory, "seg_%d.ts");
        await RunFfmpegHlsAsync(inputFilePath, fullSegPattern, fullPlaylist, previewSeconds: null, cancellationToken);

        var previewPlaylist = Path.Combine(outputDirectory, "preview.m3u8");
        var previewSegPattern = Path.Combine(outputDirectory, "preview_seg_%d.ts");
        await RunFfmpegHlsAsync(inputFilePath, previewSegPattern, previewPlaylist, _config.PreviewDurationSeconds, cancellationToken);

        var fullSegments = GetOrderedSegments(outputDirectory, "seg_", ".ts");
        var previewSegments = GetOrderedSegments(outputDirectory, "preview_seg_", ".ts");

        if (!File.Exists(fullPlaylist) || new FileInfo(fullPlaylist).Length == 0 || fullSegments.Count == 0)
            throw new AudioTranscodingException("FFmpeg produced an empty or incomplete full HLS package.");

        if (!File.Exists(previewPlaylist) || new FileInfo(previewPlaylist).Length == 0 || previewSegments.Count == 0)
            throw new AudioTranscodingException("FFmpeg produced an empty or incomplete preview HLS package.");

        // FFmpeg exits cleanly on some corrupt files and writes a stream with no audio, so check the result.
        // Its duration is also the real one: file headers can lie.
        AudioProbeResult output;
        try
        {
            output = await ProbeAsync(fullPlaylist, cancellationToken);
        }
        catch (AudioTranscodingException ex) when (ex.IsPermanentMediaError)
        {
            throw new AudioTranscodingException("The audio file is corrupt and has no playable audio.", innerException: ex);
        }

        var verified = probe with { DurationSecondsExact = output.DurationSecondsExact, DurationSeconds = output.DurationSeconds };

        return new HlsPackageResult(fullPlaylist, fullSegments, previewPlaylist, previewSegments, verified);
    }

    /// <summary>
    /// Encodes the input to AAC and writes one HLS playlist with its segments.
    /// Encodes only the first <paramref name="previewSeconds"/> seconds, or the whole file when null.
    /// </summary>
    private async Task RunFfmpegHlsAsync(
        string inputFilePath,
        string segmentPattern,
        string playlistPath,
        int? previewSeconds,
        CancellationToken cancellationToken)
    {
        var args = new List<string> { "-y", "-v", "error", "-i", inputFilePath, "-vn" };

        if (previewSeconds.HasValue)
        {
            args.Add("-t");
            args.Add(previewSeconds.Value.ToString(CultureInfo.InvariantCulture));
        }

        args.AddRange(
        [
            "-c:a", "aac",
            "-b:a", $"{_config.AudioBitrateKbps}k",
            "-ac", _config.Channels.ToString(CultureInfo.InvariantCulture),
            "-ar", _config.SampleRateHz.ToString(CultureInfo.InvariantCulture),
            "-hls_time", _config.SegmentDurationSeconds.ToString(CultureInfo.InvariantCulture),
            "-hls_list_size", "0",
            "-hls_segment_filename", segmentPattern,
            playlistPath
        ]);

        var (exitCode, _, stderr) = await RunProcessAsync(_config.FfmpegPath, args, cancellationToken);
        if (exitCode != 0)
        {
            throw new AudioTranscodingException($"ffmpeg failed with exit code {exitCode}: {Truncate(stderr, 1000)}");
        }
    }

    /// <summary>
    /// Runs a command-line tool and returns its exit code and output.
    /// Kills the tool on cancellation or timeout. A timeout or a tool that cannot start is reported as retryable.
    /// </summary>
    private async Task<(int ExitCode, string Stdout, string Stderr)> RunProcessAsync(
        string executable,
        IEnumerable<string> arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new AudioTranscodingException($"Failed to start process '{executable}'.", isPermanentMediaError: false);
            }
        }
        catch (Win32Exception ex)
        {
            throw new AudioTranscodingException($"Executable '{executable}' could not be launched: {ex.Message}", isPermanentMediaError: false, ex);
        }

        var timeoutSeconds = _config.ProcessTimeoutSeconds > 0 ? _config.ProcessTimeoutSeconds : 300;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            return (process.ExitCode, stdout, stderr);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best-effort cleanup on cancellation/timeout
            }

            if (cancellationToken.IsCancellationRequested)
                throw;

            throw new AudioTranscodingException($"Process '{executable}' timed out after {timeoutSeconds}s.", isPermanentMediaError: false);
        }
    }

    /// <summary>
    /// Reads the ffprobe JSON. Throws if there is no audio stream, the codec is not accepted, or the duration is invalid.
    /// Falls back to 44.1 kHz and stereo when ffprobe does not report them.
    /// </summary>
    private static AudioProbeResult ParseProbeJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0)
                throw new AudioTranscodingException("No audio stream found in uploaded file.");

            var stream = streams[0];
            var codecType = stream.TryGetProperty("codec_type", out var ctEl) ? ctEl.GetString() : null;
            var codecName = stream.TryGetProperty("codec_name", out var cnEl) ? cnEl.GetString() : null;

            if (!string.Equals(codecType, "audio", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(codecName))
                throw new AudioTranscodingException("Uploaded file does not contain a valid audio stream.");

            if (!AllowedCodecs.Contains(codecName) && !codecName.StartsWith("pcm_", StringComparison.OrdinalIgnoreCase))
                throw new AudioTranscodingException($"Unsupported audio codec '{codecName}'.");

            var sampleRate = stream.TryGetProperty("sample_rate", out var srEl) &&
                             int.TryParse(srEl.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSr)
                ? parsedSr
                : 44100;

            var channels = stream.TryGetProperty("channels", out var chEl) && chEl.TryGetInt32(out var parsedCh)
                ? parsedCh
                : 2;

            if (!root.TryGetProperty("format", out var format) ||
                !format.TryGetProperty("duration", out var durEl) ||
                !double.TryParse(durEl.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var durationExact) ||
                double.IsNaN(durationExact) ||
                double.IsInfinity(durationExact) ||
                durationExact <= 0)
            {
                throw new AudioTranscodingException("Uploaded audio file has invalid or zero duration.");
            }

            var durationSeconds = Math.Max(1, (int)Math.Round(durationExact, MidpointRounding.AwayFromZero));
            return new AudioProbeResult(codecName, sampleRate, channels, durationExact, durationSeconds);
        }
        catch (JsonException ex)
        {
            throw new AudioTranscodingException("Failed to parse ffprobe metadata output.", isPermanentMediaError: true, ex);
        }
    }

    /// <summary>
    /// Lists segment files in playback order, sorted by number so <c>seg_10</c> comes after <c>seg_9</c>.
    /// </summary>
    private static List<string> GetOrderedSegments(string directory, string prefix, string extension)
    {
        return Directory.EnumerateFiles(directory, $"{prefix}*{extension}")
            .Select(path => new
            {
                Path = path,
                Index = ParseSegmentIndex(path, prefix, extension)
            })
            .Where(x => x.Index >= 0)
            .OrderBy(x => x.Index)
            .Select(x => x.Path)
            .ToList();
    }

    /// <summary>
    /// Reads the number from a segment file name (<c>seg_12.ts</c> gives 12), or -1 when the name does not match.
    /// </summary>
    internal static int ParseSegmentIndex(string filePath, string prefix, string extension)
    {
        var name = Path.GetFileName(filePath);
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        var indexSpan = name.AsSpan(prefix.Length, name.Length - prefix.Length - extension.Length);
        return int.TryParse(indexSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) ? index : -1;
    }

    /// <summary>
    /// Trims tool output and shortens it so error messages stay a reasonable size.
    /// </summary>
    private static string Truncate(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var trimmed = text.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
