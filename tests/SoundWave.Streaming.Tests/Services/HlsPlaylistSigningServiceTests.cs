using FluentAssertions;
using Moq;
using SoundWave.SharedKernel.Storage;
using SoundWave.Streaming.Services;

namespace SoundWave.Streaming.Tests.Services;

/// <summary>
/// Tests how temporary download links are added to a stored HLS playlist.
/// </summary>
public class HlsPlaylistSigningServiceTests
{
    private const string PlaylistKey = "audio/hls/track/file/playlist.m3u8";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    private readonly Mock<IObjectStorageService> _storage = new();

    public HlsPlaylistSigningServiceTests()
    {
        _storage.Setup(s => s.GenerateDownloadUrlAsync(It.IsAny<string>(), Lifetime, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, TimeSpan _, CancellationToken _) => $"https://storage/{key}?signed");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task SignSegmentsAsync_SignsEverySegmentAndKeepsTags(string newLine)
    {
        var stored = string.Join(newLine, "#EXTM3U", "#EXT-X-TARGETDURATION:6", "#EXTINF:6.0,", "seg_0.ts", "#EXTINF:2.5,", "seg_1.ts", "#EXT-X-ENDLIST", "");

        var result = await new HlsPlaylistSigningService(_storage.Object).SignSegmentsAsync(stored, PlaylistKey, Lifetime, CancellationToken.None);

        result.Should().Be(
            "#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXTINF:6.0,\nhttps://storage/audio/hls/track/file/seg_0.ts?signed\n"
            + "#EXTINF:2.5,\nhttps://storage/audio/hls/track/file/seg_1.ts?signed\n#EXT-X-ENDLIST\n");
    }

    [Theory]
    [InlineData("../other/seg_0.ts")]
    [InlineData("/audio/raw/song.ts")]
    [InlineData("https://elsewhere/seg_0.ts")]
    [InlineData("song.flac")]
    [InlineData("seg_0.ts?x=1")]
    public async Task SignSegmentsAsync_UnexpectedLine_FailsWithoutSigningIt(string line)
    {
        var act = () => new HlsPlaylistSigningService(_storage.Object)
            .SignSegmentsAsync($"#EXTM3U\n{line}\n", PlaylistKey, Lifetime, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
        _storage.VerifyNoOtherCalls();
    }
}
