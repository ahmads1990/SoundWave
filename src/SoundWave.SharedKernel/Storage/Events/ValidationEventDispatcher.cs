using MassTransit;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Entities;

namespace SoundWave.SharedKernel.Storage.Events;

internal static class ValidationEventDispatcher
{
    internal static Task PublishAsync(
        FileMetadata metadata,
        IPublishEndpoint publishEndpoint,
        CancellationToken cancellationToken = default)
        => metadata.Type switch
        {
            FileType.Track => publishEndpoint.Publish(new TrackReadyForValidationEvent(metadata.Id, metadata.StorageKey), cancellationToken),
            FileType.ProfilePic => publishEndpoint.Publish(new ProfilePicReadyForValidationEvent(metadata.Id, metadata.StorageKey), cancellationToken),
            FileType.AlbumCover => publishEndpoint.Publish(new AlbumCoverReadyForValidationEvent(metadata.Id, metadata.StorageKey), cancellationToken),
            FileType.ProfileBanner => publishEndpoint.Publish(new ProfileBannerReadyForValidationEvent(metadata.Id, metadata.StorageKey), cancellationToken),
            FileType.PlaylistCover => publishEndpoint.Publish(new PlaylistCoverReadyForValidationEvent(metadata.Id, metadata.StorageKey), cancellationToken),
            FileType.Video => publishEndpoint.Publish(new VideoReadyForValidationEvent(metadata.Id, metadata.StorageKey), cancellationToken),
            _ => Task.CompletedTask
        };
}
