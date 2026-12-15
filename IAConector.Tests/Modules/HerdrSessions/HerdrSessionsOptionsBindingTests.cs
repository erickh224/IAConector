using AwesomeAssertions;
using IAConector.Application.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrSessionsOptionsBindingTests {

    [Fact]
    public void A_config_that_still_has_the_removed_DelegationReplyHint_binds_the_rest() {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Herdr:Enabled"] = "true",
            ["Herdr:DelegationReplyHint"] = "Responde breve.",
            ["Herdr:DelegationReplyChars"] = "1200"
        }).Build();
        var services = new ServiceCollection();
        services.Configure<HerdrSessionsOptions>(configuration.GetSection(HerdrSessionsOptions.SectionName));

        var options = services.BuildServiceProvider().GetRequiredService<IOptions<HerdrSessionsOptions>>().Value;

        options.Enabled.Should().BeTrue();
        options.DelegationReplyChars.Should().Be(1200);
    }

    [Fact]
    public void The_controller_answers_the_private_chat_unless_the_config_says_otherwise() {
        Bind(new Dictionary<string, string?> { ["Herdr:Controller:Enabled"] = "true" }).Controller.AnswerPrivateChat.Should().BeTrue();
        Bind(new Dictionary<string, string?> { ["Herdr:Controller:AnswerPrivateChat"] = "false" }).Controller.AnswerPrivateChat.Should().BeFalse();
    }

    private static HerdrSessionsOptions Bind(Dictionary<string, string?> values) {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.Configure<HerdrSessionsOptions>(configuration.GetSection(HerdrSessionsOptions.SectionName));
        return services.BuildServiceProvider().GetRequiredService<IOptions<HerdrSessionsOptions>>().Value;
    }
}
