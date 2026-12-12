using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace IAConector.Infra.Mcp.Transport;

/// <summary>
/// Un server MCP local, hablado por stdio con framing JSON-RPC 2.0 (un mensaje por línea, sin
/// saltos de línea embebidos — es lo que exige el transporte stdio de MCP). Maneja el handshake
/// (<c>initialize</c> + <c>notifications/initialized</c>), correlación de respuestas por <c>id</c>,
/// y arranque lazy con un piso mínimo entre reintentos para no hacer spin si el comando está roto.
/// </summary>
internal sealed class McpStdioServerProcess : IAsyncDisposable {

    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly TimeSpan _minRestartInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(30);

    private readonly string _serverName;
    private readonly string _command;
    private readonly IReadOnlyList<string> _args;
    private readonly string? _workingDirectory;
    private readonly ILogger _logger;

    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();

    private int _nextId;
    private Process? _process;
    private Task? _readLoop;
    private Task? _stderrLoop;
    private bool _initialized;
    private DateTime _lastStartAttemptUtc = DateTime.MinValue;

    public McpStdioServerProcess(string serverName, string command, IReadOnlyList<string> args, string? workingDirectory, ILogger logger) {
        _serverName = serverName;
        _command = command;
        _args = args;
        _workingDirectory = workingDirectory;
        _logger = logger;
    }

    public async Task<JsonElement> ListToolsAsync(CancellationToken cancellationToken) {
        await EnsureStartedAsync(cancellationToken);
        return await SendRequestAsync("tools/list", new { }, cancellationToken);
    }

    public async Task<JsonElement> CallToolAsync(string toolName, JsonElement arguments, CancellationToken cancellationToken) {
        await EnsureStartedAsync(cancellationToken);
        return await SendRequestAsync("tools/call", new { name = toolName, arguments }, cancellationToken);
    }

    public async Task EnsureStartedAsync(CancellationToken cancellationToken) {
        if(_initialized) {
            return;
        }

        await _startLock.WaitAsync(cancellationToken);
        try {
            if(_initialized) {
                return;
            }

            var sinceLastAttempt = DateTime.UtcNow - _lastStartAttemptUtc;
            if(sinceLastAttempt < _minRestartInterval) {
                throw new InvalidOperationException($"El MCP local '{_serverName}' se reinició hace muy poco; esperá unos segundos y reintentá.");
            }
            _lastStartAttemptUtc = DateTime.UtcNow;

            StartProcess();
            await SendRequestAsync("initialize", new {
                protocolVersion = "2025-06-18",
                capabilities = new { },
                clientInfo = new { name = "IAConector", version = "1.0.0" }
            }, cancellationToken);
            await WriteRawAsync(new Dictionary<string, object?> {
                ["jsonrpc"] = "2.0",
                ["method"] = "notifications/initialized"
            }, cancellationToken);

            _initialized = true;
            _logger.LogInformation("MCP local '{Server}' inicializado ({Command}).", _serverName, _command);
        } finally {
            _startLock.Release();
        }
    }

    private void StartProcess() {
        var startInfo = new ProcessStartInfo {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if(OperatingSystem.IsWindows()) {
            // npx/npm/yarn (y uvx si viene de un venv con pip) son shims .cmd en Windows: CreateProcess
            // no puede ejecutar un .cmd directo (no es un binario) — hay que pasar por cmd.exe /c.
            startInfo.FileName = "cmd.exe";
            startInfo.ArgumentList.Add("/c");
            startInfo.ArgumentList.Add(_command);
            foreach(var arg in _args) {
                startInfo.ArgumentList.Add(arg);
            }
        } else {
            startInfo.FileName = _command;
            foreach(var arg in _args) {
                startInfo.ArgumentList.Add(arg);
            }
        }

        if(!string.IsNullOrWhiteSpace(_workingDirectory)) {
            startInfo.WorkingDirectory = _workingDirectory;
        }

        _process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"No se pudo iniciar el MCP local '{_serverName}' ({_command}).");
        _readLoop = Task.Run(() => ReadLoopAsync(_process));
        _stderrLoop = Task.Run(() => StderrLoopAsync(_process));
    }

