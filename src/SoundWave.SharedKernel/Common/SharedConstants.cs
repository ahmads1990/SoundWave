namespace SoundWave.SharedKernel.Common;

public static class SharedConstants
{
    #region General

    public const string SchemaName = "SharedKernel";
    public const string DBConnectionStringName = "DefaultConnection";
    public const string JwtConfigSectionName = "Jwt";
    public const string ObjectStorageConfigSectionName = "ObjectStorage";

    #endregion

    #region Jobs

    public static class Jobs
    {
        public const string CleanupStaleUploadsSection = "Jobs:CleanupStaleUploads";
        public const string ReconcileStaleValidationsSection = "Jobs:ReconcileStaleValidations";
    }

    #endregion

    #region Messaging

    public static class Messaging
    {
        /// <summary>Queue that receives upload and delete events from object storage.</summary>
        public const string BucketNotificationsQueue = "s3-bucket-notifications";

        /// <summary>Exchange that object storage publishes its events to.</summary>
        public const string BucketEventsExchange = "s3-events";

        /// <summary>Routing key of the object storage events.</summary>
        public const string BucketEventsRoutingKey = "s3.events";
    }

    #endregion

    #region Caching

    public static class Caching
    {
        private const string JwtBlacklistPrefix = "blacklist:jti:";
        public static string GetJwtBlacklistKey(string jti) => $"{JwtBlacklistPrefix}{jti}";
    }

    #endregion

    #region Pagination

    public static class Pagination
    {
        public const int DefaultPageIndex = 0;
        public const int DefaultPageSize = 10;
        public const int MinPageSize = 1;
        public const int MaxPageSize = 100;
    }

    #endregion

    #region Storage

    public static class Storage
    {
        public const long DefaultMaxImageSizeBytes = global::SoundWave.SharedKernel.Storage.FileMetadataValidator.DefaultMaxImageSizeBytes;
        public const long DefaultMaxAudioSizeBytes = global::SoundWave.SharedKernel.Storage.FileMetadataValidator.DefaultMaxAudioSizeBytes;
    }

    #endregion

    #region Outbox

    public static class Outbox
    {
        public const string TableName = "OutboxMessages";
        public const int MaxRetries = 3;
    }

    #endregion
}
