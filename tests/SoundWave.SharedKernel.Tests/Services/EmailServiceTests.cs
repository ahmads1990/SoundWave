using FluentAssertions;
using SoundWave.SharedKernel.Services;

namespace SoundWave.SharedKernel.Tests.Services;

public class EmailServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"soundwave-email-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    private string CreateTemplate(string name, string ext, string content)
    {
        var dir = Path.Combine(_tempRoot, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{name}.{ext}"), content);
        return _tempRoot;
    }

    [Fact]
    public async Task FetchEmailTemplate_ShouldHtmlEncodeValuesAndPreserveDollarSigns_WhenHtmlIsTrue()
    {
        CreateTemplate("Welcome", "html", "<p>Hi {{FullName}}, price {{Amount}}</p>");

        var result = await EmailService.FetchEmailTemplate(
            "Welcome",
            new Dictionary<string, string>
            {
                ["FullName"] = "<script>alert('xss')</script>",
                ["Amount"] = "$100"
            },
            _tempRoot,
            isHtml: true);

        result.Should().Contain("&lt;script&gt;alert(&#39;xss&#39;)&lt;/script&gt;");
        result.Should().NotContain("<script>");
        result.Should().Contain("$100");
    }

    [Fact]
    public async Task FetchEmailTemplate_ShouldKeepPlainValues_WhenHtmlIsFalse()
    {
        CreateTemplate("Welcome", "txt", "Hi {{FullName}}!");

        var result = await EmailService.FetchEmailTemplate(
            "Welcome",
            new Dictionary<string, string> { ["FullName"] = "Alice & Bob" },
            _tempRoot,
            isHtml: false);

        result.Should().Be("Hi Alice & Bob!");
    }

    [Fact]
    public async Task FetchEmailTemplate_ShouldThrowFileNotFoundException_WhenMissing()
    {
        var act = () => EmailService.FetchEmailTemplate("Missing", new Dictionary<string, string>(), _tempRoot);

        await act.Should().ThrowAsync<FileNotFoundException>();
    }
}
