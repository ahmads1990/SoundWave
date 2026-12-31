namespace SoundWave.Streaming.Data.Entities.Lookups;

/// <summary>
/// Read-only view of an album in the Catalog schema.
/// </summary>
internal sealed class AlbumLookup
{
    /// <summary>
    /// The album identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Whether everyone can see the album.
    /// </summary>
    public bool IsPublished { get; set; }

    /// <summary>
    /// Whether the album was deleted. Queries skip deleted albums.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// The artists of the album.
    /// </summary>
    public ICollection<AlbumArtistLookup> AlbumArtists { get; set; } = [];
}
