using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Features.Artists.GetMyReleases;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Tests.Features.Artists;

public class GetMyReleasesTests : CatalogIntegrationTestBase
{
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<ILogger<GetMyReleasesQueryHandler>> _loggerMock = new();

    private GetMyReleasesQueryHandler BuildHandler() =>
        new(
            CreateReadDbContext(),
            _currentUserMock.Object,
            _loggerMock.Object);

    private void SetupUser(Guid userId)
    {
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.Setup(x => x.UserId).Returns(userId);
    }

    [Fact]
    public async Task Handle_ShouldReturnDraftsFirstAndOrderedTracksWithStatuses_ExcludingDeletedAndOthers()
    {
        var userId = Guid.CreateVersion7();
        var otherUserId = Guid.CreateVersion7();

        var artist = new Artist { UserId = userId, StageName = "Studio Artist", Bio = "Studio Bio" };
        var otherArtist = new Artist { UserId = otherUserId, StageName = "Other Artist" };
        await SeedAsync(artist, otherArtist);

        var publishedAlbum = new Album
        {
            Title = "Published Album",
            AlbumType = AlbumType.Album,
            IsPublished = true,
            ReleaseDate = DateTime.UtcNow.AddDays(-5),
            TrackCount = 1
        };
        var draftAlbum = new Album
        {
            Title = "Draft EP",
            AlbumType = AlbumType.EP,
            IsPublished = false,
            TrackCount = 2
        };
        var deletedAlbum = new Album
        {
            Title = "Deleted Draft",
            AlbumType = AlbumType.Single,
            IsPublished = false,
            IsDeleted = true
        };
        var otherAlbum = new Album
        {
            Title = "Someone Else's Album",
            AlbumType = AlbumType.Album,
            IsPublished = false
        };

        await SeedAsync(publishedAlbum, draftAlbum, deletedAlbum, otherAlbum);
        await SeedAsync(
            new AlbumArtist { AlbumId = publishedAlbum.Id, ArtistId = artist.Id, Order = 0 },
            new AlbumArtist { AlbumId = draftAlbum.Id, ArtistId = artist.Id, Order = 0 },
            new AlbumArtist { AlbumId = deletedAlbum.Id, ArtistId = artist.Id, Order = 0 },
            new AlbumArtist { AlbumId = otherAlbum.Id, ArtistId = otherArtist.Id, Order = 0 });

        var track1Id = Guid.CreateVersion7();
        var track2Id = Guid.CreateVersion7();
        var deletedTrackId = Guid.CreateVersion7();

        await SeedAsync(
            new Track
            {
                Id = track2Id,
                AlbumId = draftAlbum.Id,
                Title = "Second Track",
                TrackNumber = 2,
                IsExplicit = true,
                TrackFile = new TrackFile
                {
                    TrackId = track2Id,
                    Status = FileStatus.Failed,
                    FailureReason = "Invalid codec"
                }
            },
            new Track
            {
                Id = track1Id,
                AlbumId = draftAlbum.Id,
                Title = "First Track",
                TrackNumber = 1,
                DurationSeconds = 180,
                IsExplicit = false,
                TrackFile = new TrackFile
                {
                    TrackId = track1Id,
                    Status = FileStatus.Available
                }
            },
            new Track
            {
                Id = deletedTrackId,
                AlbumId = draftAlbum.Id,
                Title = "Deleted Track",
                TrackNumber = 3,
                IsDeleted = true
            });

        SetupUser(userId);
        var result = await BuildHandler().Handle(new GetMyReleasesQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var data = result.Data!;
        data.ArtistId.Should().Be(artist.Id);
        data.StageName.Should().Be("Studio Artist");
        data.Bio.Should().Be("Studio Bio");

        data.Releases.Should().HaveCount(2);
        data.Releases[0].Id.Should().Be(draftAlbum.Id);
        data.Releases[0].IsPublished.Should().BeFalse();
        data.Releases[1].Id.Should().Be(publishedAlbum.Id);
        data.Releases[1].IsPublished.Should().BeTrue();

        var draftTracks = data.Releases[0].Tracks;
        draftTracks.Should().HaveCount(2);
        draftTracks[0].Id.Should().Be(track1Id);
        draftTracks[0].IsExplicit.Should().BeFalse();
        draftTracks[0].FileStatus.Should().Be(FileStatus.Available);
        draftTracks[1].Id.Should().Be(track2Id);
        draftTracks[1].IsExplicit.Should().BeTrue();
        draftTracks[1].FileStatus.Should().Be(FileStatus.Failed);
        draftTracks[1].FailureReason.Should().Be("Invalid codec");
    }

    [Fact]
    public async Task Handle_ShouldReturnArtistNotFound_WhenUserHasNoArtistProfile()
    {
        SetupUser(Guid.CreateVersion7());

        var result = await BuildHandler().Handle(new GetMyReleasesQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(CatalogError.ArtistNotFound);
    }
}
