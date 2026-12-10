using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using IAConector.Infra.ClaudeCode.Options;
using IAConector.Abstractions.Agents;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.ClaudeCode;

/// <summary>
/// Lanza <c>claude -p "&lt;prompt&gt;" --output-format stream-json</c> como proceso hijo y traduce
/// cada línea de stdout (JSON por línea, verificado a mano contra el CLI real — la doc pública no
/// publica el schema completo) a <see cref="AgentEvent"/>. En Windows <c>claude</c> es un .exe nativo,
/// así que a diferencia de npx no hace falta pasar por cmd.exe.
/// </summary>
internal sealed class ClaudeCodeAgentRunner : ILocalAgentRunner {

    private readonly IOptionsMonitor<ClaudeCodeOptions> _options;
    private readonly ILogger<ClaudeCodeAgentRunner> _logger;

    public ClaudeCodeAgentRunner(IOptionsMonitor<ClaudeCodeOptions> options, ILogger<ClaudeCodeAgentRunner> logger) {
        _options = options;
        _logger = logger;
    }

    public async IAsyncEnumerable<AgentEvent> RunAsync(AgentTaskRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var timeoutSeconds = request.TimeoutSeconds > 0 ? request.TimeoutSeconds : options.DefaultTimeoutSeconds;
        var allowedTools = request.AllowedTools.Count > 0 ? request.AllowedTools : options.DefaultAllowedTools;
        var permissionMode = string.IsNullOrWhiteSpace(request.PermissionMode) ? options.PermissionMode : request.PermissionMode;

        var startInfo = new ProcessStartInfo {
            FileName = options.ExecutablePath,
            WorkingDirectory = request.WorkingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-p");
        startInfo.ArgumentList.Add(request.Prompt);
        startInfo.ArgumentList.Add("--output-format");
        startInfo.ArgumentList.Add("stream-json");
        startInfo.ArgumentList.Add("--verbose");
        startInfo.ArgumentList.Add("--permission-mode");
        startInfo.ArgumentList.Add(permissionMode);
        if(allowedTools.Count > 0) {
            startInfo.ArgumentList.Add("--allowedTools");
            startInfo.ArgumentList.Add(string.Join(" ", allowedTools));
        }
        if(!string.IsNullOrWhiteSpace(request.ResumeSessionId)) {
            startInfo.ArgumentList.Add("--resume");
            startInfo.ArgumentList.Add(request.ResumeSessionId);
        }

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        _ = Task.Run(() => DrainStderrAsync(process, request.WorkingDirectory), CancellationToken.None);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var sawResult = false;
        var timedOut = false;
        while(true) {
            string? line;
            try {
                line = await process.StandardOutput.ReadLineAsync(timeoutCts.Token);
            } catch(OperationCanceledException) when(timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested) {
                timedOut = true;
                break;
            }

            if(line == null) {
                break;
            }
            if(string.IsNullOrWhiteSpace(line)) {
                continue;
            }

            var agentEvent = TryParseLine(line, _logger);
            if(agentEvent == null) {
                continue;
            }

            if(agentEvent.Kind is AgentEventKind.Completed or AgentEventKind.Failed) {
                sawResult = true;
            }

            yield return agentEvent;
        }

        if(timedOut) {
            TryKill(process);
            yield return new AgentEvent { Kind = AgentEventKind.Failed, Text = $"La tarea superó el timeout de {timeoutSeconds}s y se cortó." };
            yield break;
        }

        await process.WaitForExitAsync(cancellationToken);
        if(!sawResult && process.ExitCode != 0) {
            yield return new AgentEvent { Kind = AgentEventKind.Failed, Text = $"claude terminó con código {process.ExitCode} sin emitir un evento 'result'." };
        }
    }

    private static void TryKill(Process process) {
        try {
            if(!process.HasExited) {
                process.Kill(entireProcessTree: true);
            }
        } catch {
            // best-effort
        }
    }

    private async Task DrainStderrAsync(Process process, string workingDirectory) {
        try {
            string? line;
            while((line = await process.StandardError.ReadLineAsync()) != null) {
                if(!string.IsNullOrWhiteSpace(line)) {
                    _logger.LogWarning("[claude stderr, cwd={Cwd}] {Line}", workingDirectory, line);
                }
            }
        } catch {
            // best-effort: perder stderr no debe tumbar la tarea.
        }
    }

    private static AgentEvent? TryParseLine(string line, ILogger logger) {
        try {
            return ParseLine(line);
        } catch(Exception ex) {
            logger.LogWarning(ex, "Línea de claude no se pudo interpretar: {Line}", line);
            return null;
        }
    }

    private static AgentEvent? ParseLine(string line) {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        var type = root.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
        var sessionId = root.TryGetProperty("session_id", out var sessionProp) ? sessionProp.GetString() : null;

        switch(type) {
            case "system" when root.TryGetProperty("subtype", out var subtypeProp) && subtypeProp.GetString() == "init":
                return new AgentEvent { Kind = AgentEventKind.Started, SessionId = sessionId };

            case "assistant":
                return ParseAssistantMessage(root, sessionId);

            case "user":
                return ParseToolResult(root, sessionId);

            case "result": {
                var isError = root.TryGetProperty("is_error", out var errProp) && errProp.GetBoolean();
                var resultText = root.TryGetProperty("result", out var resultProp) ? resultProp.GetString() : null;
                var cost = root.TryGetProperty("total_cost_usd", out var costProp) && costProp.TryGetDouble(out var costValue) ? costValue : (double?)null;
                var stopReason = root.TryGetProperty("stop_reason", out var stopProp) ? stopProp.GetString() : null;

                return new AgentEvent {
                    Kind = isError ? AgentEventKind.Failed : AgentEventKind.Completed,
                    SessionId = sessionId,
                    Text = resultText,
                    TotalCostUsd = cost,
                    StopReason = stopReason
                };
            }

            default:
                // rate_limit_event, system/post_turn_summary, system/task_summary, etc.: sólo narración, no hace falta modelarlos.
                return null;
        }
    }

    private static AgentEvent? ParseAssistantMessage(JsonElement root, string? sessionId) {
        if(!root.TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) {
            return null;
        }

        foreach(var block in content.EnumerateArray()) {
            var blockType = block.TryGetProperty("type", out var blockTypeProp) ? blockTypeProp.GetString() : null;

            if(blockType == "text" && block.TryGetProperty("text", out var textProp)) {
                var text = textProp.GetString();
                if(!string.IsNullOrEmpty(text)) {
                    return new AgentEvent { Kind = AgentEventKind.AssistantText, SessionId = sessionId, Text = text };
                }
            }

            if(blockType == "tool_use") {
                var name = block.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
                var id = block.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                var input = block.TryGetProperty("input", out var inputProp) ? inputProp.GetRawText() : "{}";
                return new AgentEvent { Kind = AgentEventKind.ToolUse, SessionId = sessionId, ToolName = name, ToolUseId = id, ToolInputJson = input };
            }
        }

        return null;
    }

    private static AgentEvent? ParseToolResult(JsonElement root, string? sessionId) {
        if(!root.TryGetProperty("message", out var message) || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) {
            return null;
        }

        foreach(var block in content.EnumerateArray()) {
            if(!block.TryGetProperty("type", out var blockTypeProp) || blockTypeProp.GetString() != "tool_result") {
                continue;
            }

            var toolUseId = block.TryGetProperty("tool_use_id", out var idProp) ? idProp.GetString() : null;
            var isError = block.TryGetProperty("is_error", out var errorProp) && errorProp.ValueKind == JsonValueKind.True;
            var text = ExtractToolResultText(block);
            return new AgentEvent { Kind = AgentEventKind.ToolResult, SessionId = sessionId, ToolUseId = toolUseId, ToolResultText = text, ToolIsError = isError };
        }

        return null;
    }

    private static string ExtractToolResultText(JsonElement toolResultBlock) {
        if(!toolResultBlock.TryGetProperty("content", out var content)) {
            return string.Empty;
        }

        if(content.ValueKind == JsonValueKind.String) {
            return content.GetString() ?? string.Empty;
        }

        if(content.ValueKind == JsonValueKind.Array) {
            return string.Join("\n", content.EnumerateArray()
                .Where(b => b.TryGetProperty("type", out var t) && t.GetString() == "text")
                .Select(b => b.TryGetProperty("text", out var tx) ? tx.GetString() : null)
                .Where(t => !string.IsNullOrEmpty(t)));
        }

        return content.GetRawText();
    }
}
