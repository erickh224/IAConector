namespace IAConector.Application.Services.Hosting;

public static class AppContentRoot {

    private const string _baseAppSettingsFile = "appsettings.json";

    private const string _projectFile = "IAConector.Worker.csproj";

    public static string Resolve(string currentDirectory, string executableDirectory) {
        try {
            if(Directory.Exists(currentDirectory) && File.Exists(Path.Combine(currentDirectory, _projectFile))) {
                return currentDirectory;
            }

            if(File.Exists(Path.Combine(executableDirectory, _baseAppSettingsFile))) {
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
