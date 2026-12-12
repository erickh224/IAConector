using System.Net;
using System.Text;
using AwesomeAssertions;
using IAConector.Abstractions.Ai;
using IAConector.Infra.Anthropic;
using IAConector.Infra.Anthropic.Options;
using IAConector.Tests.Modules.Forum;

namespace IAConector.Tests.Infra.Anthropic;

public class ClaudeClientErrorTests {

    private const string _lowCredit = """{"type":"error","error":{"type":"invalid_request_error","message":"Your credit balance is too low to access the Anthropic API. Please go to Plans & Billing to upgrade or purchase credits."},"request_id":"req_body"}""";

    [Theory]
    [InlineData(400, _lowCredit, ClaudeApiFailure.Billing)]
    [InlineData(402, """{"type":"error","error":{"type":"billing_error","message":"x"}}""", ClaudeApiFailure.Billing)]
    [InlineData(429, """{"type":"error","error":{"type":"rate_limit_error","message":"x","details":{"error_code":"enforced_spend_limit_reached"}}}""", ClaudeApiFailure.Billing)]
    [InlineData(401, """{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}""", ClaudeApiFailure.Authentication)]
    [InlineData(403, """{"type":"error","error":{"type":"permission_error","message":"x"}}""", ClaudeApiFailure.PermissionDenied)]
    [InlineData(429, """{"type":"error","error":{"type":"rate_limit_error","message":"x"}}""", ClaudeApiFailure.RateLimited)]
    [InlineData(529, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""", ClaudeApiFailure.Overloaded)]
    [InlineData(500, """{"type":"error","error":{"type":"api_error","message":"x"}}""", ClaudeApiFailure.ServiceError)]
    [InlineData(503, "<html>bad gateway</html>", ClaudeApiFailure.ServiceError)]
    [InlineData(400, """{"type":"error","error":{"type":"invalid_request_error","message":"max_tokens: required"}}""", ClaudeApiFailure.Other)]
    public async Task Api_errors_are_classified_by_status_and_type(int status, string body, ClaudeApiFailure expected) {
        var act = () => Client(status, body).CompleteAsync(Request());

        (await act.Should().ThrowAsync<ClaudeApiException>()).Which.Failure.Should().Be(expected);
    }

    [Fact]
    public async Task The_request_id_comes_from_the_header_and_the_body_is_kept_for_the_mcp_fallback() {
        var act = () => Client(400, _lowCredit, requestId: "req_header").CompleteAsync(Request());

        var error = (await act.Should().ThrowAsync<ClaudeApiException>()).Which;
        error.RequestId.Should().Be("req_header");
        error.StatusCode.Should().Be(400);
        error.ErrorType.Should().Be("invalid_request_error");
        error.Message.Should().StartWith("Claude API error (400):").And.Contain("credit balance");
    }

    [Fact]
    public async Task Without_the_header_the_request_id_comes_from_the_body() {
        var act = () => Client(400, _lowCredit).CompleteAsync(Request());

        (await act.Should().ThrowAsync<ClaudeApiException>()).Which.RequestId.Should().Be("req_body");
    }

    [Fact]
    public async Task Without_a_key_it_does_not_call_the_api() {
        var handler = new StubHandler(200, "{}", null);
        var client = new ClaudeClient(new HttpClient(handler), new StaticOptions<AnthropicOptions>(new AnthropicOptions()));

        var act = () => client.CompleteAsync(Request());

        client.IsConfigured.Should().BeFalse();
        (await act.Should().ThrowAsync<ClaudeApiException>()).Which.Failure.Should().Be(ClaudeApiFailure.NotConfigured);
        handler.Calls.Should().Be(0);
    }

    private static ClaudeClient Client(int status, string body, string? requestId = null) {
        var options = new AnthropicOptions { ApiKey = "sk-ant-prueba", BaseUrl = "https://api.invalid" };
        return new ClaudeClient(new HttpClient(new StubHandler(status, body, requestId)), new StaticOptions<AnthropicOptions>(options));
    }

    private static ClaudeRequest Request() {
        return ClaudeRequest.FromPrompt("s", "hola", 100);
    }

    private sealed class StubHandler(int status, string body, string? requestId) : HttpMessageHandler {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Calls++;
            var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if(requestId != null) {
                response.Headers.Add("request-id", requestId);
            }

            return Task.FromResult(response);
        }
    }
}
