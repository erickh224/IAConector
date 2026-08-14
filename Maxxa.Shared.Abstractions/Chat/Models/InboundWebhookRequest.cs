namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class InboundWebhookRequest {
    public string HttpMethod { get; init; } = null!;
    public IReadOnlyDictionary<string, string> QueryParameters { get; init; } = new Dictionary<string, string>();
    public string RawBody { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();
}
