using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Features.Tracks.MoveTrackToAlbum;

/// <summary>
/// Handles moving a track to a target album owned by the same artist.
/// Re-sequences track numbers in both source and target albums and updates track counts.
/// </summary>
internal class MoveTrackToAlbumCommandHandler(
    CatalogDbContext dbContext,
    ICatalogRepository<Track> trackRepository,
    ICatalogRepository<Album> albumRepository,
    ICurrentUserService currentUserService,
    ILogger<MoveTrackToAlbumCommandHandler> logger)
    : IRequestHandler<MoveTrackToAlbumCommand, Result<CatalogError, Guid>>
{
    public async Task<Result<CatalogError, Guid>> Handle(
        MoveTrackToAlbumCommand request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateAsync(request, cancellationToken);
        if (!validation.IsSuccess)
            return Result<CatalogError, Guid>.Failure(validation.Error, validation.ErrorMessage);

        var sourceAlbumId = validation.Data;

        if (sourceAlbumId == request.TargetAlbumId)
        {
            // Already in target album
            return Result<CatalogError, Guid>.Success(request.TrackId);
        }

        await MoveTrackAndReorderAsync(request.TrackId, sourceAlbumId, request.TargetAlbumId, cancellationToken);
        return Result<CatalogError, Guid>.Success(request.TrackId);
    }

    #region Private Methods

    private async Task<Result<CatalogError, Guid>> ValidateAsync(
        MoveTrackToAlbumCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserService.UserId!.Value;

        var trackValidation = await trackRepository.GetAll()
            .Where(t => t.Id == request.TrackId)
            .Select(t => new
            {
                Exists = true,
                SourceAlbumId = t.AlbumId,
                SourceIsPublished = t.Album.IsPublished,
                IsPrimaryArtist = t.Album.AlbumArtists.Any(aa => aa.Order == 0 && aa.Artist.UserId == userId)
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (trackValidation is null)
        {
            logger.LogWarning("Move track rejected — track {TrackId} not found", request.TrackId);
            return Result<CatalogError, Guid>.Failure(CatalogError.TrackNotFound, $"Track '{request.TrackId}' not found.");
        }

        if (!trackValidation.IsPrimaryArtist)
        {
            logger.LogWarning("Move track rejected — user {UserId} is not the primary artist of track {TrackId}", userId, request.TrackId);
            return Result<CatalogError, Guid>.Failure(CatalogError.UnauthorizedTrackAccess, "Only the primary artist can move this track.");
        }

        if (trackValidation.SourceIsPublished)
        {
            logger.LogWarning("Move track rejected — source album {AlbumId} is already published", trackValidation.SourceAlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.AlbumAlreadyPublished, "Cannot move tracks out of a published album.");
        }

        var targetAlbumValidation = await albumRepository.GetAll()
            .Where(a => a.Id == request.TargetAlbumId)
            .Select(a => new
            {
                Exists = true,
                IsPublished = a.IsPublished,
                IsPrimaryArtist = a.AlbumArtists.Any(aa => aa.Order == 0 && aa.Artist.UserId == userId)
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (targetAlbumValidation is null)
        {
            logger.LogWarning("Move track rejected — target album {AlbumId} not found", request.TargetAlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.AlbumNotFound, $"Target album '{request.TargetAlbumId}' not found.");
        }

        if (!targetAlbumValidation.IsPrimaryArtist)
        {
            logger.LogWarning("Move track rejected — user {UserId} is not the primary artist of target album {AlbumId}", userId, request.TargetAlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.UnauthorizedAlbumAccess, "Only the primary artist of the target album can move tracks into it.");
        }

        if (targetAlbumValidation.IsPublished)
        {
            logger.LogWarning("Move track rejected — target album {AlbumId} is already published", request.TargetAlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.AlbumAlreadyPublished, "Cannot move tracks into a published album.");
        }

        return Result<CatalogError, Guid>.Success(trackValidation.SourceAlbumId);
    }

    private async Task MoveTrackAndReorderAsync(
        Guid trackId,
        Guid sourceAlbumId,
        Guid targetAlbumId,
        CancellationToken cancellationToken)
    {
        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        await albumRepository.GetAll()
            .Where(a => a.Id == targetAlbumId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.TrackCount, a => a.TrackCount + 1), cancellationToken);

        var newTrackNumber = await albumRepository.GetAll()
            .Where(a => a.Id == targetAlbumId)
            .Select(a => a.TrackCount)
            .FirstAsync(cancellationToken);

        var track = await trackRepository.GetAll()
            .FirstAsync(t => t.Id == trackId, cancellationToken);

        track.AlbumId = targetAlbumId;
        track.TrackNumber = newTrackNumber;
        await trackRepository.SaveChanges(cancellationToken);

        // Re-gap source album tracks after freeing the moved track's slot
        var remainingSourceTracks = await trackRepository.GetAll()
            .Where(t => t.AlbumId == sourceAlbumId && t.Id != trackId)
            .OrderBy(t => t.TrackNumber)
            .ToListAsync(cancellationToken);

        var idsToShift = remainingSourceTracks
            .Where((t, idx) => t.TrackNumber != idx + 1)
            .Select(t => t.Id)
            .ToList();

        if (idsToShift.Count > 0)
        {
            await dbContext.Tracks
                .Where(t => idsToShift.Contains(t.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.TrackNumber, t => -t.TrackNumber), cancellationToken);

            var seq = 1;
            foreach (var remainingTrack in remainingSourceTracks)
            {
                remainingTrack.TrackNumber = seq++;
            }
        }

        await albumRepository.GetAll()
            .Where(a => a.Id == sourceAlbumId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.TrackCount, remainingSourceTracks.Count), cancellationToken);

        await trackRepository.SaveChanges(cancellationToken);

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Track '{TrackId}' moved from Album {SourceAlbumId} to Album {TargetAlbumId} as track #{TrackNumber}",
            trackId, sourceAlbumId, targetAlbumId, newTrackNumber);
    }

    #endregion
}
