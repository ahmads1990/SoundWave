using SoundWave.SharedKernel.Common;

namespace SoundWave.SharedKernel.Storage;

/// <summary>
/// Provides disk-backed file transfer operations for large objects in storage.
/// Intentionally separate from <see cref="IObjectStorageService"/> so callers only depend on what they need.
/// </summary>
public interface IFileTransferService
{
    #region Public Methods

    /// <summary>
    /// Downloads an object from storage to <paramref name="destinationPath"/>, enforcing <paramref name="maxSizeBytes"/>.
    /// Returns the written size in bytes, or fails with <see cref="SharedKernelError.FileNotFound"/> or <see cref="SharedKernelError.FileExceedsMaxSize"/>.
    /// </summary>
    /// <param name="key">The storage key of the object to download.</param>
    /// <param name="destinationPath">The local file path to write the object content to.</param>
    /// <param name="maxSizeBytes">The maximum number of bytes allowed to be downloaded.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Result<SharedKernelError, long>> DownloadToFileAsync(
        string key,
        string destinationPath,
        long maxSizeBytes,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Uploads a single local file from disk to object storage.
    /// </summary>
    /// <param name="fileId">The unique SQL file identifier associated with this upload.</param>
    /// <param name="key">The destination object storage key.</param>
    /// <param name="localPath">The local path of the file to upload.</param>
    /// <param name="contentType">The MIME content type of the file.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task UploadFileAsync(
        Guid fileId,
        string key,
        string localPath,
        string contentType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Uploads multiple local files from disk to object storage with bounded concurrency.
    /// </summary>
    /// <param name="fileId">The unique SQL file identifier associated with these uploads.</param>
    /// <param name="files">The list of storage keys and local paths to upload.</param>
    /// <param name="contentType">The MIME content type applied to every uploaded file.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task UploadFilesAsync(
        Guid fileId,
        IReadOnlyList<LocalFileUpload> files,
        string contentType,
        CancellationToken cancellationToken = default);

    #endregion
}
