using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IAConector.Infra.Anthropic.Options;
using IAConector.Abstractions.Ai;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Anthropic;

public sealed class ClaudeClient : IClaudeClient {

    private static readonly JsonSerializerOptions _jsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<AnthropicOptions> _options;

    public ClaudeClient(HttpClient httpClient, IOptionsMonitor<AnthropicOptions> options) {
        _httpClient = httpClient;
        _options = options;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.CurrentValue.ApiKey);

    public Task<ClaudeResponse> CompleteAsync(ClaudeRequest request, CancellationToken cancellationToken = default) {
        return CompleteWithToolsAsync(request, [], static (_, _) => Task.FromResult(string.Empty), maxToolRounds: 0, cancellationToken);
    }

    public async Task<ClaudeResponse> CompleteWithToolsAsync(
        ClaudeRequest request,
        IReadOnlyList<ClaudeToolDefinition> tools,
        Func<ClaudeToolCall, CancellationToken, Task<string>> executeToolAsync,
        int maxToolRounds = 6,
        CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        if(string.IsNullOrWhiteSpace(options.ApiKey)) {
            throw ClaudeApiErrors.NotConfigured();
        }

        var model = string.IsNullOrWhiteSpace(request.Model) ? options.Model : request.Model!;
        var messages = BuildInitialMessages(request);

        var totalInputTokens = 0;
        var totalOutputTokens = 0;
        var totalCacheReadTokens = 0;
        var totalCacheCreationTokens = 0;
        string? responseModel = null;
        var rounds = Math.Max(0, maxToolRounds);

        for(var round = 0; ; round++) {
            var payload = BuildPayload(request, model, messages, tools, options.ThinkingPrefixMismatchBehavior);

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/v1/messages");
            httpRequest.Headers.Add("x-api-key", options.ApiKey);
            httpRequest.Headers.Add("anthropic-version", options.ApiVersion);
            var betas = BuildBetas(request, options.ThinkingPrefixMismatchBehavior);
            if(betas.Count > 0) {
                httpRequest.Headers.Add("anthropic-beta", string.Join(",", betas));
            }
            httpRequest.Content = new StringContent(JsonSerializer.Serialize(payload, _jsonOptions), Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if(!response.IsSuccessStatusCode) {
                var requestId = response.Headers.TryGetValues(ClaudeApiErrors.RequestIdHeader, out var values) ? values.FirstOrDefault() : null;
                throw ClaudeApiErrors.FromResponse((int)response.StatusCode, responseBody, requestId);
            }

            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            responseModel = root.TryGetProperty("model", out var modelProp) ? modelProp.GetString() : model;

            if(root.TryGetProperty("usage", out var usage)) {
                totalInputTokens += ReadInt(usage, "input_tokens");
                totalOutputTokens += ReadInt(usage, "output_tokens");
                totalCacheReadTokens += ReadInt(usage, "cache_read_input_tokens");
                totalCacheCreationTokens += ReadInt(usage, "cache_creation_input_tokens");
            }

            var content = root.GetProperty("content");
            var stopReason = root.TryGetProperty("stop_reason", out var stopProp) ? stopProp.GetString() : null;

            if(string.Equals(stopReason, ClaudeStopReason.Refusal, StringComparison.Ordinal)) {
                return BuildResponse(content, ClaudeStopReason.Refusal, ReadRefusalCategory(root),
                    totalInputTokens, totalOutputTokens, totalCacheReadTokens, totalCacheCreationTokens, responseModel ?? model);
            }

            var toolUses = content.EnumerateArray().Where(b => b.GetProperty("type").GetString() == "tool_use").ToList();
            var wantsTools = toolUses.Count > 0 && string.Equals(stopReason, ClaudeStopReason.ToolUse, StringComparison.Ordinal);

            if(!wantsTools) {
                return BuildResponse(content, stopReason, null,
                    totalInputTokens, totalOutputTokens, totalCacheReadTokens, totalCacheCreationTokens, responseModel ?? model);
            }

            if(round >= rounds) {
                return BuildResponse(content, ClaudeStopReason.ToolRoundsExhausted, null,
                    totalInputTokens, totalOutputTokens, totalCacheReadTokens, totalCacheCreationTokens, responseModel ?? model);
            }

            messages.Add(new {
                role = ClaudeRoles.Assistant,
                content = JsonSerializer.Deserialize<JsonElement>(content.GetRawText())
            });

            var toolResults = new List<object>();
            foreach(var toolUse in toolUses) {
                var id = toolUse.GetProperty("id").GetString()
                    ?? throw new InvalidOperationException("Claude tool_use without id.");
                var name = toolUse.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("Claude tool_use without name.");
                var inputJson = toolUse.TryGetProperty("input", out var inputProp)
                    ? inputProp.GetRawText()
                    : "{}";

                string toolResultText;
                var isError = false;
                try {
                    toolResultText = await executeToolAsync(new ClaudeToolCall {
                        Id = id,
                        Name = name,
                        InputJson = inputJson
                    }, cancellationToken);
                } catch(Exception ex) {
                    toolResultText = $"Error ejecutando herramienta: {ex.Message}";
                    isError = true;
                }

                toolResults.Add(new {
                    type = "tool_result",
                    tool_use_id = id,
                    content = toolResultText,
                    is_error = isError ? true : (bool?)null
                });
            }

            messages.Add(new {
                role = ClaudeRoles.User,
                content = toolResults
            });
        }
    }

    private const string _mcpClientBeta = "mcp-client-2025-11-20";
    private const string _thinkingBindingBeta = "thinking-binding-controls-2026-08-01";

    private static List<string> BuildBetas(ClaudeRequest request, string? prefixMismatchBehavior) {
        var betas = new List<string>();
        if(request.McpServers.Count > 0) {
            betas.Add(_mcpClientBeta);
        }

        if(!string.IsNullOrWhiteSpace(prefixMismatchBehavior)) {
            betas.Add(_thinkingBindingBeta);
        }

        return betas;
    }

    private static Dictionary<string, object?> BuildPayload(
        ClaudeRequest request, string model, List<object> messages, IReadOnlyList<ClaudeToolDefinition> tools, string? prefixMismatchBehavior) {
        var payload = new Dictionary<string, object?> {
            ["model"] = model,
            ["max_tokens"] = request.MaxTokens,
            ["messages"] = messages
        };

        var system = BuildSystem(request);
        if(system != null) {
            payload["system"] = system;
        }

        if(!string.IsNullOrWhiteSpace(request.Effort)) {
            payload["output_config"] = new { effort = request.Effort };
        }

        if(!string.IsNullOrWhiteSpace(prefixMismatchBehavior)) {
            payload["thinking"] = new {
                type = "adaptive",
                block_binding = new { prefix_mismatch_behavior = prefixMismatchBehavior }
            };
        }

        if(request.McpServers.Count > 0) {
            payload["mcp_servers"] = request.McpServers.Select(s => new {
                type = "url",
                name = s.Name,
                url = s.Url,
                authorization_token = s.AuthorizationToken
            }).ToArray();
        }

        var toolEntries = new List<object>();
        toolEntries.AddRange(tools.Select(t => new {
            name = t.Name,
            description = t.Description,
            input_schema = t.InputSchema
        }));
        toolEntries.AddRange(request.McpServers.Select(s => new {
            type = "mcp_toolset",
            mcp_server_name = s.Name
        }));

        if(toolEntries.Count > 0) {
            payload["tools"] = toolEntries;
        }

        return payload;
    }

    private static object? BuildSystem(ClaudeRequest request) {
        if(string.IsNullOrWhiteSpace(request.SystemPrompt)) {
            return null;
        }

        if(!request.CacheSystemPrompt) {
            return request.SystemPrompt;
        }

        return new object[] {
            new {
                type = "text",
                text = request.SystemPrompt,
                cache_control = new { type = "ephemeral" }
            }
        };
    }

    private static List<object> BuildInitialMessages(ClaudeRequest request) {
        var messages = new List<object>();

        foreach(var message in request.Messages) {
            if(!string.IsNullOrWhiteSpace(message.RawContentJson)) {
                messages.Add(new {
                    role = message.Role,
                    content = JsonSerializer.Deserialize<JsonElement>(message.RawContentJson!)
                });
                continue;
            }

            var blocks = BuildContentBlocks(message.Content);
            if(blocks.Count == 0) {
                continue;
            }

            messages.Add(new {
                role = message.Role,
                content = blocks
            });
        }

        if(messages.Count == 0) {
            messages.Add(new {
                role = ClaudeRoles.User,
                content = new List<object> { new { type = "text", text = "Hola" } }
            });
        }

        return messages;
    }

    private static List<object> BuildContentBlocks(IReadOnlyList<ClaudeContentPart> parts) {
        var contentBlocks = new List<object>();
        foreach(var part in parts) {
            if(!string.IsNullOrWhiteSpace(part.Text)) {
                contentBlocks.Add(new { type = "text", text = part.Text });
                continue;
            }

            if(part.MediaBytes is { Length: > 0 } && !string.IsNullOrWhiteSpace(part.MediaMimeType)) {
                if(part.MediaMimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase)) {
                    contentBlocks.Add(new {
                        type = "document",
                        source = new {
                            type = "base64",
                            media_type = "application/pdf",
                            data = Convert.ToBase64String(part.MediaBytes)
                        }
                    });
                } else if(part.MediaMimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) {
                    contentBlocks.Add(new {
                        type = "image",
                        source = new {
                            type = "base64",
                            media_type = part.MediaMimeType,
                            data = Convert.ToBase64String(part.MediaBytes)
                        }
                    });
                }
            }
        }

        return contentBlocks;
    }

