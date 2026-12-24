namespace SoundWave.Catalog.Services;

/// <summary>
/// Verified audio stream metadata extracted via ffprobe.
/// </summary>
/// <param name="CodecName">Codec name as reported by ffprobe (e.g. <c>mp3</c>, <c>flac</c>).</param>
/// <param name="SampleRate">Sample rate in Hz.</param>
/// <param name="Channels">Number of audio channels.</param>
/// <param name="DurationSecondsExact">Exact duration in seconds.</param>
/// <param name="DurationSeconds">Duration rounded to whole seconds, at least 1.</param>
public sealed record AudioProbeResult(
    string CodecName,
    int SampleRate,
    int Channels,
    double DurationSecondsExact,
    int DurationSeconds);

/// <summary>
/// Local filesystem outputs produced by HLS transcoding (full + short preview).
/// </summary>
/// <param name="FullPlaylistFilePath">Local path of the full-length playlist.</param>
/// <param name="FullSegmentFilePaths">Local paths of the full-length segments, in playback order.</param>
/// <param name="PreviewPlaylistFilePath">Local path of the preview playlist.</param>
/// <param name="PreviewSegmentFilePaths">Local paths of the preview segments, in playback order.</param>
/// <param name="Probe">Codec details of the original file, with the duration of the finished stream.</param>
public sealed record HlsPackageResult(
    string FullPlaylistFilePath,
    IReadOnlyList<string> FullSegmentFilePaths,
    string PreviewPlaylistFilePath,
    IReadOnlyList<string> PreviewSegmentFilePaths,
    AudioProbeResult Probe);

/// <summary>
/// Exception thrown when ffprobe or ffmpeg fails to inspect or transcode audio.
/// </summary>
/// <param name="message">What went wrong; may be shown to the artist as the failure reason.</param>
/// <param name="isPermanentMediaError">True when the file itself is bad; false when a retry may succeed.</param>
/// <param name="innerException">The underlying error, if any.</param>
public sealed class AudioTranscodingException(
    string message,
    bool isPermanentMediaError = true,
    Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>
    /// True when the audio file itself is bad, so retrying cannot help.
    /// False for problems on our side, such as a timeout or a missing FFmpeg install.
    /// </summary>
    public bool IsPermanentMediaError { get; } = isPermanentMediaError;
}

/// <summary>
/// Probes and transcodes validated raw audio files into HLS playlists and TS segments.
/// </summary>
public interface IAudioTranscodingService
{
    /// <summary>
    /// Reads the codec, sample rate, channels and duration of a local audio file.
    /// Throws <see cref="AudioTranscodingException"/> when it is not a supported audio file.
    /// </summary>
    Task<AudioProbeResult> ProbeAsync(string inputFilePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Converts a local audio file into a full HLS stream and a short preview, written to <paramref name="outputDirectory"/>.
    /// Creates the directory if needed; the caller deletes it. Throws <see cref="AudioTranscodingException"/> on failure.
    /// </summary>
    Task<HlsPackageResult> TranscodeToHlsAsync(
        string inputFilePath,
        string outputDirectory,
        CancellationToken cancellationToken = default);
}
