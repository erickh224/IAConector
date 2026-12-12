using System.Globalization;
using System.Text.Json.Serialization;


using IAConector.Api.Commands;
using IAConector.Api.Endpoints;
using IAConector.Api.Filters;
using IAConector.Api.Services.Chat;
using IAConector.Api.Services.Security;
using IAConector.Api.Setup;
using IAConector.Application;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Options;
using IAConector.Infra.Anthropic;
using IAConector.Infra.ClaudeCode;
using IAConector.Infra.Documents;
using IAConector.Infra.GoogleChat;
using IAConector.Infra.Herdr;
using IAConector.Infra.Mcp;
using IAConector.Infra.OpenAi;
using IAConector.Infra.Telegram;
using IAConector.Infra.WhatsApp;
using IAConector.Abstractions.Mcp;
using IAConector.Application.Services.Hosting;
using IAConector.Application.Services.Maintenance;
using IAConector.Application.Services.ResponseEnrichment;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Infra.EntityFramework;
using IAConector.Infra.EntityFramework.Seeds;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

using Serilog;
using Serilog.Events;

if(CliRouter.Find(args) is { } cliCommand) {
    return await cliCommand(args);
}

var logPath = AppLogFile.DefaultPath();
try {
    AppLogFile.PrepareDirectory(logPath);
} catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
    Console.Error.WriteLine($"No pude preparar la carpeta del log {Path.GetDirectoryName(logPath)}: {ex.Message}");
}

var configLog = new LoggerConfiguration()
    .MinimumLevel.Warning()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Error)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Query", LogEventLevel.Error)
    // El piso global es Warning para no inundar con ruido de EFCore/Kestrel, pero eso también
    // se comía todos los LogInformation del código propio. Sin este override, cosas como el
    // resultado de un registro OAuth dinámico nunca llegaban a la consola.
    .MinimumLevel.Override("IAConector", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .Enrich.WithThreadId()
    .Enrich.WithMachineName()
    .Enrich.WithEnvironmentUserName()
    .WriteTo.Console()
    .WriteTo.File(logPath, fileSizeLimitBytes: AppLogFile.MaxFileBytes, rollOnFileSizeLimit: true, retainedFileCountLimit: AppLogFile.RetainedFiles,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .Enrich.WithProperty("Application", ServiceInfo.SerilogApplicationName);

Log.Logger = configLog.CreateLogger();
AppDomain.CurrentDomain.UnhandledException += (_, e) => {
    Log.Fatal(e.ExceptionObject as Exception, "IAConector se cayó por un error no controlado.");
    Log.CloseAndFlush();
};

var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
    Args = args,
    ContentRootPath = AppContentRoot.Resolve(Directory.GetCurrentDirectory(), AppContext.BaseDirectory)
});
var userConfigPath = UserConfigFile.ResolvePath();
UserConfigFile.AddTo(builder.Configuration, userConfigPath);

var databaseOptions = builder.Configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
var databasePath = SqliteOptionsConfigurator.ResolvePath(databaseOptions.Path);

Log.ForContext(Serilog.Core.Constants.SourceContextPropertyName, "IAConector.Startup").Information("{Banner:l} arrancando. Log: {LogPath:l}", AppVersion.Banner, logPath);
if(!File.Exists(userConfigPath) && !builder.Configuration.GetValue<bool>("Telegram:Enabled")) {
    Log.Warning("Telegram está apagado y no hay configuración de usuario en {UserConfigPath:l}. Para configurarlo, corre: IAConector setup", userConfigPath);
}

