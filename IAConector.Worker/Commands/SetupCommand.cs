using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using IAConector.Application.Services.Hosting;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Worker.Commands;

internal sealed class SetupCommand {

    public const string Name = "setup";

    private const string _exitWord = "salir";

    private readonly string _configPath;
    private readonly TelegramSetupClient _telegram;

    private SetupCommand(string configPath, TelegramSetupClient telegram) {
        _configPath = configPath;
        _telegram = telegram;
    }

    public static async Task<int> RunAsync(string[] args) {
        var previousEncoding = Console.OutputEncoding;
        Console.OutputEncoding = Encoding.UTF8;
        var configPath = OptionValue(args, "--config") is { } custom ? Path.GetFullPath(custom) : UserConfigFile.ResolvePath();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(TelegramChatSearch.PollTimeoutSeconds + 30) };
        try {
            return await new SetupCommand(configPath, new TelegramSetupClient(http)).RunAsync(CancellationToken.None);
        } catch(SetupAbortedException ex) {
            Console.WriteLine();
            Console.WriteLine(ex.Message);
            return 1;
        } finally {
            Console.OutputEncoding = previousEncoding;
        }
    }

    private async Task<int> RunAsync(CancellationToken cancellationToken) {
        Console.WriteLine();
        Console.WriteLine("Configuración de IAConector");
        Console.WriteLine($"Se guarda en {_configPath}");

        JsonObject config;
        try {
            config = UserConfigFile.Load(_configPath);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            Console.WriteLine($"No pude leer la configuración actual: {ex.Message}");
            Console.WriteLine("Corrígela o bórrala y vuelve a correr el setup.");
            return 1;
        }

        var (herdrPath, claudePath) = CheckTools();
        var (token, bot) = await AskBotTokenAsync(UserConfigSetup.SavedValue(config, "Telegram", "BotToken"), cancellationToken);
        var (ownerId, ownerName, forum, search) = await DetectChatsAsync(token, bot, cancellationToken);
        var allowedRoot = AskAllowedRoot(config);
        var (keepWritable, writable) = AskWritableSessions(config);
        var assistantName = AskAssistantName(config);
        var anthropicKey = AskAnthropicKey(config);

        var answers = new UserConfigSetupAnswers(
            token,
            bot.Username,
            ownerId,
            ownerName,
            forum?.ChatId,
            allowedRoot,
            writable,
            herdrPath,
            claudePath,
            anthropicKey,
            keepWritable,
            assistantName);
        UserConfigFile.Save(_configPath, UserConfigSetup.Apply(config, answers));
        await search.AcknowledgeAsync(cancellationToken);

        Console.WriteLine();
        Console.WriteLine($"Listo. Guardé la configuración en {_configPath}" + (OperatingSystem.IsWindows() ? "." : " (solo tu usuario puede leerla)."));
        Console.WriteLine();
        Console.WriteLine("Para arrancar IAConector:");
        Console.WriteLine("  iaconector                 (si lo instalaste con el instalador)");
        Console.WriteLine($"  \"{Environment.ProcessPath}\"");
        Console.WriteLine();
        Console.WriteLine(forum != null
            ? $"Después escribe /ayuda en el tema General de «{forum.Title}»: en unos segundos aparece un tema por cada sesión de herdr."
            : $"Después escríbele /ayuda a @{bot.Username}.");
        return 0;
    }

    private static (string? Herdr, string? Claude) CheckTools() {
        Section("Herramientas");
        var tools = UserConfigSetupInput.LocateTools();
        foreach(var tool in tools) {
            Console.WriteLine($"   {tool.Summary}");
        }

        if(tools.Any(tool => !tool.Found)) {
            Console.WriteLine($"   {UserConfigSetupInput.ToolsMissingNote}");
        }

        return (tools[0].Path, tools[1].Path);
    }

    private async Task<(string Token, TelegramBotIdentity Bot)> AskBotTokenAsync(string? savedToken, CancellationToken cancellationToken) {
        Section("1. Bot de Telegram");
        if(savedToken != null) {
            var saved = await _telegram.GetMeAsync(savedToken, cancellationToken);
            if(saved.Ok && Confirm($"   Ya tienes configurado el bot @{saved.Value!.Username}. ¿Lo mantienes?", defaultYes: true)) {
                return (savedToken, saved.Value);
            }
        }

        Console.WriteLine("   En Telegram abre @BotFather, envíale /newbot y copia el token que te entrega.");
        while(true) {
            var token = Ask("   Token del bot: ").Trim();
            var check = await _telegram.CheckTokenAsync(token, cancellationToken);
            if(check.Bot is { } identity) {
                Console.WriteLine($"   Listo: el bot es @{identity.Username}.");
                return (token, identity);
            }

            Console.WriteLine($"   {check.Problem}");
        }
    }

    private async Task<(long OwnerId, string? OwnerName, TelegramSetupChat? Forum, TelegramChatSearch Search)> DetectChatsAsync(string token, TelegramBotIdentity bot, CancellationToken cancellationToken) {
        Section("2. Grupo con temas");
        Console.WriteLine($"   a. Crea un grupo en Telegram y agrega a @{bot.Username}.");
        Console.WriteLine("   b. En la configuración del grupo activa «Temas».");
        Console.WriteLine($"   c. Haz a @{bot.Username} administrador con el permiso «Gestionar temas».");
        Console.WriteLine("   d. Escribe cualquier mensaje en el grupo.");
        Console.WriteLine($"   Si por ahora prefieres solo el chat privado, escríbele directo a @{bot.Username}.");
        var search = new TelegramChatSearch(_telegram, token);
        var prompt = "   Cuando lo hayas enviado, presiona Enter (o escribe «salir»)... ";
        while(true) {
            if(string.Equals(Ask(prompt).Trim(), _exitWord, StringComparison.OrdinalIgnoreCase)) {
                throw new SetupAbortedException("Setup cancelado: no guardé nada.");
            }

            Console.Write("   Buscando tu mensaje");
            var result = await search.SearchAsync(() => Console.Write('.'), cancellationToken);
            if(result.Detection is not { } detection) {
                Console.WriteLine();
                Console.WriteLine($"   {result.Problem}");
                Console.WriteLine();
                prompt = "   Presiona Enter para reintentar (o escribe «salir»)... ";
                continue;
            }

            Console.WriteLine();
            prompt = "   Escribe de nuevo y presiona Enter (o escribe «salir»)... ";
            if(detection.ForumGroup != null) {
                var ownerId = detection.OwnerUserId ?? AskUserId();
                var who = detection.OwnerName is { Length: > 0 } name ? $"{name} ({ownerId})" : ownerId.ToString(CultureInfo.InvariantCulture);
                if(Confirm($"   Encontré el grupo «{detection.ForumGroup.Title}» ({detection.ForumGroup.ChatId}) y a ti como {who}. ¿Es correcto?", defaultYes: true)) {
                    return (ownerId, detection.OwnerName, detection.ForumGroup, search);
                }

                search.Forget();
                continue;
            }

            if(detection.GroupWithoutTopics != null) {
                Console.WriteLine($"   El grupo «{detection.GroupWithoutTopics.Title}» todavía no tiene los temas activados: actívalos en su configuración.");
                continue;
            }

            if(detection.PrivateMessageSeen && detection.OwnerUserId is { } privateOwner) {
                if(Confirm($"   Solo vi tu mensaje en el chat privado ({detection.OwnerName ?? "sin nombre"}, {privateOwner}). ¿Sigues solo con el chat privado, sin grupo?", defaultYes: false)) {
                    return (privateOwner, detection.OwnerName, null, search);
                }

                continue;
            }

            Console.WriteLine($"   No llegó ningún mensaje. Revisa que @{bot.Username} esté en el grupo y sea administrador;");
            Console.WriteLine($"   si no lo es, menciónalo en el mensaje (@{bot.Username} hola) para que lo reciba.");
        }
    }

    private static long AskUserId() {
        Console.WriteLine("   No pude leer tu id de usuario (¿escribiste como administrador anónimo?).");
        while(true) {
            var text = Ask("   Escríbelo (te lo da @userinfobot): ").Trim();
            if(long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0) {
                return id;
            }

            Console.WriteLine("   Tiene que ser un número.");
        }
    }

    private static string AskAllowedRoot(JsonObject config) {
        Section("3. Carpeta de trabajo");
        Console.WriteLine("   El bot solo ve y abre sesiones de herdr dentro de esta carpeta (y sus subcarpetas).");
        var suggested = UserConfigSetupInput.SuggestedAllowedRoot(config);
        while(true) {
            var choice = UserConfigSetupInput.ChooseAllowedRoot(Ask($"   Carpeta [{suggested}]: "), suggested);
            if(choice.Path is { } path) {
                return path;
            }

            Console.WriteLine($"   {choice.Problem}");
        }
    }

    private static (bool Keep, IReadOnlyList<string>? Names) AskWritableSessions(JsonObject config) {
        Section("4. Sesiones a las que el bot puede escribir");
        Console.WriteLine("   Escribirle a una sesión es delegarle tareas, cerrarla o cambiarle el modo; mirarla siempre se puede.");
        var saved = UserConfigSetup.SavedWritableSessions(config);
        var text = Ask(saved == null
            ? "   Enter: ninguna por ahora. *: todas. O los nombres de pestaña separados por coma: "
            : $"   Enter: mantener las de ahora ({UserConfigSetupInput.DescribeWritableSessions(saved)}). -: ninguna. *: todas. O los nombres de pestaña separados por coma: ");
        var choice = UserConfigSetupInput.ChooseWritableSessions(text, saved);
        return (choice.Keep, choice.Names);
    }

    private static string? AskAssistantName(JsonObject config) {
        Section("5. Tu asistente central");
        Console.WriteLine("   Es una pestaña de herdr con Claude Code que el bot mantiene siempre abierta: le hablas desde su tema");
        Console.WriteLine("   en Telegram para todo lo que no tiene comando. Dale el nombre que quieras (por ejemplo Hermes).");
        var suggested = UserConfigSetupInput.SuggestedAssistantName(config);
        while(true) {
            var choice = UserConfigSetupInput.ChooseAssistantName(Ask($"   Nombre [{suggested}] (-: sin asistente central): "), suggested);
            if(choice.Ok) {
                return choice.Name;
            }

            Console.WriteLine($"   {choice.Problem}");
        }
    }

    private static string? AskAnthropicKey(JsonObject config) {
        Section("6. Llave de la API de Anthropic (opcional)");
        Console.WriteLine("   Sirve para conversar con Claude en el chat sin pasar por una sesión de herdr.");
        var hasKey = UserConfigSetup.SavedValue(config, "Anthropic", "ApiKey") != null;
        return UserConfigSetupInput.ChooseAnthropicKey(Ask(hasKey ? "   Llave (Enter para mantener la actual): " : "   Llave (Enter para omitir): "));
    }

    private static void Section(string title) {
        Console.WriteLine();
        Console.WriteLine(title);
    }

    private static string Ask(string prompt) {
        Console.Write(prompt);
        return Console.ReadLine() ?? throw new SetupAbortedException("El setup necesita una terminal interactiva: no guardé nada.");
    }

    private static bool Confirm(string question, bool defaultYes) {
        while(true) {
            var answer = Ask($"{question} {(defaultYes ? "[S/n]" : "[s/N]")} ").Trim().ToLowerInvariant();
            switch(answer) {
                case "":
                    return defaultYes;
                case "s" or "si" or "sí" or "y" or "yes":
                    return true;
                case "n" or "no":
                    return false;
            }
        }
    }

    private static string? OptionValue(string[] args, string name) {
        var index = Array.FindIndex(args, arg => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private sealed class SetupAbortedException(string message) : Exception(message);
}
