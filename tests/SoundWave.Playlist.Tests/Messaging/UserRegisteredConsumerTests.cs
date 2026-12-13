using FluentAssertions;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Identity.Contracts.IntegrationEvents;
using SoundWave.Playlist.Common;
using SoundWave.Playlist.Common.Enums;
using SoundWave.Playlist.Messaging.Consumers;

namespace SoundWave.Playlist.Tests.Messaging;

public class UserRegisteredConsumerTests : PlaylistIntegrationTestBase
{
    private UserRegisteredConsumer BuildConsumer()
        => new(DbContext, Mock.Of<ILogger<UserRegisteredConsumer>>());

    [Fact]
    public async Task Consume_ShouldProvisionLikedSongsPlaylist_WhenUserRegistered()
    {
        var userId = Guid.NewGuid();
        var contextMock = new Mock<ConsumeContext<UserRegisteredEvent>>();
        contextMock.SetupGet(c => c.Message).Returns(new UserRegisteredEvent(userId, "user@example.com", "Listener"));
        contextMock.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await BuildConsumer().Consume(contextMock.Object);

        var likedSongs = await DbContext.Playlists
            .FirstOrDefaultAsync(p => p.OwnerId == userId && p.IsSystem);

        likedSongs.Should().NotBeNull();
        likedSongs!.Title.Should().Be(Constants.LikedSongsPlaylistTitle);
        likedSongs.Visibility.Should().Be(PlaylistVisibility.Private);
    }

    [Fact]
    public async Task Consume_ShouldBeIdempotent_WhenLikedSongsPlaylistAlreadyExists()
    {
        var userId = Guid.NewGuid();
        await SeedAsync(new Data.Entities.Playlist
        {
            OwnerId = userId,
            Title = Constants.LikedSongsPlaylistTitle,
            Visibility = PlaylistVisibility.Private,
            IsSystem = true
        });

        var contextMock = new Mock<ConsumeContext<UserRegisteredEvent>>();
        contextMock.SetupGet(c => c.Message).Returns(new UserRegisteredEvent(userId, "user@example.com", "Listener"));
        contextMock.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await BuildConsumer().Consume(contextMock.Object);

        var count = await DbContext.Playlists.CountAsync(p => p.OwnerId == userId && p.IsSystem);
        count.Should().Be(1);
    }
}
