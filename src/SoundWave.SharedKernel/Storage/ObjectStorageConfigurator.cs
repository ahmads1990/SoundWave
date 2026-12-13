using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Storage.Configs;

namespace SoundWave.SharedKernel.Storage;

/// <summary>
/// Configures S3 object storage buckets, event notifications, lifecycle policies, and public access rules in the background.
/// </summary>
public sealed class ObjectStorageConfigurator(
    IAmazonS3 s3Client,
    IOptions<ObjectStorageConfig> config,
    ILogger<ObjectStorageConfigurator> logger) : BackgroundService
{
    private readonly IAmazonS3 _s3Client = s3Client;
    private readonly ObjectStorageConfig _config = config.Value;
    private readonly ILogger<ObjectStorageConfigurator> _logger = logger;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.AutoProvision || string.IsNullOrWhiteSpace(_config.ServiceUrl) || string.IsNullOrWhiteSpace(_config.BucketName))
        {
            return;
        }

        await Task.Yield();

        try
        {
            // 1. Ensure Bucket Exists (Idempotent)
            try
            {
                var bucketExists = await Amazon.S3.Util.AmazonS3Util.DoesS3BucketExistV2Async(_s3Client, _config.BucketName);
                if (!bucketExists)
                {
                    await _s3Client.PutBucketAsync(_config.BucketName, stoppingToken);
                    _logger.LogInformation("Bucket '{BucketName}' created in object storage at {Url}.", _config.BucketName, _config.ServiceUrl);
                }
                else
                {
                    _logger.LogDebug("Bucket '{BucketName}' already exists.", _config.BucketName);
                }
            }
            catch (AmazonS3Exception ex) when (ex.ErrorCode == "BucketAlreadyOwnedByYou" ||
                                               ex.ErrorCode == "BucketAlreadyExists" ||
                                               ex.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                _logger.LogDebug("Bucket '{BucketName}' already exists.", _config.BucketName);
            }

            // 2. Configure Event Notifications (e.g. RabbitMQ AMQP queue)
            if (_config.Notifications.Count > 0)
            {
                try
                {
                    var notificationRequest = new PutBucketNotificationRequest
                    {
                        BucketName = _config.BucketName,
                        QueueConfigurations = _config.Notifications.Select(n => new QueueConfiguration
                        {
                            Id = n.Id,
                            Queue = n.Arn,
                            Events = n.Events.Select(e => EventType.FindValue(e)).ToList()
                        }).ToList()
                    };

                    await _s3Client.PutBucketNotificationAsync(notificationRequest, stoppingToken);
                    _logger.LogInformation("Configured {Count} notification(s) on bucket '{BucketName}'.", _config.Notifications.Count, _config.BucketName);
                }
                catch (AmazonS3Exception ex)
                {
                    _logger.LogWarning(ex, "Could not apply notification configuration on bucket '{BucketName}'. Continuing storage setup.", _config.BucketName);
                }
            }

            // 3. Configure Lifecycle Rules for soft-deleted items
            if (_config.Lifecycle.Enabled)
            {
                try
                {
                    var lifecycleRequest = new PutLifecycleConfigurationRequest
                    {
                        BucketName = _config.BucketName,
                        Configuration = new LifecycleConfiguration
                        {
                            Rules =
                            [
                                new LifecycleRule
                                {
                                    Id = "PurgeExpiredTaggedObjectsRule",
                                    Status = LifecycleRuleStatus.Enabled,
                                    Expiration = new LifecycleRuleExpiration { Days = _config.Lifecycle.ExpiredRetentionDays },
                                    Filter = new LifecycleFilter
                                    {
                                        LifecycleFilterPredicate = new LifecycleTagPredicate
                                        {
                                            Tag = new Tag
                                            {
                                                Key = _config.Lifecycle.StatusTagKey,
                                                Value = _config.Lifecycle.ExpiredTagValue
                                            }
                                        }
                                    }
                                }
                            ]
                        }
                    };

                    await _s3Client.PutLifecycleConfigurationAsync(lifecycleRequest, stoppingToken);
                    _logger.LogInformation("Applied lifecycle rule to bucket '{BucketName}' (purge tagged '{TagKey}={TagValue}' after {Days} days).", _config.BucketName, _config.Lifecycle.StatusTagKey, _config.Lifecycle.ExpiredTagValue, _config.Lifecycle.ExpiredRetentionDays);
                }
                catch (AmazonS3Exception ex)
                {
                    _logger.LogWarning(ex, "Could not apply lifecycle configuration on bucket '{BucketName}'. Continuing storage setup.", _config.BucketName);
                }
            }

            // 4. Configure Public Read Policy for objects with 'public/*' prefix
            try
            {
                var publicPolicy = $$"""
                {
                    "Version": "2012-10-17",
                    "Statement": [
                        {
                            "Sid": "AllowPublicReadForPublicPrefix",
                            "Effect": "Allow",
                            "Principal": "*",
                            "Action": ["s3:GetObject"],
                            "Resource": [
                                "arn:aws:s3:::{{_config.BucketName}}/public/*"
                            ]
                        }
                    ]
                }
                """;

                await _s3Client.PutBucketPolicyAsync(new PutBucketPolicyRequest
                {
                    BucketName = _config.BucketName,
                    Policy = publicPolicy
                }, stoppingToken);

                _logger.LogInformation("Applied public read policy to bucket '{BucketName}' for 'public/*' prefix.", _config.BucketName);
            }
            catch (AmazonS3Exception ex)
            {
                _logger.LogWarning(ex, "Could not apply public policy on bucket '{BucketName}'. Continuing storage setup.", _config.BucketName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to auto-provision object storage bucket '{BucketName}' at {Url}. Verify storage connectivity.", _config.BucketName, _config.ServiceUrl);
        }
    }
}
