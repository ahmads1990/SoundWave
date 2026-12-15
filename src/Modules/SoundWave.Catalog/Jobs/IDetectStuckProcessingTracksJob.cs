namespace SoundWave.Catalog.Jobs;

/// <summary>
/// Contract for the recurring Hangfire job that detects and fails track files stuck in <c>Processing</c>.
/// </summary>
public interface IDetectStuckProcessingTracksJob
{
    /// <summary>
    /// Scans for track files whose processing duration exceeded the configured timeout and marks them failed.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token to cancel the execution.</param>
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}
