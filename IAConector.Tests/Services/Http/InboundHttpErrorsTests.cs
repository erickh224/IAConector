using System.Net;
using System.Text;
using AwesomeAssertions;
using IAConector.Application.Services.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IAConector.Tests.Services.Http;

public class InboundHttpErrorsTests {

    private const string _detail = "detalle-interno-del-error";

    [Fact]
    public async Task An_unhandled_error_in_development_answers_500_without_the_exception_page() {
        await using var app = await StartAsync();
        using var client = new HttpClient();

        using var response = await client.GetAsync(Url(app, "/falla"));

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await response.Content.ReadAsStringAsync()).Should().NotContain(_detail).And.NotContain(nameof(InvalidOperationException));
    }

    [Fact]
    public async Task A_body_over_the_limit_answers_413_without_details() {
        await using var app = await StartAsync();
        using var client = new HttpClient();

        using var response = await client.PostAsync(Url(app, "/webhook"), new StringContent(new string('x', 200), Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    private static async Task<WebApplication> StartAsync() {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 64);

        var app = builder.Build();
        app.UseInboundHttpErrors();
        app.MapGet("/falla", (Func<string>)(() => throw new InvalidOperationException(_detail)));
        app.MapPost("/webhook", async (HttpContext context) => {
            using var reader = new StreamReader(context.Request.Body);
            return Results.Text((await reader.ReadToEndAsync()).Length.ToString());
        });
        await app.StartAsync();
        return app;
    }

    private static string Url(WebApplication app, string path) {
        return app.Urls.Single() + path;
    }
}
