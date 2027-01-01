namespace SoundWave.Identity.Common;

internal class Constants
{
    #region General

    internal const string SCHEMA_NAME = "Auth";

    /// <summary>
    /// The root directory containing the module's email templates at runtime.
    /// </summary>
    internal static readonly string TEMPLATE_ROOT = Path.Combine(
        Path.GetDirectoryName(typeof(IdentityModule).Assembly.Location)!,
        "Templates",
        "Identity"
    );

    #endregion

    #region Tags

    internal static class Tags
    {
        internal const string Auth = "Auth";
    }

    #endregion

    #region Lockout & OTP

    internal const int MAX_FAILED_LOGIN_ATTEMPTS = 5;

    internal const int MAX_HARD_FAILED_LOGIN_ATTEMPTS = 10;

    internal const int MAX_OTP_ATTEMPTS = 5;

    internal const int OTP_EMAIL_COOLDOWN_SECONDS = 60;

    internal const int SOFT_LOCKOUT_DURATION_MINUTES = 60;

    internal const int HARD_LOCKOUT_DURATION_YEARS = 100;

    #endregion

    #region Caching

    internal static class Caching
    {
        private const string UserEmailVerificationPrefix = "userEmailVerify:";
        private const string UserEmailVerificationAttemptsPrefix = "userEmailVerifyAttempts:";
        internal const int UserEmailVerificationTtlMinutes = 15;

        private const string UserFailedLoginPrefix = "userFailedLogin:";
        internal const int UserFailedLoginTtlMinutes = 5;

        private const string UserHardFailedLoginPrefix = "userHardFailedLogin:";
        internal const int UserHardFailedLoginTtlMinutes = 60 * 12;

        private const string UserPasswordResetPrefix = "userPasswordReset:";
        private const string UserPasswordResetAttemptsPrefix = "userPasswordResetAttempts:";
        private const string OtpEmailCooldownPrefix = "otpCooldown:";
        internal const int UserPasswordResetTtlMinutes = 15;

        internal static string GetUserEmailVerificationKey(Guid userId) => $"{UserEmailVerificationPrefix}{userId}";
        internal static string GetUserEmailVerificationAttemptsKey(Guid userId) => $"{UserEmailVerificationAttemptsPrefix}{userId}";
        internal static string GetUserFailedLoginKey(Guid userId) => $"{UserFailedLoginPrefix}{userId}";
        internal static string GetUserHardFailedLoginKey(Guid userId) => $"{UserHardFailedLoginPrefix}{userId}";
        internal static string GetUserPasswordResetKey(Guid userId) => $"{UserPasswordResetPrefix}{userId}";
        internal static string GetUserPasswordResetAttemptsKey(Guid userId) => $"{UserPasswordResetAttemptsPrefix}{userId}";
        internal static string GetOtpEmailCooldownKey(string purpose, string email) => $"{OtpEmailCooldownPrefix}{purpose}:{email.Trim().ToLowerInvariant()}";
    }

    #endregion

    #region Email

    internal static class Email
    {
        internal static class Subjects
        {
            internal const string Welcome = "Welcome to SoundWave";
            internal const string VerifyEmail = "Verify your email address - SoundWave";
            internal const string PasswordReset = "Password Reset Request - SoundWave";
        }

        internal static class TemplateKeys
        {
            internal const string FullName = "FullName";
            internal const string Year = "Year";
            internal const string Otp = "Otp";
            internal const string ExpiresIn = "ExpiresIn";
        }
    }

    #endregion

    #region MessageBus

    internal static class MessageBus
    {
        /// <summary>Topic exchange for all Identity module events.</summary>
        internal const string Exchange = "soundwave.identity";

        internal static class RoutingKeys
        {
            internal const string UserRegistered = "user.registered";
        }
    }

    #endregion
}
