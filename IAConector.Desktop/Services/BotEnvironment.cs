using IAConector.Application.Services.Hosting;
using IAConector.Infra.LocalControl;
using Microsoft.Extensions.Configuration;

namespace IAConector.Desktop.Services;

public sealed record BotEnvironmentSnapshot(
    BotLocations Locations,
    LocalControlEndpoint? Endpoint,
    string? EndpointProblem,
    bool UserConfigExists,
    bool HasBotToken,
    string? AssistantName);

public interface IBotEnvironment {
    BotEnvironmentSnapshot Current { get; }

    BotEnvironmentSnapshot Reload();
}

internal sealed class BotEnvironment : IBotEnvironment {

    private readonly string _contentRoot;

    public BotEnvironment(string contentRoot) {
        _contentRoot = contentRoot;
        Current = Read();
    }

    public BotEnvironmentSnapshot Current { get; private set; }

    public BotEnvironmentSnapshot Reload() {
        Current = Read();
        return Current;
    }

    private BotEnvironmentSnapshot Read() {
        var userConfigPath = UserConfigFile.ResolvePath();
        IConfiguration configuration;
        try {
            configuration = ClientConfiguration.Load(userConfigPath, _contentRoot);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or FormatException or UnauthorizedAccessException) {
            configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        }

        var locations = BotLocations.Read(configuration, userConfigPath);
        LocalControlEndpoint? endpoint = null;
        string? problem = null;
        if(!locations.LocalControl.Enabled) {
            problem = "El canal local está apagado en la configuración (LocalControl:Enabled=false).";
        } else {
            try {
                endpoint = LocalControlEndpoint.Resolve(locations.DataDirectory, locations.LocalControl.Endpoint);
            } catch(ArgumentException ex) {
                problem = ex.Message;
            }
        }

        var controllerOn = bool.TryParse(configuration["Herdr:Controller:Enabled"], out var on) && on;
        var assistant = controllerOn ? configuration["Herdr:Controller:Name"] ?? UserConfigSetupInput.DefaultAssistantName : null;
        return new BotEnvironmentSnapshot(
            locations,
            endpoint,
            problem,
            File.Exists(userConfigPath),
            !string.IsNullOrWhiteSpace(configuration["Telegram:BotToken"]),
            string.IsNullOrWhiteSpace(assistant) ? null : assistant.Trim());
    }
}