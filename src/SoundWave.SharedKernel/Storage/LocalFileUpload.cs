namespace SoundWave.SharedKernel.Storage;

/// <summary>
/// Describes a local file to upload to a destination object storage key.
/// </summary>
/// <param name="StorageKey">The destination object storage key.</param>
/// <param name="LocalPath">The local disk path of the file to upload.</param>
public sealed record LocalFileUpload(string StorageKey, string LocalPath);
