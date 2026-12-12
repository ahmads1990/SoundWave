using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Identity.Common;
using SoundWave.Identity.Data.Entites;
using SoundWave.Identity.Data.IRepository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Identity.Features.Account.PasswordReset;

/// <summary>
/// Handles validating the OTP token and setting the new password.
/// </summary>
internal class ResetPasswordCommandHandler(
    IIdentityRepository<User> userRepository,
    IIdentityRepository<RefreshToken> refreshTokenRepository,
    ICachingService cachingService,
    ILogger<ResetPasswordCommandHandler> logger)
    : IRequestHandler<ResetPasswordCommand, Result<IdentityError, bool>>
{
    public async Task<Result<IdentityError, bool>> Handle(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var validation = await Validate(command, cancellationToken);
        if (!validation.IsSuccess)
        {
            return validation;
        }

        var user = await GetUserByEmailAsync(command.Email, cancellationToken);

        await UpdatePasswordAndRevokeSessionsAsync(user, command.NewPassword, cancellationToken);
        await ClearCacheAsync(user.Id, cancellationToken);

        logger.LogInformation("Password reset successfully for user: {UserId}", user.Id);

        return Result<IdentityError, bool>.Success(true);
    }

    #region Private Methods

    private async Task<Result<IdentityError, bool>> Validate(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await userRepository.GetAll().FirstOrDefaultAsync(u => u.Email == command.Email, cancellationToken);
        if (user is null)
        {
            logger.LogWarning("Password reset attempted for non-existent email: {Email}", command.Email);
            return Result<IdentityError, bool>.Failure(IdentityError.UserNotFound);
        }

        var cacheKey = Constants.Caching.GetUserPasswordResetKey(user.Id);
        var cachedToken = await cachingService.GetAsync(cacheKey, cancellationToken);

        if (string.IsNullOrEmpty(cachedToken))
        {
            logger.LogWarning("Missing or expired password reset token provided for user: {UserId}", user.Id);
            return Result<IdentityError, bool>.Failure(IdentityError.InvalidToken, "The password reset token is invalid or has expired.");
        }

        if (cachedToken != command.Token)
        {
            var attemptsKey = Constants.Caching.GetUserPasswordResetAttemptsKey(user.Id);
            var attempts = await cachingService.IncrementAsync(
                attemptsKey,
                TimeSpan.FromMinutes(Constants.Caching.UserPasswordResetTtlMinutes),
                cancellationToken);

            if (attempts >= Constants.MAX_OTP_ATTEMPTS)
            {
                await cachingService.RemoveAsync(cacheKey, cancellationToken);
                await cachingService.RemoveAsync(attemptsKey, cancellationToken);
            }

            logger.LogWarning("Invalid password reset OTP attempt {Attempt} for user: {UserId}", attempts, user.Id);
            return Result<IdentityError, bool>.Failure(IdentityError.InvalidToken, "The password reset token is invalid or has expired.");
        }

        return Result<IdentityError, bool>.Success(true);
    }

    private Task<User> GetUserByEmailAsync(string email, CancellationToken cancellationToken)
    {
        return userRepository.GetAll().FirstAsync(u => u.Email == email, cancellationToken);
    }

    private async Task UpdatePasswordAndRevokeSessionsAsync(User user, string newPassword, CancellationToken cancellationToken)
    {
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.LockoutUntilUtc = null;
        userRepository.SaveInclude(user, nameof(User.PasswordHash), nameof(User.LockoutUntilUtc));

        var activeTokens = await refreshTokenRepository.GetAll()
            .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
            refreshTokenRepository.Update(token);
        }

        await userRepository.SaveChanges(cancellationToken);
    }

    private async Task ClearCacheAsync(Guid userId, CancellationToken cancellationToken)
    {
        var resetTokenKey = Constants.Caching.GetUserPasswordResetKey(userId);
        var resetAttemptsKey = Constants.Caching.GetUserPasswordResetAttemptsKey(userId);
        await cachingService.RemoveAsync(resetTokenKey, cancellationToken);
        await cachingService.RemoveAsync(resetAttemptsKey, cancellationToken);

        var softLockKey = Constants.Caching.GetUserFailedLoginKey(userId);
        var hardLockKey = Constants.Caching.GetUserHardFailedLoginKey(userId);
        await cachingService.RemoveAsync(softLockKey, cancellationToken);
        await cachingService.RemoveAsync(hardLockKey, cancellationToken);
    }

    #endregion
}
