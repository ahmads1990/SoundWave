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
using SoundWave.Catalog.Data.Repository;
using SoundWave.Catalog.Messaging.Consumers;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Events;

namespace SoundWave.Catalog.Tests.Messaging;

/// <summary>
/// Runs the whole pipeline against a real database, with storage and FFmpeg replaced by mocks.
/// </summary>
[Collection(TrackFileTestCollection.Name)]
public class ProcessTrackAudioConsumerTests : CatalogIntegrationTestBase
{
    private const int MaxAttempts = 3;

    private readonly Mock<IFileMetadataRepository> _fileMetadataRepositoryMock = new();
    private readonly Mock<IFileTransferService> _fileTransferServiceMock = new();
    private readonly Mock<IAudioTranscodingService> _transcodingServiceMock = new();
    private readonly List<string> _uploadedKeys = [];
    private string? _workDirectory;

    [Fact]
    public async Task Consume_ShouldMakeTrackAvailable_WhenAudioIsValid()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupTranscoder();

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        var saved = await GetTrackAsync(track.Id);
        saved.DurationSeconds.Should().Be(187);
        saved.TrackFile!.Status.Should().Be(FileStatus.Available);
        saved.TrackFile.HlsPlaylistPath.Should().Be($"audio/hls/{track.Id:N}/{file.Id:N}/playlist.m3u8");
        saved.TrackFile.PreviewPlaylistPath.Should().Be($"audio/hls/{track.Id:N}/{file.Id:N}/preview.m3u8");
        file.Status.Should().Be(FileStatus.Available);
        file.SizeBytes.Should().Be(WavBytes().Length);
    }

    [Fact]
    public async Task Consume_ShouldUploadPlaylistsAfterSegments_AndDeleteTempFiles()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupTranscoder();

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        _uploadedKeys.Should().Equal(
            StorageKeyGenerator.HlsSegment(track.Id, file.Id, 0),
            StorageKeyGenerator.PreviewSegment(track.Id, file.Id, 0),
            StorageKeyGenerator.HlsPlaylist(track.Id, file.Id),
            StorageKeyGenerator.PreviewPlaylist(track.Id, file.Id));
        Directory.Exists(_workDirectory).Should().BeFalse();
    }

    [Fact]
    public async Task Consume_ShouldDoNothing_WhenSameMessageArrivesTwice()
    {
        var (_, file) = await SeedUploadedTrackAsync();
        SetupTranscoder();
        var consumer = BuildConsumer();

        await ConsumeAsync(consumer, file.Id, CancellationToken.None);
        await ConsumeAsync(consumer, file.Id, CancellationToken.None);

        VerifyTranscoded(Times.Once());
    }

    [Theory]
    [InlineData(FileStatus.Processing)]
    [InlineData(FileStatus.Available)]
    [InlineData(FileStatus.Failed)]
    public async Task Consume_ShouldDoNothing_WhenTrackIsNotWaiting(FileStatus status)
    {
        var (track, file) = await SeedUploadedTrackAsync(status);

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        (await GetTrackAsync(track.Id)).TrackFile!.Status.Should().Be(status);
        VerifyTranscoded(Times.Never());
    }

    [Fact]
    public async Task Consume_ShouldDoNothing_WhenTrackWasDeleted()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        await DbContext.Tracks.Where(t => t.Id == track.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.IsDeleted, true));

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        VerifyTranscoded(Times.Never());
    }

    [Fact]
    public async Task Consume_ShouldFailTrack_WhenFileIsMissing()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupDownloadFails(file, SharedKernelError.FileNotFound, "The uploaded file could not be found.");

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        await ShouldHaveFailedAsync(track.Id, file, "The uploaded file could not be found.");
    }

    [Fact]
    public async Task Consume_ShouldFailTrack_WhenFileIsNotAudio()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupDownload(file, "this is not audio"u8.ToArray());

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        (await GetTrackAsync(track.Id)).TrackFile!.Status.Should().Be(FileStatus.Failed);
        VerifyTranscoded(Times.Never());
    }

    [Fact]
    public async Task Consume_ShouldFailTrack_WhenFileIsTooLarge()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupDownloadFails(file, SharedKernelError.FileExceedsMaxSize, "Too large.");

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        await ShouldHaveFailedAsync(track.Id, file, "Too large.");
        VerifyTranscoded(Times.Never());
    }

    [Fact]
    public async Task Consume_ShouldFailTrack_WhenTranscoderRejectsAudio()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        _transcodingServiceMock
            .Setup(t => t.TranscodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<CatalogError, HlsFiles>.Failure(CatalogError.FileValidationFailed, "Corrupt."));

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        await ShouldHaveFailedAsync(track.Id, file, "Corrupt.");
        _uploadedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Consume_ShouldReleaseTrackAndRethrow_WhenSomethingBreaks()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupTranscoderThrows(new IOException("Disk full"));

        var act = () => ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        await act.Should().ThrowAsync<IOException>();
        var saved = await GetTrackAsync(track.Id);
        saved.TrackFile!.Status.Should().Be(FileStatus.PendingValidation);
        saved.TrackFile.ProcessingAttempts.Should().Be(1);
        file.Status.Should().Be(FileStatus.PendingValidation);
    }

    [Fact]
    public async Task Consume_ShouldReleaseTrack_WhenApplicationStops()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        using var shutdown = new CancellationTokenSource();
        _transcodingServiceMock
            .Setup(t => t.TranscodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, string _, CancellationToken token) =>
            {
                shutdown.Cancel();
                await Task.Delay(Timeout.Infinite, token);
                return null!;
            });

        var act = () => ConsumeAsync(BuildConsumer(), file.Id, shutdown.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        (await GetTrackAsync(track.Id)).TrackFile!.Status.Should().Be(FileStatus.PendingValidation);
    }

    [Fact]
    public async Task Consume_ShouldFailTrack_WhenAllAttemptsAreUsed()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupTranscoderThrows(new IOException("Disk full"));
        var consumer = BuildConsumer();

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var act = () => ConsumeAsync(consumer, file.Id, CancellationToken.None);
            await act.Should().ThrowAsync<IOException>();

            // Every retry gets a new DbContext in the real app
            DbContext.ChangeTracker.Clear();
        }

        await ShouldHaveFailedAsync(track.Id, file, "We couldn't process this file. Please upload it again.");
    }

    [Fact]
    public async Task Consume_ShouldCountOneAttemptPerRound_WhenQuickRetriesFail()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        SetupTranscoderThrows(new IOException("Storage is down"));

        for (var round = 1; round < MaxAttempts; round++)
        {
            for (var retryAttempt = 0; retryAttempt <= 5; retryAttempt++)
            {
                var act = () => ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None, retryAttempt);
                await act.Should().ThrowAsync<IOException>();
            }

            var trackFile = (await GetTrackAsync(track.Id)).TrackFile!;
            trackFile.ProcessingAttempts.Should().Be(round);
            trackFile.Status.Should().Be(FileStatus.PendingValidation);
        }

        var lastRound = () => ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);
        await lastRound.Should().ThrowAsync<IOException>();

        await ShouldHaveFailedAsync(track.Id, file, TrackFile.NoAttemptsLeftReason);
    }

    [Fact]
    public async Task Consume_ShouldNotTouchNewerUpload_WhenArtistReplacesFileMeanwhile()
    {
        var (track, file) = await SeedUploadedTrackAsync();
        var newFileId = Guid.CreateVersion7();
        SetupTranscoder(onTranscode: () => DbContext.TrackFiles
            .Where(tf => tf.TrackId == track.Id)
            .ExecuteUpdate(setters => setters
                .SetProperty(tf => tf.FileId, newFileId)
                .SetProperty(tf => tf.Status, FileStatus.PendingUpload)));

        await ConsumeAsync(BuildConsumer(), file.Id, CancellationToken.None);

        var saved = await GetTrackAsync(track.Id);
        saved.DurationSeconds.Should().Be(0);
        saved.TrackFile!.FileId.Should().Be(newFileId);
        saved.TrackFile.Status.Should().Be(FileStatus.PendingUpload);
        saved.TrackFile.HlsPlaylistPath.Should().BeNull();
    }

    #region Private Methods

    /// <summary>
    /// Builds the consumer with the real <see cref="FileMetadataValidator"/> and repository.
    /// </summary>
    private ProcessTrackAudioConsumer BuildConsumer()
    {
        var inspector = new ContentInspectorBuilder
        {
            Definitions = [.. MimeDetective.Definitions.DefaultDefinitions.FileTypes.Audio.All()]
        }.Build();
        var options = Options.Create(new AudioProcessingConfig { MaxAttempts = MaxAttempts });

        return new ProcessTrackAudioConsumer(
            new TrackFileRepository(DbContext),
            _fileMetadataRepositoryMock.Object,
            _fileTransferServiceMock.Object,
            new FileMetadataValidator(inspector),
            _transcodingServiceMock.Object,
            options,
            Mock.Of<ILogger<ProcessTrackAudioConsumer>>());
    }

    private static Task ConsumeAsync(
        ProcessTrackAudioConsumer consumer,
        Guid fileId,
        CancellationToken cancellationToken,
        int retryAttempt = 0)
    {
        var contextMock = new Mock<ConsumeContext<TrackReadyForValidationEvent>>();
        contextMock.Setup(c => c.Message).Returns(new TrackReadyForValidationEvent(fileId, "unused"));
        contextMock.Setup(c => c.CancellationToken).Returns(cancellationToken);

        var retryContext = Mock.Of<ConsumeRetryContext>(r => r.RetryAttempt == retryAttempt);
        contextMock.Setup(c => c.TryGetPayload(out retryContext)).Returns(retryAttempt > 0);

        return consumer.Consume(contextMock.Object);
    }

    private async Task<(Track Track, FileMetadata File)> SeedUploadedTrackAsync(FileStatus status = FileStatus.PendingUpload)
    {
        var album = new Album { Title = "Album", AlbumType = AlbumType.Album };
        await SeedAsync(album);

        var track = new Track { Id = Guid.CreateVersion7(), AlbumId = album.Id, Title = "Song", TrackNumber = 1 };
        var fileId = Guid.CreateVersion7();
        var storageKey = StorageKeyGenerator.RawAudio(track.Id, fileId, ".wav");
        track.SetPendingUpload(fileId, storageKey, 1024);
        track.TrackFile!.Status = status;
        await SeedAsync(track);
        DbContext.ChangeTracker.Clear();

        var file = FileMetadata.CreatePendingUpload(fileId, storageKey, "song.wav", FileType.Track, "audio/wav", 1024);
        file.MarkPendingValidation();
        _fileMetadataRepositoryMock.Setup(r => r.GetByIdAsync(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(file);

        SetupDownload(file, WavBytes());
        _fileTransferServiceMock
            .Setup(s => s.UploadFilesAsync(fileId, It.IsAny<IReadOnlyList<LocalFileUpload>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, IReadOnlyList<LocalFileUpload> files, string _, CancellationToken _) => _uploadedKeys.AddRange(files.Select(f => f.StorageKey)))
            .Returns(Task.CompletedTask);
        _fileTransferServiceMock
            .Setup(s => s.UploadFileAsync(fileId, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, string key, string _, string _, CancellationToken _) => _uploadedKeys.Add(key))
            .Returns(Task.CompletedTask);

        return (track, file);
    }

    private void SetupDownload(FileMetadata file, byte[] content)
        => _fileTransferServiceMock
            .Setup(s => s.DownloadToFileAsync(file.StorageKey, It.IsAny<string>(), FileMetadataValidator.DefaultMaxAudioSizeBytes, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string destinationPath, long _, CancellationToken _) =>
            {
                File.WriteAllBytes(destinationPath, content);
                return Result<SharedKernelError, long>.Success(content.Length);
            });

    private void SetupDownloadFails(FileMetadata file, SharedKernelError error, string message)
        => _fileTransferServiceMock
            .Setup(s => s.DownloadToFileAsync(file.StorageKey, It.IsAny<string>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SharedKernelError, long>.Failure(error, message));

    private void SetupTranscoder(Action? onTranscode = null)
        => _transcodingServiceMock
            .Setup(t => t.TranscodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string inputPath, string outputDirectory, CancellationToken _) =>
            {
                _workDirectory = Path.GetDirectoryName(inputPath);
                onTranscode?.Invoke();
                return Result<CatalogError, HlsFiles>.Success(new HlsFiles(
                    187,
                    CreateFile("playlist.m3u8"),
                    [CreateFile("seg_0.ts")],
                    CreateFile("preview.m3u8"),
                    [CreateFile("preview_seg_0.ts")]));

                string CreateFile(string name)
                {
                    var path = Path.Combine(outputDirectory, name);
                    File.WriteAllText(path, name);
                    return path;
                }
            });

    private void SetupTranscoderThrows(Exception exception)
        => _transcodingServiceMock
            .Setup(t => t.TranscodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);

    private void VerifyTranscoded(Times times)
        => _transcodingServiceMock.Verify(t => t.TranscodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), times);

    private Task<Track> GetTrackAsync(Guid trackId)
        => DbContext.Tracks.AsNoTracking().Include(t => t.TrackFile).SingleAsync(t => t.Id == trackId);

    private async Task ShouldHaveFailedAsync(Guid trackId, FileMetadata file, string reason)
    {
        var trackFile = (await GetTrackAsync(trackId)).TrackFile!;
        trackFile.Status.Should().Be(FileStatus.Failed);
        trackFile.FailureReason.Should().Be(reason);
        file.Status.Should().Be(FileStatus.Failed);
        file.FailureReason.Should().Be(reason);
    }

    /// <summary>
    /// The smallest header the validator recognises as WAV, followed by silence.
    /// </summary>
    private static byte[] WavBytes() =>
    [
        .. "RIFF"u8, 0x24, 0x08, 0, 0, .. "WAVE"u8,
        .. "fmt "u8, 16, 0, 0, 0, 1, 0, 2, 0, 0x44, 0xAC, 0, 0, 0x10, 0xB1, 2, 0, 4, 0, 16, 0,
        .. "data"u8, 0, 0x08, 0, 0, .. new byte[2048]
    ];

    #endregion
}
