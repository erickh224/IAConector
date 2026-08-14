using System.Diagnostics;
using System.Text;
using System.Text.Json;
using IAConector.Application.Services.Logger;
using IAConector.Domain.Tools;

namespace IAConector.Api.Filters;

public class LoggingMiddleware {

    private static readonly JsonSerializerOptions _jsonOptions = MaxxaJsonSerializerOptions.Logging;

    private readonly RequestDelegate _next;
    private readonly ILogger<LoggingMiddleware> _logger;
    private readonly IServiceProvider _serviceProvider;

    public LoggingMiddleware(RequestDelegate next, ILogger<LoggingMiddleware> logger, IServiceProvider serviceProvider) {
        _next = next;
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    public async Task InvokeAsync(HttpContext context) {
        var request = context.Request;
        var requestQueryString = request.QueryString.Value;
        var traceIdentifier = context.TraceIdentifier;
        var vTitleMessage = $"Log Request => traceIdentifier:{traceIdentifier}";

        var result = new ResponseRecord {
            Method = context.Request?.Method!,
            Path = context.Request?.Path.Value!,
            QueryString = requestQueryString!,
        };

        var watch = Stopwatch.StartNew();

        try {
            await _next(context);
            watch.Stop();
            result.TotalMilliseconds = $"{watch.ElapsedMilliseconds}ms";
            result.TotalSeconds = $"{watch.Elapsed.TotalSeconds}s";
            result.StatusCode = context.Response?.StatusCode;
            result.BodyContent = await ReadRequestBodyAsync(request);
            var bodyJson = JsonSerializer.Serialize(result, _jsonOptions);

            _logger.LogInformation($"{vTitleMessage} || {bodyJson}");

        } catch(Exception ex) {
            watch.Stop();
            result.TotalMilliseconds = $"{watch.ElapsedMilliseconds}ms";
            result.TotalSeconds = $"{watch.Elapsed.TotalSeconds}s";
            result.StatusCode = context.Response?.StatusCode;
            result.BodyContent = await ReadRequestBodyAsync(request);
            var bodyJson = JsonSerializer.Serialize(result, _jsonOptions);

            _logger.LogError(ex, $"{vTitleMessage} || {bodyJson}");

            using(var scope = _serviceProvider.CreateScope()) {
                var _loggerAppService = scope.ServiceProvider.GetRequiredService<ILoggerAppService>();
                await _loggerAppService.WriteExceptionOnTable(vTitleMessage, bodyJson, "Middleware");
                throw;
            }
        }
    }

    private static async Task<string> ReadRequestBodyAsync(HttpRequest request) {
        if(request.ContentLength is null or 0) {
            return string.Empty;
        }
        request.EnableBuffering();
        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var bodyAsText = await reader.ReadToEndAsync();
        request.Body.Position = 0;

        try {
            using var document = JsonDocument.Parse(bodyAsText);
            return JsonSerializer.Serialize(document.RootElement, _jsonOptions);
        } catch(JsonException) {
            return bodyAsText;
        }
    }

    private record ResponseRecord {
        public string Method { get; set; } = string.Empty;
        public int? StatusCode { get; set; }
        public string Path { get; set; } = string.Empty;
        public string TotalMilliseconds { get; set; } = string.Empty;
        public string TotalSeconds { get; set; } = string.Empty;
        public string QueryString { get; set; } = string.Empty;
        public string BodyContent { get; set; } = string.Empty;
    }
}
