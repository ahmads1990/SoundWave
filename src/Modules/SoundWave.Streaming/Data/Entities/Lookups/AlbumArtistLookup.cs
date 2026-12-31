namespace SoundWave.Streaming.Data.Entities.Lookups;

/// <summary>
/// Read-only view of the link between an album and one of its artists.
/// </summary>
internal sealed class AlbumArtistLookup
{
    /// <summary>
    /// The album identifier.
    /// </summary>
    public Guid AlbumId { get; set; }

    /// <summary>
    /// The artist identifier. This is not a user identifier.
    /// </summary>
    public Guid ArtistId { get; set; }

    /// <summary>
    /// The linked artist.
    /// </summary>
    public ArtistLookup Artist { get; set; } = default!;
}
