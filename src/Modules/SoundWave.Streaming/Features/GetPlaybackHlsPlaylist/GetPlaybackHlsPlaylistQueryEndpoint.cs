using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Models.Responses;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Extensions;

namespace SoundWave.Streaming.Features.GetPlaybackHlsPlaylist;

/// <summary>
/// Exposes the HLS playlist address that hls.js loads.
/// </summary>
internal sealed class GetPlaybackHlsPlaylistQueryEndpoint : IEndpoint
{
    #region Public Methods

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("v1/streaming/playbacks/{playbackId:guid}/playlist.m3u8", Handle)
            .AllowAnonymous()
            .WithName(Constants.Routes.GetPlaybackHlsPlaylist)
            .WithTags(Constants.MODULE_TAG)
            .WithSummary("Get the HLS playlist of a playback")
            .WithDescription("Returns an HLS playlist whose segments are temporary storage links. Needs no login, because the random playback ID is the permission. Load it again to get fresh links. Returns 404 once the playback expires or the audio is replaced.")
            .Produces<string>(StatusCodes.Status200OK, Constants.Http.PlaylistContentType)
            .Produces<FailureResponse<string>>(StatusCodes.Status404NotFound);
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Returns the HLS playlist and stops browsers from caching its temporary links.
    /// </summary>
    /// <param name="playbackId">The playback identifier.</param>
    /// <param name="response">The current response.</param>
    /// <param name="sender">Sends the query.</param>
    /// <param name="ct">Cancellation token for the operation.</param>
    /// <returns>The HTTP result.</returns>
    private static async Task<IResult> Handle(
        [FromRoute] Guid playbackId,
        HttpResponse response,
        ISender sender,
        CancellationToken ct = default)
    {
        response.Headers.CacheControl = Constants.Http.NoStoreCacheControl;

        var result = await sender.Send(new GetPlaybackHlsPlaylistQuery(playbackId), ct);
        if (!result.IsSuccess)
        {
            var errorResponse = new FailureResponse<string>(result.Error.ToApiErrorCode(), result.ErrorMessage);
            return result.Error switch
            {
                StreamingError.PlaybackNotFound => Results.NotFound(errorResponse),
                _ => Results.BadRequest(errorResponse)
            };
        }

        return Results.Text(result.Data!, Constants.Http.PlaylistContentType);
    }

    #endregion
}
