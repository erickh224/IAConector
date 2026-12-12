using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AppLogFileTests : IDisposable {

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-log-tests", Guid.NewGuid().ToString("N"));

    private string LogPath => Path.Combine(_dir, AppLogFile.FileName);

    public void Dispose() {
        if(Directory.Exists(_dir)) {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void The_latest_file_is_the_last_one_written_among_the_rolled_ones() {
        Directory.CreateDirectory(_dir);
        Write(AppLogFile.FileName, DateTime.UtcNow.AddMinutes(-10));
        Write("iaconector_002.log", DateTime.UtcNow);
        Write("iaconector_001.log", DateTime.UtcNow.AddMinutes(-5));
        Write("iaconector-app.log", DateTime.UtcNow.AddMinutes(5));

        AppLogFile.Latest(LogPath).Should().Be(Path.Combine(_dir, "iaconector_002.log"));
    }

    [Fact]
    public void Without_a_log_folder_there_is_no_latest_file() {
        AppLogFile.Latest(LogPath).Should().BeNull();
    }

    [Fact]
    public void Tail_reads_the_last_lines_while_the_file_is_open_for_writing() {
        Directory.CreateDirectory(_dir);
        using var writer = new StreamWriter(new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.Read));
        for(var i = 1; i <= 30; i++) {
            writer.WriteLine($"línea {i}");
        }

        writer.Flush();

        AppLogFile.Tail(LogPath, 3).Should().Equal("línea 28", "línea 29", "línea 30");
    }

    [Fact]
    public void The_log_folder_is_created_before_the_first_line() {
        AppLogFile.PrepareDirectory(LogPath);

        Directory.Exists(_dir).Should().BeTrue();
    }

    // En Windows la carpeta local del usuario ya es privada por ACL; en macOS y Linux la deja así PrepareDirectory.
    [Fact]
    public void On_unix_the_log_folder_is_private_to_the_owner_even_if_it_already_existed() {
        if(OperatingSystem.IsWindows()) {
            return;
        }
        Directory.CreateDirectory(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

        AppLogFile.PrepareDirectory(LogPath);

        File.GetUnixFileMode(_dir).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private void Write(string name, DateTime lastWrite) {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, name);
        File.SetLastWriteTimeUtc(path, lastWrite);
    }
}
