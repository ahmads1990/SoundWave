using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Features.Artists.GetMyReleases;

/// <summary>
/// Retrieves the authenticated artist's studio releases (including unpublished drafts) with per-track audio processing statuses.
/// </summary>
internal class GetMyReleasesQueryHandler(
    CatalogReadDbContext dbContext,
    ICurrentUserService currentUserService,
    ILogger<GetMyReleasesQueryHandler> logger)
    : IRequestHandler<GetMyReleasesQuery, Result<CatalogError, MyReleasesResponse>>
{
    public async Task<Result<CatalogError, MyReleasesResponse>> Handle(
        GetMyReleasesQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserService.UserId!.Value;

        var artist = await dbContext.Artists
            .Where(a => a.UserId == userId && !a.IsDeleted)
            .Select(a => new { a.Id, a.StageName, a.Bio })
            .FirstOrDefaultAsync(cancellationToken);

        if (artist is null)
        {
            logger.LogWarning("Get my releases rejected — no artist profile found for user {UserId}", userId);
            return Result<CatalogError, MyReleasesResponse>.Failure(CatalogError.ArtistNotFound, "Artist profile not found.");
        }

        var releases = await dbContext.Albums
            .Where(a => !a.IsDeleted && a.AlbumArtists.Any(aa => aa.ArtistId == artist.Id && aa.Order == 0))
            .OrderBy(a => a.IsPublished)
            .ThenByDescending(a => a.CreatedDate)
            .Select(a => new MyReleaseDto(
                a.Id,
                a.Title,
                a.AlbumType,
                a.IsPublished,
                a.ReleaseDate,
                a.CoverImageUrl,
                a.Description,
                a.TrackCount,
                a.CreatedDate,
                a.Tracks
                    .Where(t => !t.IsDeleted)
                    .OrderBy(t => t.TrackNumber)
                    .Select(t => new MyReleaseTrackDto(
                        t.Id,
                        t.Title,
                        t.TrackNumber,
                        t.DurationSeconds,
                        t.IsExplicit,
                        t.TrackFile != null ? t.TrackFile.Status : (FileStatus?)null,
                        t.TrackFile != null ? t.TrackFile.FailureReason : null,
                        t.TrackFile != null ? t.TrackFile.ProcessingStartedAt : null))
                    .ToList()))
            .ToListAsync(cancellationToken);

        return Result<CatalogError, MyReleasesResponse>.Success(
            new MyReleasesResponse(artist.Id, artist.StageName, artist.Bio, releases));
    }
}
