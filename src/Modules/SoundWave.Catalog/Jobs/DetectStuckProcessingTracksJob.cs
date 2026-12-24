using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Catalog.Jobs;

/// <summary>
/// Hangfire recurring job that detects <c>Catalog.TrackFiles</c> stuck in <see cref="FileStatus.Processing"/>
/// past the configured timeout threshold and transitions them (along with their <see cref="FileMetadata"/>) to <see cref="FileStatus.Failed"/>.
/// </summary>
internal sealed class DetectStuckProcessingTracksJob : IDetectStuckProcessingTracksJob
{
    private readonly CatalogDbContext _catalogDbContext;
    private readonly TrackProcessingState _processingState;
    private readonly DetectStuckProcessingTracksConfig _config;
    private readonly ILogger<DetectStuckProcessingTracksJob> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DetectStuckProcessingTracksJob"/> class.
    /// </summary>
    public DetectStuckProcessingTracksJob(
        CatalogDbContext catalogDbContext,
        TrackProcessingState processingState,
        IOptions<DetectStuckProcessingTracksConfig> configOptions,
        ILogger<DetectStuckProcessingTracksJob> logger)
    {
        _catalogDbContext = catalogDbContext;
        _processingState = processingState;
        _config = configOptions.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var timeout = _config.GetTimeoutTimeSpan();
        var cutoffUtc = DateTime.UtcNow - timeout;
        var batchSize = _config.BatchSize > 0 ? _config.BatchSize : 100;

        _logger.LogInformation("Starting DetectStuckProcessingTracksJob with cutoff threshold: {CutoffUtc} (timeout {Timeout})", cutoffUtc, timeout);

        var stuckTracks = await _catalogDbContext.TrackFiles
            .AsNoTracking()
            .Where(tf => !tf.IsDeleted
                && tf.Status == FileStatus.Processing
                && tf.ProcessingStartedAt != null
                && tf.ProcessingStartedAt <= cutoffUtc)
            .OrderBy(tf => tf.ProcessingStartedAt)
            .Take(batchSize)
            .Select(tf => new { tf.TrackId, tf.FileId, tf.ProcessingStartedAt })
            .ToListAsync(cancellationToken);

        if (stuckTracks.Count == 0)
        {
            _logger.LogInformation("DetectStuckProcessingTracksJob completed: no stuck processing track files found.");
            return;
        }

        _logger.LogInformation("Found {Count} stuck processing track file(s) to mark failed.", stuckTracks.Count);

        var failureReason = $"Audio processing timed out after {timeout.TotalMinutes:0} minutes.";
        var failedCount = 0;
        var skippedCount = 0;
        var errorCount = 0;

        foreach (var item in stuckTracks)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("DetectStuckProcessingTracksJob cancelled early after processing {FailedCount} record(s).", failedCount);
                break;
            }

            try
            {
                if (await _processingState.MarkFailedAsync(item.TrackId, item.FileId, failureReason, cancellationToken, cutoffUtc))
                    failedCount++;
                else
                    skippedCount++;
            }
            catch (Exception ex)
            {
                errorCount++;
                _logger.LogError(ex, "Failed to transition stuck TrackFile for Track '{TrackId}' (FileId '{FileId}') to Failed.", item.TrackId, item.FileId);
            }
        }

        _logger.LogInformation("DetectStuckProcessingTracksJob finished: {FailedCount} failed, {SkippedCount} skipped, {ErrorCount} error(s).", failedCount, skippedCount, errorCount);
    }
}
