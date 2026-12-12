using IAConector.Abstractions.Ai;

namespace IAConector.Application.Modules.ChatAssistant;

internal static class ClaudeApiFailureText {

    private const string _herdrAlternative = " Las sesiones de herdr siguen funcionando: abre una con /nuevo <carpeta> o escribe en el tema de una sesión.";

    public static string NotConfigured(bool herdrAvailable) {
        return "ℹ️ No hay una clave de Anthropic configurada, así que el asistente general está apagado." +
            (herdrAvailable ? _herdrAlternative : " Pídele al owner que la configure en Anthropic:ApiKey.");
    }

    public static string? For(ClaudeApiFailure failure, bool herdrAvailable) {
        var herdr = herdrAvailable ? _herdrAlternative : string.Empty;
        return failure switch {
            ClaudeApiFailure.NotConfigured => NotConfigured(herdrAvailable),
            ClaudeApiFailure.Billing => "⚠️ La cuenta de Anthropic no tiene saldo: carga créditos en console.anthropic.com o quita la clave para usar solo las sesiones de herdr.",
            ClaudeApiFailure.Authentication => "⚠️ Anthropic no aceptó la clave: no es válida o la revocaron. Revisa Anthropic:ApiKey en la configuración (las claves están en console.anthropic.com)." + herdr,
            ClaudeApiFailure.PermissionDenied => "⚠️ La clave de Anthropic no tiene permiso para el modelo o la función que uso: revisa la clave y Anthropic:Model en la configuración." + herdr,
            ClaudeApiFailure.RateLimited => "⏳ Anthropic está limitando las consultas de esta cuenta: espera un momento y vuelve a intentarlo.",
            ClaudeApiFailure.Overloaded => "⏳ Anthropic está sobrecargado en este momento: intenta de nuevo en unos minutos.",
            ClaudeApiFailure.ServiceError => "⚠️ Anthropic tuvo un problema de su lado: intenta de nuevo en unos minutos.",
            _ => null
        };
    }
}
