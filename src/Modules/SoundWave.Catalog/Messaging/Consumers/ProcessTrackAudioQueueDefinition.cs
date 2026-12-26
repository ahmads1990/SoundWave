using MassTransit;

namespace SoundWave.Catalog.Messaging.Consumers;

/// <summary>
/// Queue settings for <see cref="ProcessTrackAudioConsumer"/>.
/// </summary>
internal sealed class ProcessTrackAudioQueueDefinition : ConsumerDefinition<ProcessTrackAudioConsumer>
{
    #region Constants

    /// <summary>
    /// Conversions running at once. FFmpeg is heavy on the CPU and shares the machine with the API.
    /// </summary>
    private const int TracksAtOnce = 2;

    #endregion

    /// <summary>
    /// Names the queue and limits how many tracks are taken from it, so the rest wait in RabbitMQ.
    /// </summary>
    public ProcessTrackAudioQueueDefinition()
    {
        ConcurrentMessageLimit = TracksAtOnce;
        Endpoint(endpoint =>
        {
            endpoint.Name = CatalogModule.TrackProcessingQueue;
            endpoint.PrefetchCount = TracksAtOnce;
        });
    }
}
