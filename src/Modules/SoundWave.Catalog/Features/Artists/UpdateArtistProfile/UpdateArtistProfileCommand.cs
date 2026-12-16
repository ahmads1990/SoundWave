using MediatR;
using SoundWave.Catalog.Common;
using SoundWave.SharedKernel.Common;

namespace SoundWave.Catalog.Features.Artists.UpdateArtistProfile;

/// <summary>
/// Command to update the authenticated artist's stage name and biography.
/// </summary>
internal record UpdateArtistProfileCommand(
    string StageName,
    string? Bio) : IRequest<Result<CatalogError, Guid>>;
