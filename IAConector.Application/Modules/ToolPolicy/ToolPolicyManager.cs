using System.Text.RegularExpressions;
using IAConector.Application.Options;
using IAConector.Domain.Tools;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ToolPolicy;

internal class ToolPolicyManager : IToolPolicyManager {

    private readonly IOptionsMonitor<ToolPolicyOptions> _options;

    public ToolPolicyManager(IOptionsMonitor<ToolPolicyOptions> options) {
        _options = options;
    }

    public string Evaluate(string toolName) {
        var options = _options.CurrentValue;
        foreach(var rule in options.Rules) {
            if(MatchesGlob(toolName, rule.Match)) {
                return Normalize(rule.Action);
            }
        }

        return Normalize(options.Default);
    }

    private static string Normalize(string? action) {
        return action?.Trim().ToLowerInvariant() switch {
            ToolPolicyAction.Allow => ToolPolicyAction.Allow,
            ToolPolicyAction.Deny => ToolPolicyAction.Deny,
            _ => ToolPolicyAction.Ask
        };
    }

    /// <summary>Glob mínimo: sólo <c>*</c> como comodín, el resto se matchea literal.</summary>
    private static bool MatchesGlob(string input, string pattern) {
        if(string.IsNullOrWhiteSpace(pattern)) {
            return false;
        }

        var regexPattern = "^" + string.Join(".*", Regex.Split(pattern, @"\*").Select(Regex.Escape)) + "$";
        return Regex.IsMatch(input, regexPattern, RegexOptions.IgnoreCase);
    }
}