    private async Task<JsonElement> SendRequestAsync(string method, object? paramsObj, CancellationToken cancellationToken) {
        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;

        await WriteRawAsync(new Dictionary<string, object?> {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
            ["params"] = paramsObj
        }, cancellationToken);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_requestTimeout);
        await using var registration = timeoutCts.Token.Register(() =>
            tcs.TrySetException(new TimeoutException($"El MCP local '{_serverName}' no respondió a '{method}' a tiempo.")));

        try {
            return await tcs.Task;
        } finally {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task WriteRawAsync(object message, CancellationToken cancellationToken) {
        if(_process is not { HasExited: false }) {
            throw new InvalidOperationException($"El MCP local '{_serverName}' no está corriendo.");
        }

        var json = JsonSerializer.Serialize(message, _jsonOptions);
        await _writeLock.WaitAsync(cancellationToken);
        try {
            await _process.StandardInput.WriteLineAsync(json);
            await _process.StandardInput.FlushAsync(cancellationToken);
        } finally {
            _writeLock.Release();
        }
    }

    private async Task ReadLoopAsync(Process process) {
        try {
            string? line;
            while((line = await process.StandardOutput.ReadLineAsync()) != null) {
                if(!string.IsNullOrWhiteSpace(line)) {
                    HandleIncomingLine(line);
                }
            }
        } catch(Exception ex) {
            _logger.LogWarning(ex, "Se cortó la lectura de stdout del MCP local '{Server}'.", _serverName);
        } finally {
            _initialized = false;
            FailAllPending(new InvalidOperationException($"El MCP local '{_serverName}' cerró la conexión."));
        }
    }

    private async Task StderrLoopAsync(Process process) {
        try {
            string? line;
            while((line = await process.StandardError.ReadLineAsync()) != null) {
                if(!string.IsNullOrWhiteSpace(line)) {
                    _logger.LogWarning("[{Server} stderr] {Line}", _serverName, line);
                }
            }
        } catch {
            // best-effort: perder el stream de stderr no debe tumbar el server.
        }
    }

    private void HandleIncomingLine(string line) {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;

        if(!root.TryGetProperty("id", out var idProp) || idProp.ValueKind == JsonValueKind.Null) {
            // Notificación del server (ej. notifications/tools/list_changed): nada la está esperando todavía.
            return;
        }

        if(!idProp.TryGetInt32(out var id) || !_pending.TryRemove(id, out var tcs)) {
            return;
        }

        if(root.TryGetProperty("error", out var errorProp)) {
            var message = errorProp.TryGetProperty("message", out var messageProp) ? messageProp.GetString() : "error MCP sin mensaje";
            tcs.TrySetException(new InvalidOperationException($"MCP local '{_serverName}': {message}"));
            return;
        }

        var result = root.TryGetProperty("result", out var resultProp) ? resultProp.Clone() : default;
        tcs.TrySetResult(result);
    }

    private void FailAllPending(Exception ex) {
        foreach(var id in _pending.Keys.ToList()) {
            if(_pending.TryRemove(id, out var tcs)) {
                tcs.TrySetException(ex);
            }
        }
    }

    public async ValueTask DisposeAsync() {
        if(_process is { HasExited: false } process) {
            try {
                process.Kill(entireProcessTree: true);
            } catch {
                // best-effort: si ya murió o no se puede matar, seguimos con el cleanup igual.
            }
        }

        _process?.Dispose();

        if(_readLoop != null) {
            try { await _readLoop; } catch { /* ya reportado en el loop */ }
        }
        if(_stderrLoop != null) {
            try { await _stderrLoop; } catch { /* best-effort */ }
        }
    }
}
