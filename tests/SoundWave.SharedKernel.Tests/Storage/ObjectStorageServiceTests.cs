using Amazon.S3;
using Amazon.S3.Model;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Data;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Configs;
using System.Collections.Concurrent;
using System.Net;

namespace SoundWave.SharedKernel.Tests.Storage;

public class ObjectStorageServiceTests : IDisposable
{
    #region Fields

    private readonly Mock<IAmazonS3> _s3Mock = new();
    private readonly DirectoryInfo _tempDirectory = Directory.CreateTempSubdirectory("soundwave-storage-test-");

    #endregion

    #region Public Methods

    /// <summary>
    /// Presigned links must use the same scheme as the storage server, or uploads cannot connect.
    /// </summary>
    [Theory]
    [InlineData("http://localhost:9000", Protocol.HTTP)]
    [InlineData("https://s3.example.com", Protocol.HTTPS)]
    public async Task PresignedUrls_ShouldUseServiceUrlScheme(string serviceUrl, Protocol expected)
    {
        var requests = new List<GetPreSignedUrlRequest>();
        _s3Mock.Setup(s => s.GetPreSignedURL(Capture.In(requests))).Returns("url");
        var service = BuildService(new ObjectStorageConfig { BucketName = "b", ServiceUrl = serviceUrl });

        await service.GenerateUploadUrlAsync(Guid.NewGuid(), "k", TimeSpan.FromMinutes(5));
        await service.GenerateDownloadUrlAsync("k", TimeSpan.FromMinutes(5));

        requests.Should().HaveCount(2).And.OnlyContain(r => r.Protocol == expected);
        requests[0].Metadata.Count.Should().Be(0, "the browser sends no x-amz-meta headers");
    }

