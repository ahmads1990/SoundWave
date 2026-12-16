namespace SoundWave.Catalog.Features.Artists.UpdateArtistProfile;

/// <summary>
/// HTTP request body for updating the authenticated artist's profile details.
/// </summary>
internal record UpdateArtistProfileRequest(
    string StageName,
    string? Bio = null);
