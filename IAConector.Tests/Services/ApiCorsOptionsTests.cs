using FluentAssertions;
using IAConector.Application.Options;

namespace IAConector.Tests.Services;

public class ApiCorsOptionsTests {

    [Theory]
    [InlineData("http://localhost:5173")]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("https://localhost")]
    [InlineData("http://[::1]:3000")]
    public void Local_origins_are_allowed_by_default(string origin) {
        new ApiCorsOptions().IsOriginAllowed(origin).Should().BeTrue();
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://localhost.evil.example")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("file:///C:/x.html")]
    public void Other_origins_are_denied_by_default(string origin) {
        new ApiCorsOptions().IsOriginAllowed(origin).Should().BeFalse();
    }

    [Fact]
    public void Configured_origin_is_allowed_regardless_of_case_or_trailing_slash() {
        var options = new ApiCorsOptions { AllowedOrigins = ["https://Panel.Example.cl/"] };

        options.IsOriginAllowed("https://panel.example.cl").Should().BeTrue();
        options.IsOriginAllowed("http://panel.example.cl").Should().BeFalse();
        options.IsOriginAllowed("https://panel.example.cl:8443").Should().BeFalse();
    }

    [Fact]
    public void Local_origins_can_be_turned_off() {
        var options = new ApiCorsOptions { AllowLoopbackOrigins = false };

        options.IsOriginAllowed("http://localhost:5173").Should().BeFalse();
    }
}
