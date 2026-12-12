using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Modules.HerdrSessions;

public sealed class ClaudeTranscriptLocatorTests : IDisposable {

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-locator-{Guid.NewGuid():N}");
    private readonly string _file;
    private readonly RecordingLogger _logger = new();
    private Exception? _listFailure = new UnauthorizedAccessException("Acceso denegado.");

    public ClaudeTranscriptLocatorTests() {
        Directory.CreateDirectory(Path.Combine(_root, "C--repo"));
        _file = Path.Combine(_root, "C--repo", "sess-1.jsonl");
        File.WriteAllText(_file, string.Empty);
    }

    public void Dispose() {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void FindPath_returns_null_when_the_projects_folder_cannot_be_listed() {
        Exception? reported = null;

        var found = ClaudeTranscript.FindPath(_root, "sess-1", ex => reported = ex, _ => Failing(new IOException("La carpeta ya no existe.")));

        found.Should().BeNull();
        reported.Should().BeOfType<IOException>();
    }

    [Fact]
    public void FindPath_returns_null_when_listing_fails_midway() {
        var found = ClaudeTranscript.FindPath(_root, "sess-1", listProjects: _ => FailingAfter(Path.Combine(_root, "otro"), new UnauthorizedAccessException("Acceso denegado.")));

        found.Should().BeNull();
    }

    [Fact]
    public void An_unreadable_projects_folder_is_logged_once_and_its_recovery_once() {
        var locator = CreateLocator();

        locator.Find("sess-1").Should().BeNull();
        locator.Find("sess-1").Should().BeNull();
        locator.Find("sess-1").Should().BeNull();
        _listFailure = null;
        locator.Find("sess-1").Should().Be(_file);
        locator.Find("sess-1").Should().Be(_file);

        _logger.Entries.Select(e => e.Level).Should().Equal(LogLevel.Warning, LogLevel.Information);
        _logger.Entries[0].Message.Should().Contain("Acceso denegado.");
    }

    private ClaudeTranscriptLocator CreateLocator() {
        var options = new StaticOptionsMonitor(new HerdrSessionsOptions { ClaudeProjectsPath = _root });
        return new ClaudeTranscriptLocator(options, _logger) {
            ListProjects = root => _listFailure is { } failure ? Failing(failure) : Directory.EnumerateDirectories(root)
        };
    }

    private static IEnumerable<string> Failing(Exception failure) {
        throw failure;
    }

    private static IEnumerable<string> FailingAfter(string first, Exception failure) {
        yield return first;
        throw failure;
    }

    private sealed class RecordingLogger : ILogger<ClaudeTranscriptLocator> {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class StaticOptionsMonitor(HerdrSessionsOptions value) : IOptionsMonitor<HerdrSessionsOptions> {
        public HerdrSessionsOptions CurrentValue => value;

        public HerdrSessionsOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<HerdrSessionsOptions, string?> listener) => null;
    }
}
