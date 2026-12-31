using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Features.GetPlaybackHlsPlaylist;
using SoundWave.Streaming.Features.StartPlayback;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SoundWave.Streaming.Tests.Features;

/// <summary>
/// Tests the endpoints over real HTTP on a free local port, with fake handlers.
/// </summary>
public class StreamingEndpointTests : IAsyncLifetime
{
    private static readonly Guid PlaybackId = Guid.NewGuid();

    private readonly Mock<ISender> _sender = new();
    private readonly Mock<ICurrentUserService> _user = new();
    private readonly HttpClient _client = new();
    private WebApplication _app = null!;

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(_sender.Object);
        builder.Services.AddSingleton(_user.Object);

        _app = builder.Build();
        StreamingModule.MapEndpoints(_app.MapGroup("api"));
        await _app.StartAsync();
        _client.BaseAddress = new Uri(_app.Urls.Single());

        _sender.Setup(s => s.Send(It.IsAny<StartPlaybackCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StreamingError, StartedPlayback>.Success(new StartedPlayback(PlaybackId, true, null)));
        _sender.Setup(s => s.Send(new GetPlaybackHlsPlaylistQuery(PlaybackId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StreamingError, string>.Success("#EXTM3U\n"));
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task StartPlayback_ExpiredLogin_Returns401InsteadOfThePreview()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "expired");

        var response = await _client.PostAsync($"api/v1/streaming/tracks/{Guid.NewGuid()}/playbacks", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _sender.Verify(s => s.Send(It.IsAny<StartPlaybackCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StartPlayback_Guest_ReturnsAPlaylistAddressThatWorks()
    {
        var response = await _client.PostAsync($"api/v1/streaming/tracks/{Guid.NewGuid()}/playbacks", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var playlistUrl = json.RootElement.GetProperty("data").GetProperty("playlistUrl").GetString();
        playlistUrl.Should().Be($"/api/v1/streaming/playbacks/{PlaybackId}/playlist.m3u8");

        var playlist = await _client.GetAsync(playlistUrl);
        playlist.StatusCode.Should().Be(HttpStatusCode.OK);
        playlist.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.apple.mpegurl");
        playlist.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await playlist.Content.ReadAsStringAsync()).Should().Be("#EXTM3U\n");
    }

    [Fact]
    public async Task StartPlayback_LoggedIn_ReachesTheHandler()
    {
        _user.Setup(u => u.IsAuthenticated).Returns(true);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "valid");

        var response = await _client.PostAsync($"api/v1/streaming/tracks/{Guid.NewGuid()}/playbacks", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Endpoints_NotFound_Return404()
    {
        _sender.Setup(s => s.Send(It.IsAny<StartPlaybackCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StreamingError, StartedPlayback>.Failure(StreamingError.TrackNotFound));
        _sender.Setup(s => s.Send(It.IsAny<GetPlaybackHlsPlaylistQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StreamingError, string>.Failure(StreamingError.PlaybackNotFound, message: "ended"));

        var start = await _client.PostAsync($"api/v1/streaming/tracks/{Guid.NewGuid()}/playbacks", null);
        var playlist = await _client.GetAsync($"api/v1/streaming/playbacks/{Guid.NewGuid()}/playlist.m3u8");

        start.StatusCode.Should().Be(HttpStatusCode.NotFound);
        playlist.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
