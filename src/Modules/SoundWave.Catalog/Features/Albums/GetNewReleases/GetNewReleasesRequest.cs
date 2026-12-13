using SoundWave.Catalog.Common;
using SoundWave.SharedKernel.Web.Models.Requests;

namespace SoundWave.Catalog.Features.Albums.GetNewReleases;

/// <summary>
/// Query string parameters for retrieving paginated new album releases.
/// </summary>
internal record GetNewReleasesRequest : BasePaginatedRequest
{
    public int? GenreId { get; init; }
    public AlbumType? AlbumType { get; init; }
    public int? DaysOld { get; init; }
}
