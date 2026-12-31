using MediatR;
using SoundWave.SharedKernel.Common;
using SoundWave.Streaming.Common;

namespace SoundWave.Streaming.Features.StartPlayback;

/// <summary>
/// Starts playing a track for the current user or guest.
/// </summary>
/// <param name="TrackId">The track to play.</param>
internal sealed record StartPlaybackCommand(Guid TrackId) : IRequest<Result<StreamingError, StartedPlayback>>;
