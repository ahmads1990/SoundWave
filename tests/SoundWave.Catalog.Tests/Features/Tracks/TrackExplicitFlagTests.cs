using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Features.Albums.GetAlbum;
using SoundWave.Catalog.Features.Tracks.CreateTrack;
using SoundWave.Catalog.Features.Tracks.UpdateTrack;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Tests.Features.Tracks;

public class TrackExplicitFlagTests : CatalogIntegrationTestBase
{
    private readonly Mock<ICurrentUserService> _currentUserMock = new();

    private void SetupUser(Guid userId)
    {
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.Setup(x => x.UserId).Returns(userId);
    }

    [Fact]
    public async Task CreateUpdateAndGetAlbum_ShouldPersistAndProjectIsExplicitFlag()
    {
        var userId = Guid.CreateVersion7();
        var artist = new Artist { UserId = userId, StageName = "Explicit Artist" };
        var album = new Album { Title = "Explicit Album", AlbumType = AlbumType.Album, IsPublished = false };
        await SeedAsync(artist);
        await SeedAsync(album);
        await SeedAsync(new AlbumArtist { AlbumId = album.Id, ArtistId = artist.Id, Order = 0 });

        SetupUser(userId);

        var createHandler = new CreateTrackCommandHandler(
            DbContext,
            CreateRepository<Track>(),
            CreateRepository<Album>(),
            CreateRepository<Artist>(),
            Mock.Of<ISender>(),
            _currentUserMock.Object,
            Mock.Of<ILogger<CreateTrackCommandHandler>>());

        var createResult = await createHandler.Handle(
            new CreateTrackCommand(album.Id, "Explicit Song", null, null, IsExplicit: true),
            CancellationToken.None);

        createResult.IsSuccess.Should().BeTrue();
        var trackId = createResult.Data!.TrackId;

        var createdTrack = await DbContext.Tracks.AsNoTracking().SingleAsync(t => t.Id == trackId);
        createdTrack.IsExplicit.Should().BeTrue();

        var getAlbumHandler = new GetAlbumQueryHandler(
            CreateReadRepository<Album>(),
            _currentUserMock.Object,
            Mock.Of<ILogger<GetAlbumQueryHandler>>());

        var albumBefore = await getAlbumHandler.Handle(new GetAlbumQuery(album.Id), CancellationToken.None);
        albumBefore.IsSuccess.Should().BeTrue();
        albumBefore.Data!.Tracks.Single().IsExplicit.Should().BeTrue();

        var updateHandler = new UpdateTrackCommandHandler(
            CreateRepository<Track>(),
            CreateRepository<Artist>(),
            Mock.Of<ISender>(),
            _currentUserMock.Object,
            Mock.Of<ILogger<UpdateTrackCommandHandler>>());

        var updateResult = await updateHandler.Handle(
            new UpdateTrackCommand(trackId, "Clean Version", null, null, IsExplicit: false),
            CancellationToken.None);

        updateResult.IsSuccess.Should().BeTrue();

        var albumAfter = await getAlbumHandler.Handle(new GetAlbumQuery(album.Id), CancellationToken.None);
        albumAfter.IsSuccess.Should().BeTrue();
        albumAfter.Data!.Tracks.Single().IsExplicit.Should().BeFalse();
        albumAfter.Data.Tracks.Single().Title.Should().Be("Clean Version");
    }
}
