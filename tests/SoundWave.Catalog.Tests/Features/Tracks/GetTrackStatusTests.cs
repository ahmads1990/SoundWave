using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Features.Tracks.GetTrackStatus;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Tests.Features.Tracks;

public class GetTrackStatusTests : CatalogIntegrationTestBase
{
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly Mock<ILogger<GetTrackStatusQueryHandler>> _loggerMock = new();

    private GetTrackStatusQueryHandler BuildHandler()
    {
        return new GetTrackStatusQueryHandler(
            CreateReadDbContext(),
            _currentUserServiceMock.Object,
            _loggerMock.Object);
    }

    private async Task<Track> SeedOwnedTrackAsync(Guid ownerUserId, string albumTitle, string trackTitle, TrackFile? trackFile = null)
    {
        var artist = new Artist { UserId = ownerUserId, StageName = $"Artist-{ownerUserId:N}", Bio = "Bio" };
        await SeedAsync(artist);

        var album = new Album { Title = albumTitle, AlbumType = AlbumType.Album };
        await SeedAsync(album);
        await SeedAsync(new AlbumArtist { AlbumId = album.Id, ArtistId = artist.Id, Order = 0 });

        var track = new Track
        {
            AlbumId = album.Id,
            Title = trackTitle,
            DurationSeconds = 180,
            TrackNumber = 1,
            TrackFile = trackFile
        };
        await SeedAsync(track);
        return track;
    }

    [Fact]
    public async Task Handle_ShouldReturnTrackNotFound_WhenTrackDoesNotExist()
    {
        var query = new GetTrackStatusQuery(Guid.NewGuid());

        var result = await BuildHandler().Handle(query, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(CatalogError.TrackNotFound);
    }

    [Fact]
    public async Task Handle_ShouldReturnStatusAndMetadata_WhenTrackExistsWithTrackFile()
    {
        var ownerUserId = Guid.NewGuid();
        _currentUserServiceMock.Setup(u => u.UserId).Returns(ownerUserId);

        var startedAt = DateTime.UtcNow.AddMinutes(-5);
        var track = await SeedOwnedTrackAsync(ownerUserId, "Status Album", "Processed Track", new TrackFile
        {
            Status = FileStatus.Available,
            HlsPlaylistPath = "audio/hls/master.m3u8",
            PreviewPlaylistPath = "audio/hls/preview.m3u8",
            ProcessingStartedAt = startedAt
        });

        var result = await BuildHandler().Handle(new GetTrackStatusQuery(track.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data.TrackId.Should().Be(track.Id);
        result.Data.Status.Should().Be(FileStatus.Available);
        result.Data.HlsPlaylistPath.Should().Be("audio/hls/master.m3u8");
        result.Data.PreviewPlaylistPath.Should().Be("audio/hls/preview.m3u8");
        result.Data.ProcessingStartedAt.Should().BeCloseTo(startedAt, TimeSpan.FromSeconds(1));
        result.Data.FailureReason.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ShouldReturnFailedStatusAndReason_WhenProcessingFailed()
    {
        var ownerUserId = Guid.NewGuid();
        _currentUserServiceMock.Setup(u => u.UserId).Returns(ownerUserId);

        var track = await SeedOwnedTrackAsync(ownerUserId, "Failed Album", "Failed Track", new TrackFile
        {
            Status = FileStatus.Failed,
            FailureReason = "FFmpeg exit code 1: Invalid audio stream header"
        });

        var result = await BuildHandler().Handle(new GetTrackStatusQuery(track.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.Status.Should().Be(FileStatus.Failed);
        result.Data.FailureReason.Should().Be("FFmpeg exit code 1: Invalid audio stream header");
    }

    [Fact]
    public async Task Handle_ShouldReturnNullStatus_WhenNoAudioUploadedYet()
    {
        var ownerUserId = Guid.NewGuid();
        _currentUserServiceMock.Setup(u => u.UserId).Returns(ownerUserId);

        var track = await SeedOwnedTrackAsync(ownerUserId, "Draft Album", "No Audio Track");

        var result = await BuildHandler().Handle(new GetTrackStatusQuery(track.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.Status.Should().BeNull();
        result.Data.HlsPlaylistPath.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ShouldReturnUnauthorizedTrackAccess_WhenCallerDoesNotOwnTrack()
    {
        var ownerUserId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        _currentUserServiceMock.Setup(u => u.UserId).Returns(otherUserId);
        _currentUserServiceMock.Setup(u => u.IsInRole("Admin")).Returns(false);

        var track = await SeedOwnedTrackAsync(ownerUserId, "Private Album", "Private Track", new TrackFile
        {
            Status = FileStatus.Failed,
            FailureReason = "Internal FFmpeg log"
        });

        var result = await BuildHandler().Handle(new GetTrackStatusQuery(track.Id), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(CatalogError.UnauthorizedTrackAccess);
    }
}
