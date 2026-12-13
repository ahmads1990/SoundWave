using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SoundWave.Identity.Common;
using SoundWave.Identity.Dtos;
using SoundWave.Identity.Extensions;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Filters;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Identity.Features.Auth.RefreshTokens;

/// <summary>
/// Exposes the HTTP endpoint for refreshing session tokens.
/// </summary>
internal class RefreshTokensCommandEndpoint : IEndpoint
{
    /// <summary>
    /// Configures the routing, filters, and OpenAPI documentation for the refresh token endpoint.
    /// </summary>
    /// <param name="app">The endpoint route builder.</param>
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("v1/auth/refresh-tokens", Handle)
           .AddEndpointFilter<ValidationFilter<RefreshTokensRequest>>()
           .WithTags(Constants.Tags.Auth)
           .WithSummary("Refresh session credentials")
           .WithDescription("Accepts a valid refresh token and generates a new access token and refresh token pair.")
           .Produces<SuccessResponse<UserTokensDto>>(StatusCodes.Status200OK)
           .Produces<FailureResponse<UserTokensDto>>(StatusCodes.Status400BadRequest)
           .Produces<FailureResponse<UserTokensDto>>(StatusCodes.Status401Unauthorized)
           .Produces<FailureResponse<UserTokensDto>>(StatusCodes.Status500InternalServerError);
    }

    /// <summary>
    /// Handles the incoming refresh token request by converting it to a MediatR command.
    /// </summary>
    /// <param name="request">The refresh token request payload.</param>
    /// <param name="sender">The MediatR sender instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An HTTP response with the new token pair, or an error status code on failure.</returns>
    private static async Task<IResult> Handle(RefreshTokensRequest request, ISender sender, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty)
        {
            return Results.BadRequest(new FailureResponse<UserTokensDto>(ApiErrorCode.ValidationFailed, "User ID must be a valid GUID."));
        }

        var command = new RefreshTokensCommand(userId, request.RefreshToken);
        var result = await sender.Send(command, cancellationToken);

        if (!result.IsSuccess)
        {
            var response = new FailureResponse<UserTokensDto>(result.Error.ToApiErrorCode(), result.Data!, result.ErrorMessage);
            return result.Error switch
            {
                IdentityError.InvalidToken or IdentityError.InvalidCredentials or IdentityError.AccountLocked
                    => Results.Json(response, statusCode: StatusCodes.Status401Unauthorized),
                _ => Results.BadRequest(response)
            };
        }

        return Results.Ok(new SuccessResponse<UserTokensDto>(result.Data!));
    }
}
