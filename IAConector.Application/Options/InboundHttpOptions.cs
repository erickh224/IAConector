using System.Net;

namespace IAConector.Application.Options;

/// <summary>
/// Puerto HTTP de entrada. Solo se abre cuando algo lo necesita (un webhook o una conexión OAuth de MCP en curso) y,
/// por defecto, solo en esta máquina. <c>ASPNETCORE_URLS</c> y <c>urls</c> no se usan.
/// </summary>
public sealed class InboundHttpOptions {
    public const string SectionName = "Http";

    public const string LoopbackAddress = "127.0.0.1";

    /// <summary>
    /// Dirección donde escucha. <c>127.0.0.1</c> por defecto: un túnel (cloudflared, ngrok) o un proxy inverso en la
    /// misma máquina llega igual. <c>0.0.0.0</c> (o una IP de la red) solo si el túnel o el proxy corren en otra
    /// máquina o en Docker: deja el puerto abierto a la red.
    /// </summary>
    public string BindAddress { get; set; } = LoopbackAddress;

    public int Port { get; set; } = 5180;

    /// <summary>La dirección configurada; null si no es una IP válida. Vacío o <c>localhost</c> es la local; <c>*</c> o <c>+</c>, todas.</summary>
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
