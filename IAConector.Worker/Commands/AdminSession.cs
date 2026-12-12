using System.Globalization;
using System.Text;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Domain.Tools;
using IAConector.Infra.LocalControl;

namespace IAConector.Worker.Commands;

internal sealed class AdminSession {

    private const int _minShortIdLength = 4;
    private const int _shortIdLength = 8;
    private const int _nameWidth = 24;
    private const int _maxPinKeys = 32;

    private readonly LocalControlClient _client;

    public AdminSession(LocalControlClient client) {
        _client = client;
    }

    public async Task<int> RunAsync(AdminRequest request) {
        if(request.Verb == "estado") {
            return await StatusAsync();
        }

        if(request.Verb == "pin") {
            return await PinAsync();
        }

        var token = await LoginAsync();
        if(token == null) {
            return AdminCommand.PinProblem;
        }

        try {
            return request.Verb switch {
                "personas" => await ListAsync(token, pendingOnly: false),
                "pendientes" => await ListAsync(token, pendingOnly: true),
                _ => await ChangeAsync(token, request)
            };
        } finally {
            await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.SessionEnd, Token = token });
        }
    }

    private async Task<int> StatusAsync() {
        var response = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Status });
        if(response.Status is not { } status) {
            return Fail(response);
        }

        var local = status.StartedAt.ToLocalTime();
        Console.WriteLine($"IAConector {status.Version}");
        Console.WriteLine($"Proceso: PID {status.ProcessId}, corriendo hace {Duration(TimeSpan.FromSeconds(status.UptimeSeconds))} (desde {local:yyyy-MM-dd HH:mm})");
        Console.WriteLine($"Telegram: {Telegram(status.Telegram)}");
        Console.WriteLine($"herdr: {Herdr(status.Herdr)}");
        Console.WriteLine($"Controlador: {Controller(status.Controller)}");
        Console.WriteLine($"Solicitudes pendientes: {status.PendingRequests}");
        Console.WriteLine($"PIN de administración: {(status.AdminPinConfigured ? "creado" : "sin crear (créalo con «iaconector admin pin»)")}");
        Console.WriteLine(status.LastError is { } error
            ? $"Último error: {error.At.ToLocalTime():yyyy-MM-dd HH:mm} · {error.Summary}"
            : "Último error: ninguno desde que arrancó");
        return AdminCommand.Done;
    }

    private async Task<int> PinAsync() {
        var state = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinStatus });
        if(state.Pin is not { } pin) {
            return Fail(state);
        }

        LocalControlResponse response;
        if(!pin.Configured) {
            Console.WriteLine($"Vas a crear el PIN de administración: de {AdminPinFile.MinPinLength} a {AdminPinFile.MaxPinLength} dígitos.");
            var created = ReadNewPin();
            if(created == null) {
                return AdminCommand.PinProblem;
            }

            response = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinSet, Pin = created });
        } else {
            var current = ReadPin("PIN actual: ");
            var changed = current == null ? null : ReadNewPin();
            if(changed == null) {
                return AdminCommand.PinProblem;
            }

            response = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinChange, Pin = current, NewPin = changed });
        }

        if(response.Session is not { } session) {
            return Fail(response);
        }

        await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.SessionEnd, Token = session.Token });
        Console.WriteLine(pin.Configured
            ? "Listo: PIN cambiado. Las sesiones abiertas con el anterior quedaron cerradas."
            : "Listo: PIN creado. Guárdalo bien; si lo olvidas, «iaconector admin pin --reset» lo borra.");
        return AdminCommand.Done;
    }

    private async Task<string?> LoginAsync() {
        var state = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinStatus });
        if(state.Pin is not { } pin) {
            Fail(state);
            return null;
        }

        if(!pin.Configured) {
            Console.Error.WriteLine("Todavía no hay PIN de administración: créalo con «iaconector admin pin».");
            return null;
        }

        var entered = ReadPin("PIN de administración: ");
        if(entered == null) {
            return null;
        }

        var response = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinVerify, Pin = entered });
        if(response.Session is { } session) {
            return session.Token;
        }

        Fail(response);
        return null;
    }

    private async Task<int> ListAsync(string token, bool pendingOnly) {
        var response = await _client.SendAsync(new LocalControlRequest { Op = pendingOnly ? LocalControlOperations.PeoplePending : LocalControlOperations.PeopleList, Token = token });
        if(response.People is not { } people) {
            return Fail(response);
        }

        if(people.Count == 0) {
            Console.WriteLine(pendingOnly ? "No hay solicitudes pendientes." : "Todavía no hay nadie registrado.");
            return AdminCommand.Done;
        }

        Console.WriteLine(pendingOnly ? $"Solicitudes pendientes ({people.Count}):" : $"Personas registradas ({people.Count}):");
        Console.WriteLine($"  {"ID",-_shortIdLength}  {"NOMBRE",-_nameWidth}  {"CANAL",-9}  {"ID DEL CANAL",-14}  {"ROL",-9}  {"ESTADO",-10}  ÚLTIMA VEZ");
        foreach(var person in people) {
            var name = Fit(Display(person), _nameWidth);
            var seen = person.LastSeenAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "nunca";
            var role = person.IsOwner ? "owner" : RoleName(person.Role);
            Console.WriteLine($"  {ShortId(person)}  {name,-_nameWidth}  {Fit(person.Channel, 9),-9}  {Fit(person.ExternalUserId, 14),-14}  {role,-9}  {StateName(person.State),-10}  {seen}");
        }

        if(people.Any(p => p.IsOwner)) {
            Console.WriteLine();
            Console.WriteLine("Los owners vienen de la configuración (ChatAccess:Owners) y aquí son solo de lectura.");
        }

        return AdminCommand.Done;
    }

    private async Task<int> ChangeAsync(string token, AdminRequest request) {
        var everyone = await _client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PeopleList, Token = token });
        if(everyone.People is not { } people) {
            return Fail(everyone);
        }

        var matches = Match(people, request.Person!);
        if(matches.Count != 1) {
            Console.Error.WriteLine(matches.Count == 0
                ? $"No encontré a «{request.Person}». Mira los ids con «iaconector admin personas»."
                : $"«{request.Person}» coincide con {matches.Count} personas: usa más caracteres del id.");
            return matches.Count == 0 ? AdminCommand.Refused : AdminCommand.UsageError;
        }

        var target = matches[0];
        var op = request.Verb switch {
            "aprobar" => LocalControlOperations.AccessApprove,
            "rol" => LocalControlOperations.AccessRole,
            "bloquear" => LocalControlOperations.AccessBlock,
            _ => LocalControlOperations.AccessUnblock
        };
        var response = await _client.SendAsync(new LocalControlRequest { Op = op, Token = token, PersonId = target.Id, Role = request.Role });
        if(response.Error is { Code: LocalControlErrorCodes.Unchanged } unchanged) {
            Console.WriteLine($"{Display(target)}: {unchanged.Message}");
            return AdminCommand.Done;
        }

        if(!response.Ok || response.Person is not { } changed) {
            return Fail(response);
        }

        Console.WriteLine(request.Verb switch {
            "bloquear" => $"Listo: {Display(changed)} quedó bloqueado. El bot lo ignora sin avisarle.",
            "desbloquear" => changed.State == AccessStates.Active
                ? $"Listo: {Display(changed)} quedó desbloqueado y vuelve como {RoleName(changed.Role)}."
                : $"Listo: {Display(changed)} quedó desbloqueado y su solicitud vuelve a estar pendiente.",
            _ => $"Listo: {Display(changed)} ahora es {RoleName(changed.Role)}."
        });
        Console.WriteLine("Los owners reciben un aviso en Telegram.");
        return AdminCommand.Done;
    }

    private static List<AccessPersonInfo> Match(IReadOnlyList<AccessPersonInfo> people, string reference) {
        var text = reference.Trim();
        if(Guid.TryParse(text, out var id)) {
            return people.Where(p => p.Id == id).ToList();
        }

        if(text.StartsWith('@')) {
            return people.Where(p => string.Equals(p.Username, text[1..], StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var byChannelId = people.Where(p => string.Equals(p.ExternalUserId, text, StringComparison.Ordinal)).ToList();
        if(byChannelId.Count > 0 || text.Length < _minShortIdLength) {
            return byChannelId;
        }

        return people.Where(p => p.Id.ToString("N").StartsWith(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static int Fail(LocalControlResponse response) {
        var error = response.Error ?? new LocalControlError(LocalControlErrorCodes.Internal, "El bot respondió sin datos.");
        Console.Error.WriteLine(error.Message);
        return error.Code switch {
            LocalControlErrorCodes.PinNotSet or LocalControlErrorCodes.PinWrong or LocalControlErrorCodes.PinLocked
                or LocalControlErrorCodes.PinInvalid or LocalControlErrorCodes.PinUnreadable or LocalControlErrorCodes.PinAlreadySet
                or LocalControlErrorCodes.Unauthorized => AdminCommand.PinProblem,
            LocalControlErrorCodes.UnsupportedVersion or LocalControlErrorCodes.Internal => AdminCommand.BotUnavailable,
            _ => AdminCommand.Refused
        };
    }

    private static string? ReadNewPin() {
        var first = ReadPin("PIN nuevo: ");
        if(first == null) {
            return null;
        }

        if(!AdminPinFile.IsValidPin(first)) {
            Console.Error.WriteLine($"El PIN debe tener entre {AdminPinFile.MinPinLength} y {AdminPinFile.MaxPinLength} dígitos, solo números.");
            return null;
        }

        if(ReadPin("Repítelo: ") != first) {
            Console.Error.WriteLine("Los dos PIN no coinciden: no cambié nada.");
            return null;
        }

        return first;
    }

    private static string? ReadPin(string label) {
        Console.Write(label);
        if(Console.IsInputRedirected) {
            var line = Console.ReadLine();
            Console.WriteLine();
            return line?.Trim();
        }

        var pin = new StringBuilder();
        while(true) {
            var key = Console.ReadKey(intercept: true);
            switch(key.Key) {
                case ConsoleKey.Enter:
                    Console.WriteLine();
                    return pin.ToString();
                case ConsoleKey.Escape:
                    Console.WriteLine();
                    Console.Error.WriteLine("Cancelado.");
                    return null;
                case ConsoleKey.Backspace:
                    if(pin.Length > 0) {
                        pin.Length--;
                    }

                    break;
                default:
                    if(!char.IsControl(key.KeyChar) && pin.Length < _maxPinKeys) {
                        pin.Append(key.KeyChar);
                    }

                    break;
            }
        }
    }

    private static string Telegram(TelegramStatusInfo telegram) {
        return telegram.Mode switch {
            TelegramModes.Polling when telegram.Connected == true => $"conectado por polling (último contacto {telegram.LastContactAt?.ToLocalTime():HH:mm:ss})",
            TelegramModes.Polling => telegram.LastContactAt is { } last
                ? $"polling sin conexión (último contacto {last.ToLocalTime():yyyy-MM-dd HH:mm})"
                : "polling, todavía sin conectar",
            TelegramModes.Webhook => "por webhook",
            _ => "apagado"
        };
    }

    private static string Herdr(HerdrStatusInfo herdr) {
        if(!herdr.Enabled) {
            return "apagado";
        }

        return herdr.Reachable == true
            ? $"responde, {herdr.Sessions} {(herdr.Sessions == 1 ? "sesión" : "sesiones")}"
            : $"no responde ({herdr.Error})";
    }

    private static string Controller(ControllerStatusInfo controller) {
        return controller.State switch {
            ControllerStates.Open => $"«{controller.Name}» abierto",
            ControllerStates.Missing => $"«{controller.Name}» sin sesión abierta por ahora",
            ControllerStates.Unavailable => $"«{controller.Name}» no disponible (revisa el log)",
            _ => "apagado"
        };
    }

    private static string Duration(TimeSpan span) {
        if(span.TotalMinutes < 1) {
            return $"{(int)span.TotalSeconds} s";
        }

        if(span.TotalHours < 1) {
            return $"{(int)span.TotalMinutes} min";
        }

        return span.TotalDays < 1 ? $"{(int)span.TotalHours} h {span.Minutes} min" : $"{(int)span.TotalDays} d {span.Hours} h";
    }

    private static string RoleName(string? role) {
        return role switch {
            ChatRoles.Reader => "lector",
            ChatRoles.Operator => "operador",
            ChatRoles.Owner => "owner",
            null => "sin rol",
            _ => "invitado"
        };
    }

    private static string StateName(string state) {
        return state switch {
            AccessStates.Active => "activo",
            AccessStates.Blocked => "bloqueado",
            _ => "pendiente"
        };
    }

    private static string Display(AccessPersonInfo person) {
        var name = string.IsNullOrWhiteSpace(person.Name) ? "Sin nombre" : person.Name.Trim();
        return string.IsNullOrWhiteSpace(person.Username) ? name : $"{name} (@{person.Username})";
    }

    private static string ShortId(AccessPersonInfo person) {
        return person.Id.ToString("N")[.._shortIdLength];
    }

    private static string Fit(string value, int width) {
        return value.Length <= width ? value : value[..(width - 1)] + "…";
    }
}
