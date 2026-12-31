namespace SoundWave.Streaming.Configs;

/// <summary>
/// Settings for playing tracks. Every value has a working default.
/// </summary>
public sealed class StreamingConfig
{
    /// <summary>
    /// Configuration section name in <c>appsettings.json</c>.
    /// </summary>
    public const string SectionName = "Streaming";

    /// <summary>
    /// How long the temporary link of each segment works, in minutes.
    /// </summary>
    public int SegmentLinkMinutes { get; set; } = 60;

    /// <summary>
    /// How long a started playback can load its playlist again, in hours.
    /// </summary>
    public int PlaybackHours { get; set; } = 12;

    /// <summary>
    /// Seconds of listening that count as a play. Tracks shorter than twice this count at half their length.
    /// </summary>
    public int CountAfterSeconds { get; set; } = 30;
}
