using FluentAssertions;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Features.GetPlaybackHlsPlaylist;
using SoundWave.Streaming.Features.StartPlayback;

namespace SoundWave.Streaming.Tests.Features;

/// <summary>
/// Tests the HLS playlist of a playback that was really started, over a fake cache and storage.
/// </summary>
public class GetPlaybackHlsPlaylistTests
{
    private readonly PlaybackTestContext _context = new();

    [Fact]
    public async Task Handle_Guest_OnlyGetsPreviewSegments()
    {
        var playlist = await _context.CreateHlsPlaylistHandler().Handle(await StartAsync(), CancellationToken.None);

        playlist.IsSuccess.Should().BeTrue();
        GetLinks(playlist.Data!).Should().Equal("https://storage/audio/hls/t/f/preview_seg_0.ts?signed");
    }

    [Fact]
    public async Task Handle_User_GetsEverySegmentOfTheFullTrack()
    {
        _context.LogIn();

        var playlist = await _context.CreateHlsPlaylistHandler().Handle(await StartAsync(), CancellationToken.None);

        GetLinks(playlist.Data!).Should().Equal(
            "https://storage/audio/hls/t/f/seg_0.ts?signed",
            "https://storage/audio/hls/t/f/seg_1.ts?signed");
    }

    [Fact]
    public async Task Handle_UnknownPlayback_ReturnsNotFound()
    {
        var result = await _context.CreateHlsPlaylistHandler().Handle(new GetPlaybackHlsPlaylistQuery(Guid.NewGuid()), CancellationToken.None);

        result.Error.Should().Be(StreamingError.PlaybackNotFound);
    }

    [Fact]
    public async Task Handle_AudioReplaced_ReturnsNotFound()
    {
        var query = await StartAsync();
        _context.Track = _context.Track! with { FileId = Guid.NewGuid() };

        var result = await _context.CreateHlsPlaylistHandler().Handle(query, CancellationToken.None);

        result.Error.Should().Be(StreamingError.PlaybackNotFound);
    }

    [Fact]
    public async Task Handle_TrackRemoved_ReturnsNotFound()
    {
        var query = await StartAsync();
        _context.Track = null;

        var result = await _context.CreateHlsPlaylistHandler().Handle(query, CancellationToken.None);

        result.Error.Should().Be(StreamingError.PlaybackNotFound);
    }

    [Fact]
    public async Task Handle_PlaylistMissingFromStorage_ReturnsNotFound()
    {
        var query = await StartAsync();
        _context.Storage.Clear();

        var result = await _context.CreateHlsPlaylistHandler().Handle(query, CancellationToken.None);

        result.Error.Should().Be(StreamingError.PlaybackNotFound);
    }

    private async Task<GetPlaybackHlsPlaylistQuery> StartAsync()
    {
        var started = await _context.CreateStartHandler()
            .Handle(new StartPlaybackCommand(PlaybackTestContext.TrackId), CancellationToken.None);
        return new GetPlaybackHlsPlaylistQuery(started.Data!.PlaybackId);
    }

    private static string[] GetLinks(string playlist)
        => [.. playlist.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => !line.StartsWith('#'))];
}
