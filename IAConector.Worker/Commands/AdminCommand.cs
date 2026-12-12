using System.Globalization;
using System.Text;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Services.Hosting;
using IAConector.Domain.Tools;
using IAConector.Infra.LocalControl;
using IAConector.Worker.Hosting;

namespace IAConector.Worker.Commands;

internal static class AdminCommand {

    public const string Name = "admin";

    public const int Done = 0;
    public const int Refused = 1;
    public const int UsageError = 2;
    public const int BotUnavailable = 4;
    public const int PinProblem = 5;

    public const string AuditFileName = "admin-audit.log";

    private const string _resetFlag = "--reset";

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        var verb = args.Length > 1 ? args[1].ToLowerInvariant() : string.Empty;
        var operands = args.Skip(2).ToArray();
        if(verb is "" or "ayuda" or "-h" or "--help") {
            PrintUsage();
            return verb.Length == 0 ? UsageError : Done;
        }

        if(Parse(verb, operands) is not { } command) {
            PrintUsage();
            return UsageError;
        }

        LocalControlSettings settings;
        try {
            settings = LocalControlSettings.Read(ClientConfiguration.Load(UserConfigFile.ResolvePath()));
        } catch(ArgumentException ex) {
            Console.Error.WriteLine(ex.Message);
            return UsageError;
        }

        if(command.Verb == "pin" && command.Reset) {
            return ResetPin(settings);
        }

        try {
            await using var client = await LocalControlClient.ConnectAsync(settings.Endpoint);
            return await new AdminSession(client).RunAsync(command);
        } catch(LocalControlUnavailableException ex) {
            Console.Error.WriteLine($"No pude hablar con el bot. {ex.Message}");
            Console.Error.WriteLine("Arráncalo con «iaconector» o «iaconector restart» y vuelve a intentar.");
            return BotUnavailable;
        } catch(LocalControlProtocolException ex) {
            Console.Error.WriteLine($"La conversación con el bot se cortó: {ex.Message}");
            return BotUnavailable;
        }
    }

    private static AdminRequest? Parse(string verb, string[] operands) {
        return verb switch {
            "estado" or "personas" or "pendientes" when operands.Length == 0 => new AdminRequest(verb),
            "pin" when operands.Length == 0 => new AdminRequest(verb),
            "pin" when operands is [_resetFlag] => new AdminRequest(verb, Reset: true),
            "aprobar" when operands.Length is 1 or 2 && RoleOf(operands.ElementAtOrDefault(1) ?? "lector") is { } role => new AdminRequest(verb, operands[0], role),
            "rol" when operands.Length == 2 && RoleOf(operands[1]) is { } role => new AdminRequest(verb, operands[0], role),
            "bloquear" or "desbloquear" when operands.Length == 1 => new AdminRequest(verb, operands[0]),
            _ => null
        };
    }

    private static string? RoleOf(string word) {
        return word.ToLowerInvariant() switch {
            "lector" or ChatRoles.Reader => ChatRoles.Reader,
            "operador" or ChatRoles.Operator => ChatRoles.Operator,
            _ => null
        };
    }

    private static int ResetPin(LocalControlSettings settings) {
        var existed = new AdminPinFile(settings.PinPath, TimeProvider.System).Reset();
        if(!existed) {
            Console.WriteLine("No había PIN de administración: no hay nada que borrar.");
            return Done;
        }

        try {
            AppendAudit(settings.DataDirectory, "pin-reset");
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            Console.Error.WriteLine($"Borré el PIN, pero no pude anotarlo en {AuditFileName}: {ex.Message}");
        }

        Console.WriteLine("Listo: borré el PIN de administración y quedaron cerradas las sesiones abiertas con él.");
        Console.WriteLine("Crea uno nuevo con «iaconector admin pin».");
        return Done;
    }

    private static void AppendAudit(string dataDirectory, string action) {
        var path = Path.Combine(dataDirectory, AuditFileName);
        var line = string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:O} {action} usuario={Environment.UserName} equipo={Environment.MachineName}\n");
        var options = new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.Read };
        if(!OperatingSystem.IsWindows()) {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        Directory.CreateDirectory(dataDirectory);
        using var stream = new FileStream(path, options);
        stream.Write(Encoding.UTF8.GetBytes(line));
    }

    private static void PrintUsage() {
        Console.Error.WriteLine("Uso: iaconector admin <comando>");
        Console.Error.WriteLine();
        Console.Error.WriteLine("  estado                          Cómo está el bot (no pide PIN)");
        Console.Error.WriteLine("  personas                        Todas las personas registradas");
        Console.Error.WriteLine("  pendientes                      Solo las solicitudes sin aprobar");
        Console.Error.WriteLine("  aprobar <persona> [lector|operador]   Aprueba una solicitud (lector si no dices otro)");
        Console.Error.WriteLine("  rol <persona> <lector|operador>        Cambia el rol de alguien activo");
        Console.Error.WriteLine("  bloquear <persona>              El bot la ignora sin avisarle");
        Console.Error.WriteLine("  desbloquear <persona>           Vuelve a su rol, o a pendiente si nunca se aprobó");
        Console.Error.WriteLine("  pin                             Crea el PIN, o lo cambia si ya existe");
        Console.Error.WriteLine("  pin --reset                     Borra el PIN olvidado (funciona con el bot apagado)");
        Console.Error.WriteLine();
        Console.Error.WriteLine("<persona> es el id corto de la lista, el id del canal (por ejemplo el número de Telegram) o el @usuario.");
    }
}

internal sealed record AdminRequest(string Verb, string? Person = null, string? Role = null, bool Reset = false);
