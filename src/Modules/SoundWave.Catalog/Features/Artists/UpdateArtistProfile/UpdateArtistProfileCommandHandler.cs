using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Caching;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Features.Artists.UpdateArtistProfile;

/// <summary>
/// Updates the authenticated artist's stage name and biography and invalidates their cached profile.
/// </summary>
internal class UpdateArtistProfileCommandHandler(
    ICatalogRepository<Artist> artistRepository,
    ICurrentUserService currentUserService,
    ICachingService cachingService,
    ILogger<UpdateArtistProfileCommandHandler> logger)
    : IRequestHandler<UpdateArtistProfileCommand, Result<CatalogError, Guid>>
{
    public async Task<Result<CatalogError, Guid>> Handle(
        UpdateArtistProfileCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserService.UserId!.Value;

        var artist = await artistRepository.GetAll()
            .FirstOrDefaultAsync(a => a.UserId == userId && !a.IsDeleted, cancellationToken);

        if (artist is null)
        {
            logger.LogWarning("Update artist profile rejected — no artist profile found for user {UserId}", userId);
            return Result<CatalogError, Guid>.Failure(CatalogError.ArtistNotFound, "Artist profile not found.");
        }

        artist.StageName = request.StageName.Trim();
        artist.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();

        await artistRepository.SaveChanges(cancellationToken);
        await cachingService.InvalidateAlbumsAndArtistsAsync([artist.Id], cancellationToken);

        logger.LogInformation("Artist profile {ArtistId} updated by user {UserId}", artist.Id, userId);
        return Result<CatalogError, Guid>.Success(artist.Id);
    }
}
