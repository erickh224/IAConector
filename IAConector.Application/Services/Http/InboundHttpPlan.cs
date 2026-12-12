using Microsoft.Extensions.Configuration;

namespace IAConector.Application.Services.Http;

/// <summary>Qué canales necesitan el puerto HTTP abierto todo el tiempo. Sin ninguno, no se abre al arrancar.</summary>
public static class InboundHttpPlan {

    public static IReadOnlyList<string> PermanentReasons(IConfiguration configuration) {
        var reasons = new List<string>();
        if(configuration.GetValue<bool>("Telegram:Enabled") && !configuration.GetValue("Telegram:UsePolling", true)) {
            reasons.Add("webhook de Telegram");
        }

        if(configuration.GetValue<bool>("WhatsApp:Enabled")) {
            reasons.Add("webhook de WhatsApp");
        }

        if(configuration.GetValue<bool>("GoogleChat:Enabled")) {
            reasons.Add("webhook de Google Chat");
        }

        return reasons;
    }
}
