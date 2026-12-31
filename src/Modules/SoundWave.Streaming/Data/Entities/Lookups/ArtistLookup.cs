namespace SoundWave.Streaming.Data.Entities.Lookups;

/// <summary>
/// Read-only view of an artist in the Catalog schema.
/// </summary>
internal sealed class ArtistLookup
{
    /// <summary>
    /// The artist identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// The user account behind the artist.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Whether the artist was deleted. Queries skip deleted artists.
    /// </summary>
    public bool IsDeleted { get; set; }
}
