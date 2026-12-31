namespace SoundWave.Streaming.Data.Entities.Lookups;

/// <summary>
/// Read-only view of a track in the Catalog schema.
/// </summary>
internal sealed class TrackLookup
{
    /// <summary>
    /// The track identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// The album the track belongs to.
    /// </summary>
    public Guid AlbumId { get; set; }

    /// <summary>
    /// Real length of the audio, measured during processing.
    /// </summary>
    public int DurationSeconds { get; set; }

    /// <summary>
    /// Whether the track was deleted. Queries skip deleted tracks.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// The album the track belongs to.
    /// </summary>
    public AlbumLookup Album { get; set; } = default!;

    /// <summary>
    /// The audio of the track, or null when nothing was uploaded yet.
    /// </summary>
    public TrackFileLookup? TrackFile { get; set; }
}
