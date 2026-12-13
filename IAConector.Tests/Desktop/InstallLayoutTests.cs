using AwesomeAssertions;
using IAConector.Abstractions.Hosting;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Services;
using IAConector.Desktop.Services.Updates;

namespace IAConector.Tests.Desktop;

public sealed class InstallLayoutTests : IDisposable {

    private const string _localAppData = @"C:\Users\ana\AppData\Local";
    private const string _roamingAppData = @"C:\Users\ana\AppData\Roaming";
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "iaconector-tests", "install-layout", Guid.NewGuid().ToString("N"));

    public void Dispose() {
        if(Directory.Exists(_temp)) {
            Directory.Delete(_temp, true);
        }
    }

    [Fact]
    public void The_velopack_root_is_a_sibling_of_the_data_folder_and_never_contains_user_data() {
        var root = InstallLayout.DefaultRoot(_localAppData);
        var locations = DefaultLocations(_localAppData, _roamingAppData);

        root.Should().Be(@"C:\Users\ana\AppData\Local\IAConectorApp");
        InstallLayout.ProtectedFolders(locations).Should().BeEquivalentTo(
            @"C:\Users\ana\AppData\Local\IAConector", @"C:\Users\ana\AppData\Roaming\IAConector", @"C:\Users\ana\AppData\Local\IAConector\logs");
        InstallLayout.FoldersAtRisk(root, locations).Should().BeEmpty();
        InstallLayout.IsInside(locations.DatabaseFile, root).Should().BeFalse();
        InstallLayout.IsInside(locations.UserConfigFile, root).Should().BeFalse();
        InstallLayout.IsInside(InstallLayout.BotExecutable(root), root).Should().BeTrue();
    }

    [Fact]
    public void The_real_default_folders_of_this_user_stay_outside_the_install_root() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = InstallLayout.DefaultRoot(localAppData);

        InstallLayout.Overlaps(root, BotDataPaths.DefaultDirectory()).Should().BeFalse();
        InstallLayout.Overlaps(root, Path.GetDirectoryName(AppLogFile.DefaultPath())!).Should().BeFalse();
        InstallLayout.Overlaps(root, Path.GetDirectoryName(SingleInstanceLock.ResolvePath(null))!).Should().BeFalse();
        InstallLayout.PackId.Should().NotBe(BotDataPaths.FolderName);
    }

    [Theory]
    [InlineData(@"C:\x\IAConector", @"C:\x\IAConectorApp", false)]
    [InlineData(@"C:\x\IAConectorApp", @"C:\x\IAConector", false)]
    [InlineData(@"C:\x\IAConector", @"C:\x\IAConector", true)]
    [InlineData(@"C:\x\IAConector\", @"c:\X\iaconector", true)]
    [InlineData(@"C:\x", @"C:\x\IAConector", true)]
    [InlineData(@"C:\x\IAConector\app", @"C:\x\IAConector", true)]
    public void Overlap_respects_folder_boundaries(string first, string second, bool expected) {
        InstallLayout.Overlaps(first, second).Should().Be(expected);
    }

    [Fact]
    public void An_install_root_chosen_over_the_data_folder_is_reported_as_a_risk() {
        var locations = DefaultLocations(_localAppData, _roamingAppData);

        InstallLayout.FoldersAtRisk(@"C:\Users\ana\AppData\Local\IAConector", locations).Should().Contain(@"C:\Users\ana\AppData\Local\IAConector");
        InstallLayout.FoldersAtRisk(_localAppData, locations).Should().HaveCount(2);
    }

    [Fact]
    public void Autostart_registered_from_the_installed_app_points_to_the_stable_current_folder() {
        var root = Path.Combine(_temp, InstallLayout.PackId);
        var content = InstallLayout.ContentDirectory(root);
        Directory.CreateDirectory(content);
        File.WriteAllText(Path.Combine(content, BotExecutable.FileName), string.Empty);

        var found = BotExecutable.Find(content);
        var xml = AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(found!, @"C:\Windows\System32", "S-1-5-21-1", new DateTime(2026, 12, 13)));

        found.Should().Be(InstallLayout.BotExecutable(root));
        Path.GetRelativePath(root, found!).Should().Be(Path.Combine("current", BotExecutable.FileName));
        xml.Should().Contain($"<Arguments>--headless &quot;{found}&quot; run --supervised</Arguments>");
        xml.Should().Contain($"<WorkingDirectory>{content}</WorkingDirectory>");
        xml.Should().NotContain("app-").And.NotContain(@"\packages\");
    }

    [Fact]
    public void The_package_script_uses_the_same_pack_id_and_main_executable() {
        var script = File.ReadAllText(Path.Combine(RepositoryRoot(), "scripts", "package", "package-windows.ps1"));

        script.Should().Contain($"'{InstallLayout.PackId}'").And.Contain($"'{InstallLayout.MainExecutable}'").And.Contain($"'{InstallLayout.Title}'")
            .And.Contain("--packId").And.Contain("--mainExe").And.Contain("--packTitle");
    }

    [Fact]
    public void The_launcher_stub_named_after_the_title_is_never_mistaken_for_the_bot_process() {
        var stub = InstallLayout.Title + ".exe";

        Path.GetFileNameWithoutExtension(stub).Should().NotBeEquivalentTo(BotServiceControl.BotProcessName);
        Path.GetFileNameWithoutExtension(InstallLayout.MainExecutable).Should().NotBeEquivalentTo(BotServiceControl.BotProcessName);
    }

    [Fact]
    public void The_update_feed_defaults_to_a_folder_in_the_user_profile_and_accepts_a_configured_path() {
        UpdateFeed.Resolve(null, @"C:\Users\ana").Should().Be(@"C:\Users\ana\IAConector-actualizaciones");
        UpdateFeed.Resolve("  ", @"C:\Users\ana").Should().Be(@"C:\Users\ana\IAConector-actualizaciones");
        UpdateFeed.Resolve(@"""D:\releases\iaconector""", @"C:\Users\ana").Should().Be(@"D:\releases\iaconector");
        UpdateFeed.Resolve(@"~\feed", @"C:\Users\ana").Should().Be(@"C:\Users\ana\feed");
    }

    [Fact]
    public void Uninstall_removes_the_autostart_task_only_when_it_runs_this_installation() {
        var root = @"C:\Users\ana\AppData\Local\IAConectorApp";
        var host = new ServiceHost(UserConfigPlatform.Windows, @"C:\Windows\System32", InstallLayout.BotExecutable(root), string.Empty);
        var request = new AutostartRequest(host, "S-1", DateTime.Now, string.Empty, @"C:\temp\task.xml", 10, 20);
        var ours = AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(InstallLayout.BotExecutable(root), host.SystemDirectory, "S-1", DateTime.Now));
        var zip = AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(@"C:\Users\ana\AppData\Local\Programs\IAConector\iaconector.exe", host.SystemDirectory, "S-1", DateTime.Now));

        UninstallCleanupPlanner.Plan(request, ours, root).Select(s => s.Description).Should().Equal("Borro la tarea IAConector-app", "Termino el supervisor (PID 20); el bot sigue corriendo");
        UninstallCleanupPlanner.Plan(request, zip, root).Should().BeEmpty();
        UninstallCleanupPlanner.Plan(request, null, root).Should().BeEmpty();
        UninstallCleanupPlanner.Plan(request with { CustomInstanceLock = @"C:\prueba\iaconector.lock" }, ours, root).Should().BeEmpty();
    }

    [Fact]
    public void Uninstall_recognizes_the_task_when_the_user_folder_needs_xml_escaping() {
        var root = @"C:\Users\O'Brien & Co\AppData\Local\IAConectorApp";
        var xml = AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(InstallLayout.BotExecutable(root), @"C:\Windows\System32", "S-1", DateTime.Now));

        UninstallCleanupPlanner.PointsInto(xml, root).Should().BeTrue();
    }

    private static BotLocations DefaultLocations(string localAppData, string roamingAppData) {
        var data = Path.Combine(localAppData, BotDataPaths.FolderName);
        return new BotLocations(
            Path.Combine(roamingAppData, "IAConector", "config.json"),
            Path.Combine(data, "logs", "iaconector.log"),
            Path.Combine(data, BotDataPaths.DatabaseFileName),
            Path.Combine(data, "iaconector.lock"),
            new LocalControlOptions());
    }

    private static string RepositoryRoot() {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while(directory is not null && !File.Exists(Path.Combine(directory.FullName, "IAConector.sln"))) {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("IAConector.sln not found above the test output folder.");
    }
}