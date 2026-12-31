using Microsoft.EntityFrameworkCore;
using SoundWave.SharedKernel.Common;
using SoundWave.Streaming.Data.IRepository;
using SoundWave.Streaming.Models;

namespace SoundWave.Streaming.Data.Repository;

/// <summary>
/// Reads playable tracks from the Catalog tables.
/// </summary>
/// <param name="readDbContext">The read-only Streaming context.</param>
internal sealed class PlayableTrackRepository(StreamingReadDbContext readDbContext) : IPlayableTrackRepository
{
    #region Public Methods

    /// <inheritdoc />
    public Task<PlayableTrack?> GetAsync(Guid trackId, Guid? userId, CancellationToken cancellationToken)
    {
        return readDbContext.Tracks
            .Where(track => track.Id == trackId
                && track.TrackFile != null
                && track.TrackFile.Status == FileStatus.Available
                && track.TrackFile.FileId != null
                && track.TrackFile.HlsPlaylistPath != null
                && track.TrackFile.PreviewPlaylistPath != null)
            .Select(track => new PlayableTrack(
                track.TrackFile!.FileId!.Value,
                track.DurationSeconds,
                track.TrackFile.HlsPlaylistPath!,
                track.TrackFile.PreviewPlaylistPath!,
                track.Album.IsPublished,
                userId != null && track.Album.AlbumArtists.Any(link => link.Artist.UserId == userId)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    #endregion
}
