using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace IAConector.Desktop.Controls;

internal static class ClipboardText {

    public static async Task<bool> CopyAsync(Control source, string? text) {
        if(string.IsNullOrEmpty(text) || TopLevel.GetTopLevel(source)?.Clipboard is not { } clipboard) {
            return false;
        }

        await clipboard.SetTextAsync(text);
        return true;
    }

    public static async Task<string?> ReadAsync(Control source) {
        return TopLevel.GetTopLevel(source)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
    }
}
