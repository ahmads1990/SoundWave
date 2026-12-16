using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Extensions;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Catalog.Features.Artists.GetMyReleases;

/// <summary>
/// Exposes the HTTP endpoint for retrieving the authenticated artist's releases and track readiness statuses.
/// </summary>
internal class GetMyReleasesQueryEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("v1/catalog/artists/me/releases", Handle)
            .RequireAuthorization(Policies.RequireArtistRole)
            .WithTags(Constants.Tags.Artists)
            .WithSummary("Get my studio releases")
            .WithDescription("Retrieves the authenticated artist's profile metadata and all releases (drafts and published) with per-track audio processing statuses.")
            .Produces<SuccessResponse<MyReleasesResponse>>(StatusCodes.Status200OK)
            .Produces<FailureResponse<MyReleasesResponse>>(StatusCodes.Status401Unauthorized)
            .Produces<FailureResponse<MyReleasesResponse>>(StatusCodes.Status403Forbidden)
            .Produces<FailureResponse<MyReleasesResponse>>(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> Handle(
        ISender sender,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetMyReleasesQuery(), ct);

        if (!result.IsSuccess)
        {
            var response = new FailureResponse<MyReleasesResponse>(result.Error.ToApiErrorCode(), result.ErrorMessage);
            return result.Error switch
            {
                CatalogError.ArtistNotFound => Results.NotFound(response),
                CatalogError.UserNotAuthenticated => Results.Unauthorized(),
                _ => Results.BadRequest(response)
            };
        }

        return Results.Ok(new SuccessResponse<MyReleasesResponse>(result.Data!));
    }
}
