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

namespace SoundWave.Catalog.Features.Tracks.UpdateTrack;

/// <summary>
/// Exposes the HTTP endpoint for updating track metadata.
/// Restricted to artists only.
/// </summary>
internal class UpdateTrackCommandEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPut("v1/catalog/tracks/{trackId:guid}", Handle)
            .RequireAuthorization(policy => policy.RequireRole(UserRole.Artist.ToString()))
            .AddEndpointFilter<ValidationFilter<UpdateTrackRequest>>()
            .WithTags(Constants.Tags.Tracks)
            .WithSummary("Update track")
            .WithDescription("Updates a track's title, duration, genres, and featured artists.")
            .Produces<SuccessResponse<Guid>>(StatusCodes.Status200OK)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status400BadRequest)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status401Unauthorized)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status403Forbidden)
            .Produces<FailureResponse<Guid>>(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> Handle(
        Guid trackId,
        UpdateTrackRequest request,
        ISender sender,
        CancellationToken ct = default)
    {
        var command = new UpdateTrackCommand(
            trackId,
            request.Title,
            request.GenreIds,
            request.FeaturedArtistIds,
            request.IsExplicit);

        var result = await sender.Send(command, ct);

        if (!result.IsSuccess)
        {
            var response = new FailureResponse<Guid>(result.Error.ToApiErrorCode(), result.ErrorMessage);
            return result.Error switch
            {
                CatalogError.TrackNotFound => Results.NotFound(response),
                CatalogError.ArtistNotFound => Results.NotFound(response),
                CatalogError.UnauthorizedTrackAccess => Results.Forbid(),
                CatalogError.UserNotAuthenticated => Results.Unauthorized(),
                _ => Results.BadRequest(response)
            };
        }

        return Results.Ok(new SuccessResponse<Guid>(result.Data));
    }
}
