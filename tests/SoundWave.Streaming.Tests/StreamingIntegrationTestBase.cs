using Microsoft.EntityFrameworkCore;
using SoundWave.SharedKernel.Common;
using SoundWave.Streaming.Data;
using SoundWave.Streaming.Data.Entities.Lookups;
using SoundWave.Testing.Core;

namespace SoundWave.Streaming.Tests;

/// <summary>
/// Base class for Streaming tests that need the lookup tables. Every test is rolled back.
/// </summary>
public abstract class StreamingIntegrationTestBase : IntegrationTestBase
{
    /// <summary>
    /// The read context under test.
    /// </summary>
    internal StreamingReadDbContext DbContext => (StreamingReadDbContext)BaseDbContext;

    /// <inheritdoc />
    protected override DbContext CreateDbContext(string connectionString)
        => new StreamingReadDbContext(new DbContextOptionsBuilder<StreamingReadDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    /// <summary>
    /// Saves a track that is ready to play on a published album with one artist.
    /// </summary>
    /// <param name="change">Changes the track before it is saved.</param>
    /// <returns>The saved track.</returns>
    internal async Task<TrackLookup> SeedTrackAsync(Action<TrackLookup>? change = null)
    {
        var artist = new ArtistLookup { Id = Guid.NewGuid(), UserId = Guid.NewGuid() };
        var album = new AlbumLookup { Id = Guid.NewGuid(), IsPublished = true };
        album.AlbumArtists.Add(new AlbumArtistLookup { AlbumId = album.Id, Artist = artist });

        var track = new TrackLookup
        {
            Id = Guid.NewGuid(),
            Album = album,
            DurationSeconds = 240,
            TrackFile = new TrackFileLookup
            {
                FileId = Guid.NewGuid(),
                Status = FileStatus.Available,
                HlsPlaylistPath = "audio/hls/track/file/playlist.m3u8",
                PreviewPlaylistPath = "audio/hls/track/file/preview.m3u8"
            }
        };
        change?.Invoke(track);

        DbContext.Add(track);

        // The other overload always throws, because the context is read-only
        await DbContext.SaveChangesAsync(acceptAllChangesOnSuccess: true);
        DbContext.ChangeTracker.Clear();
        return track;
    }
}
