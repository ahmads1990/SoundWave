using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Entities;
using SoundWave.SharedKernel.Interfaces;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;
using SoundWave.SharedKernel.Validation;

namespace SoundWave.Catalog.Events.Consumers;

/// <summary>
/// Consumes <see cref="TrackReadyForValidationEvent"/>, validates audio signatures,
/// transcodes full and preview HLS outputs, and updates Track/TrackFile/FileMetadata state.
/// </summary>
internal sealed class TrackFileValidatorConsumer(
    CatalogDbContext catalogDbContext,
    IFileMetadataRepository fileMetadataRepository,
    IObjectStorageService storageService,
    FileMetadataValidator validator,
    IAudioTranscodingService transcodingService,
    IOptions<AudioProcessingConfig> audioConfig,
    ILogger<TrackFileValidatorConsumer> logger) : IConsumer<TrackReadyForValidationEvent>
{
    private const int MaxFileMetadataFailureReasonLength = 1024;
    private const int MaxTrackFileFailureReasonLength = 2048;

    public async Task Consume(ConsumeContext<TrackReadyForValidationEvent> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;

        var fileMetadata = await fileMetadataRepository.GetByIdAsync(message.FileId, ct);
        if (fileMetadata is null || fileMetadata.IsDeleted)
        {
            logger.LogWarning("Skipping track validation — FileMetadata '{FileId}' not found or deleted.", message.FileId);
            return;
        }

        if (fileMetadata.Type != FileType.Track)
        {
            logger.LogWarning("Skipping track validation — FileMetadata '{FileId}' has unexpected type {Type}.", message.FileId, fileMetadata.Type);
            return;
        }

        if (fileMetadata.Status is FileStatus.Available or FileStatus.Failed or FileStatus.Processing)
        {
            logger.LogDebug("Skipping duplicate validation for FileMetadata '{FileId}' already in status {Status}.", message.FileId, fileMetadata.Status);
            return;
        }

        var now = DateTime.UtcNow;
        var claimedRows = await catalogDbContext.TrackFiles
            .Where(tf => tf.FileId == message.FileId
                && !tf.IsDeleted
                && (tf.Status == FileStatus.PendingUpload || tf.Status == FileStatus.PendingValidation))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Processing)
                .SetProperty(tf => tf.ProcessingStartedAt, now)
                .SetProperty(tf => tf.FailureReason, (string?)null)
                .SetProperty(tf => tf.UpdatedDate, now),
                ct);

        if (claimedRows == 0)
        {
            await HandleUnclaimedTrackFileAsync(fileMetadata, message.StorageKey, ct);
            return;
        }

        var trackId = await catalogDbContext.TrackFiles
            .AsNoTracking()
            .Where(tf => tf.FileId == message.FileId && !tf.IsDeleted)
            .Select(tf => tf.TrackId)
            .SingleAsync(ct);

        fileMetadata.MarkProcessing();
        await fileMetadataRepository.UpdateAsync(fileMetadata, ct);

        var tempRoot = string.IsNullOrWhiteSpace(audioConfig.Value.TempDirectory)
            ? Path.Combine(Path.GetTempPath(), "soundwave-transcode")
            : audioConfig.Value.TempDirectory;
        var scratchDir = Path.Combine(tempRoot, $"{trackId:N}_{message.FileId:N}_{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(scratchDir);
            var rawExt = StorageKeyGenerator.NormalizeExtension(
                Path.GetExtension(!string.IsNullOrWhiteSpace(fileMetadata.FileName) ? fileMetadata.FileName : message.StorageKey));
            var rawFilePath = Path.Combine(scratchDir, $"raw{rawExt}");

            var (copiedOk, copiedBytes, copyError) = await DownloadToScratchAsync(message.StorageKey, rawFilePath, ct);
            if (!copiedOk)
            {
                await MarkPermanentFailureAsync(trackId, message.FileId, fileMetadata, copyError!, ct);
                return;
            }

            var effectiveFileName = string.IsNullOrWhiteSpace(fileMetadata.FileName)
                ? Path.GetFileName(message.StorageKey)
                : fileMetadata.FileName;

            await using (var rawStream = new FileStream(rawFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var validationResult = validator.ValidateAudio(rawStream, effectiveFileName);
                if (!validationResult.IsSuccess)
                {
                    await MarkPermanentFailureAsync(trackId, message.FileId, fileMetadata, validationResult.ErrorMessage ?? "Audio file failed validation.", ct);
                    return;
                }
            }

            HlsPackageResult package;
            try
            {
                package = await transcodingService.TranscodeToHlsAsync(rawFilePath, scratchDir, ct);
            }
            catch (AudioTranscodingException ex) when (ex.IsPermanentMediaError)
            {
                await MarkPermanentFailureAsync(trackId, message.FileId, fileMetadata, ex.Message, ct);
                return;
            }

            await UploadHlsPackageAsync(trackId, message.FileId, package, ct);

            var hlsPlaylistPath = StorageKeyGenerator.HlsPlaylist(trackId);
            var previewPlaylistPath = StorageKeyGenerator.PreviewPlaylist(trackId);
            var completedAt = DateTime.UtcNow;

            var promoted = await catalogDbContext.TrackFiles
                .Where(tf => tf.TrackId == trackId && tf.FileId == message.FileId && !tf.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(tf => tf.Status, FileStatus.Available)
                    .SetProperty(tf => tf.HlsPlaylistPath, hlsPlaylistPath)
                    .SetProperty(tf => tf.PreviewPlaylistPath, previewPlaylistPath)
                    .SetProperty(tf => tf.FailureReason, (string?)null)
                    .SetProperty(tf => tf.UpdatedDate, completedAt),
                    ct);

            if (promoted == 0)
            {
                logger.LogInformation("TrackFile for Track '{TrackId}' was superseded during transcode of FileId '{FileId}'; skipping promotion.", trackId, message.FileId);
                return;
            }

            await catalogDbContext.Tracks
                .Where(t => t.Id == trackId && !t.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(t => t.DurationSeconds, package.Probe.DurationSeconds)
                    .SetProperty(t => t.UpdatedDate, completedAt),
                    ct);

            fileMetadata.MarkAvailable(copiedBytes);
            await fileMetadataRepository.UpdateAsync(fileMetadata, ct);

            logger.LogInformation("Track '{TrackId}' (FileId '{FileId}') transcoded and marked Available ({Duration}s).", trackId, message.FileId, package.Probe.DurationSeconds);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Transient failure processing Track '{TrackId}' (FileId '{FileId}'); resetting to PendingValidation for retry.", trackId, message.FileId);
            await ResetForRetryBestEffortAsync(trackId, message.FileId, fileMetadata);
            throw;
        }
        finally
        {
            CleanupScratchDirectory(scratchDir);
        }
    }

    private async Task HandleUnclaimedTrackFileAsync(FileMetadata fileMetadata, string storageKey, CancellationToken ct)
    {
        var parsedTrackId = TryExtractTrackIdFromStorageKey(storageKey);

        var existing = await catalogDbContext.TrackFiles
            .AsNoTracking()
            .Where(tf => tf.FileId == fileMetadata.Id
                || tf.RawFilePath == storageKey
                || (parsedTrackId.HasValue && tf.TrackId == parsedTrackId.Value))
            .Select(tf => new { tf.FileId, tf.Status })
            .FirstOrDefaultAsync(ct);

        if (existing is null)
        {
            fileMetadata.MarkFailed("Associated TrackFile record not found.");
            await fileMetadataRepository.UpdateAsync(fileMetadata, ct);
            logger.LogWarning("Marked FileMetadata '{FileId}' Failed — associated TrackFile record not found.", fileMetadata.Id);
            return;
        }

        if (existing.FileId != fileMetadata.Id)
        {
            logger.LogInformation("Skipping superseded validation for FileId '{FileId}' (current TrackFile FileId is '{CurrentFileId}').", fileMetadata.Id, existing.FileId);
            return;
        }

        logger.LogInformation("Skipping TrackFile validation for FileId '{FileId}' already in status {Status}.", fileMetadata.Id, existing.Status);
    }

    private async Task<(bool Success, long BytesCopied, string? Error)> DownloadToScratchAsync(
        string storageKey,
        string destinationPath,
        CancellationToken ct)
    {
        await using var downloadStream = await storageService.DownloadAsync(storageKey, ct);
        if (downloadStream is null)
        {
            return (false, 0, "Raw audio object missing in storage.");
        }

        const int bufferSize = 81920;
        var buffer = new byte[bufferSize];
        long totalBytes = 0;

        await using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, useAsync: true);
        int read;
        while ((read = await downloadStream.ReadAsync(buffer, ct)) > 0)
        {
            totalBytes += read;
            if (totalBytes > FileMetadataValidator.DefaultMaxAudioSizeBytes)
            {
                return (false, totalBytes, "Audio file exceeds the maximum allowed size of 50 MB.");
            }

            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (totalBytes == 0)
        {
            return (false, 0, "The uploaded file is empty.");
        }

        return (true, totalBytes, null);
    }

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

    private async Task MarkPermanentFailureAsync(
        Guid trackId,
        Guid fileId,
        FileMetadata fileMetadata,
        string reason,
        CancellationToken ct)
    {
        var trackReason = Truncate(reason, MaxTrackFileFailureReasonLength);
        var metadataReason = Truncate(reason, MaxFileMetadataFailureReasonLength);
        var failedAt = DateTime.UtcNow;

        await catalogDbContext.TrackFiles
            .Where(tf => tf.TrackId == trackId && tf.FileId == fileId && !tf.IsDeleted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(tf => tf.Status, FileStatus.Failed)
                .SetProperty(tf => tf.FailureReason, trackReason)
                .SetProperty(tf => tf.UpdatedDate, failedAt),
                ct);

        fileMetadata.MarkFailed(metadataReason);
        await fileMetadataRepository.UpdateAsync(fileMetadata, ct);

        logger.LogWarning("Permanent validation/transcode failure for Track '{TrackId}' (FileId '{FileId}'): {Reason}", trackId, fileId, metadataReason);
    }

    private async Task ResetForRetryBestEffortAsync(Guid trackId, Guid fileId, FileMetadata fileMetadata)
    {
        try
        {
            var resetAt = DateTime.UtcNow;
            await catalogDbContext.TrackFiles
                .Where(tf => tf.TrackId == trackId && tf.FileId == fileId && !tf.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(tf => tf.Status, FileStatus.PendingValidation)
                    .SetProperty(tf => tf.UpdatedDate, resetAt),
                    CancellationToken.None);

            fileMetadata.MarkPendingValidation();
            await fileMetadataRepository.UpdateAsync(fileMetadata, CancellationToken.None);
        }
        catch (Exception resetEx)
        {
            logger.LogWarning(resetEx, "Failed to reset Track '{TrackId}' / FileId '{FileId}' back to PendingValidation.", trackId, fileId);
        }
    }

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

    private static Guid? TryExtractTrackIdFromStorageKey(string storageKey)
    {
        const string prefix = "audio/raw/";
        if (!storageKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var remainder = storageKey.AsSpan(prefix.Length);
        var slashIndex = remainder.IndexOf('/');
        var trackSegment = slashIndex >= 0 ? remainder[..slashIndex] : remainder;
        return Guid.TryParse(trackSegment, out var trackId) ? trackId : null;
    }

    private static string Truncate(string? reason, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(reason)) return "Unknown audio validation error.";
        var trimmed = reason.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