    private static ClaudeResponse BuildResponse(
        JsonElement content, string? stopReason, string? refusalCategory,
        int inputTokens, int outputTokens, int cacheReadTokens, int cacheCreationTokens, string model) {
        return new ClaudeResponse {
            Text = ExtractText(content),
            RawContentJson = content.GetRawText(),
            StopReason = stopReason,
            RefusalCategory = refusalCategory,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            CacheReadInputTokens = cacheReadTokens,
            CacheCreationInputTokens = cacheCreationTokens,
            Model = model
        };
    }

    private static string ExtractText(JsonElement content) {
        var parts = content.EnumerateArray()
            .Where(b => b.GetProperty("type").GetString() == "text")
            .Select(b => b.TryGetProperty("text", out var textProp) ? textProp.GetString() : null)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();

        return parts.Count == 0 ? string.Empty : string.Join("\n\n", parts);
    }

    private static string? ReadRefusalCategory(JsonElement root) {
        if(root.TryGetProperty("stop_details", out var details) && details.ValueKind == JsonValueKind.Object) {
            return details.TryGetProperty("category", out var category) ? category.GetString() : null;
        }
        return null;
    }

    private static int ReadInt(JsonElement element, string propertyName) {
        return element.TryGetProperty(propertyName, out var prop) && prop.TryGetInt32(out var value) ? value : 0;
    }
}
