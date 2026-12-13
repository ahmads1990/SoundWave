using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.SharedKernel.Configs;
using SoundWave.SharedKernel.Services;
using StackExchange.Redis;

namespace SoundWave.SharedKernel.Tests.Services;

public class CachingServiceTests
{
    [Fact]
    public async Task Methods_ShouldPrefixKeysWithInstanceName_WhenConfigured()
    {
        var dbMock = new Mock<IDatabase>();
        dbMock.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)"cached-value");
        dbMock.Setup(d => d.StringIncrementAsync(It.IsAny<RedisKey>(), 1, It.IsAny<CommandFlags>()))
            .ReturnsAsync(2);

        var muxMock = new Mock<IConnectionMultiplexer>();
        muxMock.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object?>()))
            .Returns(dbMock.Object);

        var service = new CachingService(
            muxMock.Object,
            Options.Create(new RedisConfig { InstanceName = "SoundWave:" }));

        var val = await service.GetAsync("users:1");
        await service.AddAsync("users:1", "v", TimeSpan.FromMinutes(5));
        await service.RemoveAsync("users:1");
        var count = await service.IncrementAsync("attempts:1", TimeSpan.FromMinutes(15));

        val.Should().Be("cached-value");
        count.Should().Be(2);

        dbMock.Verify(d => d.StringGetAsync((RedisKey)"SoundWave:users:1", It.IsAny<CommandFlags>()), Times.Once);
        dbMock.Verify(d => d.StringSetAsync(
            (RedisKey)"SoundWave:users:1",
            (RedisValue)"v",
            It.IsAny<Expiration>(),
            It.IsAny<ValueCondition>(),
            It.IsAny<CommandFlags>()), Times.Once);
        dbMock.Verify(d => d.KeyDeleteAsync((RedisKey)"SoundWave:users:1", It.IsAny<CommandFlags>()), Times.Once);
        dbMock.Verify(d => d.StringIncrementAsync((RedisKey)"SoundWave:attempts:1", 1, It.IsAny<CommandFlags>()), Times.Once);
        dbMock.Verify(d => d.KeyExpireAsync(
            (RedisKey)"SoundWave:attempts:1",
            TimeSpan.FromMinutes(15),
            ExpireWhen.HasNoExpiry,
            It.IsAny<CommandFlags>()), Times.Once);
    }
}
