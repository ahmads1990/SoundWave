using MediatR;
using SoundWave.SharedKernel.Common;
using SoundWave.Streaming.Common;

namespace SoundWave.Streaming.Features.GetPlaybackHlsPlaylist;

/// <summary>
/// Gets the HLS playlist of a started playback, with fresh temporary links.
/// </summary>
/// <param name="PlaybackId">The playback identifier.</param>
internal sealed record GetPlaybackHlsPlaylistQuery(Guid PlaybackId) : IRequest<Result<StreamingError, string>>;
