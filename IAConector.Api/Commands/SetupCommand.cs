using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Api.Commands;

/// <summary>
/// <c>IAConector setup</c>: configuración guiada en la terminal. Pide el token del bot y lo valida con getMe, detecta tu id
/// y el del grupo con temas a partir de un mensaje que escribes (getUpdates), pregunta la carpeta de herdr y qué sesiones
/// puede escribir el bot, revisa que herdr y claude estén en el PATH y guarda todo en el config.json de tu usuario
/// (<see cref="UserConfigFile"/>). No escribe el token en ningún log. Con <c>--config &lt;ruta&gt;</c> usa otro archivo.
/// </summary>
internal sealed class SetupCommand {

    public const string Name = "setup";

    private const int PollTimeoutSeconds = 5;
    private const int PollsPerAttempt = 12;
    private const string ExitWord = "salir";

    private readonly string _configPath;
    private readonly TelegramSetupClient _telegram;

    private SetupCommand(string configPath, TelegramSetupClient telegram) {
        _configPath = configPath;
        _telegram = telegram;
    }

    public static bool IsRequested(string[] args) {
        return args.Length > 0 && string.Equals(args[0], Name, StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<int> RunAsync(string[] args) {
        var previousEncoding = Console.OutputEncoding;
        Console.OutputEncoding = Encoding.UTF8;
        var configPath = OptionValue(args, "--config") is { } custom ? Path.GetFullPath(custom) : UserConfigFile.ResolvePath();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(PollTimeoutSeconds + 30) };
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
        var (ownerId, ownerName, forum, nextOffset) = await DetectChatsAsync(token, bot, cancellationToken);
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
        await _telegram.GetUpdatesAsync(token, nextOffset, 0, cancellationToken);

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
        var herdr = Locate("herdr", "Instálalo desde https://herdr.dev: sin herdr el bot no ve tus sesiones.");
        var claude = Locate("claude", "Instala Claude Code e inicia sesión con «claude»: las sesiones de herdr lo necesitan.");
        if(herdr == null || claude == null) {
            Console.WriteLine("   Puedes seguir: el setup guarda la configuración igual y el bot los usa cuando estén en el PATH.");
        }

        return (herdr, claude);
    }

    private static string? Locate(string name, string missingHint) {
        var path = ExecutableLocator.Find(name);
        if(path == null) {
            Console.WriteLine($"   {name}: no lo encontré en el PATH. {missingHint}");
            return null;
        }

        if(OperatingSystem.IsWindows() && ExecutableLocator.IsWindowsScriptShim(path)) {
            Console.WriteLine($"   {name}: {path} es un script .cmd y IAConector necesita el ejecutable. Instala la versión nativa.");
            return null;
        }

        Console.WriteLine($"   {name}: {path}");
        return path;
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
            if(!TelegramSetupDetector.LooksLikeBotToken(token)) {
                Console.WriteLine("   Eso no parece un token de bot: son números, dos puntos y una clave larga (123456789:AA...).");
                continue;
            }

            var me = await _telegram.GetMeAsync(token, cancellationToken);
            if(me.Ok) {
                Console.WriteLine($"   Listo: el bot es @{me.Value!.Username}.");
                return (token, me.Value);
            }

            Console.WriteLine(me.IsUnauthorized
                ? "   Telegram no reconoce ese token. Cópialo de nuevo desde @BotFather."
                : $"   No pude validar el token: {me.Error}");
        }
    }

    private async Task<(long OwnerId, string? OwnerName, TelegramSetupChat? Forum, long NextOffset)> DetectChatsAsync(string token, TelegramBotIdentity bot, CancellationToken cancellationToken) {
        Section("2. Grupo con temas");
        Console.WriteLine($"   a. Crea un grupo en Telegram y agrega a @{bot.Username}.");
        Console.WriteLine("   b. En la configuración del grupo activa «Temas».");
        Console.WriteLine($"   c. Haz a @{bot.Username} administrador con el permiso «Gestionar temas».");
        Console.WriteLine("   d. Escribe cualquier mensaje en el grupo.");
        Console.WriteLine($"   Si por ahora prefieres solo el chat privado, escríbele directo a @{bot.Username}.");
        var updates = new List<JsonElement>();
        long offset = 0;
        var prompt = "   Cuando lo hayas enviado, presiona Enter (o escribe «salir»)... ";
        while(true) {
            if(string.Equals(Ask(prompt).Trim(), ExitWord, StringComparison.OrdinalIgnoreCase)) {
                throw new SetupAbortedException("Setup cancelado: no guardé nada.");
            }

            Console.Write("   Buscando tu mensaje");
            var detection = await PollAsync(token, updates, offset, cancellationToken);
            Console.WriteLine();
            if(detection == null) {
                prompt = "   Presiona Enter para reintentar (o escribe «salir»)... ";
                continue;
            }

            offset = detection.NextOffset;
            prompt = "   Escribe de nuevo y presiona Enter (o escribe «salir»)... ";
            if(detection.ForumGroup != null) {
                var ownerId = detection.OwnerUserId ?? AskUserId();
                var who = detection.OwnerName is { Length: > 0 } name ? $"{name} ({ownerId})" : ownerId.ToString(CultureInfo.InvariantCulture);
                if(Confirm($"   Encontré el grupo «{detection.ForumGroup.Title}» ({detection.ForumGroup.ChatId}) y a ti como {who}. ¿Es correcto?", defaultYes: true)) {
                    return (ownerId, detection.OwnerName, detection.ForumGroup, offset);
                }

                updates.Clear();
                continue;
            }

            if(detection.GroupWithoutTopics != null) {
                Console.WriteLine($"   El grupo «{detection.GroupWithoutTopics.Title}» todavía no tiene los temas activados: actívalos en su configuración.");
                continue;
            }

            if(detection.PrivateMessageSeen && detection.OwnerUserId is { } privateOwner) {
                if(Confirm($"   Solo vi tu mensaje en el chat privado ({detection.OwnerName ?? "sin nombre"}, {privateOwner}). ¿Sigues solo con el chat privado, sin grupo?", defaultYes: false)) {
                    return (privateOwner, detection.OwnerName, null, offset);
                }

                continue;
            }

            Console.WriteLine($"   No llegó ningún mensaje. Revisa que @{bot.Username} esté en el grupo y sea administrador;");
            Console.WriteLine($"   si no lo es, menciónalo en el mensaje (@{bot.Username} hola) para que lo reciba.");
        }
    }

