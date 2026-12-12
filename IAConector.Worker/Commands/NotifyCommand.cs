using System.Text;
using IAConector.Abstractions.Chat;
using IAConector.Application.Services.Hosting;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.Telegram.Options;
using IAConector.Infra.Telegram.Setup;
using Microsoft.Data.Sqlite;

namespace IAConector.Worker.Commands;

/// <summary>
/// <c>iaconector notify &lt;tema|general&gt; &lt;texto&gt;</c>: manda un aviso al grupo con temas, al tema de una sesión
/// por su nombre o al General, con el bot corriendo o no. Lee la misma configuración que el bot y los temas de su base
/// en solo lectura; no crea temas. Con <c>-</c> (o sin texto) lee el texto de la entrada estándar. El token nunca se
/// muestra: los errores traen la descripción de Telegram o la causa de red, no la URL.
/// </summary>
internal static class NotifyCommand {

    public const string Name = "notify";

    private const int UsageError = 2;
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        if(args.Length < 2 || args[1] is "-h" or "--help") {
            Console.Error.WriteLine("Uso: iaconector notify <tema|general> <texto>");
            Console.Error.WriteLine("     echo \"texto\" | iaconector notify <tema|general> -");
            return UsageError;
        }

        var text = await ReadTextAsync(args);
        if(string.IsNullOrWhiteSpace(text)) {
            Console.Error.WriteLine("Falta el texto del aviso.");
            return UsageError;
        }

        var configuration = CliConfiguration.Load(UserConfigFile.ResolvePath());
        var token = configuration[$"{TelegramOptions.SectionName}:{nameof(TelegramOptions.BotToken)}"]?.Trim();
        var chatId = configuration[$"{TelegramForumOptions.SectionName}:{nameof(TelegramForumOptions.ForumChatId)}"]?.Trim();
        if(string.IsNullOrEmpty(token)) {
            Console.Error.WriteLine("Falta el token del bot (Telegram:BotToken): corre «iaconector setup».");
            return UsageError;
        }

        if(string.IsNullOrEmpty(chatId)) {
            Console.Error.WriteLine("notify escribe en el grupo con temas y falta Telegram:ForumChatId: corre «iaconector setup» para configurarlo.");
            return UsageError;
        }

        var choice = ResolveTopic(args[1], configuration, chatId);
        if(!choice.Found) {
            Console.Error.WriteLine(choice.Error);
            return 1;
        }

        var apiBaseUrl = configuration[$"{TelegramOptions.SectionName}:ApiBaseUrl"];
        using var http = new HttpClient { Timeout = SendTimeout };
        var client = new TelegramSetupClient(http, string.IsNullOrWhiteSpace(apiBaseUrl) ? TelegramSetupClient.DefaultApiBaseUrl : apiBaseUrl);
        var result = await client.SendMessageAsync(token, chatId, choice.ThreadId, text.Trim(), CancellationToken.None);
        if(!result.Ok) {
            Console.Error.WriteLine($"No pude enviar el aviso a «{choice.Name}»: {result.Error}");
            return 1;
        }

        Console.WriteLine($"Aviso enviado a «{choice.Name}».");
        return 0;
    }

    private static TelegramTopicChoice ResolveTopic(string query, IConfiguration configuration, string chatId) {
        if(string.Equals(query.Trim(), TelegramTopicResolver.General, StringComparison.OrdinalIgnoreCase)) {
            return TelegramTopicResolver.Resolve(query, []);
        }

        var databasePath = SqliteOptionsConfigurator.ResolvePath(configuration[$"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.Path)}"]);
        IReadOnlyList<OpenSessionTopic> open;
        try {
            open = SessionTopicSnapshot.ReadOpen(databasePath, ChatChannel.Telegram.ToString(), chatId);
        } catch(SqliteException ex) {
            return new TelegramTopicChoice(null, query, $"No pude leer los temas de {databasePath}: {ex.Message}");
        }

        return TelegramTopicResolver.Resolve(query, open.Select(t => new TelegramTopic(t.ThreadId, t.Name)).ToList());
    }

    private static async Task<string> ReadTextAsync(string[] args) {
        var words = args.Skip(2).ToList();
        if(words is ["-"] || (words.Count == 0 && Console.IsInputRedirected)) {
            return await Console.In.ReadToEndAsync();
        }

        return string.Join(' ', words);
    }
}
