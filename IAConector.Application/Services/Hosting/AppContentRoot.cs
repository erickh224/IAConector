namespace IAConector.Application.Services.Hosting;

public static class AppContentRoot {

    private const string BaseAppSettingsFile = "appsettings.json";

    private const string ProjectFile = "IAConector.Worker.csproj";

    public static string Resolve(string currentDirectory, string executableDirectory) {
        try {
            if(Directory.Exists(currentDirectory) && File.Exists(Path.Combine(currentDirectory, ProjectFile))) {
                return currentDirectory;
            }

            if(File.Exists(Path.Combine(executableDirectory, BaseAppSettingsFile))) {
                return executableDirectory;
            }

            return Directory.Exists(currentDirectory) && Directory.EnumerateFiles(currentDirectory, "appsettings*.json").Any()
                ? currentDirectory
                : executableDirectory;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return executableDirectory;
        }
    }
}
