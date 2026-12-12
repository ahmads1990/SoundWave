using FluentAssertions;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeDetective;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Events.Consumers;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Entities;
using SoundWave.SharedKernel.Interfaces;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;
using SoundWave.SharedKernel.Validation;

namespace SoundWave.Catalog.Tests.Consumers;

public class TrackFileValidatorConsumerTests : CatalogIntegrationTestBase
{
    private readonly Mock<IFileMetadataRepository> _fileMetadataRepoMock = new();
    private readonly Mock<IObjectStorageService> _storageServiceMock = new();
    private readonly Mock<IAudioTranscodingService> _transcodingServiceMock = new();
    private readonly FileMetadataValidator _validator;
    private readonly string _tempDir;

    public TrackFileValidatorConsumerTests()
    {
        var inspector = new ContentInspectorBuilder
        {
            Definitions = [.. MimeDetective.Definitions.DefaultDefinitions.FileTypes.Audio.All()]
        }.Build();

        _validator = new FileMetadataValidator(inspector);
        _tempDir = Path.Combine(Path.GetTempPath(), $"sw-test-{Guid.NewGuid():N}");
    }

    public override async Task DisposeAsync()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);

        await base.DisposeAsync();
    }

    private TrackFileValidatorConsumer BuildConsumer()
        => new(
            DbContext,
            _fileMetadataRepoMock.Object,
            _storageServiceMock.Object,
            _validator,
            _transcodingServiceMock.Object,
            Options.Create(new AudioProcessingConfig { TempDirectory = _tempDir, MaxUploadConcurrency = 2 }),
            Mock.Of<ILogger<TrackFileValidatorConsumer>>());

    private static Mock<ConsumeContext<TrackReadyForValidationEvent>> BuildContext(Guid fileId, string storageKey)
    {
        var ctx = new Mock<ConsumeContext<TrackReadyForValidationEvent>>();
        ctx.Setup(c => c.Message).Returns(new TrackReadyForValidationEvent(fileId, storageKey));
        ctx.Setup(c => c.CancellationToken).Returns(CancellationToken.None);
        return ctx;
    }

    private static byte[] CreateMinimalWavBytes()
    {
        // Valid RIFF/WAVE PCM header (44 bytes)
        return
        [
            0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00,
            0x57, 0x41, 0x56, 0x45, 0x66, 0x6D, 0x74, 0x20,
            0x10, 0x00, 0x00, 0x00, 0x01, 0x00, 0x02, 0x00,
            0x44, 0xAC, 0x00, 0x00, 0x10, 0xB1, 0x02, 0x00,
            0x04, 0x00, 0x10, 0x00, 0x64, 0x61, 0x74, 0x61,
            0x00, 0x00, 0x00, 0x00
        ];
    }

    private async Task<(Album Album, Track Track)> SeedTrackAsync(Guid fileId, FileStatus status = FileStatus.PendingUpload)
    {
        var album = new Album { Title = "Test Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var trackId = Guid.CreateVersion7();
        var storageKey = StorageKeyGenerator.RawAudio(trackId, fileId, ".wav");
        var track = new Track
        {
            Id = trackId,
            AlbumId = album.Id,
            Title = "Test Track",
            TrackNumber = 1,
            TrackFile = new TrackFile
            {
                TrackId = trackId,
                FileId = fileId,
                RawFilePath = storageKey,
                Status = status
            }
        };
        await SeedAsync(track);
        return (album, track);
    }

    [Fact]
    public async Task Consume_ShouldSkip_WhenFileMetadataIsMissingOrAlreadyAvailable()
    {
        var missingId = Guid.NewGuid();
        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(missingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((FileMetadata?)null);

        await BuildConsumer().Consume(BuildContext(missingId, "audio/raw/t/f.wav").Object);

        var availableId = Guid.NewGuid();
        var availableMeta = FileMetadata.CreateAvailable(availableId, "audio/raw/t/a.wav", "a.wav", FileType.Track, "audio/wav", 100);
        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(availableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(availableMeta);

        await BuildConsumer().Consume(BuildContext(availableId, "audio/raw/t/a.wav").Object);

        _storageServiceMock.Verify(s => s.DownloadAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Consume_ShouldSkipWithoutFailingNewerUpload_WhenTrackFileWasSuperseded()
    {
        var newerFileId = Guid.CreateVersion7();
        var oldFileId = Guid.CreateVersion7();
        var (_, track) = await SeedTrackAsync(newerFileId, FileStatus.PendingUpload);

        var oldKey = StorageKeyGenerator.RawAudio(track.Id, oldFileId, ".wav");
        var oldMeta = FileMetadata.CreatePendingUpload(oldFileId, oldKey, "old.wav", FileType.Track, "audio/wav", 100);
        oldMeta.MarkPendingValidation();

        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(oldFileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(oldMeta);

        await BuildConsumer().Consume(BuildContext(oldFileId, oldKey).Object);

        oldMeta.Status.Should().Be(FileStatus.PendingValidation);
        var currentTrackFile = await DbContext.TrackFiles.AsNoTracking().FirstAsync(tf => tf.TrackId == track.Id);
        currentTrackFile.FileId.Should().Be(newerFileId);
        currentTrackFile.Status.Should().Be(FileStatus.PendingUpload);
        _storageServiceMock.Verify(s => s.DownloadAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Consume_ShouldMarkFailed_WhenRawObjectMissingInStorage()
    {
        var fileId = Guid.CreateVersion7();
        var (_, track) = await SeedTrackAsync(fileId);
        var key = track.TrackFile!.RawFilePath!;
        var meta = FileMetadata.CreatePendingUpload(fileId, key, "track.wav", FileType.Track, "audio/wav", 44);
        meta.MarkPendingValidation();

        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(meta);
        _storageServiceMock.Setup(s => s.DownloadAsync(key, It.IsAny<CancellationToken>())).ReturnsAsync((Stream?)null);

        await BuildConsumer().Consume(BuildContext(fileId, key).Object);

        meta.Status.Should().Be(FileStatus.Failed);
        var tf = await DbContext.TrackFiles.AsNoTracking().FirstAsync(x => x.TrackId == track.Id);
        tf.Status.Should().Be(FileStatus.Failed);
        tf.FailureReason.Should().Contain("missing");
    }

    [Fact]
    public async Task Consume_ShouldMarkFailedWithoutRethrow_WhenMagicByteValidationFails()
    {
        var fileId = Guid.CreateVersion7();
        var (_, track) = await SeedTrackAsync(fileId);
        var key = track.TrackFile!.RawFilePath!;
        var meta = FileMetadata.CreatePendingUpload(fileId, key, "track.wav", FileType.Track, "audio/wav", 16);
        meta.MarkPendingValidation();

        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(meta);
        _storageServiceMock.Setup(s => s.DownloadAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream([0x00, 0x01, 0x02, 0x03, 0x04]));

        await BuildConsumer().Consume(BuildContext(fileId, key).Object);

        meta.Status.Should().Be(FileStatus.Failed);
        var tf = await DbContext.TrackFiles.AsNoTracking().FirstAsync(x => x.TrackId == track.Id);
        tf.Status.Should().Be(FileStatus.Failed);
        _transcodingServiceMock.Verify(t => t.TranscodeToHlsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Consume_ShouldMarkFailedWithTruncatedReason_WhenTranscodingThrowsPermanentError()
    {
        var fileId = Guid.CreateVersion7();
        var (_, track) = await SeedTrackAsync(fileId);
        var key = track.TrackFile!.RawFilePath!;
        var meta = FileMetadata.CreatePendingUpload(fileId, key, "track.wav", FileType.Track, "audio/wav", 44);
        meta.MarkPendingValidation();

        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(meta);
        _storageServiceMock.Setup(s => s.DownloadAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(CreateMinimalWavBytes()));

        var longError = new string('X', 1500);
        _transcodingServiceMock
            .Setup(t => t.TranscodeToHlsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AudioTranscodingException(longError, isPermanentMediaError: true));

        await BuildConsumer().Consume(BuildContext(fileId, key).Object);

        meta.Status.Should().Be(FileStatus.Failed);
        meta.FailureReason!.Length.Should().BeLessThanOrEqualTo(1024);

        var tf = await DbContext.TrackFiles.AsNoTracking().FirstAsync(x => x.TrackId == track.Id);
        tf.Status.Should().Be(FileStatus.Failed);
    }

    [Fact]
    public async Task Consume_ShouldResetToPendingValidationAndRethrow_WhenTransientUploadErrorOccurs()
    {
        var fileId = Guid.CreateVersion7();
        var (_, track) = await SeedTrackAsync(fileId);
        var key = track.TrackFile!.RawFilePath!;
        var meta = FileMetadata.CreatePendingUpload(fileId, key, "track.wav", FileType.Track, "audio/wav", 44);
        meta.MarkPendingValidation();

        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(meta);
        _storageServiceMock.Setup(s => s.DownloadAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(CreateMinimalWavBytes()));

        _transcodingServiceMock
            .Setup(t => t.TranscodeToHlsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string dir, CancellationToken _) =>
            {
                var fullSeg = Path.Combine(dir, "seg_0.ts");
                var prevSeg = Path.Combine(dir, "preview_seg_0.ts");
                var fullPl = Path.Combine(dir, "playlist.m3u8");
                var prevPl = Path.Combine(dir, "preview.m3u8");
                File.WriteAllBytes(fullSeg, [1, 2, 3]);
                File.WriteAllBytes(prevSeg, [1, 2]);
                File.WriteAllText(fullPl, "#EXTM3U");
                File.WriteAllText(prevPl, "#EXTM3U");
                return new HlsPackageResult(fullPl, [fullSeg], prevPl, [prevSeg], new AudioProbeResult("pcm_s16le", 44100, 2, 12.4, 12));
            });

        _storageServiceMock
            .Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("S3 temporary 503"));

        var act = async () => await BuildConsumer().Consume(BuildContext(fileId, key).Object);
        await act.Should().ThrowAsync<HttpRequestException>();

        meta.Status.Should().Be(FileStatus.PendingValidation);
        var tf = await DbContext.TrackFiles.AsNoTracking().FirstAsync(x => x.TrackId == track.Id);
        tf.Status.Should().Be(FileStatus.PendingValidation);
    }

    [Fact]
    public async Task Consume_ShouldUploadSegmentsAndPlaylists_AndMarkAvailable_WhenTranscodeSucceeds()
    {
        var fileId = Guid.CreateVersion7();
        var (_, track) = await SeedTrackAsync(fileId);
        var key = track.TrackFile!.RawFilePath!;
        var wavBytes = CreateMinimalWavBytes();
        var meta = FileMetadata.CreatePendingUpload(fileId, key, "track.wav", FileType.Track, "audio/wav", wavBytes.Length);
        meta.MarkPendingValidation();

        _fileMetadataRepoMock.Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(meta);
        _storageServiceMock.Setup(s => s.DownloadAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(wavBytes));

        _transcodingServiceMock
            .Setup(t => t.TranscodeToHlsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string dir, CancellationToken _) =>
            {
                var fullSeg = Path.Combine(dir, "seg_0.ts");
                var prevSeg = Path.Combine(dir, "preview_seg_0.ts");
                var fullPl = Path.Combine(dir, "playlist.m3u8");
                var prevPl = Path.Combine(dir, "preview.m3u8");
                File.WriteAllBytes(fullSeg, [1, 2, 3]);
                File.WriteAllBytes(prevSeg, [1, 2]);
                File.WriteAllText(fullPl, "#EXTM3U");
                File.WriteAllText(prevPl, "#EXTM3U");
                return new HlsPackageResult(fullPl, [fullSeg], prevPl, [prevSeg], new AudioProbeResult("pcm_s16le", 44100, 2, 185.6, 186));
            });

        var uploadedKeys = new List<string>();
        _storageServiceMock
            .Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, string, Stream, string, IDictionary<string, string>?, CancellationToken>((_, k, _, _, _, _) =>
            {
                lock (uploadedKeys) uploadedKeys.Add(k);
            })
            .Returns(Task.CompletedTask);

        await BuildConsumer().Consume(BuildContext(fileId, key).Object);

        uploadedKeys.Should().Contain(StorageKeyGenerator.HlsSegment(track.Id, 0));
        uploadedKeys.Should().Contain(StorageKeyGenerator.PreviewSegment(track.Id, 0));
        uploadedKeys.Should().Contain(StorageKeyGenerator.HlsPlaylist(track.Id));
        uploadedKeys.Should().Contain(StorageKeyGenerator.PreviewPlaylist(track.Id));

        meta.Status.Should().Be(FileStatus.Available);
        var updatedTrack = await DbContext.Tracks.AsNoTracking().Include(t => t.TrackFile).FirstAsync(t => t.Id == track.Id);
        updatedTrack.DurationSeconds.Should().Be(186);
        updatedTrack.TrackFile!.Status.Should().Be(FileStatus.Available);
        updatedTrack.TrackFile.HlsPlaylistPath.Should().Be(StorageKeyGenerator.HlsPlaylist(track.Id));
        updatedTrack.TrackFile.PreviewPlaylistPath.Should().Be(StorageKeyGenerator.PreviewPlaylist(track.Id));

        if (Directory.Exists(_tempDir))
            Directory.GetDirectories(_tempDir).Should().BeEmpty();
    }
}