var instanceOptions = builder.Configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
SingleInstanceLock? instanceLock = null;
if(instanceOptions.SingleInstance) {
    var lockPath = SingleInstanceLock.ResolvePath(instanceOptions.InstanceLockPath);
    if(!SingleInstanceLock.TryAcquire(lockPath, out instanceLock, out var ownerPid)) {
        Log.Warning("Ya hay otra instancia de IAConector corriendo (PID {OwnerPid:l}). Esta sale con código {ExitCode} sin arrancar nada. Candado: {LockPath:l}",
            ownerPid?.ToString(CultureInfo.InvariantCulture) ?? "desconocido", SingleInstanceLock.AnotherInstanceExitCode, lockPath);
        await Log.CloseAndFlushAsync();
        return SingleInstanceLock.AnotherInstanceExitCode;
    }
}
using var heldInstanceLock = instanceLock;

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddRegionalSettings(builder.Configuration);
builder.Services.AddChatAssistant(builder.Configuration);
builder.Services.AddChatAccess(builder.Configuration);
builder.Services.AddApplicationServiceLayer();
builder.Services.AddClaude(builder.Configuration);
builder.Services.AddOpenAiSpeechToText(builder.Configuration);
builder.Services.AddDocumentExtraction();
builder.Services.AddLocalKnowledge(builder.Configuration);
builder.Services.AddWhatsApp(builder.Configuration);
builder.Services.AddGoogleChat(builder.Configuration);
builder.Services.AddTelegram(builder.Configuration);
builder.Services.AddChatConnectors();
builder.Services.AddSingleton<ChatWebhookBackgroundProcessor>();
builder.Services.AddSingleton<TelegramPollingHostedService>();
builder.Services.AddSingleton<ITelegramUpdateSink>(sp => sp.GetRequiredService<TelegramPollingHostedService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<TelegramPollingHostedService>());
builder.Services.AddHostedService<TelegramCommandMenuService>();
builder.Services.Configure<AgentJobProcessorOptions>(builder.Configuration.GetSection(AgentJobProcessorOptions.SectionName));
builder.Services.AddHostedService<AgentJobProcessorService>();
builder.Services.AddHostedService<HerdrDelegationWatcherService>();
builder.Services.AddHostedService<HerdrActivityWatcherService>();
builder.Services.AddHostedService<HerdrControllerWatcherService>();
builder.Services.AddScoped<ICurrentUserContext, CurrentUserContext>();
builder.Services.AddPersistenceSqlite(databasePath);
builder.Services.Configure<RetentionOptions>(builder.Configuration.GetSection(RetentionOptions.SectionName));
builder.Services.AddHostedService<DataRetentionService>();
builder.Services.Configure<McpOptions>(builder.Configuration.GetSection(McpOptions.SectionName));
builder.Services.Configure<ToolPolicyOptions>(builder.Configuration.GetSection(ToolPolicyOptions.SectionName));
builder.Services.Configure<WorkspaceOptions>(builder.Configuration.GetSection(WorkspaceOptions.SectionName));
builder.Services.Configure<AgentModeOptions>(builder.Configuration.GetSection(AgentModeOptions.SectionName));
builder.Services.AddMcpLocal(builder.Configuration);
builder.Services.AddClaudeCodeAgentRunner(builder.Configuration);
builder.Services.Configure<HerdrSessionsOptions>(builder.Configuration.GetSection(HerdrSessionsOptions.SectionName));
builder.Services.AddHerdrClient(builder.Configuration);
// Cifra credenciales en reposo (token de MCP servers). Las claves persisten en
// %LOCALAPPDATA%\ASP.NET\DataProtection-Keys por defecto en Windows.
builder.Services.AddDataProtection();
builder.Services.AddHttpContextAccessor();
builder.Host.UseSerilog();
builder.Configuration["ElasticApm:ServiceName"] = ServiceInfo.ElasticApmServiceName;
builder.Services.AddAllElasticApm();
builder.Services.AddSingleton<LocalDatesEnrichingConverterFactory>();
builder.Services.AddSingleton<IPostConfigureOptions<Microsoft.AspNetCore.Mvc.JsonOptions>, ConfigureLocalDatesJsonOptions>();
builder.Services.AddSingleton<IPostConfigureOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>, ConfigureLocalDatesHttpJsonOptions>();

