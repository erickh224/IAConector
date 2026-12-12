using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AppContentRootTests : IDisposable {

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-contentroot-tests", Guid.NewGuid().ToString("N"));
    private readonly string _current;
    private readonly string _executable;

    public AppContentRootTests() {
        _current = Directory.CreateDirectory(Path.Combine(_dir, "current")).FullName;
        _executable = Directory.CreateDirectory(Path.Combine(_dir, "app")).FullName;
    }

    public void Dispose() {
        try {
            Directory.Delete(_dir, recursive: true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    public void Current_folder_with_appsettings_is_kept(string fileName) {
        File.WriteAllText(Path.Combine(_current, fileName), "{}");

        AppContentRoot.Resolve(_current, _executable).Should().Be(_current);
    }

    [Fact]
    public void Installed_executable_launched_from_another_folder_reads_its_own_appsettings() {
        AppContentRoot.Resolve(_current, _executable).Should().Be(_executable);
        AppContentRoot.Resolve(Path.Combine(_dir, "no-existe"), _executable).Should().Be(_executable);
    }

    [Fact]
    public void Appsettings_of_another_project_in_the_current_folder_do_not_replace_the_installed_ones() {
        File.WriteAllText(Path.Combine(_executable, "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(_current, "appsettings.json"), "{}");

        AppContentRoot.Resolve(_current, _executable).Should().Be(_executable);
    }

    [Fact]
    public void Dotnet_run_from_the_project_folder_reads_the_project_appsettings() {
        File.WriteAllText(Path.Combine(_executable, "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(_current, "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(_current, "IAConector.Worker.csproj"), "<Project />");

        AppContentRoot.Resolve(_current, _executable).Should().Be(_current);
    }
}
