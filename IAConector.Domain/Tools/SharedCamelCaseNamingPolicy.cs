using System.Text.Json;

namespace IAConector.Domain.Tools;

public class SharedCamelCaseNamingPolicy : JsonNamingPolicy {
    public static SharedCamelCaseNamingPolicy Instance { get; } = new SharedCamelCaseNamingPolicy();

    public override string ConvertName(string name) {
        return name.ToLowerInvariant();
    }
}