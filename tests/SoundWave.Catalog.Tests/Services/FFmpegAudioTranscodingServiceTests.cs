using FluentAssertions;
using Microsoft.Extensions.Options;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Services;
using System.ComponentModel;
using System.Diagnostics;

namespace SoundWave.Catalog.Tests.Services;

/// <summary>
/// Runs the real ffmpeg and ffprobe. Skipped on machines where they are not on the PATH.
/// </summary>
public sealed class FFmpegAudioTranscodingServiceTests : IDisposable
{
    #region Fields

    /// <summary>
    /// Temp folder for this test's input and output files.
    /// </summary>
    private readonly string _dir = Directory.CreateTempSubdirectory("sw-ffmpeg-test-").FullName;

    /// <summary>
    /// The real service with default settings.
    /// </summary>
    private readonly FFmpegAudioTranscodingService _service = new(Options.Create(new AudioProcessingConfig()));

    #endregion

    #region Public Methods

    /// <summary>
    /// A 40-second song must give a full stream and a preview cut to 30 seconds.
    /// </summary>
    [FFmpegFact]
    public async Task TranscodeToHlsAsync_ShouldProduceFullStreamAndPreview()
    {
        var package = await _service.TranscodeToHlsAsync(CreateFlac(), Path.Combine(_dir, "out"));

        package.Probe.CodecName.Should().Be("flac");
        package.Probe.DurationSeconds.Should().Be(40);
        package.FullSegmentFilePaths.Should().HaveCountGreaterThan(package.PreviewSegmentFilePaths.Count);
        (await _service.ProbeAsync(package.PreviewPlaylistFilePath)).DurationSeconds.Should().Be(30);
    }

    /// <summary>
    /// A file with a valid header but no usable audio must be rejected, not turned into a silent track.
    /// </summary>
    [FFmpegFact]
    public async Task TranscodeToHlsAsync_ShouldThrowPermanentError_WhenAudioDataIsCorrupt()
    {
        var broken = Path.Combine(_dir, "broken.flac");
        await File.WriteAllBytesAsync(broken, [.. File.ReadAllBytes(CreateFlac()).Take(4096), .. new byte[200_000]]);

        var act = () => _service.TranscodeToHlsAsync(broken, Path.Combine(_dir, "out"));

        (await act.Should().ThrowAsync<AudioTranscodingException>().WithMessage("The audio file is corrupt*"))
            .Which.IsPermanentMediaError.Should().BeTrue();
    }

    /// <summary>
    /// Deletes the temp folder.
    /// </summary>
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    #endregion

    #region Private Methods

    /// <summary>
    /// Creates a 40-second FLAC of noise and returns its path. Noise, so frames are large like real music.
    /// </summary>
    private string CreateFlac()
    {
        var path = Path.Combine(_dir, "song.flac");
        using var process = Process.Start("ffmpeg", ["-y", "-v", "error", "-f", "lavfi", "-i", "anoisesrc=d=40:a=0.3", "-ac", "2", path]);
        process.WaitForExit();
        process.ExitCode.Should().Be(0);
        return path;
    }

    #endregion
}

/// <summary>
/// A fact that is skipped when ffmpeg is not installed.
/// </summary>
public sealed class FFmpegFactAttribute : FactAttribute
{
    /// <summary>
    /// Tries to start ffmpeg once and sets the skip reason if it cannot be found.
    /// </summary>
    public FFmpegFactAttribute()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("ffmpeg", "-version") { RedirectStandardOutput = true });
        }
        catch (Win32Exception)
        {
            Skip = "ffmpeg is not on the PATH.";
        }
    }
}
