using IAConector.Abstractions.Diagnostics;
using IAConector.Application.Services.Hosting;
using IAConector.Worker.Commands;
using IAConector.Worker.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

if(CliRouter.Find(args) is { } cliCommand) {
    return await cliCommand(args);
}

var health = new BotHealth();
var logPath = BotLog.Start(health);
HostApplicationBuilder builder;
try {
    builder = BotHostBuilder.Create(args);
} catch(InvalidDataException ex) {
    return await ExitForInvalidConfigurationAsync(ex);
}

builder.LogStarting(logPath);

if(!BotInstance.TryHoldLock(builder.Configuration, out var instanceLock)) {
    await Log.CloseAndFlushAsync();
    return SingleInstanceLock.AnotherInstanceExitCode;
}

using var heldInstanceLock = instanceLock;
builder.AddBotServices(health);

using var host = builder.Build();
try {
    await host.InitializeAsync();
    await host.RunAsync();
} catch(OptionsValidationException ex) {
    return await ExitForInvalidConfigurationAsync(ex);
}

return Environment.ExitCode;

static async Task<int> ExitForInvalidConfigurationAsync(Exception problem) {
    Log.Fatal("La configuración no es válida: {Problem} Corrígela y vuelve a iniciar el bot. Sale con código {ExitCode}.", problem.Message, BotExitCodes.InvalidConfiguration);
    await Log.CloseAndFlushAsync();
    return BotExitCodes.InvalidConfiguration;
}