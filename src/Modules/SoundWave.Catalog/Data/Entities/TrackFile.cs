using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Catalog.Data.Entities;

/// <summary>
/// Processing and HLS metadata for a track. 1:1 relationship with <see cref="Track"/>.
/// Created when a track file is uploaded, updated as FFmpeg processing progresses.
/// </summary>
internal class TrackFile : BaseEntity
{
    /// <summary>Failure reason shown to the artist when every attempt was interrupted.</summary>
    public const string NoAttemptsLeftReason = "We couldn't process this file. Please upload it again.";

    /// <summary>FK to the parent track. Also the UNIQUE constraint column.</summary>
    public Guid TrackId { get; set; }

    /// <summary>Lifecycle of the current audio file: PendingUpload → PendingValidation → Processing → Available | Failed.</summary>
    public FileStatus Status { get; set; } = FileStatus.PendingUpload;

    /// <summary>Id of the current <c>FileMetadata</c> row (a new row is created per upload attempt).</summary>
    public Guid? FileId { get; set; }

    /// <summary>Path to the full HLS playlist (.m3u8) — set when Status = Available.</summary>
    public string? HlsPlaylistPath { get; set; }

    /// <summary>Path to the 30-second preview HLS playlist — set when Status = Available.</summary>
    public string? PreviewPlaylistPath { get; set; }

    /// <summary>Why processing failed, in words the artist can read — set when Status = Failed.</summary>
    public string? FailureReason { get; set; }

    /// <summary>Path to the uploaded raw audio file before processing.</summary>
    public string? RawFilePath { get; set; }

    /// <summary>Original uploaded file size in bytes.</summary>
    public long FileSizeBytes { get; set; }

    /// <summary>Set when FFmpeg processing starts, used by the stuck track detector.</summary>
    public DateTime? ProcessingStartedAt { get; set; }

    /// <summary>How many rounds of processing the current file has had. Quick retries within a round are not counted.</summary>
    public int ProcessingAttempts { get; set; }

    // Navigation
    public Track Track { get; set; } = default!;

    /// <summary>
    /// Returns whether an interrupted file may be tried again.
    /// </summary>
    public bool HasAttemptsLeft(int maxAttempts)
        => ProcessingAttempts < maxAttempts;
}
