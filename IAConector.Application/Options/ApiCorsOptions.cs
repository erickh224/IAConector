namespace IAConector.Application.Options;

/// <summary>
/// Orígenes que pueden llamar a la API desde un navegador. Sin entradas solo pasan los de la propia máquina
/// (localhost, 127.0.0.1, ::1, en cualquier puerto): ninguna página de internet puede llamar a la API, que corre local.
/// </summary>
public sealed class ApiCorsOptions {
    public const string SectionName = "Cors";

    /// <summary>Orígenes exactos además de los locales, por ejemplo "https://panel.midominio.cl".</summary>
    public List<string> AllowedOrigins { get; set; } = [];

    /// <summary>False: tampoco se aceptan los orígenes locales, solo los de <see cref="AllowedOrigins"/>.</summary>
    public bool AllowLoopbackOrigins { get; set; } = true;

    public bool IsOriginAllowed(string? origin) {
        if(string.IsNullOrWhiteSpace(origin) || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) {
            return false;
        }

        if(AllowLoopbackOrigins && uri.IsLoopback) {
            return true;
        }

        var normalized = uri.GetLeftPart(UriPartial.Authority);
        return AllowedOrigins.Any(allowed =>
            Uri.TryCreate(allowed?.Trim(), UriKind.Absolute, out var allowedUri)
            && string.Equals(allowedUri.GetLeftPart(UriPartial.Authority), normalized, StringComparison.OrdinalIgnoreCase));
    }
}
