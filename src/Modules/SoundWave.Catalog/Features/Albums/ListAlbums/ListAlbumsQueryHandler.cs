using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Common;
using System.Text.Json;
using SoundWave.SharedKernel.Caching;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Catalog.Features.Albums.ListAlbums;

/// <summary>
/// Handles paginated album listing with filtering, sorting, and Redis caching.
/// </summary>
internal class ListAlbumsQueryHandler(
    ICatalogReadRepository<Album> albumReadRepository,
    ICachingService cachingService,
    ICurrentUserService currentUserService,
    ILogger<ListAlbumsQueryHandler> logger)
    : IRequestHandler<ListAlbumsQuery, Result<CatalogError, PaginatedResponse<AlbumSummaryListDto>>>
{
    public async Task<Result<CatalogError, PaginatedResponse<AlbumSummaryListDto>>> Handle(
        ListAlbumsQuery request,
        CancellationToken cancellationToken)
    {
        bool? effectiveIsPublished = currentUserService.IsInRole("Admin") ? request.IsPublished : true;

        var version = await cachingService.GetAsync(Constants.Caching.AlbumsVersionKey, cancellationToken) ?? "0";
        var cacheKey = Constants.Caching.GetListAlbumsKey(
            request.PageIndex, request.PageSize, request.Title, request.GenreId,
            request.ArtistId, effectiveIsPublished, request.AlbumType,
            request.OrderBy, request.SortDirection, version);

        var cached = await cachingService.GetAsync(cacheKey, cancellationToken);
        if (!string.IsNullOrEmpty(cached))
        {
            logger.LogInformation("Cache hit for album list (Key: {CacheKey})", cacheKey);
            return Result<CatalogError, PaginatedResponse<AlbumSummaryListDto>>.Success(
                JsonSerializer.Deserialize<PaginatedResponse<AlbumSummaryListDto>>(cached)!);
        }

        var response = await GetAlbumsAsync(request, effectiveIsPublished, cancellationToken);

        await cachingService.AddAsync(
            cacheKey,
            JsonSerializer.Serialize(response),
            TimeSpan.FromMinutes(Constants.Caching.AlbumsListTtlMinutes),
            cancellationToken);

        return Result<CatalogError, PaginatedResponse<AlbumSummaryListDto>>.Success(response);
    }

    #region Private Methods

    private async Task<PaginatedResponse<AlbumSummaryListDto>> GetAlbumsAsync(
        ListAlbumsQuery request,
        bool? effectiveIsPublished,
        CancellationToken cancellationToken)
    {
        logger.LogInformation("Cache miss for album list — querying database (PageIndex: {PageIndex})", request.PageIndex);

        var query = albumReadRepository.GetAll();
        query = ApplyFilters(query, request, effectiveIsPublished);
        query = ApplySorting(query, request);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Skip(request.PageIndex * request.PageSize)
            .Take(request.PageSize)
            .Select(a => new AlbumSummaryListDto(
                a.Id,
                a.Title,
                a.AlbumType,
                a.IsPublished,
                a.ReleaseDate,
                a.CoverImageUrl,
                a.TrackCount,
                a.AlbumArtists
                    .OrderBy(aa => aa.Order)
                    .Select(aa => new AlbumSummaryListArtistDto(aa.ArtistId, aa.Artist.StageName, aa.Order))
                    .ToList(),
                a.AlbumGenres
                    .Select(ag => new AlbumSummaryListGenreDto(ag.GenreId, ag.Genre.Name))
                    .ToList()))
            .ToListAsync(cancellationToken);

        return new PaginatedResponse<AlbumSummaryListDto>(items, totalCount, request.PageIndex, request.PageSize);
    }

    private static IQueryable<Album> ApplyFilters(IQueryable<Album> query, ListAlbumsQuery request, bool? effectiveIsPublished)
    {
        if (!string.IsNullOrWhiteSpace(request.Title))
            query = query.Where(a => EF.Functions.Like(a.Title, $"%{request.Title}%"));

        if (request.GenreId.HasValue)
            query = query.Where(a => a.AlbumGenres.Any(ag => ag.GenreId == request.GenreId.Value));

        if (request.ArtistId.HasValue)
            query = query.Where(a => a.AlbumArtists.Any(aa => aa.ArtistId == request.ArtistId.Value));

        if (effectiveIsPublished.HasValue)
            query = query.Where(a => a.IsPublished == effectiveIsPublished.Value);

        if (request.AlbumType.HasValue)
            query = query.Where(a => a.AlbumType == request.AlbumType.Value);

        return query;
    }

    private static IQueryable<Album> ApplySorting(IQueryable<Album> query, ListAlbumsQuery request)
    {
        var isDescending = request.SortDirection == SortingDirection.Descending;

        if (string.Equals(request.OrderBy, nameof(Album.ReleaseDate), StringComparison.OrdinalIgnoreCase))
            return isDescending ? query.OrderByDescending(a => a.ReleaseDate) : query.OrderBy(a => a.ReleaseDate);

        if (string.Equals(request.OrderBy, nameof(Album.TrackCount), StringComparison.OrdinalIgnoreCase))
            return isDescending ? query.OrderByDescending(a => a.TrackCount) : query.OrderBy(a => a.TrackCount);

        return isDescending ? query.OrderByDescending(a => a.Title) : query.OrderBy(a => a.Title);
    }

    #endregion
}
