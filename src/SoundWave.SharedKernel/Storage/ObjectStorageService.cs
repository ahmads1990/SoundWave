using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage.Configs;
using System.Net;

namespace SoundWave.SharedKernel.Storage;

/// <summary>
/// S3-compatible implementation of <see cref="IObjectStorageService"/> and <see cref="IFileTransferService"/>
/// supporting RustFS, MinIO, and AWS S3.
/// </summary>
public class ObjectStorageService : IObjectStorageService, IFileTransferService
{
    #region Constants

    /// <summary>Maximum number of files uploaded concurrently by <see cref="UploadFilesAsync"/>.</summary>
    private const int MaxConcurrentTransfers = 4;

    /// <summary>Buffer size used when streaming object downloads to disk.</summary>
    private const int CopyBufferSizeBytes = 81920;

    /// <summary>Number of bytes in one megabyte.</summary>
    private const long BytesPerMegabyte = 1024 * 1024;

    /// <summary>Metadata key storing the associated SQL file identifier on uploaded objects.</summary>
    private const string FileIdMetadataKey = "file-id";

    /// <summary>HTTP scheme prefix used to choose the presigned URL protocol.</summary>
    private const string HttpSchemePrefix = "http://";

    #endregion

    #region Fields

    /// <summary>The AWS S3 client instance.</summary>
    private readonly IAmazonS3 _storageClient;

    /// <summary>The object storage configuration options.</summary>
    private readonly ObjectStorageConfig _config;

    /// <summary>The logger instance.</summary>
    private readonly ILogger<ObjectStorageService> _logger;

    /// <summary>
    /// Scheme for presigned URLs, taken from the storage service URL.
    /// The AWS SDK otherwise always signs <c>https</c>, which breaks plain-HTTP local storage.
    /// </summary>
    private Protocol PresignedUrlProtocol =>
        _config.ServiceUrl.StartsWith(HttpSchemePrefix, StringComparison.OrdinalIgnoreCase) ? Protocol.HTTP : Protocol.HTTPS;

    #endregion

    /// <summary>
    /// Initializes a new instance of the <see cref="ObjectStorageService"/> class.
    /// </summary>
    /// <param name="storageClient">The AWS S3 client instance.</param>
    /// <param name="config">The object storage configuration options.</param>
    /// <param name="logger">The logger instance.</param>
    public ObjectStorageService(
        IAmazonS3 storageClient,
        IOptions<ObjectStorageConfig> config,
        ILogger<ObjectStorageService> logger)
    {
        _storageClient = storageClient;
        _config = config.Value;
        _logger = logger;
    }

    #region Public Methods

    /// <inheritdoc />
    public Task<string> GenerateUploadUrlAsync(
        Guid fileId,
        string key,
        TimeSpan expiry,
        string? contentType = null,
        IDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Generating presigned upload URL for object '{ObjectKey}' (FileId: {FileId}, Expiry: {Expiry})", key, fileId, expiry);

        var preSignedUrlRequest = new GetPreSignedUrlRequest
        {
            BucketName = _config.BucketName,
            Key = key,
            Verb = HttpVerb.PUT,
            Protocol = PresignedUrlProtocol,
            Expires = DateTime.UtcNow.Add(expiry)
        };

        if (!string.IsNullOrWhiteSpace(contentType))
        {
            preSignedUrlRequest.ContentType = contentType;
        }

        // Signed metadata becomes a header the uploader must send, so only add what the caller asked for
        if (metadata != null)
        {
            foreach (var (metaKey, metaValue) in metadata)
            {
                preSignedUrlRequest.Metadata[metaKey] = metaValue;
            }
        }

        var url = _storageClient.GetPreSignedURL(preSignedUrlRequest);
        return Task.FromResult(url);
    }

    /// <inheritdoc />
    public Task<string> GenerateDownloadUrlAsync(
        string key,
        TimeSpan expiry,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Generating presigned download URL for object '{ObjectKey}' (Expiry: {Expiry})", key, expiry);

        var preSignedUrlRequest = new GetPreSignedUrlRequest
        {
            BucketName = _config.BucketName,
            Key = key,
            Verb = HttpVerb.GET,
            Protocol = PresignedUrlProtocol,
            Expires = DateTime.UtcNow.Add(expiry)
        };

        var url = _storageClient.GetPreSignedURL(preSignedUrlRequest);
        return Task.FromResult(url);
    }

