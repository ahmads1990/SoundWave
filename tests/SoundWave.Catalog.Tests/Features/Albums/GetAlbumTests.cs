using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Features.Albums.GetAlbum;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Tests.Features.Albums;

public class GetAlbumTests : CatalogIntegrationTestBase
{
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly Mock<ILogger<GetAlbumQueryHandler>> _loggerMock = new();

    private GetAlbumQueryHandler BuildHandler()
        => new(CreateReadRepository<Album>(), _currentUserServiceMock.Object, _loggerMock.Object);

    #region Handler Tests

    [Fact]
    public async Task Handle_ShouldReturnAlbumNotFound_WhenAlbumDoesNotExist()
    {
        var result = await BuildHandler().Handle(new GetAlbumQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(CatalogError.AlbumNotFound);
    }

    [Fact]
    public async Task Handle_ShouldReturnAlbumWithOrderedTracks_FromDatabase()
    {
        var artist = new Artist { UserId = Guid.NewGuid(), StageName = "Test Artist", Bio = "Bio" };
        await SeedAsync(artist);

        var album = new Album { Title = "Test Album", AlbumType = AlbumType.Album, IsPublished = true, TrackCount = 2, ReleaseDate = DateTime.UtcNow };
        await SeedAsync(album);
        await SeedAsync(new AlbumArtist { AlbumId = album.Id, ArtistId = artist.Id, Order = 0 });

        var track1 = new Track { AlbumId = album.Id, Title = "Track A", DurationSeconds = 180, TrackNumber = 1 };
        var track2 = new Track { AlbumId = album.Id, Title = "Track B", DurationSeconds = 200, TrackNumber = 2 };
        await SeedAsync(track1, track2);
        await SeedAsync(new TrackFile { TrackId = track1.Id, Status = FileStatus.PendingUpload });
        await SeedAsync(new TrackFile { TrackId = track2.Id, Status = FileStatus.PendingUpload });
        await SeedAsync(
            new TrackArtist { TrackId = track1.Id, ArtistId = artist.Id, Order = 0 },
            new TrackArtist { TrackId = track2.Id, ArtistId = artist.Id, Order = 0 });

        var result = await BuildHandler().Handle(new GetAlbumQuery(album.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.Title.Should().Be("Test Album");
        result.Data.Tracks.Should().HaveCount(2);
        result.Data.Tracks[0].TrackNumber.Should().Be(1);
        result.Data.Tracks[1].TrackNumber.Should().Be(2);
        result.Data.Artists.Should().HaveCount(1);
    }

    [Fact]
    public async Task Handle_ShouldExcludeSoftDeletedTracks()
    {
        var artist = new Artist { UserId = Guid.NewGuid(), StageName = "Filter Artist", Bio = "Bio" };
        await SeedAsync(artist);

        var album = new Album { Title = "Filter Album", AlbumType = AlbumType.Album, IsPublished = true, TrackCount = 1, ReleaseDate = DateTime.UtcNow };
        await SeedAsync(album);
        await SeedAsync(new AlbumArtist { AlbumId = album.Id, ArtistId = artist.Id, Order = 0 });

        var activeTrack = new Track { AlbumId = album.Id, Title = "Active Track", DurationSeconds = 180, TrackNumber = 1 };
        var deletedTrack = new Track { AlbumId = album.Id, Title = "Deleted Track", DurationSeconds = 180, TrackNumber = 2, IsDeleted = true };
        await SeedAsync(activeTrack, deletedTrack);

        var result = await BuildHandler().Handle(new GetAlbumQuery(album.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.Tracks.Should().ContainSingle(t => t.Id == activeTrack.Id);
    }

    [Fact]
    public async Task Handle_ShouldReturnAlbumNotFound_WhenAlbumIsUnpublishedAndCallerIsAnonymous()
    {
        var artist = new Artist { UserId = Guid.NewGuid(), StageName = "Draft Artist", Bio = "Bio" };
        await SeedAsync(artist);

        var draft = new Album { Title = "Draft Album", AlbumType = AlbumType.Album, IsPublished = false };
        await SeedAsync(draft);
        await SeedAsync(new AlbumArtist { AlbumId = draft.Id, ArtistId = artist.Id, Order = 0 });

        var result = await BuildHandler().Handle(new GetAlbumQuery(draft.Id), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(CatalogError.AlbumNotFound);
    }

    [Fact]
    public async Task Handle_ShouldReturnUnpublishedAlbum_WhenCallerIsOwner()
    {
        var ownerUserId = Guid.NewGuid();
        var artist = new Artist { UserId = ownerUserId, StageName = "Draft Owner", Bio = "Bio" };
        await SeedAsync(artist);

        var draft = new Album { Title = "Owner Draft", AlbumType = AlbumType.Album, IsPublished = false };
        await SeedAsync(draft);
        await SeedAsync(new AlbumArtist { AlbumId = draft.Id, ArtistId = artist.Id, Order = 0 });

        _currentUserServiceMock.Setup(u => u.UserId).Returns(ownerUserId);

        var result = await BuildHandler().Handle(new GetAlbumQuery(draft.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.Title.Should().Be("Owner Draft");
    }

    #endregion
}
