using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.API.Middlewares;
using SoundWave.SharedKernel.Common;
using StackExchange.Redis;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using SoundWave.SharedKernel.Caching;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.API.Tests.Middlewares;

public class TokenBlacklistMiddlewareTests
{
    private static DefaultHttpContext CreateHttpContext(ICachingService cachingService, bool authenticated, string? jti = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(cachingService);

        var context = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };

        if (authenticated)
        {
            var claims = jti is null
                ? Array.Empty<Claim>()
                : [new Claim(JwtRegisteredClaimNames.Jti, jti)];
            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
        }

        return context;
    }

    [Fact]
    public async Task InvokeAsync_ShouldCallNext_WhenUserIsNotAuthenticated()
    {
        var cacheMock = new Mock<ICachingService>();
        var nextCalled = false;
        var middleware = new TokenBlacklistMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, Mock.Of<ILogger<TokenBlacklistMiddleware>>());

        await middleware.InvokeAsync(CreateHttpContext(cacheMock.Object, authenticated: false));

        nextCalled.Should().BeTrue();
        cacheMock.Verify(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_ShouldCallNext_WhenTokenIsNotBlacklisted()
    {
        var jti = Guid.NewGuid().ToString();
        var cacheMock = new Mock<ICachingService>();
        cacheMock.Setup(c => c.GetAsync(SharedConstants.Caching.GetJwtBlacklistKey(jti), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);

        var nextCalled = false;
        var middleware = new TokenBlacklistMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, Mock.Of<ILogger<TokenBlacklistMiddleware>>());

        await middleware.InvokeAsync(CreateHttpContext(cacheMock.Object, authenticated: true, jti: jti));

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn401FailureResponse_WhenTokenIsBlacklisted()
    {
        var jti = Guid.NewGuid().ToString();
        var cacheMock = new Mock<ICachingService>();
        cacheMock.Setup(c => c.GetAsync(SharedConstants.Caching.GetJwtBlacklistKey(jti), It.IsAny<CancellationToken>()))
            .ReturnsAsync("revoked");

        var nextCalled = false;
        var middleware = new TokenBlacklistMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, Mock.Of<ILogger<TokenBlacklistMiddleware>>());

        var context = CreateHttpContext(cacheMock.Object, authenticated: true, jti: jti);
        await middleware.InvokeAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        doc.RootElement.GetProperty("success").GetBoolean().Should().BeFalse();
        doc.RootElement.GetProperty("errorCode").GetInt32().Should().Be((int)ApiErrorCode.Unauthorized);
    }

    [Fact]
    public async Task InvokeAsync_ShouldFailOpenAndCallNext_WhenCacheThrows()
    {
        var jti = Guid.NewGuid().ToString();
        var cacheMock = new Mock<ICachingService>();
        cacheMock.Setup(c => c.GetAsync(SharedConstants.Caching.GetJwtBlacklistKey(jti), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RedisConnectionException(ConnectionFailureType.UnableToConnect, "Redis unavailable"));

        var nextCalled = false;
        var middleware = new TokenBlacklistMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, Mock.Of<ILogger<TokenBlacklistMiddleware>>());

        await middleware.InvokeAsync(CreateHttpContext(cacheMock.Object, authenticated: true, jti: jti));

        nextCalled.Should().BeTrue();
    }
}
