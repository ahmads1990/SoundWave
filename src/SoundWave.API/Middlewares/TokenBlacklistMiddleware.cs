using SoundWave.SharedKernel.Common;
using System.IdentityModel.Tokens.Jwt;
using SoundWave.SharedKernel.Caching;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.API.Middlewares;

public class TokenBlacklistMiddleware(RequestDelegate next, ILogger<TokenBlacklistMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var jti = context.User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;

            if (!string.IsNullOrEmpty(jti))
            {
                try
                {
                    var cachingService = context.RequestServices.GetRequiredService<ICachingService>();
                    var cacheKey = SharedConstants.Caching.GetJwtBlacklistKey(jti);

                    var isBlacklisted = await cachingService.GetAsync(cacheKey, context.RequestAborted);
                    if (!string.IsNullOrEmpty(isBlacklisted))
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await context.Response.WriteAsJsonAsync(
                            new FailureResponse<object>(ApiErrorCode.Unauthorized, "Token has been revoked or logged out."),
                            context.RequestAborted);
                        return;
                    }
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to check JWT blacklist in cache for JTI {Jti}; failing open", jti);
                }
            }
        }

        await next(context);
    }
}
