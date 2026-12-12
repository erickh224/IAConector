using AwesomeAssertions;
using IAConector.Abstractions.Documents;
using IAConector.Infra.Documents.Options;
using IAConector.Infra.Documents.Pdf;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Infra.Documents;

public class HeadlessBrowserPdfRendererTests {

    [Fact]
    public void The_browser_runs_headless_without_extensions_or_background_traffic_in_its_own_profile() {
        var work = Path.Combine(Path.GetTempPath(), "iaconector-pdf-x");

        var arguments = HeadlessBrowserPdfRenderer.BrowserArguments(work, Path.Combine(work, "page.html"), Path.Combine(work, "page.pdf"));

        arguments.Should().Contain(["--headless=new", "--disable-extensions", "--disable-background-networking", "--disable-sync"]);
        arguments.Should().Contain($"--user-data-dir={Path.Combine(work, "profile")}").And.Contain($"--print-to-pdf={Path.Combine(work, "page.pdf")}");
        arguments.Should().NotContain(a => a.Contains("no-sandbox") || a.Contains("allow-file-access") || a.Contains("remote-debugging"));
        arguments[^1].Should().StartWith("file:///").And.EndWith("page.html");
    }

    [Fact]
    public async Task A_configured_browser_that_does_not_exist_is_reported_without_running_anything() {
        var options = Mock.Of<IOptionsMonitor<PdfOptions>>(m => m.CurrentValue == new PdfOptions { BrowserPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.exe") });
        var sut = new HeadlessBrowserPdfRenderer(options, NullLogger<HeadlessBrowserPdfRenderer>.Instance);

        sut.IsAvailable.Should().BeFalse();
        var act = () => sut.RenderAsync(new MarkdownPdfRequest("hola", "t", string.Empty));

        (await act.Should().ThrowAsync<PdfRenderingException>()).WithMessage("*Pdf:BrowserPath*");
    }
}
