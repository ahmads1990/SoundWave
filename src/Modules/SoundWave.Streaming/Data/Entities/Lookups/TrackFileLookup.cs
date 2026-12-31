using SoundWave.SharedKernel.Common;

namespace SoundWave.Streaming.Data.Entities.Lookups;

/// <summary>
/// Read-only view of a track's audio file in the Catalog schema.
/// </summary>
internal sealed class TrackFileLookup
{
    /// <summary>
    /// The track this audio belongs to. Also the primary key.
    /// </summary>
    public Guid TrackId { get; set; }

    /// <summary>
    /// The uploaded file. Changes when the artist replaces the audio.
    /// </summary>
    public Guid? FileId { get; set; }

    /// <summary>
    /// Processing status. Only <see cref="FileStatus.Available"/> can be played.
    /// </summary>
    public FileStatus Status { get; set; }

    /// <summary>
    /// Storage key of the full playlist, or null until processing finishes.
    /// </summary>
    public string? HlsPlaylistPath { get; set; }

    /// <summary>
    /// Storage key of the preview playlist, or null until processing finishes.
    /// </summary>
    public string? PreviewPlaylistPath { get; set; }

    /// <summary>
    /// Whether the file was deleted. Queries skip deleted files.
    /// </summary>
    public bool IsDeleted { get; set; }
}
