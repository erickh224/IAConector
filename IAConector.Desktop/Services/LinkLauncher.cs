using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;

namespace IAConector.Desktop.Services;

public interface ILinkLauncher {
    string? Open(string url);

    Task<string?> CopyAsync(string text);
}

internal sealed class LinkLauncher : ILinkLauncher {

    public string? Open(string url) {
        if(!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) {
            return "Ese enlace no es válido.";
        }

        var info = OperatingSystem.IsWindows() ? new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }
            : OperatingSystem.IsMacOS() ? new ProcessStartInfo("open", [uri.AbsoluteUri])
            : new ProcessStartInfo("xdg-open", [uri.AbsoluteUri]);
        try {
            using var process = Process.Start(info);
            return null;
        } catch(Win32Exception ex) {
            return $"No pude abrir el navegador: {ex.Message}";
        }
    }

    public async Task<string?> CopyAsync(string text) {
        var window = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if(window?.Clipboard is not { } clipboard) {
            return "No pude usar el portapapeles.";
        }

        await clipboard.SetTextAsync(text);
        return null;
    }
}
