namespace SoundWave.SharedKernel.Common;

public static class SharedConstants
{
    public const string SchemaName = "SharedKernel";
    public const string DBConnectionStringName = "DefaultConnection";
    public const string JwtConfigSectionName = "Jwt";
    public const string ObjectStorageConfigSectionName = "ObjectStorage";

    public static class Jobs
    {
        public const string CleanupStaleUploadsSection = "Jobs:CleanupStaleUploads";
        public const string ReconcileStaleValidationsSection = "Jobs:ReconcileStaleValidations";
    }

    public static class Caching
    {
        private const string JwtBlacklistPrefix = "blacklist:jti:";
        public static string GetJwtBlacklistKey(string jti) => $"{JwtBlacklistPrefix}{jti}";
    }

    public static class Pagination
    {
        public const int DefaultPageIndex = 0;
        public const int DefaultPageSize = 10;
        public const int MinPageSize = 1;
        public const int MaxPageSize = 100;
    }

    public static class Storage
    {
        public const long DefaultMaxImageSizeBytes = global::SoundWave.SharedKernel.Storage.FileMetadataValidator.DefaultMaxImageSizeBytes;
        public const long DefaultMaxAudioSizeBytes = global::SoundWave.SharedKernel.Storage.FileMetadataValidator.DefaultMaxAudioSizeBytes;
    }

    public static class Outbox
    {
        public const string TableName = "OutboxMessages";
        public const int MaxRetries = 3;
    }
}
