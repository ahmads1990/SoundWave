using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Extensions;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Filters;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Catalog.Features.Artists.UpdateArtistProfile;

/// <summary>
/// Exposes the HTTP endpoint for updating the authenticated artist's studio profile.
/// </summary>
internal class UpdateArtistProfileCommandEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("v1/catalog/artists/me", Handle)
            .RequireAuthorization(Policies.RequireArtistRole)
            .AddEndpointFilter<ValidationFilter<UpdateArtistProfileRequest>>()
            .WithTags(Constants.Tags.Artists)
            .WithSummary("Update my artist profile")
            .WithDescription("Updates the authenticated artist's stage name and biography.")
            .Produces<SuccessResponse<Guid>>(StatusCodes.Status200OK)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status400BadRequest)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status401Unauthorized)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status403Forbidden)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> Handle(
        UpdateArtistProfileRequest request,
        ISender sender,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new UpdateArtistProfileCommand(request.StageName, request.Bio), ct);

        if (!result.IsSuccess)
        {
            var response = new FailureResponse<Guid>(result.Error.ToApiErrorCode(), result.ErrorMessage);
            return result.Error switch
            {
                CatalogError.ArtistNotFound => Results.NotFound(response),
                CatalogError.UserNotAuthenticated => Results.Unauthorized(),
                _ => Results.BadRequest(response)
            };
        }

        return Results.Ok(new SuccessResponse<Guid>(result.Data));
    }
}
