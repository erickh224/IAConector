using FluentAssertions;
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
}
