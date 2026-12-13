using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Identity.Common;
using SoundWave.Identity.Data.Entites;
using SoundWave.Identity.Data.IRepository;
using SoundWave.Identity.Events.Notifications.PasswordResetRequested;
using SoundWave.Identity.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Identity.Features.Account.PasswordReset;

/// <summary>
/// Handles generating a password reset OTP and caching it.
/// </summary>
internal class ForgotPasswordCommandHandler(
    IIdentityRepository<User> userRepository,
    IOtpService otpService,
    ICachingService cachingService,
    IPublisher publisher,
    ILogger<ForgotPasswordCommandHandler> logger)
    : IRequestHandler<ForgotPasswordCommand, Result<IdentityError, bool>>
{
    public async Task<Result<IdentityError, bool>> Handle(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        var cooldownKey = Constants.Caching.GetOtpEmailCooldownKey("forgot", command.Email);
        var activeCooldown = await cachingService.GetAsync(cooldownKey, cancellationToken);
        if (!string.IsNullOrEmpty(activeCooldown))
        {
            logger.LogInformation("Password reset request throttled by cooldown for {Email}", command.Email);
            return Result<IdentityError, bool>.Success(true);
        }

        var user = await userRepository.GetAll().FirstOrDefaultAsync(u => u.Email == command.Email, cancellationToken);
        if (user is null)
        {
            logger.LogWarning("Password reset requested for non-existent email: {Email}", command.Email);
            return Result<IdentityError, bool>.Success(true);
        }

        var otp = await GenerateAndCacheOtpAsync(user.Id, cancellationToken);
        await cachingService.AddAsync(
            cooldownKey,
            "1",
            TimeSpan.FromSeconds(Constants.OTP_EMAIL_COOLDOWN_SECONDS),
            cancellationToken);

        await publisher.Publish(new PasswordResetRequestedNotification(user.Id, user.Email, otp), cancellationToken);

        logger.LogInformation("Password reset requested for user {UserId}", user.Id);

        return Result<IdentityError, bool>.Success(true);
    }

    #region Private Methods

    private async Task<string> GenerateAndCacheOtpAsync(Guid userId, CancellationToken cancellationToken)
    {
        var otp = otpService.GenerateOtp();
        var cacheKey = Constants.Caching.GetUserPasswordResetKey(userId);
        var ttl = TimeSpan.FromMinutes(Constants.Caching.UserPasswordResetTtlMinutes);

        await cachingService.AddAsync(cacheKey, otp, ttl, cancellationToken);
        await cachingService.RemoveAsync(Constants.Caching.GetUserPasswordResetAttemptsKey(userId), cancellationToken);

        return otp;
    }

    #endregion
}
