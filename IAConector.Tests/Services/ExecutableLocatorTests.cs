using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class ExecutableLocatorTests : IDisposable {

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-locator-tests", Guid.NewGuid().ToString("N"));
    private readonly string _first;
    private readonly string _second;

    public ExecutableLocatorTests() {
        _first = Directory.CreateDirectory(Path.Combine(_dir, "first")).FullName;
        _second = Directory.CreateDirectory(Path.Combine(_dir, "second")).FullName;
    }

    public void Dispose() {
        try {
            Directory.Delete(_dir, recursive: true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Fact]
    public void Windows_tries_the_pathext_extensions_in_path_order() {
        Touch(_second, "herdr.exe");

        ExecutableLocator.Find("herdr", $"{_first};\"{_second}\"", isWindows: true, ".COM;.EXE;.CMD")
            .Should().Be(Path.Combine(_second, "herdr.exe"));
    }

    [Fact]
    public void First_directory_in_path_wins() {
        Touch(_first, "claude.cmd");
        Touch(_second, "claude.exe");

        var found = ExecutableLocator.Find("claude", $"{_first};{_second}", isWindows: true, ".EXE;.CMD");

        found.Should().Be(Path.Combine(_first, "claude.cmd"));
        ExecutableLocator.IsWindowsScriptShim(found!).Should().BeTrue();
        ExecutableLocator.IsWindowsScriptShim(Path.Combine(_second, "claude.exe")).Should().BeFalse();
    }

    [Fact]
    public void Missing_program_or_empty_path_gives_null() {
        ExecutableLocator.Find("herdr", $"{_first};{_second}", isWindows: true, null).Should().BeNull();
        ExecutableLocator.Find("herdr", null, isWindows: true, null).Should().BeNull();
    }

    [Fact]
    public void Unix_needs_the_exact_name_with_the_execute_bit() {
        if(OperatingSystem.IsWindows()) {
            return;
        }

        var notExecutable = Touch(_first, "herdr");
        File.SetUnixFileMode(notExecutable, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var executable = Touch(_second, "herdr");
        File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        ExecutableLocator.Find("herdr", $"{_first}:{_second}", isWindows: false, null).Should().Be(executable);
    }

    private static string Touch(string folder, string name) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, string.Empty);
        return path;
    }
}
