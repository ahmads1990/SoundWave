using Hangfire;
using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Configs;
using SoundWave.SharedKernel.Interfaces;
using SoundWave.SharedKernel.Interfaces.Jobs;
using SoundWave.SharedKernel.Storage.Events;

namespace SoundWave.SharedKernel.Jobs;

/// <summary>
/// Hangfire recurring job that re-dispatches validation events for uploads stuck in <see cref="FileStatus.PendingValidation"/>.
/// </summary>
public class ReconcileStaleValidationsJob : IReconcileStaleValidationsJob
{
    private readonly IFileMetadataRepository _fileMetadataRepository;
    private readonly IBus _bus;
    private readonly ReconcileStaleValidationsConfig _config;
    private readonly ILogger<ReconcileStaleValidationsJob> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReconcileStaleValidationsJob"/> class.
    /// </summary>
    /// <param name="fileMetadataRepository">The file metadata repository.</param>
    /// <param name="bus">The MassTransit message bus.</param>
    /// <param name="configOptions">The reconciliation job configuration options.</param>
    /// <param name="logger">The logger instance.</param>
    public ReconcileStaleValidationsJob(
        IFileMetadataRepository fileMetadataRepository,
        IBus bus,
        IOptions<ReconcileStaleValidationsConfig> configOptions,
        ILogger<ReconcileStaleValidationsJob> logger)
    {
        _fileMetadataRepository = fileMetadataRepository;
        _bus = bus;
        _config = configOptions.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var cutoffWindow = _config.GetCutoffTimeSpan();
        var cutoffUtc = DateTime.UtcNow - cutoffWindow;
        var batchSize = _config.BatchSize > 0 ? _config.BatchSize : 100;
        var maxAgeHours = _config.MaxValidationAgeHours > 0 ? _config.MaxValidationAgeHours : 24;
        var maxCreatedBeforeUtc = DateTime.UtcNow.AddHours(-maxAgeHours);

        _logger.LogInformation("Starting ReconcileStaleValidationsJob with cutoff threshold: {CutoffUtc} (older than {Window})", cutoffUtc, cutoffWindow);

        var stuckRecords = await _fileMetadataRepository.GetStaleValidationsAsync(cutoffUtc, batchSize, cancellationToken);
        if (stuckRecords.Count == 0)
        {
            _logger.LogInformation("ReconcileStaleValidationsJob completed: no stuck validation records found.");
            return;
        }

        _logger.LogInformation("Found {Count} stuck validation record(s) to reconcile.", stuckRecords.Count);

        var reconciledCount = 0;
        var failedCount = 0;
        var errorCount = 0;

        foreach (var metadata in stuckRecords)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("ReconcileStaleValidationsJob cancelled early after processing {Count} record(s).", reconciledCount);
                break;
            }

            try
            {
                if (metadata.CreatedDate < maxCreatedBeforeUtc)
                {
                    metadata.MarkFailed("Validation timed out after maximum retry window.");
                    await _fileMetadataRepository.UpdateAsync(metadata, cancellationToken);
                    failedCount++;
                    _logger.LogWarning("Marked stuck validation FileMetadata '{FileId}' as Failed after exceeding {Hours}h window.", metadata.Id, maxAgeHours);
                    continue;
                }

                await ValidationEventDispatcher.PublishAsync(metadata, _bus, cancellationToken);
                metadata.UpdatedDate = DateTime.UtcNow;
                await _fileMetadataRepository.UpdateAsync(metadata, cancellationToken);

                reconciledCount++;
                _logger.LogInformation("Re-dispatched validation event for FileMetadata '{FileId}' (Type: {FileType}, StorageKey: '{StorageKey}').", metadata.Id, metadata.Type, metadata.StorageKey);
            }
            catch (Exception ex)
            {
                errorCount++;
                _logger.LogError(ex, "Failed to re-dispatch validation event for FileMetadata '{FileId}'.", metadata.Id);
            }
        }

        _logger.LogInformation("ReconcileStaleValidationsJob finished: {ReconciledCount} event(s) re-dispatched, {FailedCount} timed out, {ErrorCount} error(s).", reconciledCount, failedCount, errorCount);
    }
}
