using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Configs;
using SoundWave.Streaming.Data.IRepository;
using SoundWave.Streaming.Models;
using SoundWave.Streaming.Services;

namespace SoundWave.Streaming.Features.StartPlayback;

/// <summary>
/// Decides what the listener may hear and saves the playback.
/// </summary>
/// <param name="playableTrackRepository">Reads the track.</param>
/// <param name="playbackCacheService">Saves the playback.</param>
/// <param name="currentUserService">The current user, if any.</param>
/// <param name="options">The streaming settings.</param>
/// <param name="logger">The logger.</param>
internal sealed class StartPlaybackCommandHandler(
    IPlayableTrackRepository playableTrackRepository,
    IPlaybackCacheService playbackCacheService,
    ICurrentUserService currentUserService,
    IOptions<StreamingConfig> options,
    ILogger<StartPlaybackCommandHandler> logger)
    : IRequestHandler<StartPlaybackCommand, Result<StreamingError, StartedPlayback>>
{
    #region Public Methods

    /// <summary>
    /// Starts a playback of the full track, or of the preview for a guest.
    /// </summary>
    /// <param name="request">The track to play.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The started playback, or <see cref="StreamingError.TrackNotFound"/>.</returns>
    public async Task<Result<StreamingError, StartedPlayback>> Handle(
        StartPlaybackCommand request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateAsync(request.TrackId, cancellationToken);
        if (!validation.IsSuccess)
            return validation.ToFailure<StartedPlayback>();

        var track = validation.Data!;
        var isPreview = !currentUserService.IsAuthenticated;
        var playback = new CachedPlaybackEntry(
            request.TrackId,
            track.FileId,
            currentUserService.UserId,
            isPreview,
            DateTime.UtcNow,
            GetCountAfterSeconds(track, isPreview));

        // Random on purpose: a version 7 ID starts with the time, so parts of it can be guessed
        var playbackId = Guid.NewGuid();
        await playbackCacheService.SaveAsync(playbackId, playback, cancellationToken);

        return Result<StreamingError, StartedPlayback>.Success(new StartedPlayback(playbackId, isPreview, playback.CountAfterSeconds));
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Finds the track and checks that this listener may hear it.
    /// </summary>
    /// <param name="trackId">The track identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The track, or the same error for every refusal, so unpublished tracks stay hidden.</returns>
    private async Task<Result<StreamingError, PlayableTrack>> ValidateAsync(Guid trackId, CancellationToken cancellationToken)
    {
        var track = await playableTrackRepository.GetAsync(trackId, currentUserService.UserId, cancellationToken);

        var canPlay = track is not null
            && (track.IsPublished || track.IsOwnedByUser || currentUserService.IsInRole(Constants.AdminRole));

        if (!canPlay)
        {
            logger.LogWarning("Playback rejected — track {TrackId} is missing, not ready or not published", trackId);
            return Result<StreamingError, PlayableTrack>.Failure(StreamingError.TrackNotFound, "This track isn't available.");
        }

        return Result<StreamingError, PlayableTrack>.Success(track!);
    }

    /// <summary>
    /// Works out how much listening counts as a play.
    /// </summary>
    /// <param name="track">The track.</param>
    /// <param name="isPreview">Whether only the preview will play.</param>
    /// <returns>The seconds, or null for previews and unpublished albums.</returns>
    private int? GetCountAfterSeconds(PlayableTrack track, bool isPreview)
    {
        if (isPreview || !track.IsPublished)
            return null;

        return Math.Clamp(track.DurationSeconds / 2, 1, options.Value.CountAfterSeconds);
    }

    #endregion
}
