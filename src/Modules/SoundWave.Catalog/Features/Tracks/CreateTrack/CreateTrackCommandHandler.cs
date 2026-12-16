using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.Catalog.Features.Genres.ValidateGenresExist;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Features.Tracks.CreateTrack;

/// <summary>
/// Handles creating a new track (metadata only) within an album. Audio is uploaded separately via the upload-url flow.
/// Only the album's primary artist (Order = 0) may create tracks.
/// </summary>
internal class CreateTrackCommandHandler(
    CatalogDbContext dbContext,
    ICatalogRepository<Track> trackRepository,
    ICatalogRepository<Album> albumRepository,
    ICatalogRepository<Artist> artistRepository,
    ISender sender,
    ICurrentUserService currentUserService,
    ILogger<CreateTrackCommandHandler> logger)
    : IRequestHandler<CreateTrackCommand, Result<CatalogError, CreateTrackResponse>>
{
    public async Task<Result<CatalogError, CreateTrackResponse>> Handle(
        CreateTrackCommand request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateAsync(request, cancellationToken);
        if (!validation.IsSuccess)
            return Result<CatalogError, CreateTrackResponse>.Failure(validation.Error, validation.ErrorMessage);

        return await CreateAndSaveTrackAsync(request, validation.Data, cancellationToken);
    }

    #region Private Methods

    private async Task<Result<CatalogError, Guid>> ValidateAsync(
        CreateTrackCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserService.UserId!.Value;

        var albumValidation = await albumRepository.GetAll()
            .Where(a => a.Id == request.AlbumId)
            .Select(a => new
            {
                Exists = true,
                IsPublished = a.IsPublished,
                PrimaryArtistId = a.AlbumArtists
                    .Where(aa => aa.Order == 0 && aa.Artist.UserId == userId)
                    .Select(aa => (Guid?)aa.ArtistId)
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (albumValidation is null)
        {
            logger.LogWarning("Create track rejected — album {AlbumId} not found", request.AlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.AlbumNotFound, $"Album '{request.AlbumId}' not found.");
        }

        if (albumValidation.PrimaryArtistId is null)
        {
            logger.LogWarning("Create track rejected — user {UserId} is not the primary artist of album {AlbumId}", userId, request.AlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.UnauthorizedAlbumAccess, "Only the primary artist can add tracks to this album.");
        }

        if (albumValidation.IsPublished)
        {
            logger.LogWarning("Create track rejected — album {AlbumId} is already published", request.AlbumId);
            return Result<CatalogError, Guid>.Failure(CatalogError.AlbumAlreadyPublished, "Cannot add tracks to an album that has already been published.");
        }

        if (request.GenreIds is { Count: > 0 })
        {
            var allGenresExist = await sender.Send(new ValidateGenresExistQuery(request.GenreIds), cancellationToken);
            if (!allGenresExist)
            {
                logger.LogWarning("Create track rejected — one or more genre IDs are invalid");
                return Result<CatalogError, Guid>.Failure(CatalogError.InvalidGenreId, "One or more specified genre IDs do not exist.");
            }
        }

        if (!await artistRepository.AllFeaturedArtistsExistAsync(request.FeaturedArtistIds, cancellationToken))
        {
            logger.LogWarning("Create track rejected — one or more featured artists do not exist");
            return Result<CatalogError, Guid>.Failure(CatalogError.ArtistNotFound, "One or more specified featured artists do not exist.");
        }

        return Result<CatalogError, Guid>.Success(albumValidation.PrimaryArtistId.Value);
    }

    private async Task<Result<CatalogError, CreateTrackResponse>> CreateAndSaveTrackAsync(
        CreateTrackCommand request,
        Guid primaryArtistId,
        CancellationToken cancellationToken)
    {
        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var reserved = await albumRepository.GetAll()
            .Where(a => a.Id == request.AlbumId && !a.IsPublished)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.TrackCount, a => a.TrackCount + 1), cancellationToken);

        if (reserved == 0)
        {
            logger.LogWarning("Create track rejected — album {AlbumId} was published or deleted during the request", request.AlbumId);
            return Result<CatalogError, CreateTrackResponse>.Failure(CatalogError.AlbumAlreadyPublished, "Cannot add tracks to an album that has already been published.");
        }

        var nextTrackNumber = await albumRepository.GetAll()
            .Where(a => a.Id == request.AlbumId)
            .Select(a => a.TrackCount)
            .FirstAsync(cancellationToken);

        var track = new Track
        {
            Id = Guid.CreateVersion7(),
            AlbumId = request.AlbumId,
            Title = request.Title,
            TrackNumber = nextTrackNumber,
            IsExplicit = request.IsExplicit,
            PlayCount = 0,
            LikeCount = 0
        };

        // Primary artist (Order = 0)
        track.TrackArtists.Add(new TrackArtist { ArtistId = primaryArtistId, Order = 0 });

        // Featured artists
        if (request.FeaturedArtistIds is { Count: > 0 })
        {
            var order = 1;
            foreach (var featuredId in request.FeaturedArtistIds.Distinct().Where(id => id != primaryArtistId))
            {
                track.TrackArtists.Add(new TrackArtist { ArtistId = featuredId, Order = order++ });
            }
        }

        // Genres
        if (request.GenreIds is { Count: > 0 })
        {
            foreach (var genreId in request.GenreIds.Distinct())
            {
                track.TrackGenres.Add(new TrackGenre { GenreId = genreId });
            }
        }

        await trackRepository.Add(track, cancellationToken);
        await trackRepository.SaveChanges(cancellationToken);

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Track '{TrackTitle}' ({TrackId}) created in album {AlbumId} as track #{TrackNumber}", track.Title, track.Id, request.AlbumId, track.TrackNumber);

        return Result<CatalogError, CreateTrackResponse>.Success(new CreateTrackResponse(track.Id, track.TrackNumber));
    }

    #endregion
}
