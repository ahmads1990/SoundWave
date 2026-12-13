using MediatR;
using SoundWave.Catalog.Common;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web.Models;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Catalog.Features.Artists.ListArtistAccountApprovals;

internal record ListArtistAccountApprovalsQuery : BasePaginatedQuery, IRequest<Result<CatalogError, PaginatedResponse<ListArtistAccountApprovalDto>>>
{
    public string? StageName { get; init; }
    public ArtistApprovalStatus? Status { get; init; } = ArtistApprovalStatus.Pending;
}
