namespace IAConector.Application.Options;

public sealed class BotInstanceOptions {
    public const string SectionName = "Bot";

    public bool SingleInstance { get; set; } = true;

    public string InstanceLockPath { get; set; } = string.Empty;
}
