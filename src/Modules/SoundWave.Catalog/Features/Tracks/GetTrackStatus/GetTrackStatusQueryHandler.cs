using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Features.Tracks.GetTrackStatus;

/// <summary>
/// Handles querying the current processing status and metadata for a track file.
/// Uses the read-only DbContext without tracking.
/// </summary>
internal class GetTrackStatusQueryHandler(
    CatalogReadDbContext readDbContext,
    ICurrentUserService currentUserService,
    ILogger<GetTrackStatusQueryHandler> logger)
    : IRequestHandler<GetTrackStatusQuery, Result<CatalogError, TrackStatusResponse>>
{
    public async Task<Result<CatalogError, TrackStatusResponse>> Handle(
        GetTrackStatusQuery request,
        CancellationToken cancellationToken)
    {
        var currentUserId = currentUserService.UserId;
        var isAdmin = currentUserService.IsInRole("Admin");

        var trackStatus = await readDbContext.Tracks
            .Where(t => t.Id == request.TrackId)
            .Select(t => new
            {
                IsOwner = currentUserId.HasValue && t.Album.AlbumArtists.Any(aa => aa.Artist.UserId == currentUserId.Value),
                Response = new TrackStatusResponse(
                    t.Id,
                    t.TrackFile != null ? t.TrackFile.Status : (FileStatus?)null,
                    t.TrackFile != null ? t.TrackFile.FailureReason : null,
                    t.TrackFile != null ? t.TrackFile.ProcessingStartedAt : null,
                    t.TrackFile != null ? t.TrackFile.HlsPlaylistPath : null,
                    t.TrackFile != null ? t.TrackFile.PreviewPlaylistPath : null)
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (trackStatus is null)
        {
            logger.LogWarning("Get track status rejected — track {TrackId} not found", request.TrackId);
            return Result<CatalogError, TrackStatusResponse>.Failure(CatalogError.TrackNotFound, $"Track '{request.TrackId}' not found.");
        }

        if (!isAdmin && !trackStatus.IsOwner)
        {
            logger.LogWarning("Get track status forbidden — UserId {UserId} does not own track {TrackId}", currentUserId, request.TrackId);
            return Result<CatalogError, TrackStatusResponse>.Failure(
                CatalogError.UnauthorizedTrackAccess,
                "You do not have permission to view this track's processing status.");
        }

        return Result<CatalogError, TrackStatusResponse>.Success(trackStatus.Response);
    }
}
