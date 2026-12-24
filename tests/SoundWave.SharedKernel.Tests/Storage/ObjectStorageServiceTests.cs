using Amazon.S3;
using Amazon.S3.Model;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SoundWave.SharedKernel.Storage;
using System.Net;
using SoundWave.SharedKernel.Storage.Configs;

namespace SoundWave.SharedKernel.Tests.Storage;

public class ObjectStorageServiceTests
{
    private readonly Mock<IAmazonS3> _s3Mock = new();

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
}
