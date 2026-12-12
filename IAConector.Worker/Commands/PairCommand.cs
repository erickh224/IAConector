using System.Text;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Infra.LocalControl;
using IAConector.Worker.Hosting;
using QRCoder;

namespace IAConector.Worker.Commands;

internal static class PairCommand {

    public const string Name = "vincular";

    private static readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(2);

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        if(KindsFor(args.Skip(1).ToArray()) is not { } kinds) {
            PrintUsage();
            return AdminCommand.UsageError;
        }

        LocalControlSettings settings;
        try {
            settings = LocalControlSettings.Read(ClientConfiguration.Load(UserConfigFile.ResolvePath()));
        } catch(ArgumentException ex) {
            Console.Error.WriteLine(ex.Message);
            return AdminCommand.UsageError;
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => {
            e.Cancel = true;
            stop.Cancel();
        };

        var restart = false;
        try {
            await using var client = await LocalControlClient.ConnectAsync(settings.Endpoint);
            string? token = null;
            foreach(var kind in kinds) {
                var outcome = await PairAsync(client, kind, token, stop.Token);
                token = outcome.Token;
                restart |= outcome.RestartRequired;
                if(outcome.ExitCode != AdminCommand.Done) {
                    return await FinishAsync(restart, outcome.ExitCode);
                }
            }
        } catch(LocalControlUnavailableException ex) {
            Console.Error.WriteLine($"No pude hablar con el bot. {ex.Message}");
            Console.Error.WriteLine("Guarda el token del bot con «iaconector setup» (o la app), arráncalo con «iaconector restart» y vuelve a intentar.");
            return AdminCommand.BotUnavailable;
        } catch(LocalControlProtocolException ex) {
            Console.Error.WriteLine($"La conversación con el bot se cortó: {ex.Message}");
            return await FinishAsync(restart, AdminCommand.BotUnavailable);
        }

        return await FinishAsync(restart, AdminCommand.Done);
    }

    internal static IReadOnlyList<string>? KindsFor(string[] operands) {
        return operands switch {
            [] or ["todo"] => [PairingKinds.Owner, PairingKinds.Group],
            ["dueño" or "dueno" or PairingKinds.Owner] => [PairingKinds.Owner],
            ["grupo" or PairingKinds.Group] => [PairingKinds.Group],
            _ => null
        };
    }

    private static async Task<PairOutcome> PairAsync(LocalControlClient client, string kind, string? token, CancellationToken stop) {
        var started = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingStart, Kind = kind, Token = token }, stop);
        if(started.Error?.Code == LocalControlErrorCodes.Unauthorized && token == null) {
            token = await LoginAsync(client);
            if(token == null) {
                return new PairOutcome(AdminCommand.PinProblem, null, false);
            }

            started = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingStart, Kind = kind, Token = token }, stop);
        }

        if(started.Pairing is not { } pairing) {
            var error = started.Error ?? new LocalControlError(LocalControlErrorCodes.Internal, "El bot respondió sin datos.");
            Console.Error.WriteLine(error.Message);
            if(error.Code == LocalControlErrorCodes.PinNotSet) {
                Console.Error.WriteLine("Créalo con «iaconector admin pin» y vuelve a intentar.");
            }

            return new PairOutcome(error.Code is LocalControlErrorCodes.PinNotSet or LocalControlErrorCodes.Unauthorized ? AdminCommand.PinProblem : AdminCommand.Refused, token, false);
        }

        PrintInvitation(pairing);
        var last = pairing.Message;
        while(!PairingStates.IsFinal(pairing.State)) {
            try {
                await Task.Delay(_pollInterval, stop);
            } catch(OperationCanceledException) {
                await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingCancel, PairingId = pairing.Id, Token = token });
                Console.WriteLine("Cancelado: el código ya no sirve.");
                return new PairOutcome(AdminCommand.Refused, token, false);
            }

            var status = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingStatus, PairingId = pairing.Id, Token = token });
            if(status.Pairing is not { } current) {
                Console.Error.WriteLine(status.Error?.Message ?? "El bot respondió sin datos.");
                return new PairOutcome(AdminCommand.Refused, token, false);
            }

            pairing = current;
            if(pairing.Message != last) {
                last = pairing.Message;
                Console.WriteLine($"  {pairing.Message}");
            }
        }

        return new PairOutcome(pairing.State == PairingStates.Done ? AdminCommand.Done : AdminCommand.Refused, token, pairing.RestartRequired);
    }

    private static async Task<string?> LoginAsync(LocalControlClient client) {
        var pin = AdminSession.ReadPin("PIN de administración: ");
        if(pin == null) {
            return null;
        }

        var response = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinVerify, Pin = pin });
        if(response.Session is { } session) {
            return session.Token;
        }

        Console.Error.WriteLine(response.Error?.Message ?? "El bot respondió sin datos.");
        return null;
    }

    private static void PrintInvitation(PairingInfo pairing) {
        Console.WriteLine();
        Console.WriteLine(pairing.Kind == PairingKinds.Owner
            ? "Vincula tu Telegram: escanea este código con el teléfono (o abre el enlace) y toca «Iniciar»."
            : "Vincula el grupo: escanea este código, elige o crea el grupo y acepta que el bot sea administrador.");
        Console.WriteLine();
        Console.WriteLine(AsciiQr(pairing.Link!));
        Console.WriteLine(pairing.Link);
        Console.WriteLine();
        Console.WriteLine($"El código vence a las {pairing.ExpiresAt.ToLocalTime():HH:mm} y sirve una sola vez. Ctrl+C cancela.");
        Console.WriteLine($"  {pairing.Message}");
    }

    internal static string AsciiQr(string text) {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new AsciiQRCode(data).GetGraphicSmall();
    }

    private static async Task<int> FinishAsync(bool restart, int exitCode) {
        if(!restart) {
            return exitCode;
        }

        Console.WriteLine();
        Console.WriteLine("Guardé los cambios en la configuración. Reinicio el bot para que los use:");
        var restarted = await ServiceCommand.RunAsync([ServiceCommand.Restart]);
        return exitCode != AdminCommand.Done ? exitCode : restarted;
    }

    private static void PrintUsage() {
        Console.Error.WriteLine("Uso: iaconector vincular [dueño|grupo]");
        Console.Error.WriteLine();
        Console.Error.WriteLine("  (sin nada)   Vincula tu Telegram como dueño y después el grupo con temas");
        Console.Error.WriteLine("  dueño        Solo te vincula a ti (o a otra persona) como dueño");
        Console.Error.WriteLine("  grupo        Solo vincula el grupo con temas");
        Console.Error.WriteLine();
        Console.Error.WriteLine("Muestra un código QR y el enlace; el bot tiene que estar corriendo con su token.");
    }

    private sealed record PairOutcome(int ExitCode, string? Token, bool RestartRequired);
}
