using SoundWave.SharedKernel.Web.Models.Responses;
using SoundWave.Streaming.Common;

namespace SoundWave.Streaming.Extensions;

/// <summary>
/// Translates Streaming errors for API responses.
/// </summary>
internal static class StreamingErrorExtensions
{
    #region Public Methods

    /// <summary>
    /// Maps a Streaming error to the shared API error code.
    /// </summary>
    /// <param name="error">The Streaming error.</param>
    /// <returns>The API error code.</returns>
    public static ApiErrorCode ToApiErrorCode(this StreamingError error) => error switch
    {
        StreamingError.TrackNotFound => ApiErrorCode.ResourceNotFound,
        StreamingError.PlaybackNotFound => ApiErrorCode.ResourceNotFound,
        _ => ApiErrorCode.InternalServerError
    };

    #endregion
}
