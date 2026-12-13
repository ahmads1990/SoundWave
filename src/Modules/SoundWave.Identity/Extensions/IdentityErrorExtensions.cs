using SoundWave.Identity.Common;
using SoundWave.SharedKernel.Web.Models.Responses;

namespace SoundWave.Identity.Extensions;

internal static class IdentityErrorExtensions
{
    public static ApiErrorCode ToApiErrorCode(this IdentityError error) => error switch
    {
        IdentityError.InvalidCredentials => ApiErrorCode.InvalidCredentials,
        IdentityError.EmailNotVerified => ApiErrorCode.EmailNotVerified,
        IdentityError.EmailAlreadyExists => ApiErrorCode.EmailAlreadyExists,
        IdentityError.AccountLocked => ApiErrorCode.Unauthorized,
        IdentityError.AccountTemporarilyLocked => ApiErrorCode.Forbidden,
        IdentityError.InvalidToken => ApiErrorCode.InvalidToken,
        IdentityError.UserNotFound => ApiErrorCode.ResourceNotFound,
        IdentityError.EmailAlreadyVerified => ApiErrorCode.ValidationFailed,
        IdentityError.InvalidCountry => ApiErrorCode.ValidationFailed,
        IdentityError.FileValidationFailed => ApiErrorCode.ValidationFailed,
        IdentityError.Forbidden => ApiErrorCode.Forbidden,
        IdentityError.InternalError => ApiErrorCode.InternalServerError,
        _ => ApiErrorCode.InternalServerError,
    };
}
