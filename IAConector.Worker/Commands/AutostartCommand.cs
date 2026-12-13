using System.Text;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

internal static class AutostartCommand {

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        var configuration = ClientConfiguration.Load(UserConfigFile.ResolvePath());
        var instance = configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
        var lockPath = SingleInstanceLock.ResolvePath(instance.InstanceLockPath);
        var host = BotServiceControl.CurrentHost(Environment.ProcessPath ?? BotServiceControl.BotProcessName);
        var context = new AutostartCliContext(BotServiceControl.AutostartRequestFor(host, lockPath), SystemCommands.Instance, BotServiceControl.ExecuteAsync);
        return await AutostartCli.RunAsync(args, context, Console.Out);
    }
}