    /// <summary>Lee mensajes hasta encontrar uno en un grupo con temas o hasta que pasa un minuto. Null si Telegram falló.</summary>
    private async Task<TelegramSetupDetection?> PollAsync(string token, List<JsonElement> updates, long offset, CancellationToken cancellationToken) {
        var detection = TelegramSetupDetector.Detect(updates, offset);
        for(var attempt = 0; attempt < PollsPerAttempt; attempt++) {
            var response = await _telegram.GetUpdatesAsync(token, detection.NextOffset, PollTimeoutSeconds, cancellationToken);
            if(!response.Ok) {
                Console.WriteLine();
                Console.WriteLine(response.IsConflict
                    ? "   Otro programa está leyendo los mensajes de este bot (¿IAConector ya está corriendo?) o el bot tiene un webhook. Detenlo y reintenta."
                    : $"   Telegram respondió con un error: {response.Error}");
                return null;
            }

            if(response.Value.ValueKind == JsonValueKind.Array) {
                updates.AddRange(response.Value.EnumerateArray());
            }

            detection = TelegramSetupDetector.Detect(updates, offset);
            if(detection.ForumGroup != null) {
                return detection;
            }

            Console.Write('.');
        }

        return detection;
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
        var saved = UserConfigSetup.SavedValue(config, "Herdr", "AllowedRootPath");
        var suggested = !string.IsNullOrWhiteSpace(saved) ? saved : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        while(true) {
            var text = Ask($"   Carpeta [{suggested}]: ").Trim().Trim('"');
            var path = ExpandHome(text.Length == 0 ? suggested : text);
            if(Directory.Exists(path)) {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            }

            Console.WriteLine($"   No existe la carpeta {path}.");
        }
    }

    /// <summary>Keep: deja las que ya estaban guardadas. Names null: todas. Vacía: ninguna.</summary>
    private static (bool Keep, List<string>? Names) AskWritableSessions(JsonObject config) {
        Section("4. Sesiones a las que el bot puede escribir");
        Console.WriteLine("   Escribirle a una sesión es delegarle tareas, cerrarla o cambiarle el modo; mirarla siempre se puede.");
        var saved = UserConfigSetup.SavedWritableSessions(config);
        var text = Ask(saved == null
            ? "   Enter: ninguna por ahora. *: todas. O los nombres de pestaña separados por coma: "
            : $"   Enter: mantener las de ahora ({Describe(saved)}). -: ninguna. *: todas. O los nombres de pestaña separados por coma: ").Trim();
        if(saved != null && text.Length == 0) {
            return (true, null);
        }

        if(text == "*") {
            return (false, null);
        }

        if(text == "-") {
            return (false, []);
        }

        return (false, text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    private static string Describe(UserConfigWritableSessions sessions) {
        if(sessions.All) {
            return "todas";
        }

        return sessions.Names.Count == 0 ? "ninguna" : string.Join(", ", sessions.Names);
    }

    /// <summary>Null: sin asistente central.</summary>
    private static string? AskAssistantName(JsonObject config) {
        Section("5. Tu asistente central");
        Console.WriteLine("   Es una pestaña de herdr con Claude Code que el bot mantiene siempre abierta: le hablas desde su tema");
        Console.WriteLine("   en Telegram para todo lo que no tiene comando. Dale el nombre que quieras (por ejemplo Hermes).");
        var suggested = UserConfigSetup.SavedAssistantName(config) ?? "controlador";
        while(true) {
            var text = Ask($"   Nombre [{suggested}] (-: sin asistente central): ").Trim();
            if(text == "-") {
                return null;
            }

            var name = text.Length == 0 ? suggested : text;
            if(HerdrControllerOptions.IsValidName(name)) {
                return name;
            }

            Console.WriteLine("   Usa de 1 a 30 letras, números, espacios, _ o -.");
        }
    }

    private static string? AskAnthropicKey(JsonObject config) {
        Section("6. Llave de la API de Anthropic (opcional)");
        Console.WriteLine("   Sirve para conversar con Claude en el chat sin pasar por una sesión de herdr.");
        var hasKey = UserConfigSetup.SavedValue(config, "Anthropic", "ApiKey") != null;
        var text = Ask(hasKey ? "   Llave (Enter para mantener la actual): " : "   Llave (Enter para omitir): ").Trim();
        return text.Length == 0 ? null : text;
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

    private static string ExpandHome(string path) {
        if(path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal)) {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Length > 2 ? path[2..] : string.Empty);
        }

        return Environment.ExpandEnvironmentVariables(path);
    }

    private static string? OptionValue(string[] args, string name) {
        var index = Array.FindIndex(args, arg => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private sealed class SetupAbortedException(string message) : Exception(message);
}
