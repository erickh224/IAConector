using AwesomeAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Infra;

public class TelegramOptionsValidatorTests {

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_webhook_without_a_secret_fails_with_a_clear_message(string? secret) {
        var options = Resolve(new() { ["Telegram:Enabled"] = "true", ["Telegram:UsePolling"] = "false", ["Telegram:WebhookSecretToken"] = secret });

        var act = () => options.Value;

        act.Should().Throw<OptionsValidationException>().WithMessage("*Telegram:WebhookSecretToken es obligatorio*UsePolling*");
    }

    [Theory]
    [InlineData("true", "true", "")]
    [InlineData("false", "false", "")]
    [InlineData("true", "false", "s3cr3t")]
    public void Polling_a_disabled_channel_or_a_webhook_with_its_secret_are_valid(string enabled, string usePolling, string secret) {
        var options = Resolve(new() { ["Telegram:Enabled"] = enabled, ["Telegram:UsePolling"] = usePolling, ["Telegram:WebhookSecretToken"] = secret });

        options.Value.UsePolling.Should().Be(bool.Parse(usePolling));
    }

    [Fact]
    public void The_check_runs_when_the_host_starts() {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Telegram:Enabled"] = "true", ["Telegram:UsePolling"] = "false" }).Build();
        var provider = new ServiceCollection().AddTelegram(configuration).BuildServiceProvider();

        var act = () => provider.GetRequiredService<IStartupValidator>().Validate();

        act.Should().Throw<OptionsValidationException>().WithMessage("*WebhookSecretToken*");
    }

    private static IOptions<TelegramOptions> Resolve(Dictionary<string, string?> settings) {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddTelegram(configuration).BuildServiceProvider().GetRequiredService<IOptions<TelegramOptions>>();
    }
}
