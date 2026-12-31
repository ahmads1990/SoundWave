using FluentAssertions;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Features.StartPlayback;

namespace SoundWave.Streaming.Tests.Features;

/// <summary>
/// Tests who may hear what, and which playbacks count.
/// </summary>
public class StartPlaybackTests
{
    private readonly PlaybackTestContext _context = new();

    private static readonly StartPlaybackCommand Command = new(PlaybackTestContext.TrackId);

    [Fact]
    public async Task Handle_GuestOnPublishedAlbum_GetsPreviewThatNeverCounts()
    {
        var result = await _context.CreateStartHandler().Handle(Command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.IsPreview.Should().BeTrue();
        result.Data.CountAfterSeconds.Should().BeNull();
        _context.Cache.Should().ContainSingle();
        _context.SavedFor.Should().Be(TimeSpan.FromHours(12));
    }

    [Fact]
    public async Task Handle_UserOnPublishedAlbum_GetsFullTrack()
    {
        _context.LogIn();

        var result = await _context.CreateStartHandler().Handle(Command, CancellationToken.None);

        result.Data!.IsPreview.Should().BeFalse();
        result.Data.CountAfterSeconds.Should().Be(30);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(20, 10)]
    [InlineData(59, 29)]
    [InlineData(60, 30)]
    [InlineData(600, 30)]
    public async Task Handle_CountsAfterThirtySecondsOrHalfAShortTrack(int duration, int expected)
    {
        _context.LogIn();
        _context.Track = _context.Track! with { DurationSeconds = duration };

        var result = await _context.CreateStartHandler().Handle(Command, CancellationToken.None);

        result.Data!.CountAfterSeconds.Should().Be(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Handle_UnpublishedAlbum_IsHiddenFromGuestsAndOtherUsers(bool loggedIn)
    {
        if (loggedIn)
            _context.LogIn();
        _context.Track = _context.Track! with { IsPublished = false };

        var result = await _context.CreateStartHandler().Handle(Command, CancellationToken.None);

        result.Error.Should().Be(StreamingError.TrackNotFound);
        _context.Cache.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "Admin")]
    public async Task Handle_UnpublishedAlbum_PlaysInFullForArtistAndAdminWithoutCounting(bool isOwner, string? role)
    {
        _context.LogIn(role);
        _context.Track = _context.Track! with { IsPublished = false, IsOwnedByUser = isOwner };

        var result = await _context.CreateStartHandler().Handle(Command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.IsPreview.Should().BeFalse();
        result.Data.CountAfterSeconds.Should().BeNull();
    }

    [Fact]
    public async Task Handle_TrackCannotBePlayed_ReturnsNotFound()
    {
        _context.LogIn("Admin");
        _context.Track = null;

        var result = await _context.CreateStartHandler().Handle(Command, CancellationToken.None);

        result.Error.Should().Be(StreamingError.TrackNotFound);
    }
}
