using System.Net;

namespace IAConector.Application.Options;

public sealed class InboundHttpOptions {
    public const string SectionName = "Http";

    public const string LoopbackAddress = "127.0.0.1";

    public string BindAddress { get; set; } = LoopbackAddress;

    public int Port { get; set; } = 5180;

    public IPAddress? ResolveAddress() {
        var value = BindAddress?.Trim();
        if(string.IsNullOrEmpty(value) || value.Equals("localhost", StringComparison.OrdinalIgnoreCase)) {
            return IPAddress.Loopback;
        }

        if(value is "*" or "+") {
            return IPAddress.Any;
        }

        return IPAddress.TryParse(value, out var address) ? address : null;
    }
}
