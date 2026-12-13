using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

internal static class CliRouter {

    public static Func<string[], Task<int>>? Find(string[] args) {
        if(args.Length == 0) {
            return null;
        }

        if(SupervisorCommand.Matches(args)) {
            return SupervisorCommand.RunAsync;
        }

        return args[0].ToLowerInvariant() switch {
            SetupCommand.Name => SetupCommand.RunAsync,
            NotifyCommand.Name => NotifyCommand.RunAsync,
            AdminCommand.Name => AdminCommand.RunAsync,
            PairCommand.Name => PairCommand.RunAsync,
            AutostartCli.Name => AutostartCommand.RunAsync,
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