builder.Services.AddAntiforgery(options => {
    options.HeaderName = "X-XSRF-TOKEN";
});

var corsOptions = builder.Configuration.GetSection(ApiCorsOptions.SectionName).Get<ApiCorsOptions>() ?? new ApiCorsOptions();
builder.Services.AddCors(options => {
    options.AddPolicy("ConfiguredOrigins", builder => {
        builder.SetIsOriginAllowed(corsOptions.IsOriginAllowed)
               .AllowAnyMethod()
               .AllowAnyHeader();
    });
});

builder.Services.AddSwaggerGen(c => {
    c.SwaggerDoc("v1", new OpenApiInfo {
        Title = $"{ServiceInfo.ServiceName} API",
        Version = "v1"
    });

    c.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme {
        Description = $"Ingrese su API Key en el encabezado utilizando el formato '{ServiceInfo.ApiKeyHeaderName}: {{api_key}}'",
        Name = ServiceInfo.ApiKeyHeaderName,
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey
    });

    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement {
        [new OpenApiSecuritySchemeReference("ApiKey", document)] = []
    });
});

builder.Services.AddControllers(options => {
    options.Filters.Add(typeof(CustomExceptionBehaviour));

}).AddJsonOptions(options => {
    AppJsonSerializerOptions.Configure(options.JsonSerializerOptions);
});

builder.Services.ConfigureHttpJsonOptions(options => {
    AppJsonSerializerOptions.Configure(options.SerializerOptions);
});

var app = builder.Build();

app.UseCors("ConfiguredOrigins");
app.UseSwagger(options => {
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
    options.PreSerializeFilters.Add((document, request) => {
        var scheme = request.Scheme;
        var host = request.Host.Value;
        document.Servers = [
            new OpenApiServer { Url = $"{scheme}://{host}" }
        ];
    });
});
app.UseSwaggerUI(options => {
    options.SwaggerEndpoint("/swagger/v1/swagger.json", $"{ServiceInfo.ServiceName} API v1");
    options.RoutePrefix = "swagger";
    options.DisplayRequestDuration();
    options.ConfigObject.TryItOutEnabled = true;
});

app.UseMiddleware<ApiKeyMiddleware>();
app.UseMiddleware<LoggingMiddleware>();
app.UseMiddleware<CustomErrorHandlingMiddleware>();
if(!app.Environment.IsDevelopment()) {
    app.UseHttpsRedirection();
}
app.UseRouting();
if(!app.Environment.IsDevelopment()) {
    app.UseAntiforgery();
}
app.UseWebSockets();

app.Logger.LogInformation("Base de datos SQLite: {DatabasePath}", databasePath);
if(!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection"))) {
    app.Logger.LogWarning("ConnectionStrings:DefaultConnection ya no se usa: IAConector guarda sus datos en SQLite ({DatabasePath}). Puedes borrar esa clave.", databasePath);
}

using(var scope = app.Services.CreateScope()) {
    var services = scope.ServiceProvider;
    try {
        var context = services.GetService<IAConectorDbContext>()!;
        await context.ApplyMigrationsAsync();
        await SeedDb.SeedAsync(services);
        await services.GetRequiredService<IChatAccessAppService>().BootstrapAsync();
        await services.GetRequiredService<IMcpServerManager>().BootstrapAsync();
        await services.GetRequiredService<IMcpLocalToolProvider>().WarmUpAsync();

    } catch(Exception vEx) {
        Console.WriteLine($"An error occurred while migrating or initializing the database: {vEx.Message}");
        throw;
    }
}

#region Controllers (opcional — descomentar UsersController.cs y comentar MapUserEndpoints)
app.MapControllers();
#endregion

#region Endpoints (por defecto — Minimal APIs)
app.MapUserEndpoints();
app.MapClaudeTestEndpoints();
app.MapChatWebhookEndpoints();
app.MapMcpOAuthEndpoints();
#endregion

app.Run();
return Environment.ExitCode;
