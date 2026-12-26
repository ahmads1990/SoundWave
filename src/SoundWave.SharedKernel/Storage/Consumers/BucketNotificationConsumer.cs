using MassTransit;
using Microsoft.Extensions.Logging;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage.Events;
using System.Net;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.SharedKernel.Storage.Consumers;

/// <summary>
/// Consumes object storage bucket notifications (ObjectCreated, ObjectRemoved) from RabbitMQ.
/// Updates <see cref="FileMetadata"/> status in SQL and fires type-specific validation events.
/// </summary>
public class BucketNotificationConsumer : IConsumer<BucketNotification>
{
    private readonly IFileMetadataRepository _fileMetadataRepository;
    private readonly ILogger<BucketNotificationConsumer> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BucketNotificationConsumer"/> class.
    /// </summary>
    /// <param name="fileMetadataRepository">The file metadata repository.</param>
    /// <param name="logger">The logger instance.</param>
    public BucketNotificationConsumer(
        IFileMetadataRepository fileMetadataRepository,
        ILogger<BucketNotificationConsumer> logger)
    {
        _fileMetadataRepository = fileMetadataRepository;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task Consume(ConsumeContext<BucketNotification> context)
    {
        var message = context.Message;
        var cancellationToken = context.CancellationToken;

        if (message.Records.Count == 0) return;

        foreach (var envelope in message.Records)
        {
            var record = envelope.Data ?? envelope;
            var rawKey = record.Storage?.Object?.Key;
            if (string.IsNullOrWhiteSpace(rawKey)) continue;

            var storageKey = WebUtility.UrlDecode(rawKey);
            var eventName = record.EventName ?? string.Empty;

            if (eventName.Contains("ObjectCreated", StringComparison.OrdinalIgnoreCase))
            {
                await HandleObjectCreatedAsync(storageKey, record, context, cancellationToken);
            }
            else if (eventName.Contains("ObjectRemoved", StringComparison.OrdinalIgnoreCase))
            {
                await HandleObjectRemovedAsync(storageKey, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Handles S3 ObjectCreated events by transitioning FileMetadata status and publishing validation events.
    /// </summary>
    private async Task HandleObjectCreatedAsync(string storageKey, BucketNotificationRecord record, ConsumeContext context, CancellationToken cancellationToken)
    {
        if (storageKey.StartsWith("audio/hls/", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogDebug("Ignoring ObjectCreated notification for generated HLS artifact '{StorageKey}'.", storageKey);
            return;
        }

        var metadata = await _fileMetadataRepository.GetByStorageKeyAsync(storageKey, cancellationToken);
        if (metadata == null)
        {
            _logger.LogWarning("FileMetadata not found in database for created storage object '{StorageKey}'.", storageKey);
            return;
        }

        switch (metadata.Status)
        {
            case FileStatus.PendingUpload:
                var claimed = await _fileMetadataRepository.TryTransitionToPendingValidationAsync(
                    metadata.Id,
                    record.Storage.Object.Size,
                    record.Storage.Object.ETag,
                    cancellationToken);

                if (!claimed)
                {
                    _logger.LogWarning("Skipping concurrent ObjectCreated notification for FileMetadata '{FileId}' (already transitioned).", metadata.Id);
                    return;
                }

                metadata.MarkPendingValidation(record.Storage.Object.Size, record.Storage.Object.ETag);
                _logger.LogInformation("FileMetadata '{FileId}' transitioned from PendingUpload to PendingValidation for object '{StorageKey}'.", metadata.Id, storageKey);

                await ValidationEventDispatcher.PublishAsync(metadata, context, cancellationToken);
                break;

            case FileStatus.PendingValidation:
                // Either a duplicate, or the event was never sent last time. Sending it twice is safe, losing it is not
                await ValidationEventDispatcher.PublishAsync(metadata, context, cancellationToken);
                break;

            case FileStatus.Available:
                // Direct uploads are validated server-side and persisted as Available before the PUT
                _logger.LogDebug("FileMetadata '{FileId}' is a pre-validated direct upload, skipping transition for object '{StorageKey}'.", metadata.Id, storageKey);
                break;

            default:
                // Duplicate or late notification (S3 delivers at-least-once) — never bypass validation
                _logger.LogWarning("Ignoring duplicate ObjectCreated notification for FileMetadata '{FileId}' in status '{Status}' (object '{StorageKey}').", metadata.Id, metadata.Status, storageKey);
                break;
        }
    }

    /// <summary>
    /// Handles S3 ObjectRemoved events by deleting FileMetadata from SQL storage.
    /// </summary>
    private async Task HandleObjectRemovedAsync(string storageKey, CancellationToken cancellationToken)
    {
        await _fileMetadataRepository.DeleteByStorageKeyAsync(storageKey, cancellationToken);
        _logger.LogInformation("Deleted FileMetadata for expired/removed storage object '{StorageKey}'.", storageKey);
    }
}
