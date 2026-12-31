using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Configs;
using SoundWave.Streaming.Data.IRepository;
using SoundWave.Streaming.Services;

namespace SoundWave.Streaming.Features.GetPlaybackHlsPlaylist;

/// <summary>
/// Loads the stored HLS playlist of a playback and adds temporary links.
/// </summary>
/// <param name="playbackCacheService">Finds the playback.</param>
/// <param name="playableTrackRepository">Checks that the audio is still the same.</param>
/// <param name="storageService">Downloads the stored HLS playlist.</param>
/// <param name="hlsPlaylistSigningService">Replaces segment names with temporary download links.</param>
/// <param name="options">The streaming settings.</param>
/// <param name="logger">The logger.</param>
internal sealed class GetPlaybackHlsPlaylistQueryHandler(
    IPlaybackCacheService playbackCacheService,
    IPlayableTrackRepository playableTrackRepository,
    IObjectStorageService storageService,
    IHlsPlaylistSigningService hlsPlaylistSigningService,
    IOptions<StreamingConfig> options,
    ILogger<GetPlaybackHlsPlaylistQueryHandler> logger)
    : IRequestHandler<GetPlaybackHlsPlaylistQuery, Result<StreamingError, string>>
{
    /// <summary>
    /// Target HLS playlist path resolved after validating a playback.
    /// </summary>
    /// <param name="HlsPlaylistStoragePath">S3 storage key of the full or preview HLS playlist.</param>
    private sealed record ValidatedHlsPlaylistTarget(string HlsPlaylistStoragePath);

    #region Public Methods

    /// <summary>
    /// Returns the full HLS playlist, or the preview playlist when the playback is a preview.
    /// </summary>
    /// <param name="request">The playback.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The HLS playlist text, or <see cref="StreamingError.PlaybackNotFound"/>.</returns>
    public async Task<Result<StreamingError, string>> Handle(
        GetPlaybackHlsPlaylistQuery request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateAsync(request.PlaybackId, cancellationToken);
        if (!validation.IsSuccess)
            return validation.ToFailure<string>();

        var hlsPlaylistStoragePath = validation.Data!.HlsPlaylistStoragePath;
        var playlist = await ReadPlaylistAsync(hlsPlaylistStoragePath, cancellationToken);
        if (playlist is null)
        {
            logger.LogError("HLS playlist {HlsPlaylistStoragePath} of an available track is missing from storage", hlsPlaylistStoragePath);
            return NotFound();
        }

        var linkLifetime = TimeSpan.FromMinutes(options.Value.SegmentLinkMinutes);
        return Result<StreamingError, string>.Success(
            await hlsPlaylistSigningService.SignSegmentsAsync(playlist, hlsPlaylistStoragePath, linkLifetime, cancellationToken));
    }

    #endregion

    #region Private Methods

    /// <summary>
    /// Checks that the playback exists and that its audio was not replaced or removed since it started.
    /// </summary>
    /// <param name="playbackId">The playback identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>Storage key of the HLS playlist this playback may use.</returns>
    private async Task<Result<StreamingError, ValidatedHlsPlaylistTarget>> ValidateAsync(Guid playbackId, CancellationToken cancellationToken)
    {
        var playback = await playbackCacheService.GetAsync(playbackId, cancellationToken);
        if (playback is null)
        {
            logger.LogWarning("Playlist rejected — the playback expired or never existed");
            return TargetNotFound();
        }

        var track = await playableTrackRepository.GetAsync(playback.TrackId, playback.UserId, cancellationToken);
        if (track is null || track.FileId != playback.FileId)
        {
            logger.LogWarning("Playlist rejected — the audio of track {TrackId} was replaced or removed", playback.TrackId);
            return TargetNotFound();
        }

        var targetPath = playback.IsPreview ? track.PreviewPlaylistPath : track.HlsPlaylistPath;
        return Result<StreamingError, ValidatedHlsPlaylistTarget>.Success(new ValidatedHlsPlaylistTarget(targetPath));
    }

    /// <summary>
    /// Downloads a stored HLS playlist.
    /// </summary>
    /// <param name="playlistKey">Storage key of the playlist.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The playlist text, or null when storage does not have it.</returns>
    private async Task<string?> ReadPlaylistAsync(string playlistKey, CancellationToken cancellationToken)
    {
        await using var stream = await storageService.DownloadAsync(playlistKey, cancellationToken);
        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    /// <summary>
    /// The answer for every playback that can no longer be played.
    /// </summary>
    /// <returns>The failed result.</returns>
    private static Result<StreamingError, string> NotFound()
        => Result<StreamingError, string>.Failure(StreamingError.PlaybackNotFound, message: "This playback has ended. Start the track again.");

    /// <summary>
    /// The validation failure returned when a playback can no longer resolve a playlist target.
    /// </summary>
    /// <returns>The failed validation result.</returns>
    private static Result<StreamingError, ValidatedHlsPlaylistTarget> TargetNotFound()
        => Result<StreamingError, ValidatedHlsPlaylistTarget>.Failure(StreamingError.PlaybackNotFound, message: "This playback has ended. Start the track again.");

    #endregion
}
