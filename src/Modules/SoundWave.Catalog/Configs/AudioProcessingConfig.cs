namespace SoundWave.Catalog.Configs;

/// <summary>
/// Configuration options for FFmpeg/FFprobe audio inspection and HLS packaging.
/// </summary>
public sealed class AudioProcessingConfig
{
    public const string SectionName = "AudioProcessing";

    public string FfmpegPath { get; set; } = "ffmpeg";
    public string FfprobePath { get; set; } = "ffprobe";
    public string TempDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "soundwave-transcode");
    public int SegmentDurationSeconds { get; set; } = 6;
    public int PreviewDurationSeconds { get; set; } = 30;
    public int AudioBitrateKbps { get; set; } = 192;
    public int SampleRateHz { get; set; } = 44100;
    public int Channels { get; set; } = 2;
    public int MaxUploadConcurrency { get; set; } = 4;
    public int ProcessTimeoutSeconds { get; set; } = 300;
    public bool DeleteRawAudioAfterTranscode { get; set; } = false;
}
