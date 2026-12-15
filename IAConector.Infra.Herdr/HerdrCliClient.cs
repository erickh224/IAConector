using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using IAConector.Infra.Herdr.Options;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Herdr;

internal sealed partial class HerdrCliClient : IHerdrClient {

    private const int _agentStartTimeoutSeconds = 75;
    private const int _maxLoggedStderrChars = 1000;

    private readonly IOptionsMonitor<HerdrClientOptions> _options;
    private readonly IHerdrProcessRunner _processRunner;
    private readonly ILogger<HerdrCliClient> _logger;

    public HerdrCliClient(IOptionsMonitor<HerdrClientOptions> options, IHerdrProcessRunner processRunner, ILogger<HerdrCliClient> logger) {
        _options = options;
        _processRunner = processRunner;
        _logger = logger;
    }

    public async Task<IReadOnlyList<HerdrAgent>> ListAgentsAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["agent", "list"], cancellationToken);
        return HerdrAgentListParser.Parse(output);
    }

    public Task<string> ReadAsync(string paneId, int lines, HerdrReadSource source, CancellationToken cancellationToken = default) {
        var sourceArgument = source == HerdrReadSource.Visible ? "visible" : "recent-unwrapped";
        return RunAsync(
            ["agent", "read", paneId, "--source", sourceArgument, "--lines", lines.ToString(CultureInfo.InvariantCulture), "--format", "text"],
            cancellationToken);
    }

    public async Task<IReadOnlyList<HerdrTab>> ListTabsAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["tab", "list"], cancellationToken);
        return HerdrAgentListParser.ParseTabs(output);
    }

    public async Task<IReadOnlyList<HerdrPane>> ListPanesAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["pane", "list"], cancellationToken);
        return HerdrAgentListParser.ParsePanes(output);
    }

    public async Task<IReadOnlyList<HerdrWorkspace>> ListWorkspacesAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["workspace", "list"], cancellationToken);
        return HerdrAgentListParser.ParseWorkspaces(output);
    }

    public async Task PromptAsync(string paneId, string text, CancellationToken cancellationToken = default) {
        var multiLine = PromptLineBreak().Replace(text, "\n");
        var printable = PromptControl().Replace(multiLine, string.Empty).Trim();
        if(!printable.Any(c => !char.IsWhiteSpace(c))) {
            throw new InvalidOperationException("La instrucción no tiene texto que se pueda escribir.");
        }

        var safeText = printable.StartsWith('-') ? $"Instrucción: {printable}" : printable;
        await RunAsync(["agent", "prompt", paneId, safeText], cancellationToken);
    }

    public async Task SendKeysAsync(string paneId, IReadOnlyList<string> keys, CancellationToken cancellationToken = default) {
        await RunAsync(["agent", "send-keys", paneId, .. keys], cancellationToken);
    }

    public async Task TypeWithoutSubmittingAsync(string paneId, string text, CancellationToken cancellationToken = default) {
        var singleLine = LineBreak().Replace(text, " ").Replace('\t', ' ');
        var printable = TerminalControl().Replace(singleLine, string.Empty);
        if(string.IsNullOrWhiteSpace(printable)) {
            throw new ArgumentException("No hay texto para escribir en el panel.", nameof(text));
        }

        await RunAsync(["pane", "send-text", paneId, printable], cancellationToken);
    }

    public async Task<string> CreateTabAsync(string workspaceId, string cwd, string label, CancellationToken cancellationToken = default) {
        string[] workspace = string.IsNullOrWhiteSpace(workspaceId) ? [] : ["--workspace", workspaceId];
        var output = await RunAsync(["tab", "create", .. workspace, "--cwd", cwd, "--label", label, "--no-focus"], cancellationToken);
        return HerdrAgentListParser.ParseCreatedRootPaneId(output);
    }

    public async Task StartAgentAsync(string paneId, string name, CancellationToken cancellationToken = default) {
        await RunAsync(["agent", "start", name, "--kind", "claude", "--pane", paneId, "--timeout", "60000"], cancellationToken, _agentStartTimeoutSeconds);
    }

    public async Task CloseTabAsync(string tabId, CancellationToken cancellationToken = default) {
        await RunAsync(["tab", "close", tabId], cancellationToken);
    }

    private async Task<string> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken, int? timeoutSeconds = null) {
        var options = _options.CurrentValue;
        var effectiveTimeout = timeoutSeconds ?? options.TimeoutSeconds;
        HerdrProcessResult result;
        try {
            result = await _processRunner.RunAsync(options.ExecutablePath, arguments, TimeSpan.FromSeconds(effectiveTimeout), cancellationToken);
        } catch(Win32Exception ex) {
            throw HerdrErrors.NotInstalled(options.ExecutablePath, ex);
        } catch(TimeoutException) {
            throw HerdrErrors.Timeout(effectiveTimeout);
        }

        if(result.ExitCode != 0) {
            var error = HerdrErrors.FromExit(result.ExitCode, result.Stderr, result.Stdout);
            _logger.LogDebug(
                "herdr {Command} terminó con código {ExitCode} ({Error}): {Stderr}",
                string.Join(' ', arguments.Take(2)), result.ExitCode, error.Message, Truncate(result.Stderr.Trim(), _maxLoggedStderrChars));
            throw error;
        }

        return result.Stdout;
    }

    [GeneratedRegex(@"[ \t]*(\r\n|\r|\n|\u0085|\u2028|\u2029)\s*")]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"[\u0000-\u001F\u007F-\u009F]")]
    private static partial Regex TerminalControl();

    [GeneratedRegex(@"\r\n|\r|\u0085|\u2028|\u2029")]
    private static partial Regex PromptLineBreak();

    [GeneratedRegex(@"[\u0000-\u0008\u000B-\u001F\u007F-\u009F]")]
    private static partial Regex PromptControl();

    private static string Truncate(string text, int maxChars) {
        return text.Length > maxChars ? text[..maxChars] : text;
    }
}
