namespace SoundWave.Catalog.Services;

/// <summary>
/// Verified audio stream metadata extracted via ffprobe.
/// </summary>
public sealed record AudioProbeResult(
    string CodecName,
    int SampleRate,
    int Channels,
    double DurationSecondsExact,
    int DurationSeconds);

/// <summary>
/// Local filesystem outputs produced by HLS transcoding (full + 30s preview).
/// </summary>
public sealed record HlsPackageResult(
    string FullPlaylistFilePath,
    IReadOnlyList<string> FullSegmentFilePaths,
    string PreviewPlaylistFilePath,
    IReadOnlyList<string> PreviewSegmentFilePaths,
    AudioProbeResult Probe);

/// <summary>
/// Exception thrown when ffprobe or ffmpeg fails to inspect or transcode audio.
/// </summary>
public sealed class AudioTranscodingException(
    string message,
    bool isPermanentMediaError = true,
    Exception? innerException = null) : Exception(message, innerException)
{
    public bool IsPermanentMediaError { get; } = isPermanentMediaError;
}

/// <summary>
/// Probes and transcodes validated raw audio files into HLS playlists and TS segments.
/// </summary>
public interface IAudioTranscodingService
{
    Task<AudioProbeResult> ProbeAsync(string inputFilePath, CancellationToken cancellationToken = default);

    Task<HlsPackageResult> TranscodeToHlsAsync(
        string inputFilePath,
        string outputDirectory,
        CancellationToken cancellationToken = default);
}
