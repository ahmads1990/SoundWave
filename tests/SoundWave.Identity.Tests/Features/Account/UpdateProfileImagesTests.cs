using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SoundWave.Identity.Common;
using SoundWave.Identity.Data.Entites;
using SoundWave.Identity.Data.Repository;
using SoundWave.Identity.Features.Account.UpdateProfileImages;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Entities;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Identity.Tests.Features.Account;

public class UpdateProfileImagesTests : IdentityIntegrationTestBase
{
    private readonly Mock<IFileMetadataRepository> _fileMetadataRepoMock = new();
    private readonly Mock<ILogger<UpdateProfileImagesCommandHandler>> _loggerMock = new();

    private UpdateProfileImagesCommandHandler BuildHandler()
    {
        var repo = new IdentityRepository<UserProfile>(DbContext);
        return new UpdateProfileImagesCommandHandler(repo, _fileMetadataRepoMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_WhenProfileDoesNotExist_ShouldReturnUserNotFound()
    {
        var handler = BuildHandler();
        var command = new UpdateProfileImagesCommand(Guid.NewGuid(), "http://img.jpg", "http://cover.jpg");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(IdentityError.UserNotFound);
    }

    [Fact]
    public async Task Handle_WhenProfileExists_ShouldUpdateProfileAndCoverImages()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            Id = userId,
            Email = "profileuser@example.com",
            PasswordHash = "hash",
            IsEmailVerified = true,
            Role = UserRole.Listener
        };
        await SeedAsync(user);

        var profile = new UserProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FirstName = "John",
            LastName = "Doe",
            DisplayName = "johndoe",
            ProfilePicUrl = "http://old-pic.jpg",
            CoverImageUrl = "http://old-cover.jpg",
            Gender = Gender.Male
        };
        await SeedAsync(profile);

        var handler = BuildHandler();
        var command = new UpdateProfileImagesCommand(userId, "http://new-pic.jpg", "http://new-cover.jpg");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();

        var updated = await DbContext.UserProfiles.FindAsync(profile.Id);
        updated.Should().NotBeNull();
        updated!.ProfilePicUrl.Should().Be("http://new-pic.jpg");
        updated.CoverImageUrl.Should().Be("http://new-cover.jpg");
    }

    [Fact]
    public void Validator_WhenUrlsExceedMaxLength_ShouldHaveValidationErrors()
    {
        var validator = new UpdateProfileImagesRequestValidator();
        var tooLongUrl = new string('a', 501);
        var request = new UpdateProfileImagesRequest(tooLongUrl, tooLongUrl);

        var validationResult = validator.Validate(request);

        validationResult.IsValid.Should().BeFalse();
        validationResult.Errors.Should().Contain(e => e.PropertyName == nameof(UpdateProfileImagesRequest.ProfilePicUrl));
        validationResult.Errors.Should().Contain(e => e.PropertyName == nameof(UpdateProfileImagesRequest.CoverImageUrl));
    }

    [Fact]
    public async Task Handle_WhenReferencingUnownedInternalImage_ShouldReturnForbidden()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        await SeedAsync(new User
        {
            Id = userId,
            Email = "caller@example.com",
            PasswordHash = "hash",
            IsEmailVerified = true,
            Role = UserRole.Listener
        });
        await SeedAsync(new UserProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FirstName = "Caller",
            LastName = "User",
            DisplayName = "caller",
            Gender = Gender.Other
        });

        var key = "public/images/avatars/other-user.png";
        var metadata = FileMetadata.CreateAvailable(Guid.NewGuid(), key, "other.png", FileType.ProfilePic, "image/png", 100);
        metadata.CreatedBy = otherUserId;

        _fileMetadataRepoMock
            .Setup(r => r.GetByStorageKeyAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata);

        var result = await BuildHandler().Handle(
            new UpdateProfileImagesCommand(userId, $"http://localhost:9000/{key}", null),
            CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(IdentityError.Forbidden);
    }

    [Fact]
    public async Task Handle_WhenReferencingOwnedInternalImage_ShouldSucceed()
    {
        var userId = Guid.NewGuid();
        await SeedAsync(new User
        {
            Id = userId,
            Email = "owner@example.com",
            PasswordHash = "hash",
            IsEmailVerified = true,
            Role = UserRole.Listener
        });
        await SeedAsync(new UserProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FirstName = "Owner",
            LastName = "User",
            DisplayName = "owner",
            Gender = Gender.Other
        });

        var key = "public/images/avatars/mine.png";
        var url = $"http://localhost:9000/{key}";
        var metadata = FileMetadata.CreateAvailable(Guid.NewGuid(), key, "mine.png", FileType.ProfilePic, "image/png", 100);
        metadata.CreatedBy = userId;

        _fileMetadataRepoMock
            .Setup(r => r.GetByStorageKeyAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata);

        var result = await BuildHandler().Handle(
            new UpdateProfileImagesCommand(userId, url, null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }
}
