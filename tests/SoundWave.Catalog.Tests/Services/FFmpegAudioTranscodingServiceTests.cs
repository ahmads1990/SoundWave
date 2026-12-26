using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Services;
using System.ComponentModel;
using System.Diagnostics;

namespace SoundWave.Catalog.Tests.Services;

/// <summary>
/// Runs the real ffmpeg and ffprobe. Skipped on machines that don't have them.
/// </summary>
public sealed class FFmpegAudioTranscodingServiceTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("soundwave-test-");
    private readonly string _output;

    public FFmpegAudioTranscodingServiceTests()
        => _output = _directory.CreateSubdirectory("hls").FullName;

    [FFmpegFact]
    public async Task TranscodeAsync_ShouldCreateFullStreamAndShorterPreview()
    {
        var result = await BuildService().TranscodeAsync(CreateSong(), _output, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Data!.DurationSeconds.Should().Be(40);
        PlaylistSeconds("playlist.m3u8").Should().BeApproximately(40, 0.5);
        PlaylistSeconds("preview.m3u8").Should().BeApproximately(30, 0.5);
    }

    [FFmpegFact]
    public async Task TranscodeAsync_ShouldReturnSegmentsInPlaylistOrder()
    {
        var result = await BuildService(new AudioProcessingConfig { SegmentSeconds = 2 }).TranscodeAsync(CreateSong(), _output, CancellationToken.None);

        var segments = File.ReadLines(Path.Combine(_output, "playlist.m3u8")).Where(line => !line.StartsWith('#')).ToList();

        segments.Should().HaveCountGreaterThan(10);
        result.Data!.SegmentPaths.Select(Path.GetFileName).Should().Equal(segments);
        result.Data.SegmentPaths.Should().OnlyContain(path => File.Exists(path));
    }

    [FFmpegFact]
    public async Task TranscodeAsync_ShouldFail_WhenAudioDataIsCorrupt()
    {
        var path = Path.Combine(_directory.FullName, "broken.flac");
        await File.WriteAllBytesAsync(path, [.. File.ReadAllBytes(CreateSong()).Take(4096), .. new byte[200_000]]);

        var result = await BuildService().TranscodeAsync(path, _output, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorMessage.Should().Be("The audio file is corrupt and cannot be played.");
    }

    [FFmpegFact]
    public async Task TranscodeAsync_ShouldFail_WhenFileIsNotAudio()
    {
        var path = Path.Combine(_directory.FullName, "text.mp3");
        await File.WriteAllTextAsync(path, "just text");

        var result = await BuildService().TranscodeAsync(path, _output, CancellationToken.None);

        result.ErrorMessage.Should().Be("The file is not a playable audio file.");
    }

    [FFmpegFact]
    public async Task TranscodeAsync_ShouldThrow_WhenOutputCannotBeWritten()
    {
        var act = () => BuildService().TranscodeAsync(CreateSong(), Path.Combine(_output, "missing"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("ffmpeg exited with code*");
    }

    [Fact]
    public async Task TranscodeAsync_ShouldThrow_WhenFFmpegIsNotInstalled()
    {
        var service = BuildService(new AudioProcessingConfig { FfprobePath = "no-such-ffprobe" });

        var act = () => service.TranscodeAsync("song.mp3", _output, CancellationToken.None);

        await act.Should().ThrowAsync<Win32Exception>();
    }

    public void Dispose() => _directory.Delete(recursive: true);

    #region Private Methods

    /// <summary>
    /// Builds an <see cref="FFmpegAudioTranscodingService"/> with optional configuration overrides.
    /// </summary>
    private static FFmpegAudioTranscodingService BuildService(AudioProcessingConfig? config = null)
        => new(Options.Create(config ?? new AudioProcessingConfig()), Mock.Of<ILogger<FFmpegAudioTranscodingService>>());

    /// <summary>
    /// Creates 40 seconds of noise, which compresses to a realistic size.
    /// </summary>
    private string CreateSong()
    {
        var path = Path.Combine(_directory.FullName, "song.flac");
        using var process = Process.Start("ffmpeg", ["-y", "-v", "error", "-f", "lavfi", "-i", "anoisesrc=d=40:a=0.3", "-ac", "2", path]);
        process.WaitForExit();
        process.ExitCode.Should().Be(0);
        return path;
    }

    /// <summary>
    /// Sums the segment durations declared in an HLS playlist.
    /// </summary>
    private double PlaylistSeconds(string fileName)
        => File.ReadLines(Path.Combine(_output, fileName))
            .Where(line => line.StartsWith("#EXTINF:"))
            .Sum(line => double.Parse(line["#EXTINF:".Length..].TrimEnd(','), System.Globalization.CultureInfo.InvariantCulture));

    #endregion
}

/// <summary>
/// A test that is skipped when ffmpeg is not installed.
/// </summary>
public sealed class FFmpegFactAttribute : FactAttribute
{
    public FFmpegFactAttribute()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("ffmpeg", "-version") { RedirectStandardOutput = true });
        }
        catch (Win32Exception)
        {
            Skip = "ffmpeg is not installed.";
        }
    }
}
