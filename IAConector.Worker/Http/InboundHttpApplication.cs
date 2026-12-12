using IAConector.Application.Services.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace IAConector.Worker.Http;

internal sealed class InboundHttpApplication : IHttpApplication<HttpContext> {

    private readonly RequestDelegate _pipeline;
    private readonly IHttpContextFactory _contextFactory;

    private InboundHttpApplication(RequestDelegate pipeline, IHttpContextFactory contextFactory) {
        _pipeline = pipeline;
        _contextFactory = contextFactory;
    }

    public static InboundHttpApplication Create(IServiceProvider services) {
        var app = new ApplicationBuilder(services);
        app.UseInboundHttpErrors();
        app.UseRouting();
        app.UseEndpoints(endpoints => {
            endpoints.MapChatWebhookEndpoints();
            endpoints.MapMcpOAuthEndpoints();
        });
        return new InboundHttpApplication(app.Build(), services.GetRequiredService<IHttpContextFactory>());
    }

    public HttpContext CreateContext(IFeatureCollection contextFeatures) {
        return _contextFactory.Create(contextFeatures);
    }

    public Task ProcessRequestAsync(HttpContext context) {
        return _pipeline(context);
    }

    public void DisposeContext(HttpContext context, Exception? exception) {
        _contextFactory.Dispose(context);
    }
}
