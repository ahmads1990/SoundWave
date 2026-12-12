using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Playlist.Common;
using SoundWave.Playlist.Data;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Playlist.Features.Likes.UnlikePlaylist;

/// <summary>
/// Handles unfollowing/unliking a playlist and decrementing its follower count.
/// </summary>
internal class UnlikePlaylistCommandHandler(
    PlaylistDbContext dbContext,
    ICurrentUserService currentUserService,
    ILogger<UnlikePlaylistCommandHandler> logger)
    : IRequestHandler<UnlikePlaylistCommand, Result<PlaylistError, bool>>
{
    public async Task<Result<PlaylistError, bool>> Handle(
        UnlikePlaylistCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUserService.UserId!.Value;

        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var removed = await dbContext.LikedPlaylists
            .Where(lp => lp.UserId == userId && lp.PlaylistId == request.PlaylistId)
            .ExecuteDeleteAsync(cancellationToken);

        if (removed > 0)
        {
            await dbContext.Playlists
                .Where(p => p.Id == request.PlaylistId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(p => p.FollowerCount, p => p.FollowerCount > 0 ? p.FollowerCount - 1 : 0),
                    cancellationToken);
        }

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Playlist {PlaylistId} unfollowed/unliked by user {UserId}", request.PlaylistId, userId);
        return Result<PlaylistError, bool>.Success(true);
    }
}
