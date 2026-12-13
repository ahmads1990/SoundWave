using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SoundWave.Playlist.Common;
using SoundWave.Playlist.Extensions;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Playlist.Features.Likes.UnlikeTrack;

/// <summary>
/// Exposes the HTTP endpoint for unliking a track.
/// </summary>
internal class UnlikeTrackCommandEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapDelete("v1/playlists/likes/tracks/{trackId:guid}", Handle)
            .RequireAuthorization()
            .WithTags(Constants.Tags.Likes)
            .WithSummary("Unlike a track")
            .WithDescription("Removes a track from the user's liked tracks and system 'Liked Songs' playlist.")
            .Produces<SuccessResponse<bool>>(StatusCodes.Status200OK)
            .Produces<FailureResponse<bool>>(StatusCodes.Status400BadRequest)
            .Produces<FailureResponse<bool>>(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> Handle(
        Guid trackId,
        ISender sender,
        CancellationToken ct = default)
    {
        var command = new UnlikeTrackCommand(trackId);
        var result = await sender.Send(command, ct);

        if (!result.IsSuccess)
        {
            var response = new FailureResponse<bool>(result.Error.ToApiErrorCode(), result.ErrorMessage);
            return result.Error switch
            {
                PlaylistError.UserNotAuthenticated => Results.Unauthorized(),
                _ => Results.BadRequest(response)
            };
        }

        return Results.Ok(new SuccessResponse<bool>(result.Data));
    }
}
