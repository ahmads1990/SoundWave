using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Identity.Common;
using SoundWave.Identity.Data.Entites;
using SoundWave.Identity.Data.Repository;
using SoundWave.Identity.Features.Account.PasswordReset;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Identity.Tests.Features.Account;

public class ResetPasswordTests : IdentityIntegrationTestBase
{
    private readonly Mock<ICachingService> _cachingServiceMock = new();
    private readonly Mock<ILogger<ResetPasswordCommandHandler>> _loggerMock = new();

    private ResetPasswordCommandHandler BuildHandler()
    {
        var userRepository = new IdentityRepository<User>(DbContext);
        var refreshTokenRepository = new IdentityRepository<RefreshToken>(DbContext);
        return new ResetPasswordCommandHandler(
            userRepository,
            refreshTokenRepository,
            _cachingServiceMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_ShouldReturnUserNotFound_WhenUserDoesNotExist()
    {
        var handler = BuildHandler();
        var command = new ResetPasswordCommand("nonexistent@example.com", "123456", "NewPassword123!");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(IdentityError.UserNotFound);
    }

    [Fact]
    public async Task Handle_ShouldReturnInvalidToken_WhenTokenIsMissingFromCache()
    {
        var userId = Guid.CreateVersion7();
        await SeedAsync(new User
        {
            Id = userId,
            Email = "user@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
            IsEmailVerified = true,
            Role = UserRole.Listener
        });

        var expectedCacheKey = Constants.Caching.GetUserPasswordResetKey(userId);
        _cachingServiceMock.Setup(c => c.GetAsync(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string)null!);

        var handler = BuildHandler();
        var command = new ResetPasswordCommand("user@example.com", "123456", "NewPassword123!");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(IdentityError.InvalidToken);
    }

    [Fact]
    public async Task Handle_ShouldReturnInvalidToken_WhenTokenDoesNotMatch()
    {
        var userId = Guid.CreateVersion7();
        await SeedAsync(new User
        {
            Id = userId,
            Email = "user@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
            IsEmailVerified = true,
            Role = UserRole.Listener
        });

        var expectedCacheKey = Constants.Caching.GetUserPasswordResetKey(userId);
        _cachingServiceMock.Setup(c => c.GetAsync(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync("654321"); // Stored token is different

        var handler = BuildHandler();
        var command = new ResetPasswordCommand("user@example.com", "123456", "NewPassword123!");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(IdentityError.InvalidToken);
    }

    [Fact]
    public async Task Handle_ShouldUpdatePasswordAndClearLockout_WhenTokenIsValid()
    {
        var userId = Guid.CreateVersion7();
        var originalHash = BCrypt.Net.BCrypt.HashPassword("OldPassword123!");
        await SeedAsync(new User
        {
            Id = userId,
            Email = "user@example.com",
            PasswordHash = originalHash,
            IsEmailVerified = true,
            Role = UserRole.Listener,
            LockoutUntilUtc = DateTime.UtcNow.AddYears(100) // Hard locked
        });

        var expectedCacheKey = Constants.Caching.GetUserPasswordResetKey(userId);
        _cachingServiceMock.Setup(c => c.GetAsync(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync("123456");

        var handler = BuildHandler();
        var command = new ResetPasswordCommand("user@example.com", "123456", "NewPassword123!");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();

        // Fetch user from DB
        var updatedUser = await DbContext.Users.FirstAsync(u => u.Id == userId);

        // Ensure new hash is generated and different from old hash
        updatedUser.PasswordHash.Should().NotBe(originalHash);
        BCrypt.Net.BCrypt.Verify("NewPassword123!", updatedUser.PasswordHash).Should().BeTrue();

        // Ensure lockout is cleared
        updatedUser.LockoutUntilUtc.Should().BeNull();

        // Verify caches cleared
        _cachingServiceMock.Verify(c => c.RemoveAsync(expectedCacheKey, It.IsAny<CancellationToken>()), Times.Once);

        var softLockKey = Constants.Caching.GetUserFailedLoginKey(userId);
        var hardLockKey = Constants.Caching.GetUserHardFailedLoginKey(userId);
        _cachingServiceMock.Verify(c => c.RemoveAsync(softLockKey, It.IsAny<CancellationToken>()), Times.Once);
        _cachingServiceMock.Verify(c => c.RemoveAsync(hardLockKey, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldInvalidateResetOtp_WhenMaxAttemptsReached()
    {
        var userId = Guid.CreateVersion7();
        await SeedAsync(new User
        {
            Id = userId,
            Email = "user@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
            IsEmailVerified = true,
            Role = UserRole.Listener
        });

        var cacheKey = Constants.Caching.GetUserPasswordResetKey(userId);
        var attemptsKey = Constants.Caching.GetUserPasswordResetAttemptsKey(userId);

        _cachingServiceMock.Setup(c => c.GetAsync(cacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync("654321");
        _cachingServiceMock.Setup(c => c.IncrementAsync(attemptsKey, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Constants.MAX_OTP_ATTEMPTS);

        var handler = BuildHandler();
        var result = await handler.Handle(new ResetPasswordCommand("user@example.com", "123456", "NewPassword123!"), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(IdentityError.InvalidToken);
        _cachingServiceMock.Verify(c => c.RemoveAsync(cacheKey, It.IsAny<CancellationToken>()), Times.Once);
        _cachingServiceMock.Verify(c => c.RemoveAsync(attemptsKey, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRevokeAllActiveRefreshTokens_WhenPasswordIsReset()
    {
        var userId = Guid.CreateVersion7();
        await SeedAsync(new User
        {
            Id = userId,
            Email = "user@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
            IsEmailVerified = true,
            Role = UserRole.Listener
        });
        await SeedAsync(
            new RefreshToken { Id = Guid.CreateVersion7(), UserId = userId, TokenHash = "hash-1", ExpiresAt = DateTime.UtcNow.AddDays(7) },
            new RefreshToken { Id = Guid.CreateVersion7(), UserId = userId, TokenHash = "hash-2", ExpiresAt = DateTime.UtcNow.AddDays(7) });

        var cacheKey = Constants.Caching.GetUserPasswordResetKey(userId);
        _cachingServiceMock.Setup(c => c.GetAsync(cacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync("123456");

        var handler = BuildHandler();
        var result = await handler.Handle(new ResetPasswordCommand("user@example.com", "123456", "NewPassword123!"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var tokens = await DbContext.RefreshTokens.Where(t => t.UserId == userId).ToListAsync();
        tokens.Should().HaveCount(2);
        tokens.Should().AllSatisfy(t => t.RevokedAt.Should().NotBeNull());
    }
}
