namespace SoundWave.Catalog.Configs;

/// <summary>
/// Settings for converting uploaded tracks to HLS. Every value has a working default.
/// </summary>
public sealed class AudioProcessingConfig
{
    /// <summary>
    /// Configuration section name in <c>appsettings.json</c>.
    /// </summary>
    public const string SectionName = "AudioProcessing";

    /// <summary>
    /// Path to ffmpeg, or just its name when it is on the PATH.
    /// </summary>
    public string FfmpegPath { get; set; } = "ffmpeg";

    /// <summary>
    /// Path to ffprobe, or just its name when it is on the PATH.
    /// </summary>
    public string FfprobePath { get; set; } = "ffprobe";

    /// <summary>
    /// Bitrate of the AAC streams, in kbps.
    /// </summary>
    public int BitrateKbps { get; set; } = 192;

    /// <summary>
    /// Length of each HLS segment, in seconds.
    /// </summary>
    public int SegmentSeconds { get; set; } = 6;

    /// <summary>
    /// Length of the preview, in seconds.
    /// </summary>
    public int PreviewSeconds { get; set; } = 30;

    /// <summary>
    /// Longest one attempt may take, from download to upload.
    /// All quick retries of a message together must stay under RabbitMQ's 30-minute limit.
    /// </summary>
    public int TimeoutMinutes { get; set; } = 4;

    /// <summary>
    /// How many rounds a track gets before it is marked Failed. A round is one try plus its quick retries.
    /// Rounds are 30 to 45 minutes apart, so 10 rounds survive a storage outage of at least 4 hours.
    /// </summary>
    public int MaxAttempts { get; set; } = 10;
}
