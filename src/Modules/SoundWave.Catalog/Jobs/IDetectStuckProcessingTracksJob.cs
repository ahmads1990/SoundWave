namespace SoundWave.Catalog.Jobs;

/// <summary>
/// Contract for the recurring Hangfire job that retries track files stuck in <c>Processing</c>.
/// </summary>
public interface IDetectStuckProcessingTracksJob
{
    /// <summary>
    /// Scans for track files whose processing duration exceeded the configured timeout and queues them again,
    /// or marks them failed when they have used all their attempts.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token to cancel the execution.</param>
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}
