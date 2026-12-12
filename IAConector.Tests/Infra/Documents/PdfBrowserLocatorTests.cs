using AwesomeAssertions;
using IAConector.Infra.Documents.Pdf;

namespace IAConector.Tests.Infra.Documents;

public class PdfBrowserLocatorTests {

    private static readonly Dictionary<string, string?> _windowsEnvironment = new() {
        ["ProgramFiles(x86)"] = @"C:\Program Files (x86)",
        ["ProgramFiles"] = @"C:\Program Files",
        ["LOCALAPPDATA"] = @"C:\Users\dev\AppData\Local",
        ["PATH"] = @"relativo;C:\Tools"
    };

    [Fact]
    public void On_windows_edge_wins_over_chrome() {
        var installed = new HashSet<string> { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" };

        Find(null, PdfPlatform.Windows, installed, _windowsEnvironment).Should().Be(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe");
    }

    [Fact]
    public void On_windows_a_per_user_chrome_or_one_on_the_path_is_found() {
        Find(null, PdfPlatform.Windows, [@"C:\Users\dev\AppData\Local\Google\Chrome\Application\chrome.exe"], _windowsEnvironment)
            .Should().Be(@"C:\Users\dev\AppData\Local\Google\Chrome\Application\chrome.exe");
        Find(null, PdfPlatform.Windows, [@"C:\Tools\chrome.exe", @"relativo\chrome.exe"], _windowsEnvironment).Should().Be(@"C:\Tools\chrome.exe");
    }

    [Fact]
    public void On_macos_the_app_bundles_are_checked_including_the_user_applications() {
        var environment = new Dictionary<string, string?> { ["HOME"] = "/Users/dev" };

        Find(null, PdfPlatform.MacOs, ["/Users/dev/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"], environment)
            .Should().Be("/Users/dev/Applications/Google Chrome.app/Contents/MacOS/Google Chrome");
    }

    [Fact]
    public void On_linux_the_browser_comes_from_absolute_path_entries_only() {
        var environment = new Dictionary<string, string?> { ["PATH"] = "bin:/usr/local/bin:/usr/bin" };

        Find(null, PdfPlatform.Linux, ["/usr/bin/chromium", "bin/google-chrome"], environment).Should().Be("/usr/bin/chromium");
    }

    [Fact]
    public void A_configured_path_is_used_only_if_it_is_absolute_and_exists() {
        Find(@"""C:\Apps\chrome.exe""", PdfPlatform.Windows, [@"C:\Apps\chrome.exe"], _windowsEnvironment).Should().Be(@"C:\Apps\chrome.exe");
        Find("chrome.exe", PdfPlatform.Windows, ["chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe"], _windowsEnvironment).Should().BeNull();
        Find(@"C:\Apps\falta.exe", PdfPlatform.Windows, [@"C:\Program Files\Google\Chrome\Application\chrome.exe"], _windowsEnvironment).Should().BeNull();
    }

    [Fact]
    public void Nothing_installed_means_no_browser() {
        Find(null, PdfPlatform.Windows, [], _windowsEnvironment).Should().BeNull();
        Find(null, PdfPlatform.Linux, [], new Dictionary<string, string?>()).Should().BeNull();
    }

    private static string? Find(string? configured, PdfPlatform platform, IReadOnlyCollection<string> installed, IReadOnlyDictionary<string, string?> environment) {
        return PdfBrowserLocator.Find(configured, platform, installed.Contains, name => environment.GetValueOrDefault(name));
    }
}
