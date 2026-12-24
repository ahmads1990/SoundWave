using FluentAssertions;
using SoundWave.SharedKernel.Storage;
using SoundWave.SharedKernel.Storage.Configs;
using System.Text.Json;

namespace SoundWave.SharedKernel.Tests.Storage;

/// <summary>
/// Checks which response values become full image URLs.
/// </summary>
public class StorageUrlJsonExtensionsTests
{
    #region Public Methods

    /// <summary>
    /// Only stored public image keys are expanded; full URLs, nulls and other text stay as they are.
    /// </summary>
    [Theory]
    [InlineData("public/images/covers/albums/abc", "http://localhost:9000/bucket/public/images/covers/albums/abc")]
    [InlineData("https://cdn.example.com/a.jpg", "https://cdn.example.com/a.jpg")]
    [InlineData("audio/raw/private.mp3", "audio/raw/private.mp3")]
    [InlineData(null, null)]
    public void UrlProperties_ShouldExpandOnlyPublicImageKeys(string? stored, string? expected)
    {
        var config = new ObjectStorageConfig { ServiceUrl = "http://localhost:9000/", BucketName = "bucket" };
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.WritePublicImageUrls(config.GetPublicUrl);

        var json = JsonSerializer.SerializeToElement(new { Items = new[] { new Sample(stored, "public/images/x") } }, options);

        var item = json.GetProperty("items")[0];
        item.GetProperty("coverImageUrl").GetString().Should().Be(expected);
        item.GetProperty("title").GetString().Should().Be("public/images/x");
    }

    #endregion

    /// <summary>
    /// Stand-in for a list item DTO.
    /// </summary>
    private sealed record Sample(string? CoverImageUrl, string Title);
}
