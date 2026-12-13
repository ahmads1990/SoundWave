using Microsoft.EntityFrameworkCore;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;

namespace SoundWave.Catalog.Common;

internal static class ArtistValidationExtensions
{
    internal static async Task<bool> AllFeaturedArtistsExistAsync(
        this ICatalogRepository<Artist> artistRepository,
        IReadOnlyCollection<Guid>? featuredArtistIds,
        CancellationToken cancellationToken)
    {
        if (featuredArtistIds is not { Count: > 0 })
            return true;

        var distinctIds = featuredArtistIds.Distinct().ToList();
        var existingCount = await artistRepository.GetAll()
            .CountAsync(a => distinctIds.Contains(a.Id), cancellationToken);

        return existingCount == distinctIds.Count;
    }
}
