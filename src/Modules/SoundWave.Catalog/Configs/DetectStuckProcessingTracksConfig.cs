using SoundWave.Catalog.Common;

namespace SoundWave.Catalog.Configs;

/// <summary>
/// Configuration settings for the Hangfire <c>DetectStuckProcessingTracksJob</c>.
/// Controls recurring execution schedule, stuck processing timeout threshold, batch size, and job identifier.
/// </summary>
public sealed class DetectStuckProcessingTracksConfig
{
    /// <summary>
    /// Configuration section path in <c>appsettings.json</c>.
    /// </summary>
    public const string SectionPath = Constants.Jobs.DetectStuckProcessingTracksSection;

    /// <summary>
    /// Unique Hangfire recurring job identifier.
    /// Defaults to <c>detect-stuck-processing-tracks</c>.
    /// </summary>
    public string JobId { get; set; } = "detect-stuck-processing-tracks";

    /// <summary>
    /// Cron expression defining when the stuck-processing detector executes.
    /// Defaults to every 10 minutes (<c>*/10 * * * *</c>).
    /// </summary>
    public string CronExpression { get; set; } = "*/10 * * * *";

    /// <summary>
    /// Timeout in minutes beyond which a track file in Processing counts as stuck and is tried again.
    /// Must be longer than <see cref="AudioProcessingConfig.TimeoutMinutes"/>. Defaults to 30 minutes.
    /// </summary>
    public int StuckTimeoutMinutes { get; set; } = 30;

    /// <summary>
    /// Maximum number of stuck processing track files processed per execution.
    /// Defaults to 100.
    /// </summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// Calculates the effective timeout duration for stuck processing detection.
    /// </summary>
    /// <returns>A <see cref="TimeSpan"/> representing the configured timeout threshold.</returns>
    public TimeSpan GetTimeoutTimeSpan() =>
        TimeSpan.FromMinutes(StuckTimeoutMinutes > 0 ? StuckTimeoutMinutes : 30);
}
