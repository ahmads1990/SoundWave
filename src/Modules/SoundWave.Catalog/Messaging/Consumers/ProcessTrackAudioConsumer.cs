using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;

namespace SoundWave.Catalog.Messaging.Consumers;

/// <summary>
/// Turns an uploaded audio file into a track people can play, once the raw file has arrived in object storage.
/// </summary>
/// <remarks>
/// FileMetadata is always saved before TrackFile. If the API stops in between, the TrackFile is still Processing,
/// so the stuck-track job picks it up.
/// </remarks>
internal sealed class ProcessTrackAudioConsumer(
    ITrackFileRepository trackFileRepository,
    IFileMetadataRepository fileMetadataRepository,
    IFileTransferService fileTransferService,
    FileMetadataValidator fileValidator,
    IAudioTranscodingService transcodingService,
    IOptions<AudioProcessingConfig> options,
    ILogger<ProcessTrackAudioConsumer> logger)
    : IConsumer<TrackReadyForValidationEvent>
{
    #region Constants

    /// <summary>Prefix for per-attempt temporary working directories.</summary>
    private const string TempDirectoryPrefix = "soundwave-";

    /// <summary>Base file name used when saving the downloaded raw audio locally.</summary>
    private const string RawFileBaseName = "raw";

    /// <summary>Content type of HLS transport stream segments.</summary>
    private const string SegmentContentType = "video/mp2t";

    /// <summary>Content type of HLS playlist manifests.</summary>
    private const string PlaylistContentType = "application/vnd.apple.mpegurl";

    #endregion

    #region Public Methods

    /// <summary>
    /// Processes the file if it is still waiting. Bad audio marks the track Failed.
    /// Any other problem puts it back in line and rethrows, so the message is retried.
    /// </summary>
    public async Task Consume(ConsumeContext<TrackReadyForValidationEvent> context)
    {
        var fileId = context.Message.FileId;
        var cancellationToken = context.CancellationToken;

        // Quick retries follow each other within a few minutes. Counting them would fail good tracks during a short storage outage
        var isQuickRetry = context.GetRetryAttempt() > 0;

        var trackFile = await trackFileRepository.TryClaimAsync(fileId, isQuickRetry, cancellationToken);
        if (trackFile is null)
        {
            logger.LogInformation("Skipped file {FileId}: it is not waiting to be processed", fileId);
            return;
        }

        var workDirectory = Directory.CreateTempSubdirectory(TempDirectoryPrefix);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(options.Value.TimeoutMinutes));

            await ConvertAsync(trackFile, fileId, workDirectory, timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Processing track {TrackId} (file {FileId}) was interrupted", trackFile.TrackId, fileId);

            // The token may already be cancelled, but the track must still be released
            await ReleaseAsync(trackFile, fileId, CancellationToken.None);
            throw;
        }
        finally
        {
            DeleteWorkDirectory(workDirectory);
        }
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Downloads, validates, converts and uploads the audio, then saves the outcome.
    /// </summary>
    private async Task ConvertAsync(TrackFile trackFile, Guid fileId, DirectoryInfo workDirectory, CancellationToken cancellationToken)
    {
        var file = await fileMetadataRepository.GetByIdAsync(fileId, cancellationToken);
        if (file is not null)
        {
            file.MarkProcessing();
            await fileMetadataRepository.UpdateAsync(file, cancellationToken);
        }

        var storageKey = trackFile.RawFilePath!;
        var rawPath = Path.Combine(workDirectory.FullName, RawFileBaseName + Path.GetExtension(storageKey));

        var download = await fileTransferService.DownloadToFileAsync(
            storageKey,
            rawPath,
            FileMetadataValidator.DefaultMaxAudioSizeBytes,
            cancellationToken);
        if (!download.IsSuccess)
        {
            await FailAsync(trackFile, fileId, download.ErrorMessage!, cancellationToken);
            return;
        }

        var validation = ValidateAudioFile(rawPath, Path.GetFileName(storageKey));
        if (!validation.IsSuccess)
        {
            await FailAsync(trackFile, fileId, validation.ErrorMessage!, cancellationToken);
            return;
        }

        var transcode = await transcodingService.TranscodeAsync(rawPath, workDirectory.FullName, cancellationToken);
        if (!transcode.IsSuccess)
        {
            await FailAsync(trackFile, fileId, transcode.ErrorMessage!, cancellationToken);
            return;
        }

        await UploadHlsAsync(trackFile.TrackId, fileId, transcode.Data!, cancellationToken);
        await CompleteAsync(trackFile, fileId, download.Data, transcode.Data!.DurationSeconds, cancellationToken);
    }

    /// <summary>
    /// Checks that the downloaded file matches an allowed audio extension, size, and binary signature.
    /// </summary>
    private Result<SharedKernelError, ValidatedFileMetadata> ValidateAudioFile(string rawPath, string fileName)
    {
        using var rawStream = File.OpenRead(rawPath);
        return fileValidator.ValidateAudio(rawStream, fileName);
    }

    /// <summary>
    /// Uploads all segments before uploading playlists, so playlists never point to missing segments.
    /// </summary>
    private async Task UploadHlsAsync(Guid trackId, Guid fileId, HlsFiles hls, CancellationToken cancellationToken)
    {
        var segments = new List<LocalFileUpload>(hls.SegmentPaths.Count);
        for (var index = 0; index < hls.SegmentPaths.Count; index++)
        {
            segments.Add(new LocalFileUpload(StorageKeyGenerator.HlsSegment(trackId, fileId, index), hls.SegmentPaths[index]));
        }

        var previewSegments = new List<LocalFileUpload>(hls.PreviewSegmentPaths.Count);
        for (var index = 0; index < hls.PreviewSegmentPaths.Count; index++)
        {
            previewSegments.Add(new LocalFileUpload(StorageKeyGenerator.PreviewSegment(trackId, fileId, index), hls.PreviewSegmentPaths[index]));
        }

        await fileTransferService.UploadFilesAsync(fileId, segments, SegmentContentType, cancellationToken);
        await fileTransferService.UploadFilesAsync(fileId, previewSegments, SegmentContentType, cancellationToken);

        await fileTransferService.UploadFileAsync(fileId, StorageKeyGenerator.HlsPlaylist(trackId, fileId), hls.PlaylistPath, PlaylistContentType, cancellationToken);
        await fileTransferService.UploadFileAsync(fileId, StorageKeyGenerator.PreviewPlaylist(trackId, fileId), hls.PreviewPlaylistPath, PlaylistContentType, cancellationToken);
    }

    /// <summary>
    /// Makes the track playable and saves its real length.
    /// </summary>
    private async Task CompleteAsync(TrackFile trackFile, Guid fileId, long sizeBytes, int durationSeconds, CancellationToken cancellationToken)
    {
        var file = await fileMetadataRepository.GetByIdAsync(fileId, cancellationToken);
        if (file is not null)
        {
            file.MarkAvailable(sizeBytes);
            await fileMetadataRepository.UpdateAsync(file, cancellationToken);
        }

        var saved = await trackFileRepository.TryMarkAvailableAsync(
            trackFile.TrackId,
            fileId,
            StorageKeyGenerator.HlsPlaylist(trackFile.TrackId, fileId),
            StorageKeyGenerator.PreviewPlaylist(trackFile.TrackId, fileId),
            durationSeconds,
            cancellationToken);

        if (!saved)
        {
            logger.LogInformation("Track {TrackId} no longer uses file {FileId}, so its result was ignored", trackFile.TrackId, fileId);
            return;
        }

        logger.LogInformation("Track {TrackId} is ready to play ({DurationSeconds}s)", trackFile.TrackId, durationSeconds);
    }

    /// <summary>
    /// Marks the track Failed. The artist sees the reason and has to upload again.
    /// </summary>
    private async Task FailAsync(TrackFile trackFile, Guid fileId, string reason, CancellationToken cancellationToken)
    {
        var file = await fileMetadataRepository.GetByIdAsync(fileId, cancellationToken);
        if (file is not null)
        {
            file.MarkFailed(reason);
            await fileMetadataRepository.UpdateAsync(file, cancellationToken);
        }

        var saved = await trackFileRepository.TryMarkFailedAsync(trackFile.TrackId, fileId, reason, cancellationToken);
        if (!saved)
        {
            logger.LogInformation("Track {TrackId} no longer uses file {FileId}, so its failure was ignored", trackFile.TrackId, fileId);
            return;
        }

        logger.LogWarning("Processing track {TrackId} (file {FileId}) failed: {Reason}", trackFile.TrackId, fileId, reason);
    }

    /// <summary>
    /// Puts an interrupted track back in line, or marks it Failed when it has used all its attempts.
    /// </summary>
    private async Task ReleaseAsync(TrackFile trackFile, Guid fileId, CancellationToken cancellationToken)
    {
        if (!trackFile.HasAttemptsLeft(options.Value.MaxAttempts))
        {
            await FailAsync(trackFile, fileId, TrackFile.NoAttemptsLeftReason, cancellationToken);
            return;
        }

        var file = await fileMetadataRepository.GetByIdAsync(fileId, cancellationToken);
        if (file is not null)
        {
            file.MarkPendingValidation();
            await fileMetadataRepository.UpdateAsync(file, cancellationToken);
        }

        var returned = await trackFileRepository.TryReturnToQueueAsync(trackFile.TrackId, fileId, cancellationToken);
        if (!returned)
            logger.LogInformation("Track {TrackId} no longer uses file {FileId}, so its release was ignored", trackFile.TrackId, fileId);
    }

    /// <summary>
    /// Deletes the temp files. A failure is only logged, because the track itself is fine.
    /// </summary>
    private void DeleteWorkDirectory(DirectoryInfo workDirectory)
    {
        try
        {
            workDirectory.Delete(recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete temp folder {Path}", workDirectory.FullName);
        }
    }

    #endregion
}
