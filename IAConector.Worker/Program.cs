using IAConector.Abstractions.Diagnostics;
using IAConector.Application.Services.Hosting;
using IAConector.Worker.Commands;
using IAConector.Worker.Hosting;
using Serilog;

if(CliRouter.Find(args) is { } cliCommand) {
    return await cliCommand(args);
}

var health = new BotHealth();
var logPath = BotLog.Start(health);
var builder = BotHostBuilder.Create(args);
builder.LogStarting(logPath);

if(!BotInstance.TryHoldLock(builder.Configuration, out var instanceLock)) {
    await Log.CloseAndFlushAsync();
    return SingleInstanceLock.AnotherInstanceExitCode;
}

using var heldInstanceLock = instanceLock;
builder.AddBotServices(health);

using var host = builder.Build();
await host.InitializeAsync();
await host.RunAsync();
return Environment.ExitCode;
