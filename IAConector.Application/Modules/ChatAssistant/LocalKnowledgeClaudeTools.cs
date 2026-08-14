using System.Text.Json;
using Maxxa.Shared.Abstractions.Ai;
using Maxxa.Shared.Abstractions.Knowledge;

namespace IAConector.Application.Modules.ChatAssistant;

internal static class LocalKnowledgeClaudeTools {

    public const string ListDocuments = "list_local_documents";
    public const string SearchDocuments = "search_local_documents";
    public const string ReadDocument = "read_local_document";
    public const string SendDocument = "send_local_document";

    public static IReadOnlyList<ClaudeToolDefinition> All { get; } = [
        new ClaudeToolDefinition {
            Name = ListDocuments,
            Description =
                "Lista archivos y carpetas dentro del sandbox local IA-test. " +
                "Usa path relativo opcional (ej. 'notas' o ''). Solo puede ver esa carpeta.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object> {
                    ["path"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Carpeta relativa dentro de IA-test. Vacío = raíz."
                    }
                }
            }
        },
        new ClaudeToolDefinition {
            Name = SearchDocuments,
            Description =
                "Busca por nombre de archivo o contenido de texto dentro de IA-test. " +
                "Úsala cuando el usuario pide encontrar información o un documento.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object> {
                    ["query"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Texto a buscar en nombres o contenido."
                    }
                },
                ["required"] = new[] { "query" }
            }
        },
        new ClaudeToolDefinition {
            Name = ReadDocument,
            Description =
                "Lee el contenido de un archivo de texto dentro de IA-test usando su ruta relativa. " +
                "Úsala para analizar o responder con base en el documento.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object> {
                    ["path"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Ruta relativa del archivo (ej. 'README.md' o 'notas/demo.txt')."
                    }
                },
                ["required"] = new[] { "path" }
            }
        },
        new ClaudeToolDefinition {
            Name = SendDocument,
            Description =
                "Envía un archivo de IA-test al chat como adjunto descargable (Telegram). " +
                "Úsala cuando el usuario pida el archivo, descargarlo, mandárselo o adjuntarlo. " +
                "No pegues el binario en el texto; encola el envío con esta herramienta.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object> {
                    ["path"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Ruta relativa del archivo a enviar (ej. 'demo-pg.txt')."
                    },
                    ["caption"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Leyenda corta opcional para el adjunto."
                    }
                },
                ["required"] = new[] { "path" }
            }
        }
    ];

    public static async Task<string> ExecuteAsync(
        ILocalKnowledgeStore store,
        ClaudeToolCall call,
        IList<PendingLocalDocumentSend> pendingSends,
        CancellationToken cancellationToken) {
        using var input = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.InputJson) ? "{}" : call.InputJson);
        var root = input.RootElement;

        switch(call.Name) {
            case ListDocuments: {
                var path = GetOptionalString(root, "path");
                var items = await store.ListAsync(path, cancellationToken);
                return JsonSerializer.Serialize(new {
                    count = items.Count,
                    items = items.Select(i => new {
                        path = i.RelativePath,
                        is_directory = i.IsDirectory,
                        size_bytes = i.SizeBytes
                    })
                });
            }
            case SearchDocuments: {
                var query = GetRequiredString(root, "query");
                var hits = await store.SearchAsync(query, cancellationToken);
                return JsonSerializer.Serialize(new {
                    count = hits.Count,
                    hits = hits.Select(h => new {
                        path = h.RelativePath,
                        match_kind = h.MatchKind,
                        snippet = h.Snippet
                    })
                });
            }
            case ReadDocument: {
                var path = GetRequiredString(root, "path");
                var content = await store.ReadAsync(path, cancellationToken);
                return JsonSerializer.Serialize(new {
                    path = content.RelativePath,
                    size_bytes = content.SizeBytes,
                    truncated = content.Truncated,
                    text = content.Text
                });
            }
            case SendDocument: {
                var path = GetRequiredString(root, "path");
                var caption = GetOptionalString(root, "caption");
                if(pendingSends.Count >= store.MaxSendFilesPerTurn) {
                    throw new InvalidOperationException($"Solo se pueden enviar hasta {store.MaxSendFilesPerTurn} archivos por mensaje.");
                }

                var file = await store.OpenFileAsync(path, cancellationToken);
                if(pendingSends.Any(p => p.File.RelativePath.Equals(file.RelativePath, StringComparison.OrdinalIgnoreCase))) {
                    return JsonSerializer.Serialize(new {
                        queued = true,
                        already_queued = true,
                        path = file.RelativePath,
                        file_name = file.FileName,
                        size_bytes = file.SizeBytes
                    });
                }

                pendingSends.Add(new PendingLocalDocumentSend {
                    File = file,
                    Caption = caption
                });

                return JsonSerializer.Serialize(new {
                    queued = true,
                    path = file.RelativePath,
                    file_name = file.FileName,
                    size_bytes = file.SizeBytes,
                    message = "Archivo encolado. Se enviará al chat como adjunto después de tu respuesta de texto."
                });
            }
            default:
                return $"Herramienta desconocida: {call.Name}";
        }
    }

    private static string? GetOptionalString(JsonElement root, string propertyName) {
        if(!root.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.String) {
            return null;
        }

        var value = prop.GetString();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string GetRequiredString(JsonElement root, string propertyName) {
        var value = GetOptionalString(root, propertyName);
        if(string.IsNullOrWhiteSpace(value)) {
            throw new InvalidOperationException($"Falta el parámetro '{propertyName}'.");
        }

        return value;
    }
}

internal sealed class PendingLocalDocumentSend {
    public required LocalDocumentFile File { get; init; }
    public string? Caption { get; init; }
}
