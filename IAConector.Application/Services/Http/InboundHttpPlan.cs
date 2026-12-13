using Microsoft.Extensions.Configuration;

namespace IAConector.Application.Services.Http;

public static class InboundHttpPlan {

    public static IReadOnlyList<string> PermanentReasons(IConfiguration configuration) {
        var reasons = new List<string>();
        if(configuration.GetValue<bool>("Telegram:Enabled") && !configuration.GetValue("Telegram:UsePolling", true)) {
            reasons.Add("webhook de Telegram");
        }

        return reasons;
    }
}
