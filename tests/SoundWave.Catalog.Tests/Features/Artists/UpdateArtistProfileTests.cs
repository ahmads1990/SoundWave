using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Features.Artists.UpdateArtistProfile;
using SoundWave.SharedKernel.Caching;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Tests.Features.Artists;

public class UpdateArtistProfileTests : CatalogIntegrationTestBase
{
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<ICachingService> _cachingServiceMock = new();
    private readonly Mock<ILogger<UpdateArtistProfileCommandHandler>> _loggerMock = new();
    private readonly UpdateArtistProfileRequestValidator _validator = new();

    private UpdateArtistProfileCommandHandler BuildHandler() =>
        new(
            CreateRepository<Artist>(),
            _currentUserMock.Object,
            _cachingServiceMock.Object,
            _loggerMock.Object);

    private void SetupUser(Guid userId)
    {
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.Setup(x => x.UserId).Returns(userId);
    }

    [Fact]
    public async Task Handle_ShouldUpdateStageNameAndBio_AndInvalidateCaches()
    {
        var userId = Guid.CreateVersion7();
        var artist = new Artist { UserId = userId, StageName = "Old Name", Bio = "Old Bio" };
        await SeedAsync(artist);
        DbContext.ChangeTracker.Clear();

        SetupUser(userId);
        var result = await BuildHandler().Handle(
            new UpdateArtistProfileCommand("  New Stage Name  ", "  Updated artist bio.  "),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data.Should().Be(artist.Id);

        var updated = await DbContext.Artists.AsNoTracking().SingleAsync(a => a.Id == artist.Id);
        updated.StageName.Should().Be("New Stage Name");
        updated.Bio.Should().Be("Updated artist bio.");

        _cachingServiceMock.Verify(
            c => c.RemoveAsync(Constants.Caching.GetArtistProfileKey(artist.Id), It.IsAny<CancellationToken>()),
            Times.Once);
        _cachingServiceMock.Verify(
            c => c.IncrementAsync(Constants.Caching.AlbumsVersionKey, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _cachingServiceMock.Verify(
            c => c.IncrementAsync(Constants.Caching.NewReleasesVersionKey, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldClearBioToNull_WhenBioIsWhitespace()
    {
        var userId = Guid.CreateVersion7();
        var artist = new Artist { UserId = userId, StageName = "Artist", Bio = "Existing bio" };
        await SeedAsync(artist);
        DbContext.ChangeTracker.Clear();

        SetupUser(userId);
        var result = await BuildHandler().Handle(
            new UpdateArtistProfileCommand("Artist", "   "),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();

        var updated = await DbContext.Artists.AsNoTracking().SingleAsync(a => a.Id == artist.Id);
        updated.Bio.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ShouldReturnArtistNotFound_WhenUserHasNoArtistProfile()
    {
        SetupUser(Guid.CreateVersion7());

        var result = await BuildHandler().Handle(
            new UpdateArtistProfileCommand("Stage Name", "Bio"),
            CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(CatalogError.ArtistNotFound);
    }

    [Fact]
    public void Validator_ShouldRejectEmptyOrOverlongStageNameAndOverlongBio()
    {
        _validator.Validate(new UpdateArtistProfileRequest("")).IsValid.Should().BeFalse();
        _validator.Validate(new UpdateArtistProfileRequest(new string('a', 101))).IsValid.Should().BeFalse();
        _validator.Validate(new UpdateArtistProfileRequest("Valid Name", new string('b', 1001))).IsValid.Should().BeFalse();
        _validator.Validate(new UpdateArtistProfileRequest("Valid Name", "Valid Bio")).IsValid.Should().BeTrue();
    }
}
