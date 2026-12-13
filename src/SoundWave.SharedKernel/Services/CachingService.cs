using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Configs;
using SoundWave.SharedKernel.Interfaces;
using StackExchange.Redis;

namespace SoundWave.SharedKernel.Services;

public class CachingService : ICachingService
{
    #region Fields

    private readonly IDatabase _database;
    private readonly string _instanceName;

    #endregion

    #region Constructors

    public CachingService(
        IConnectionMultiplexer connectionMultiplexer,
        IOptions<RedisConfig>? redisOptions = null)
    {
        _database = connectionMultiplexer.GetDatabase();
        _instanceName = redisOptions?.Value.InstanceName?.Trim() ?? string.Empty;
    }

    #endregion

    #region Public Methods

    /// <inheritdoc />
    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        return await _database.StringGetAsync(PrefixKey(key));
    }

    /// <inheritdoc />
    public async Task AddAsync(string key, string value, TimeSpan? timeToLive, CancellationToken cancellationToken = default)
    {
        var prefixedKey = PrefixKey(key);
        if (timeToLive.HasValue)
        {
            await _database.StringSetAsync(prefixedKey, value, (StackExchange.Redis.Expiration)timeToLive.Value);
        }
        else
        {
            await _database.StringSetAsync(prefixedKey, value);
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        await _database.KeyDeleteAsync(PrefixKey(key));
    }

    /// <inheritdoc />
    public async Task<long> IncrementAsync(string key, TimeSpan timeToLive, CancellationToken cancellationToken = default)
    {
        var prefixedKey = PrefixKey(key);
        var count = await _database.StringIncrementAsync(prefixedKey);
        await _database.KeyExpireAsync(prefixedKey, timeToLive, ExpireWhen.HasNoExpiry);
        return count;
    }

    #endregion

    #region Private Methods

    private string PrefixKey(string key)
    {
        if (string.IsNullOrEmpty(_instanceName))
            return key;

        return _instanceName.EndsWith(':')
            ? $"{_instanceName}{key}"
            : $"{_instanceName}:{key}";
    }

    #endregion
}
