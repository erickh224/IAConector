using AwesomeAssertions;
using IAConector.Application.Modules.ChatAssistant;

namespace IAConector.Tests.Modules.ChatAssistant;

public class McpAuthFailureDetectorTests {

    [Fact]
    public void TryGetServerName_WithAnthropicMcpAuthError_ReturnsServerName() {
        const string error = "Claude API error (400): {\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"mcp_servers[0] 'linear': Authentication error while communicating with MCP server.\"}}";

        McpAuthFailureDetector.TryGetServerName(error, out var server).Should().BeTrue();
        server.Should().Be("linear");
    }

    [Fact]
    public void TryGetServerName_WithOtherError_ReturnsFalse() {
        McpAuthFailureDetector.TryGetServerName("Claude API error (529): overloaded", out _).Should().BeFalse();
    }

    [Fact]
    public void AuthFailedNotice_SaysItWillNotRetryUntilReconnected() {
        McpAuthFailureDetector.AuthFailedNotice("linear").Should().Contain("no lo vuelvo a usar").And.Contain("/mcp connect linear");
    }

    [Theory]
    [InlineData("revisa mis issues de Linear")]
    [InlineData("LINEAR: crea un ticket")]
    [InlineData("qué hay en linear?")]
    public void UnavailableNotice_WhenTheMessageNamesTheConnector_ExplainsItIsNotConnected(string text) {
        McpAuthFailureDetector.UnavailableNotice(text, ["linear"]).Should().Contain("El conector linear no está conectado").And.Contain("/mcp connect linear");
    }

    [Theory]
    [InlineData("cómo va la sesión de Soportes")]
    [InlineData("crece linealmente")]
    [InlineData("")]
    public void UnavailableNotice_WhenTheMessageDoesNotNameIt_SaysNothing(string text) {
        McpAuthFailureDetector.UnavailableNotice(text, ["linear"]).Should().BeNull();
    }

    [Fact]
    public void UnavailableNotice_WithEveryConnectorReady_SaysNothing() {
        McpAuthFailureDetector.UnavailableNotice("revisa Linear", []).Should().BeNull();
    }
}
