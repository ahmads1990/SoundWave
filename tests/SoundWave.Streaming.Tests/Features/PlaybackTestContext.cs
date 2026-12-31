using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.SharedKernel.Caching;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Web;
using SoundWave.Streaming.Configs;
using SoundWave.Streaming.Data.IRepository;
using SoundWave.Streaming.Features.GetPlaybackHlsPlaylist;
using SoundWave.Streaming.Features.StartPlayback;
using SoundWave.Streaming.Models;
using SoundWave.Streaming.Services;
using System.Text;

namespace SoundWave.Streaming.Tests.Features;

/// <summary>
/// Both playback handlers over one fake cache, so a test can start a playback and then load its playlist.
/// </summary>
internal sealed class PlaybackTestContext
{
    /// <summary>The track every test plays.</summary>
    public static readonly Guid TrackId = Guid.NewGuid();

    /// <summary>What was saved in the cache.</summary>
    public Dictionary<string, string> Cache { get; } = [];

    /// <summary>How long the last playback was saved for.</summary>
    public TimeSpan? SavedFor { get; private set; }

    /// <summary>The track returned by the repository, or null when it cannot be played.</summary>
    public PlayableTrack? Track { get; set; } = new(
        Guid.NewGuid(), 240, "audio/hls/t/f/playlist.m3u8", "audio/hls/t/f/preview.m3u8", IsPublished: true, IsOwnedByUser: false);

    /// <summary>Stored playlists by storage key.</summary>
    public Dictionary<string, string> Storage { get; } = new()
    {
        ["audio/hls/t/f/playlist.m3u8"] = "#EXTM3U\n#EXTINF:6.0,\nseg_0.ts\n#EXTINF:6.0,\nseg_1.ts\n#EXT-X-ENDLIST\n",
        ["audio/hls/t/f/preview.m3u8"] = "#EXTM3U\n#EXTINF:6.0,\npreview_seg_0.ts\n#EXT-X-ENDLIST\n"
    };

    /// <summary>The current user.</summary>
    public Mock<ICurrentUserService> User { get; } = new();

    private readonly Mock<ICachingService> _caching = new();
    private readonly Mock<IPlayableTrackRepository> _tracks = new();
    private readonly Mock<IObjectStorageService> _storage = new();
    private readonly IOptions<StreamingConfig> _options = Options.Create(new StreamingConfig());

    /// <summary>
    /// Connects the fakes. The listener starts as a guest.
    /// </summary>
    public PlaybackTestContext()
    {
        _caching.Setup(c => c.AddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
            .Callback((string key, string value, TimeSpan? lifetime, CancellationToken _) =>
            {
                Cache[key] = value;
                SavedFor = lifetime;
            })
            .Returns(Task.CompletedTask);
        _caching.Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) => Cache.GetValueOrDefault(key));
        _tracks.Setup(t => t.GetAsync(TrackId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Track);
        _storage.Setup(s => s.DownloadAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) =>
                Storage.TryGetValue(key, out var text) ? new MemoryStream(Encoding.UTF8.GetBytes(text)) : null);
        _storage.Setup(s => s.GenerateDownloadUrlAsync(It.IsAny<string>(), TimeSpan.FromMinutes(60), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, TimeSpan _, CancellationToken _) => $"https://storage/{key}?signed");
    }

    /// <summary>
    /// Logs a user in.
    /// </summary>
    /// <param name="role">An optional role.</param>
    public void LogIn(string? role = null)
    {
        User.Setup(u => u.IsAuthenticated).Returns(true);
        User.Setup(u => u.UserId).Returns(Guid.NewGuid());
        if (role is not null)
            User.Setup(u => u.IsInRole(role)).Returns(true);
    }

    /// <summary>
    /// Creates the handler that starts a playback.
    /// </summary>
    public StartPlaybackCommandHandler CreateStartHandler()
        => new(_tracks.Object, CreateCache(), User.Object, _options, NullLogger<StartPlaybackCommandHandler>.Instance);

    /// <summary>
    /// Creates the handler that loads an HLS playlist.
    /// </summary>
    public GetPlaybackHlsPlaylistQueryHandler CreateHlsPlaylistHandler()
        => new(CreateCache(), _tracks.Object, _storage.Object, new HlsPlaylistSigningService(_storage.Object), _options,
            NullLogger<GetPlaybackHlsPlaylistQueryHandler>.Instance);

    private PlaybackCacheService CreateCache() => new(_caching.Object, _options);
}
