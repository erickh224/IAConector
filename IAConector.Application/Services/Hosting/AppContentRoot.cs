namespace IAConector.Application.Services.Hosting;

/// <summary>
/// Carpeta desde la que se leen los appsettings. El ejecutable instalado se lanza desde cualquier carpeta (un acceso en
/// el PATH, launchd, systemd), y esa carpeta puede ser otro proyecto con sus propios appsettings: si la carpeta del
/// ejecutable tiene appsettings.json, se usa esa. Con <c>dotnet run</c> desde la carpeta del proyecto se usa la del
/// proyecto, como siempre; y si el ejecutable no trae appsettings.json, la carpeta actual.
/// </summary>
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
