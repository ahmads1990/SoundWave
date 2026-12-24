using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Identity.Common;
using SoundWave.Identity.Data.Entities;
using SoundWave.Identity.Data.IRepository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage.Services;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.Identity.Features.Account.UpdateProfileImages;

/// <summary>
/// Handles updating the profile picture and cover image URLs for a user.
/// </summary>
internal class UpdateProfileImagesCommandHandler(
    IIdentityRepository<UserProfile> userProfileRepository,
    IFileMetadataRepository fileMetadataRepository,
    ILogger<UpdateProfileImagesCommandHandler> logger)
    : IRequestHandler<UpdateProfileImagesCommand, Result<IdentityError, Unit>>
{
    public async Task<Result<IdentityError, Unit>> Handle(
        UpdateProfileImagesCommand request,
        CancellationToken cancellationToken)
    {
        var profile = await userProfileRepository.GetByCondition(p => p.UserId == request.UserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (profile is null)
        {
            logger.LogWarning("Profile update failed: UserProfile for UserId {UserId} not found", request.UserId);
            return Result<IdentityError, Unit>.Failure(IdentityError.UserNotFound, "User profile not found.");
        }

        if (!await HasOwnershipOfInternalImageAsync(request.ProfilePicUrl, request.UserId, cancellationToken)
            || !await HasOwnershipOfInternalImageAsync(request.CoverImageUrl, request.UserId, cancellationToken))
        {
            logger.LogWarning("Profile update forbidden: UserId {UserId} attempted to reference unowned internal image", request.UserId);
            return Result<IdentityError, Unit>.Failure(
                IdentityError.Forbidden,
                "You do not have permission to use one or more of the specified images.");
        }

        profile.ProfilePicUrl = request.ProfilePicUrl is null ? null : ImageUploadService.ExtractStorageKey(request.ProfilePicUrl);
        profile.CoverImageUrl = request.CoverImageUrl is null ? null : ImageUploadService.ExtractStorageKey(request.CoverImageUrl);

        userProfileRepository.SaveInclude(profile, nameof(UserProfile.ProfilePicUrl), nameof(UserProfile.CoverImageUrl));
        await userProfileRepository.SaveChanges(cancellationToken);

        logger.LogInformation("Updated profile images for UserId {UserId}", request.UserId);
        return Result<IdentityError, Unit>.Success(Unit.Value);
    }

    private async Task<bool> HasOwnershipOfInternalImageAsync(
        string? urlOrKey,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(urlOrKey)
            || !urlOrKey.Contains("public/images/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var key = ImageUploadService.ExtractStorageKey(urlOrKey);
        var metadata = await fileMetadataRepository.GetByStorageKeyAsync(key, cancellationToken);
        return metadata is not null && !metadata.IsDeleted && metadata.CreatedBy == userId;
    }
}