    [Fact]
    public async Task ExistsAsync_ShouldReturnTrue_WhenObjectExists()
    {
        _s3Mock.Setup(s => s.GetObjectMetadataAsync("soundwave-bucket", "k/1.mp3", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetObjectMetadataResponse());

        var exists = await BuildService().ExistsAsync("k/1.mp3");

        exists.Should().BeTrue();
    }

    [Fact]
    public async Task ExistsAsync_ShouldReturnFalse_WhenNotFoundThrown()
    {
        _s3Mock.Setup(s => s.GetObjectMetadataAsync("soundwave-bucket", "missing.mp3", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("Not found") { StatusCode = HttpStatusCode.NotFound });

        var exists = await BuildService().ExistsAsync("missing.mp3");

        exists.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteAsync_ShouldIgnoreNotFound_WhenLifecycleEnabled()
    {
        _s3Mock.Setup(s => s.PutObjectTaggingAsync(It.IsAny<PutObjectTaggingRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("NoSuchKey") { StatusCode = HttpStatusCode.NotFound });

        var act = () => BuildService().DeleteAsync("absent.mp3");

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task DeleteAsync_ShouldHardDelete_WhenLifecycleDisabled()
    {
        var config = new ObjectStorageConfig
        {
            BucketName = "soundwave-bucket",
            Lifecycle = new ObjectStorageLifecycleConfig { Enabled = false }
        };

        await BuildService(config).DeleteAsync("hard/1.mp3");

        _s3Mock.Verify(s => s.DeleteObjectAsync("soundwave-bucket", "hard/1.mp3", It.IsAny<CancellationToken>()), Times.Once);
        _s3Mock.Verify(s => s.PutObjectTaggingAsync(It.IsAny<PutObjectTaggingRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UploadAsync_ShouldReject_WhenStreamExceedsMaxDirectUploadSizeBytes()
    {
        var config = new ObjectStorageConfig { MaxDirectUploadSizeBytes = 1024 };
        using var oversized = new MemoryStream(new byte[2048]);

        var act = () => BuildService(config).UploadAsync(Guid.NewGuid(), "big.mp3", oversized, "audio/mpeg");

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task DownloadAsync_ShouldDisposeInnerResponseStream_WhenReturnedStreamIsDisposed()
    {
        var innerStream = new MemoryStream([1, 2, 3]);
        var response = new GetObjectResponse { ResponseStream = innerStream };
        _s3Mock.Setup(s => s.GetObjectAsync("soundwave-bucket", "audio/1.mp3", It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var stream = await BuildService().DownloadAsync("audio/1.mp3");
        stream.Should().NotBeNull();
        innerStream.CanRead.Should().BeTrue();

        await stream!.DisposeAsync();
        innerStream.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task DownloadToFileAsync_ShouldReturnFileNotFound_WhenObjectIsMissing()
    {
        _s3Mock.Setup(s => s.GetObjectAsync("soundwave-bucket", "missing.mp3", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("Not found") { StatusCode = HttpStatusCode.NotFound });
        var destination = Path.Combine(_tempDirectory.FullName, "missing.mp3");

        var result = await BuildService().DownloadToFileAsync("missing.mp3", destination, 1024);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(SharedKernelError.FileNotFound);
        File.Exists(destination).Should().BeFalse();
    }

    [Fact]
    public async Task DownloadToFileAsync_ShouldReturnFileExceedsMaxSize_WhenContentLengthExceedsLimit()
    {
        var response = new GetObjectResponse
        {
            ContentLength = 2048,
            ResponseStream = new ThrowingReadStream()
        };
        _s3Mock.Setup(s => s.GetObjectAsync("soundwave-bucket", "huge.mp3", It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);
        var destination = Path.Combine(_tempDirectory.FullName, "huge.mp3");

        var result = await BuildService().DownloadToFileAsync("huge.mp3", destination, 1024);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(SharedKernelError.FileExceedsMaxSize);
        File.Exists(destination).Should().BeFalse();
    }

    [Fact]
    public async Task DownloadToFileAsync_ShouldReturnFileExceedsMaxSize_WhenStreamExceedsLimitWhileCopying()
    {
        var payload = new byte[2048];
        var response = new GetObjectResponse
        {
            ContentLength = 0,
            ResponseStream = new MemoryStream(payload)
        };
        _s3Mock.Setup(s => s.GetObjectAsync("soundwave-bucket", "lying.mp3", It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);
        var destination = Path.Combine(_tempDirectory.FullName, "lying.mp3");

        var result = await BuildService().DownloadToFileAsync("lying.mp3", destination, 1024);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(SharedKernelError.FileExceedsMaxSize);
        File.Exists(destination).Should().BeFalse();
    }

    [Fact]
    public async Task DownloadToFileAsync_ShouldSaveFileAndReturnByteCount_WhenWithinLimit()
    {
        byte[] payload = [10, 20, 30, 40, 50];
        var response = new GetObjectResponse
        {
            ContentLength = payload.Length,
            ResponseStream = new MemoryStream(payload)
        };
        _s3Mock.Setup(s => s.GetObjectAsync("soundwave-bucket", "ok.mp3", It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);
        var destination = Path.Combine(_tempDirectory.FullName, "ok.mp3");

        var result = await BuildService().DownloadToFileAsync("ok.mp3", destination, 1024);

        result.IsSuccess.Should().BeTrue();
        result.Data.Should().Be(payload.Length);
        (await File.ReadAllBytesAsync(destination)).Should().Equal(payload);
    }

    [Fact]
    public async Task UploadFileAsync_And_UploadFilesAsync_ShouldUploadFilesFromDisk()
    {
        var fileId = Guid.CreateVersion7();
        var singlePath = Path.Combine(_tempDirectory.FullName, "playlist.m3u8");
        var seg0Path = Path.Combine(_tempDirectory.FullName, "seg_0.ts");
        var seg1Path = Path.Combine(_tempDirectory.FullName, "seg_1.ts");
        await File.WriteAllBytesAsync(singlePath, [1, 2, 3]);
        await File.WriteAllBytesAsync(seg0Path, [4, 5]);
        await File.WriteAllBytesAsync(seg1Path, [6, 7, 8, 9]);

        var captured = new ConcurrentBag<(string Key, string ContentType, string FileId, byte[] Bytes)>();
        _s3Mock
            .Setup(s => s.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .Callback((PutObjectRequest req, CancellationToken _) =>
            {
                using var copy = new MemoryStream();
                req.InputStream.CopyTo(copy);
                captured.Add((req.Key, req.ContentType, req.Metadata["file-id"], copy.ToArray()));
            })
            .ReturnsAsync(new PutObjectResponse());

        var service = BuildService();
        await service.UploadFilesAsync(
            fileId,
            [
                new LocalFileUpload("hls/seg_0.ts", seg0Path),
                new LocalFileUpload("hls/seg_1.ts", seg1Path)
            ],
            "video/mp2t");
        await service.UploadFileAsync(fileId, "hls/playlist.m3u8", singlePath, "application/vnd.apple.mpegurl");

        captured.Should().BeEquivalentTo(
        [
            ("hls/seg_0.ts", "video/mp2t", fileId.ToString(), new byte[] { 4, 5 }),
            ("hls/seg_1.ts", "video/mp2t", fileId.ToString(), new byte[] { 6, 7, 8, 9 }),
            ("hls/playlist.m3u8", "application/vnd.apple.mpegurl", fileId.ToString(), new byte[] { 1, 2, 3 })
        ]);
    }

    [Fact]
    public void AddSharedKernelServices_ShouldResolveBothStorageInterfacesToSameObjectStorageService()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<SharedKernelDbContext>(o => o.UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=Unused;Trusted_Connection=True;"));
        services.AddSingleton(_s3Mock.Object);
        services.AddSingleton(Options.Create(new ObjectStorageConfig { BucketName = "b", ServiceUrl = "http://localhost:9000" }));
        services.AddSharedKernelServices();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var objectStorage = scope.ServiceProvider.GetRequiredService<IObjectStorageService>();
        var fileTransfer = scope.ServiceProvider.GetRequiredService<IFileTransferService>();

        objectStorage.Should().BeOfType<ObjectStorageService>();
        fileTransfer.Should().BeSameAs(objectStorage);
    }

    [Fact]
    public void GetPublicUrl_ShouldFormatUrl_WithPublicBaseUrlOrServiceUrlFallback()
    {
        BuildService().GetPublicUrl("/covers/1.webp")
            .Should().Be("https://cdn.soundwave.local/assets/covers/1.webp");

        var fallbackService = BuildService(new ObjectStorageConfig
        {
            BucketName = "media",
            ServiceUrl = "http://localhost:9000/",
            PublicBaseUrl = string.Empty
        });

        fallbackService.GetPublicUrl("covers/1.webp")
            .Should().Be("http://localhost:9000/media/covers/1.webp");
    }

    /// <summary>
    /// Removes the temporary test directory.
    /// </summary>
    public void Dispose() => _tempDirectory.Delete(recursive: true);

    #endregion

    #region Private Methods

    /// <summary>
    /// Builds an <see cref="ObjectStorageService"/> backed by the S3 mock.
    /// </summary>
    private ObjectStorageService BuildService(ObjectStorageConfig? config = null)
        => new(
            _s3Mock.Object,
            Options.Create(config ?? new ObjectStorageConfig
            {
                BucketName = "soundwave-bucket",
                ServiceUrl = "http://localhost:9000",
                PublicBaseUrl = "https://cdn.soundwave.local/assets/"
            }),
            Mock.Of<ILogger<ObjectStorageService>>());

    /// <summary>
    /// Stream that fails if read, used to prove pre-download size checks skip reading the body.
    /// </summary>
    private sealed class ThrowingReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Stream should not be read.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Stream should not be read.");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    #endregion
}
