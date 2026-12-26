using Hangfire;
using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;

namespace SoundWave.Catalog.Jobs;

/// <summary>
/// Hangfire recurring job that finds tracks left in <see cref="FileStatus.Processing"/>, usually because the API stopped
/// while converting them. Queues them again, or marks them Failed when they have used all their attempts.
/// </summary>
internal sealed class DetectStuckProcessingTracksJob(
    ITrackFileRepository trackFileRepository,
    IFileMetadataRepository fileMetadataRepository,
    IBus bus,
    IOptions<DetectStuckProcessingTracksConfig> jobOptions,
    IOptions<AudioProcessingConfig> audioOptions,
    ILogger<DetectStuckProcessingTracksJob> logger)
    : IDetectStuckProcessingTracksJob
{
    #region Public Methods

    /// <inheritdoc />
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var startedBefore = DateTime.UtcNow - jobOptions.Value.GetTimeoutTimeSpan();
        var batchSize = jobOptions.Value.BatchSize > 0 ? jobOptions.Value.BatchSize : 100;
        var stuckTracks = await trackFileRepository.GetStuckAsync(startedBefore, batchSize, cancellationToken);
        var retriedCount = 0;

        foreach (var trackFile in stuckTracks)
        {
            try
            {
                if (await RetryOrFailAsync(trackFile, cancellationToken))
                    retriedCount++;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not retry stuck track {TrackId}", trackFile.TrackId);
            }
        }

        logger.LogInformation("DetectStuckProcessingTracksJob found {StuckCount} stuck track(s) and queued {RetriedCount} again", stuckTracks.Count, retriedCount);
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Queues the track again and returns true, or marks it Failed when it has used all its attempts.
    /// Does nothing when the upload was replaced or is no longer processing.
    /// </summary>
    private async Task<bool> RetryOrFailAsync(TrackFile trackFile, CancellationToken cancellationToken)
    {
        var fileId = trackFile.FileId!.Value;
        var canRetry = trackFile.HasAttemptsLeft(audioOptions.Value.MaxAttempts);

        // FileMetadata first: if this stops halfway, the track is still Processing and the next run finds it again
        var file = await fileMetadataRepository.GetByIdAsync(fileId, cancellationToken);
        if (file is not null)
        {
            if (canRetry)
                file.MarkPendingValidation();
            else
                file.MarkFailed(TrackFile.NoAttemptsLeftReason);

            await fileMetadataRepository.UpdateAsync(file, cancellationToken);
        }

        if (!canRetry)
        {
            var markedFailed = await trackFileRepository.TryMarkFailedAsync(
                trackFile.TrackId,
                fileId,
                TrackFile.NoAttemptsLeftReason,
                cancellationToken);

            if (!markedFailed)
            {
                logger.LogInformation("Track {TrackId} no longer uses file {FileId}, so stuck-track failure was ignored", trackFile.TrackId, fileId);
                return false;
            }

            logger.LogWarning("Processing track {TrackId} (file {FileId}) failed: no attempts left", trackFile.TrackId, fileId);
            return false;
        }

        var returned = await trackFileRepository.TryReturnToQueueAsync(trackFile.TrackId, fileId, cancellationToken);
        if (!returned)
        {
            logger.LogInformation("Track {TrackId} no longer uses file {FileId}, so stuck-track retry was ignored", trackFile.TrackId, fileId);
            return false;
        }

        // If this publish is lost, ReconcileStaleValidationsJob sends the event later
        await bus.Publish(new TrackReadyForValidationEvent(fileId, trackFile.RawFilePath!), cancellationToken);
        return true;
    }

    #endregion
}
