using MediatR;
using SoundWave.Catalog.Common;
using SoundWave.SharedKernel.Common;

namespace SoundWave.Catalog.Features.Artists.GetMyReleases;

/// <summary>
/// Query to retrieve the authenticated artist's studio profile and all own releases (drafts and published).
/// </summary>
internal record GetMyReleasesQuery() : IRequest<Result<CatalogError, MyReleasesResponse>>;
