using SoundWave.SharedKernel.Common;

namespace SoundWave.Identity.Data.Entities;

internal class User : BaseEntity
{
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool IsEmailVerified { get; set; }
    public DateTime? LockoutUntilUtc { get; set; }
    public int FollowerCount { get; set; }
    public int FollowingCount { get; set; }
    public UserProfile? UserProfile { get; set; }
    public AdminProfile? AdminProfile { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}
