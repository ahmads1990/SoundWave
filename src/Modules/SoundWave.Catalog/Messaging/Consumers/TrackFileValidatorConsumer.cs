using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;
using System.Diagnostics.CodeAnalysis;

namespace SoundWave.Catalog.Messaging.Consumers;

/// <summary>
/// Consumes <see cref="TrackReadyForValidationEvent"/>, validates audio signatures,
/// transcodes full and preview HLS outputs, and uploads them. Status changes live in <see cref="TrackProcessingState"/>.
/// </summary>
internal sealed class TrackFileValidatorConsumer(
    IFileMetadataRepository fileMetadataRepository,
    IObjectStorageService storageService,
    FileMetadataValidator validator,
    IAudioTranscodingService transcodingService,
    TrackProcessingState processingState,
    IOptions<AudioProcessingConfig> audioConfig,
    ILogger<TrackFileValidatorConsumer> logger) : IConsumer<TrackReadyForValidationEvent>
{
    #region Constants

    /// <summary>
    /// Folder under the system temp path that holds one working folder per track.
    /// </summary>
    private const string ScratchFolderName = "soundwave-transcode";

    #endregion

    #region Public Methods

    /// <summary>
    /// Entry point: claims the uploaded track, processes it in a temp folder, and always cleans that folder up.
    /// Unexpected errors put the track back to PendingValidation and rethrow so MassTransit retries.
    /// </summary>
    public async Task Consume(ConsumeContext<TrackReadyForValidationEvent> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;

        var fileMetadata = await fileMetadataRepository.GetByIdAsync(message.FileId, ct);
        if (!ShouldProcess(fileMetadata, message.FileId))
            return;

        if (await processingState.TryClaimAsync(fileMetadata, ct) is not { } trackId)
            return;

        var scratchDir = Path.Combine(Path.GetTempPath(), ScratchFolderName, $"{trackId:N}_{message.FileId:N}_{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(scratchDir);
            await ProcessAudioAsync(trackId, message, fileMetadata, scratchDir, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Transient failure processing Track '{TrackId}' (FileId '{FileId}'); resetting to PendingValidation for retry.", trackId, message.FileId);
            await processingState.ResetForRetryAsync(trackId, fileMetadata);
            throw;
        }
        finally
        {
            CleanupScratchDirectory(scratchDir);
        }
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Returns false for messages to ignore: missing or deleted files, non-track files, and files already handled.
    /// </summary>
    private bool ShouldProcess([NotNullWhen(true)] FileMetadata? fileMetadata, Guid fileId)
    {
        if (fileMetadata is null || fileMetadata.IsDeleted)
        {
            logger.LogWarning("Skipping track validation — FileMetadata '{FileId}' not found or deleted.", fileId);
            return false;
        }

        if (fileMetadata.Type != FileType.Track)
        {
            logger.LogWarning("Skipping track validation — FileMetadata '{FileId}' has unexpected type {Type}.", fileId, fileMetadata.Type);
            return false;
        }

        if (fileMetadata.Status is FileStatus.Available or FileStatus.Failed or FileStatus.Processing)
        {
            logger.LogDebug("Skipping duplicate validation for FileMetadata '{FileId}' already in status {Status}.", fileId, fileMetadata.Status);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Runs the pipeline for a claimed track: download and validate, transcode to HLS, upload, mark Available.
    /// Bad audio marks the track Failed; any other error is thrown so the message is retried.
    /// </summary>
    private async Task ProcessAudioAsync(
        Guid trackId,
        TrackReadyForValidationEvent message,
        FileMetadata fileMetadata,
        string scratchDir,
        CancellationToken ct)
    {
        var fileName = string.IsNullOrWhiteSpace(fileMetadata.FileName)
            ? Path.GetFileName(message.StorageKey)
            : fileMetadata.FileName;
        var extension = StorageKeyGenerator.NormalizeExtension(Path.GetExtension(fileName));
        var rawFilePath = Path.Combine(scratchDir, $"raw{extension}");

        var (sizeBytes, error) = await DownloadAndValidateAsync(message.StorageKey, rawFilePath, fileName, ct);
        if (error is not null)
        {
            await processingState.MarkFailedAsync(trackId, message.FileId, error, ct);
            return;
        }

        HlsPackageResult package;
        try
        {
            package = await transcodingService.TranscodeToHlsAsync(rawFilePath, scratchDir, ct);
        }
        catch (AudioTranscodingException ex) when (ex.IsPermanentMediaError)
        {
            await processingState.MarkFailedAsync(trackId, message.FileId, ex.Message, ct);
            return;
        }

        await UploadHlsPackageAsync(trackId, message.FileId, package, ct);
        await processingState.MarkAvailableAsync(trackId, fileMetadata, sizeBytes, package.Probe.DurationSeconds, ct);
    }

    /// <summary>
    /// Saves the raw upload to disk and checks its size and audio signature.
    /// Returns the file size, plus an error message when the file is unusable.
    /// </summary>
    private async Task<(long SizeBytes, string? Error)> DownloadAndValidateAsync(
        string storageKey,
        string destinationPath,
        string fileName,
        CancellationToken ct)
    {
        await using var downloadStream = await storageService.DownloadAsync(storageKey, ct);
        if (downloadStream is null)
            return (0, "Raw audio object missing in storage.");

        const int bufferSize = 81920;
        var buffer = new byte[bufferSize];
        long totalBytes = 0;

        await using (var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, useAsync: true))
        {
            int read;
            while ((read = await downloadStream.ReadAsync(buffer, ct)) > 0)
            {
                totalBytes += read;
                if (totalBytes > FileMetadataValidator.DefaultMaxAudioSizeBytes)
                    return (totalBytes, "Audio file exceeds the maximum allowed size of 50 MB.");

                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            }
        }

        if (totalBytes == 0)
            return (0, "The uploaded file is empty.");

        await using var rawStream = new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var result = validator.ValidateAudio(rawStream, fileName);
        return (totalBytes, result.IsSuccess ? null : result.ErrorMessage ?? "Audio file failed validation.");
    }

    /// <summary>
    /// Uploads the full and preview HLS files. Segments go first, so a playlist never points at missing segments.
    /// </summary>
    private async Task UploadHlsPackageAsync(
        Guid trackId,
        Guid fileId,
        HlsPackageResult package,
        CancellationToken ct)
    {
        var maxConcurrency = audioConfig.Value.MaxUploadConcurrency > 0 ? audioConfig.Value.MaxUploadConcurrency : 4;
        var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = maxConcurrency, CancellationToken = ct };

        var segmentUploads = package.FullSegmentFilePaths
            .Select(path => (LocalPath: path, StorageKey: StorageKeyGenerator.HlsSegment(
                trackId, FFmpegAudioTranscodingService.ParseSegmentIndex(path, "seg_", ".ts"))))
            .Concat(package.PreviewSegmentFilePaths
                .Select(path => (LocalPath: path, StorageKey: StorageKeyGenerator.PreviewSegment(
                    trackId, FFmpegAudioTranscodingService.ParseSegmentIndex(path, "preview_seg_", ".ts")))))
            .ToList();

        await Parallel.ForEachAsync(segmentUploads, parallelOptions, async (item, token) =>
        {
            await using var stream = new FileStream(item.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
            await storageService.UploadAsync(fileId, item.StorageKey, stream, "video/mp2t", cancellationToken: token);
        });

        await using (var fullPlaylistStream = new FileStream(package.FullPlaylistFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 16384, useAsync: true))
        {
            await storageService.UploadAsync(fileId, StorageKeyGenerator.HlsPlaylist(trackId), fullPlaylistStream, "application/vnd.apple.mpegurl", cancellationToken: ct);
        }

        await using (var previewPlaylistStream = new FileStream(package.PreviewPlaylistFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 16384, useAsync: true))
        {
            await storageService.UploadAsync(fileId, StorageKeyGenerator.PreviewPlaylist(trackId), previewPlaylistStream, "application/vnd.apple.mpegurl", cancellationToken: ct);
        }
    }

    /// <summary>
    /// Deletes the temp folder. A locked file is logged and does not fail the track.
    /// </summary>
    private void CleanupScratchDirectory(string scratchDir)
    {
        try
        {
            if (Directory.Exists(scratchDir))
                Directory.Delete(scratchDir, recursive: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Could not clean up scratch directory '{ScratchDir}'.", scratchDir);
        }
    }

    #endregion
}
