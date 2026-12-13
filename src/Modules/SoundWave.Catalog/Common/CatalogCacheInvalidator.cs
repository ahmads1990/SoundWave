using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Common;

internal static class CatalogCacheInvalidator
{
    private static readonly TimeSpan VersionTtl = TimeSpan.FromDays(Constants.Caching.CacheVersionTtlDays);

    internal static Task InvalidateGenresAsync(this ICachingService cachingService, CancellationToken cancellationToken)
        => cachingService.IncrementAsync(Constants.Caching.GenresVersionKey, VersionTtl, cancellationToken);

    internal static async Task InvalidateAlbumsAndArtistsAsync(
        this ICachingService cachingService,
        IEnumerable<Guid> artistIds,
        CancellationToken cancellationToken)
    {
        foreach (var artistId in artistIds.Distinct())
        {
            await cachingService.RemoveAsync(Constants.Caching.GetArtistProfileKey(artistId), cancellationToken);
        }

        await cachingService.IncrementAsync(Constants.Caching.AlbumsVersionKey, VersionTtl, cancellationToken);
        await cachingService.IncrementAsync(Constants.Caching.NewReleasesVersionKey, VersionTtl, cancellationToken);
    }
}
