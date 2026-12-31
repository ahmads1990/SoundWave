using FluentAssertions;
using SoundWave.SharedKernel.Common;
using SoundWave.Streaming.Data.Repository;

namespace SoundWave.Streaming.Tests.Data;

/// <summary>
/// Tests which tracks are ready to play, against a real database.
/// </summary>
public class PlayableTrackRepositoryTests : StreamingIntegrationTestBase
{
    [Fact]
    public async Task GetAsync_ReadyTrack_ReturnsItsFileAndPlaylists()
    {
        var track = await SeedTrackAsync();

        var result = await new PlayableTrackRepository(DbContext).GetAsync(track.Id, userId: null, CancellationToken.None);

        result.Should().NotBeNull();
        result!.FileId.Should().Be(track.TrackFile!.FileId!.Value);
        result.DurationSeconds.Should().Be(240);
        result.HlsPlaylistPath.Should().Be(track.TrackFile.HlsPlaylistPath);
        result.PreviewPlaylistPath.Should().Be(track.TrackFile.PreviewPlaylistPath);
        result.IsPublished.Should().BeTrue();
        result.IsOwnedByUser.Should().BeFalse();
    }

    [Fact]
    public async Task GetAsync_ArtistOfTheAlbum_IsTheOwner()
    {
        var track = await SeedTrackAsync(t => t.Album.IsPublished = false);
        var artistUserId = track.Album.AlbumArtists.Single().Artist.UserId;
        var repository = new PlayableTrackRepository(DbContext);

        var forArtist = await repository.GetAsync(track.Id, artistUserId, CancellationToken.None);
        var forSomeoneElse = await repository.GetAsync(track.Id, Guid.NewGuid(), CancellationToken.None);

        forArtist!.IsPublished.Should().BeFalse();
        forArtist.IsOwnedByUser.Should().BeTrue();
        forSomeoneElse!.IsOwnedByUser.Should().BeFalse();
    }

    [Theory]
    [InlineData(FileStatus.PendingUpload)]
    [InlineData(FileStatus.PendingValidation)]
    [InlineData(FileStatus.Processing)]
    [InlineData(FileStatus.Failed)]
    public async Task GetAsync_AudioNotReady_ReturnsNull(FileStatus status)
    {
        var track = await SeedTrackAsync(t => t.TrackFile!.Status = status);

        (await new PlayableTrackRepository(DbContext).GetAsync(track.Id, null, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_NoAudio_ReturnsNull()
    {
        var track = await SeedTrackAsync(t => t.TrackFile = null);

        (await new PlayableTrackRepository(DbContext).GetAsync(track.Id, null, CancellationToken.None)).Should().BeNull();
    }

    [Theory]
    [InlineData("track")]
    [InlineData("file")]
    [InlineData("album")]
    public async Task GetAsync_Deleted_ReturnsNull(string deleted)
    {
        var track = await SeedTrackAsync(t =>
        {
            t.IsDeleted = deleted == "track";
            t.TrackFile!.IsDeleted = deleted == "file";
            t.Album.IsDeleted = deleted == "album";
        });

        (await new PlayableTrackRepository(DbContext).GetAsync(track.Id, null, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_UnknownTrack_ReturnsNull()
        => (await new PlayableTrackRepository(DbContext).GetAsync(Guid.NewGuid(), null, CancellationToken.None)).Should().BeNull();
}
