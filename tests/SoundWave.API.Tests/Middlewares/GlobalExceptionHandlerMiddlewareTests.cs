using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.API.Middlewares;

namespace SoundWave.API.Tests.Middlewares;

public class GlobalExceptionHandlerMiddlewareTests
{
    private static GlobalExceptionHandlerMiddleware BuildMiddleware(RequestDelegate next, string environmentName = "Production")
    {
        var envMock = new Mock<IHostEnvironment>();
        envMock.SetupGet(e => e.EnvironmentName).Returns(environmentName);

        return new GlobalExceptionHandlerMiddleware(
            next,
            Mock.Of<ILogger<GlobalExceptionHandlerMiddleware>>(),
            envMock.Object);
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn400_WhenValidationExceptionThrown()
    {
        var middleware = BuildMiddleware(_ => throw new ValidationException([new ValidationFailure("Title", "Required")]));
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn401_WhenUnauthorizedAccessExceptionThrown()
    {
        var middleware = BuildMiddleware(_ => throw new UnauthorizedAccessException());
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn404_WhenKeyNotFoundExceptionThrown()
    {
        var middleware = BuildMiddleware(_ => throw new KeyNotFoundException());
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", true)]
    public async Task InvokeAsync_ShouldRespectEnvironmentFor500Details(string env, bool shouldExposeExceptionMessage)
    {
        var middleware = BuildMiddleware(_ => throw new InvalidOperationException("Sensitive internals"), env);
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();

        if (shouldExposeExceptionMessage)
            body.Should().Contain("Sensitive internals");
        else
            body.Should().NotContain("Sensitive internals");
    }

    [Fact]
    public async Task InvokeAsync_ShouldSwallowOperationCanceled_WhenRequestAborted()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var middleware = BuildMiddleware(ctx => throw new OperationCanceledException(ctx.RequestAborted));
        var context = new DefaultHttpContext
        {
            RequestAborted = cts.Token,
            Response = { Body = new MemoryStream() }
        };

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Response.Body.Length.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_ShouldSkipWritingErrorBody_WhenResponseHasAlreadyStarted()
    {
        var responseFeature = new Mock<IHttpResponseFeature>();
        responseFeature.SetupGet(f => f.HasStarted).Returns(true);
        responseFeature.SetupProperty(f => f.StatusCode, StatusCodes.Status200OK);
        responseFeature.SetupGet(f => f.Headers).Returns(new HeaderDictionary());

        var context = new DefaultHttpContext();
        context.Features.Set(responseFeature.Object);
        context.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(new MemoryStream()));
        var middleware = BuildMiddleware(_ => throw new InvalidOperationException("Late boom"));

        await middleware.InvokeAsync(context);

        responseFeature.VerifySet(f => f.StatusCode = StatusCodes.Status500InternalServerError, Times.Never);
    }
}
