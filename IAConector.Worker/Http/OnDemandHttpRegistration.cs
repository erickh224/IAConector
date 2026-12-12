using System.Diagnostics;
using IAConector.Application.Options;
using IAConector.Application.Services.Http;
using IAConector.Domain.Tools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IAConector.Worker.Http;

internal static class OnDemandHttpRegistration {

    private const string _aspNetCoreDiagnosticsName = "Microsoft.AspNetCore";

    public static IServiceCollection AddOnDemandHttp(this IServiceCollection services, IConfiguration configuration) {
        services.Configure<InboundHttpOptions>(configuration.GetSection(InboundHttpOptions.SectionName));
        services.AddRouting();
        services.TryAddSingleton<IHttpContextFactory, DefaultHttpContextFactory>();
        var diagnostics = new DiagnosticListener(_aspNetCoreDiagnosticsName);
        services.TryAddSingleton(diagnostics);
        services.TryAddSingleton<DiagnosticSource>(diagnostics);
        services.ConfigureHttpJsonOptions(options => AppJsonSerializerOptions.Configure(options.SerializerOptions));
        services.AddSingleton<OnDemandHttpServer>();
        services.AddSingleton<IInboundHttpGate>(sp => sp.GetRequiredService<OnDemandHttpServer>());
        services.AddHostedService(sp => sp.GetRequiredService<OnDemandHttpServer>());
        return services;
    }
}
