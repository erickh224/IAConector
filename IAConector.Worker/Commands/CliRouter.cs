using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

/// <summary>
/// Los subcomandos del mismo ejecutable (<c>iaconector setup</c>, <c>iaconector --version</c>…): corren y salen sin
/// levantar el bot. Sin subcomando, o con uno que no es de esta lista, arranca el bot.
/// </summary>
internal static class CliRouter {

    public static Func<string[], Task<int>>? Find(string[] args) {
        if(args.Length == 0) {
            return null;
        }

        return args[0].ToLowerInvariant() switch {
            SetupCommand.Name => SetupCommand.RunAsync,
            NotifyCommand.Name => NotifyCommand.RunAsync,
            ServiceCommand.Status or ServiceCommand.Restart or ServiceCommand.Stop => ServiceCommand.RunAsync,
            "version" or "--version" or "-v" => PrintVersionAsync,
            _ => null
        };
    }

    private static Task<int> PrintVersionAsync(string[] args) {
        Console.WriteLine(AppVersion.Banner);
        return Task.FromResult(0);
    }
}
