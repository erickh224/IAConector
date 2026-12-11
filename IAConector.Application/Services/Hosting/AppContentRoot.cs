namespace IAConector.Application.Services.Hosting;

/// <summary>
/// Carpeta desde la que se leen los appsettings. Con <c>dotnet run</c> o el supervisor, la carpeta actual los tiene y se
/// usa esa, como siempre. El ejecutable instalado se lanza desde cualquier carpeta (un acceso en el PATH, launchd,
/// systemd): si la carpeta actual no tiene appsettings, se usa la del ejecutable.
/// </summary>
public static class AppContentRoot {

    public static string Resolve(string currentDirectory, string executableDirectory) {
        try {
            return Directory.Exists(currentDirectory) && Directory.EnumerateFiles(currentDirectory, "appsettings*.json").Any()
                ? currentDirectory
                : executableDirectory;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return executableDirectory;
        }
    }
}
