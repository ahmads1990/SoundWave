using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Models.Responses;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Extensions;

namespace SoundWave.Streaming.Features.StartPlayback;

/// <summary>
/// Exposes the endpoint the player calls when a listener presses Play.
/// </summary>
internal sealed class StartPlaybackCommandEndpoint : IEndpoint
{
    #region Public Methods

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("v1/streaming/tracks/{trackId:guid}/playbacks", Handle)
            .AllowAnonymous()
            .WithTags(Constants.MODULE_TAG)
            .WithSummary("Start playing a track")
            .WithDescription("Returns the playlist address of the full track, or of the 30-second preview for guests. Unpublished albums can be played by their artists and by admins, and those plays never count. An expired or invalid login returns 401 instead of the preview.")
            .Produces<SuccessResponse<StartPlaybackResponse>>(StatusCodes.Status200OK)
            .Produces<FailureResponse<StartPlaybackResponse>>(StatusCodes.Status401Unauthorized)
            .Produces<FailureResponse<StartPlaybackResponse>>(StatusCodes.Status404NotFound);
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Starts the playback and adds the playlist address.
    /// </summary>
    /// <param name="trackId">The track to play.</param>
    /// <param name="httpContext">The current request.</param>
    /// <param name="currentUserService">The current user, if any.</param>
    /// <param name="linkGenerator">Builds the playlist address.</param>
    /// <param name="sender">Sends the command.</param>
    /// <param name="ct">Cancellation token for the operation.</param>
    /// <returns>The HTTP result.</returns>
    private static async Task<IResult> Handle(
        [FromRoute] Guid trackId,
        HttpContext httpContext,
        ICurrentUserService currentUserService,
        LinkGenerator linkGenerator,
        ISender sender,
        CancellationToken ct = default)
    {
        // This endpoint is public, so an expired login would otherwise look like a guest and get the preview
        if (httpContext.Request.Headers.Authorization.Count > 0 && !currentUserService.IsAuthenticated)
        {
            return Results.Json(
                new FailureResponse<StartPlaybackResponse>(ApiErrorCode.ExpiredToken),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var result = await sender.Send(new StartPlaybackCommand(trackId), ct);
        if (!result.IsSuccess)
        {
            var response = new FailureResponse<StartPlaybackResponse>(result.Error.ToApiErrorCode(), result.ErrorMessage);
            return result.Error switch
            {
                StreamingError.TrackNotFound => Results.NotFound(response),
                _ => Results.BadRequest(response)
            };
        }

        var playback = result.Data!;
        var playlistUrl = linkGenerator.GetPathByName(
            httpContext,
            Constants.Routes.GetPlaybackHlsPlaylist,
            new { playbackId = playback.PlaybackId })!;

        return Results.Ok(new SuccessResponse<StartPlaybackResponse>(
            new StartPlaybackResponse(playback.PlaybackId, playlistUrl, playback.IsPreview, playback.CountAfterSeconds)));
    }

    #endregion
}
