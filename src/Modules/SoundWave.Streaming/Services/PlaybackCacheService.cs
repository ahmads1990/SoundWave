using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Caching;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Configs;
using SoundWave.Streaming.Models;
using System.Text.Json;

namespace SoundWave.Streaming.Services;

/// <summary>
/// Keeps started playbacks in Redis.
/// </summary>
/// <param name="cachingService">The Redis cache.</param>
/// <param name="options">The streaming settings.</param>
internal sealed class PlaybackCacheService(ICachingService cachingService, IOptions<StreamingConfig> options) : IPlaybackCacheService
{
    #region Public Methods

    /// <inheritdoc />
    public Task SaveAsync(Guid playbackId, CachedPlaybackEntry playback, CancellationToken cancellationToken)
        => cachingService.AddAsync(
            Constants.Caching.GetPlaybackKey(playbackId),
            JsonSerializer.Serialize(playback),
            TimeSpan.FromHours(options.Value.PlaybackHours),
            cancellationToken);

    /// <inheritdoc />
    public async Task<CachedPlaybackEntry?> GetAsync(Guid playbackId, CancellationToken cancellationToken)
    {
        var json = await cachingService.GetAsync(Constants.Caching.GetPlaybackKey(playbackId), cancellationToken);
        return json is null ? null : JsonSerializer.Deserialize<CachedPlaybackEntry>(json);
    }

    #endregion
}