    /// <inheritdoc />
    public async Task UploadAsync(
        Guid fileId,
        string key,
        Stream content,
        string contentType,
        IDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Uploading object '{ObjectKey}' (FileId: {FileId}, ContentType: {ContentType}) to bucket '{BucketName}'", key, fileId, contentType, _config.BucketName);
        await PutObjectAsync(fileId, key, content, contentType, metadata, cancellationToken);
        _logger.LogInformation("Successfully uploaded object '{ObjectKey}' to bucket '{BucketName}'", key, _config.BucketName);
    }

    /// <inheritdoc />
    public async Task UploadAsync(
        Guid fileId,
        string key,
        byte[] content,
        string contentType,
        IDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream(content);
        await UploadAsync(fileId, key, stream, contentType, metadata, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Stream?> DownloadAsync(string key, CancellationToken cancellationToken = default)
    {
        GetObjectResponse? response = null;
        try
        {
            response = await _storageClient.GetObjectAsync(_config.BucketName, key, cancellationToken);
            return new ResponseDisposingStream(response.ResponseStream, response);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            response?.Dispose();
            return null;
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Result<SharedKernelError, long>> DownloadToFileAsync(
        string key,
        string destinationPath,
        long maxSizeBytes,
        CancellationToken cancellationToken = default)
    {
        GetObjectResponse response;
        try
        {
            response = await _storageClient.GetObjectAsync(_config.BucketName, key, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return Result<SharedKernelError, long>.Failure(SharedKernelError.FileNotFound, "The uploaded file could not be found.");
        }

        using (response)
        {
            if (response.ContentLength > maxSizeBytes)
            {
                return Result<SharedKernelError, long>.Failure(SharedKernelError.FileExceedsMaxSize, FormatMaxSizeMessage(maxSizeBytes));
            }

            var totalBytes = await CopyToFileWithLimitAsync(response.ResponseStream, destinationPath, maxSizeBytes, cancellationToken);
            if (totalBytes is null)
            {
                return Result<SharedKernelError, long>.Failure(SharedKernelError.FileExceedsMaxSize, FormatMaxSizeMessage(maxSizeBytes));
            }

            return Result<SharedKernelError, long>.Success(totalBytes.Value);
        }
    }

    /// <inheritdoc />
    public async Task UploadFileAsync(
        Guid fileId,
        string key,
        string localPath,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        await PutLocalFileAsync(fileId, key, localPath, contentType, cancellationToken);
        _logger.LogInformation("Uploaded file '{ObjectKey}' (FileId: {FileId}, ContentType: {ContentType}) to bucket '{BucketName}'", key, fileId, contentType, _config.BucketName);
    }

    /// <inheritdoc />
    public async Task UploadFilesAsync(
        Guid fileId,
        IReadOnlyList<LocalFileUpload> files,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
            return;

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentTransfers,
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(files, parallelOptions, async (item, token) =>
            await PutLocalFileAsync(fileId, item.StorageKey, item.LocalPath, contentType, token));

        _logger.LogInformation("Uploaded {FileCount} file(s) (FileId: {FileId}, ContentType: {ContentType}) to bucket '{BucketName}'", files.Count, fileId, contentType, _config.BucketName);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            if (_config.Lifecycle.Enabled)
            {
                _logger.LogInformation("Soft-deleting object '{ObjectKey}' in bucket '{BucketName}' with tag '{TagKey}={TagValue}'", key, _config.BucketName, _config.Lifecycle.StatusTagKey, _config.Lifecycle.ExpiredTagValue);

                var taggingRequest = new PutObjectTaggingRequest
                {
                    BucketName = _config.BucketName,
                    Key = key,
                    Tagging = new Tagging
                    {
                        TagSet =
                        [
                            new Tag
                            {
                                Key = _config.Lifecycle.StatusTagKey,
                                Value = _config.Lifecycle.ExpiredTagValue
                            }
                        ]
                    }
                };

                await _storageClient.PutObjectTaggingAsync(taggingRequest, cancellationToken);
                _logger.LogInformation("Successfully tagged object '{ObjectKey}' as expired for lifecycle purge.", key);
            }
            else
            {
                _logger.LogInformation("Physically deleting object '{ObjectKey}' from bucket '{BucketName}'", key, _config.BucketName);
                await _storageClient.DeleteObjectAsync(_config.BucketName, key, cancellationToken);
                _logger.LogInformation("Successfully deleted object '{ObjectKey}' from bucket '{BucketName}'", key, _config.BucketName);
            }
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            _logger.LogDebug("Object '{ObjectKey}' was already absent from bucket '{BucketName}'; skipping delete.", key, _config.BucketName);
        }
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            await _storageClient.GetObjectMetadataAsync(_config.BucketName, key, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public string GetPublicUrl(string key) => _config.GetPublicUrl(key);

    /// <inheritdoc />
    public Task<string> GeneratePublicUrlAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(GetPublicUrl(key));

    #endregion

    #region Private Methods

    /// <summary>
    /// Streams an object response to disk and deletes the partial file if it exceeds <paramref name="maxSizeBytes"/>.
    /// Returns the total bytes written, or null when the size limit was exceeded.
    /// </summary>
    private static async Task<long?> CopyToFileWithLimitAsync(
        Stream source,
        string destinationPath,
        long maxSizeBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[CopyBufferSizeBytes];
        long totalBytes = 0;
        var exceeded = false;

        await using (var destination = File.Create(destinationPath))
        {
            int bytesRead;
            while ((bytesRead = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                totalBytes += bytesRead;
                if (totalBytes > maxSizeBytes)
                {
                    exceeded = true;
                    break;
                }

                await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            }
        }

        if (exceeded)
        {
            File.Delete(destinationPath);
            return null;
        }

        return totalBytes;
    }

    /// <summary>
    /// Formats a readable error message for files that exceed the configured maximum size.
    /// </summary>
    private static string FormatMaxSizeMessage(long maxSizeBytes)
        => maxSizeBytes >= BytesPerMegabyte
            ? $"File exceeds the maximum allowed size of {maxSizeBytes / BytesPerMegabyte} MB."
            : $"File exceeds the maximum allowed size of {maxSizeBytes} bytes.";

    /// <summary>
    /// Uploads one local file. Writes no log entry, because a track has many segments.
    /// </summary>
    private async Task PutLocalFileAsync(
        Guid fileId,
        string key,
        string localPath,
        string contentType,
        CancellationToken cancellationToken)
    {
        await using var file = File.OpenRead(localPath);
        await PutObjectAsync(fileId, key, file, contentType, metadata: null, cancellationToken);
    }

    /// <summary>
    /// Sends one object to storage. Every upload ends here, so the size limit and the file id are always applied.
    /// </summary>
    private async Task PutObjectAsync(
        Guid fileId,
        string key,
        Stream content,
        string contentType,
        IDictionary<string, string>? metadata,
        CancellationToken cancellationToken)
    {
        if (content.CanSeek && content.Length > _config.MaxDirectUploadSizeBytes)
        {
            var sizeMb = content.Length / BytesPerMegabyte;
            var maxMb = _config.MaxDirectUploadSizeBytes / BytesPerMegabyte;
            _logger.LogWarning("Direct upload rejected for '{ObjectKey}': size {SizeMb}MB exceeds maximum limit of {MaxMb}MB", key, sizeMb, maxMb);
            throw new InvalidOperationException($"Direct upload size ({sizeMb}MB) exceeds the maximum allowed limit of {maxMb}MB. Use presigned URL upload instead.");
        }

        var putRequest = new PutObjectRequest
        {
            BucketName = _config.BucketName,
            Key = key,
            InputStream = content,
            ContentType = contentType
        };

        putRequest.Metadata[FileIdMetadataKey] = fileId.ToString();

        if (metadata != null)
        {
            foreach (var (metaKey, metaValue) in metadata)
            {
                putRequest.Metadata[metaKey] = metaValue;
            }
        }

        await _storageClient.PutObjectAsync(putRequest, cancellationToken);
    }

    /// <summary>
    /// Wraps an S3 response stream so disposing the stream also disposes its owning <see cref="GetObjectResponse"/>.
    /// </summary>
    private sealed class ResponseDisposingStream(Stream inner, IDisposable owner) : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => inner.CanRead;

        /// <inheritdoc />
        public override bool CanSeek => inner.CanSeek;

        /// <inheritdoc />
        public override bool CanWrite => inner.CanWrite;

        /// <inheritdoc />
        public override long Length => inner.Length;

        /// <inheritdoc />
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        /// <inheritdoc />
        public override void Flush() => inner.Flush();

        /// <inheritdoc />
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        /// <inheritdoc />
        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => inner.ReadAsync(buffer, offset, count, cancellationToken);

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        /// <inheritdoc />
        public override void SetLength(long value) => inner.SetLength(value);

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        /// <inheritdoc />
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => inner.WriteAsync(buffer, offset, count, cancellationToken);

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                owner.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <inheritdoc />
        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            owner.Dispose();
            await base.DisposeAsync();
        }
    }

    #endregion
}
