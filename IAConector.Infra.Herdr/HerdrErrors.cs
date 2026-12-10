using System.Text.Json;
using IAConector.Abstractions.Herdr;

namespace IAConector.Infra.Herdr;

/// <summary>
/// Traduce las fallas de herdr a mensajes cortos en español. herdr deja sus errores como una línea JSON
/// ({"error":{"code","message"}}) en stderr y sale con código 1; los errores de sintaxis del CLI salen con código 2 y
/// texto plano. Del texto libre se muestra solo la primera línea, recortada.
/// </summary>
internal static class HerdrErrors {

    private const int MaxDetailChars = 200;

    public static HerdrException NotInstalled(string executablePath, Exception innerException) {
        return new HerdrException(HerdrErrorKind.NotInstalled, $"no se encontró herdr en '{executablePath}'", innerException);
    }

    public static HerdrException Timeout(int seconds) {
        return new HerdrException(HerdrErrorKind.Timeout, $"herdr no respondió en {seconds} s");
    }

    public static HerdrException InvalidResponse(Exception? innerException = null) {
        return new HerdrException(HerdrErrorKind.InvalidResponse, "herdr devolvió una respuesta que no se pudo leer", innerException);
    }

    public static HerdrException FromExit(int exitCode, string stderr, string stdout) {
        if(TryFindErrorLine(stderr, out var code, out var message) || TryFindErrorLine(stdout, out code, out message)) {
            return FromCode(code, message);
        }

        var detail = FirstLine(stderr);
        if(detail.Length == 0) {
            detail = FirstLine(stdout);
        }

        if(detail.Contains("no herdr server is running", StringComparison.OrdinalIgnoreCase)) {
            return FromCode("server_not_running", detail);
        }

        return detail.Length == 0
            ? new HerdrException(HerdrErrorKind.Failed, $"error de herdr: terminó con código {exitCode}")
            : new HerdrException(HerdrErrorKind.Failed, $"error de herdr: {detail}");
    }

    public static HerdrException? FromErrorElement(JsonElement root) {
        return TryReadError(root, out var code, out var message) ? FromCode(code, message) : null;
    }

    private static HerdrException FromCode(string code, string message) {
        return code switch {
            "server_not_running" => new HerdrException(HerdrErrorKind.NotRunning, "herdr no está corriendo"),
            "pane_not_found" or "agent_not_found" or "terminal_not_found" => new HerdrException(HerdrErrorKind.PaneNotFound, "el panel ya no existe"),
            "tab_not_found" => new HerdrException(HerdrErrorKind.TabNotFound, "la pestaña ya no existe"),
            "workspace_not_found" => new HerdrException(HerdrErrorKind.WorkspaceNotFound, "el workspace ya no existe"),
            _ => new HerdrException(HerdrErrorKind.Failed, $"error de herdr: {Describe(message, code)}")
        };
    }

    private static string Describe(string message, string code) {
        var detail = FirstLine(message);
        if(detail.Length > 0) {
            return detail;
        }

        return code.Length > 0 ? Shorten(code) : "sin detalle";
    }

    private static bool TryFindErrorLine(string output, out string code, out string message) {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach(var line in lines.Reverse()) {
            if(!line.StartsWith('{')) {
                continue;
            }

            try {
                using var document = JsonDocument.Parse(line);
                if(TryReadError(document.RootElement, out code, out message)) {
                    return true;
                }
            } catch(JsonException) {
            }
        }

        code = string.Empty;
        message = string.Empty;
        return false;
    }

    private static bool TryReadError(JsonElement root, out string code, out string message) {
        code = string.Empty;
        message = string.Empty;
        if(root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error)) {
            return false;
        }

        if(error.ValueKind == JsonValueKind.String) {
            message = error.GetString() ?? string.Empty;
            return true;
        }

        if(error.ValueKind != JsonValueKind.Object) {
            return false;
        }

        code = error.TryGetProperty("code", out var codeValue) && codeValue.ValueKind == JsonValueKind.String ? codeValue.GetString() ?? string.Empty : string.Empty;
        message = error.TryGetProperty("message", out var messageValue) && messageValue.ValueKind == JsonValueKind.String ? messageValue.GetString() ?? string.Empty : string.Empty;
        return true;
    }

    private static string FirstLine(string text) {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        return Shorten(line);
    }

    private static string Shorten(string text) {
        return text.Length > MaxDetailChars ? $"{text[..(MaxDetailChars - 1)].TrimEnd()}…" : text;
    }
}
