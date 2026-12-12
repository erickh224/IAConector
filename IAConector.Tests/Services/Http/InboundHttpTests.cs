using System.Net;
using AwesomeAssertions;
using IAConector.Application.Options;
using IAConector.Application.Services.Http;
using Microsoft.Extensions.Configuration;

namespace IAConector.Tests.Services.Http;

public class InboundHttpTests {

    private static readonly DateTimeOffset _now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Polling_without_webhook_channels_needs_no_permanent_port() {
        var reasons = InboundHttpPlan.PermanentReasons(Config(("Telegram:Enabled", "true"), ("Telegram:UsePolling", "true")));

        reasons.Should().BeEmpty();
    }

    [Fact]
    public void Default_configuration_needs_no_permanent_port() {
        InboundHttpPlan.PermanentReasons(Config()).Should().BeEmpty();
    }

    [Fact]
    public void Each_webhook_channel_keeps_the_port_open() {
        var reasons = InboundHttpPlan.PermanentReasons(Config(
            ("Telegram:Enabled", "true"), ("Telegram:UsePolling", "false"), ("WhatsApp:Enabled", "true"), ("GoogleChat:Enabled", "true")));

        reasons.Should().HaveCount(3);
    }

    [Fact]
    public void Telegram_webhook_mode_counts_only_when_telegram_is_enabled() {
        InboundHttpPlan.PermanentReasons(Config(("Telegram:Enabled", "false"), ("Telegram:UsePolling", "false"))).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    public void Bind_address_defaults_to_loopback(string? configured) {
        new InboundHttpOptions { BindAddress = configured! }.ResolveAddress().Should().Be(IPAddress.Loopback);
    }

    [Fact]
    public void Default_options_bind_to_loopback() {
        IPAddress.IsLoopback(new InboundHttpOptions().ResolveAddress()!).Should().BeTrue();
    }

    [Theory]
    [InlineData("*")]
    [InlineData("0.0.0.0")]
    public void Bind_address_can_be_opened_to_the_network_explicitly(string configured) {
        new InboundHttpOptions { BindAddress = configured }.ResolveAddress().Should().Be(IPAddress.Any);
    }

    [Fact]
    public void Invalid_bind_address_resolves_to_nothing() {
        new InboundHttpOptions { BindAddress = "mi-servidor" }.ResolveAddress().Should().BeNull();
    }

    [Fact]
    public void Lease_is_active_until_it_expires() {
        var leases = new InboundHttpLeases();
        leases.Hold("a", _now.AddMinutes(10));

        leases.AnyActive(_now.AddMinutes(9)).Should().BeTrue();
        leases.AnyActive(_now.AddMinutes(10)).Should().BeFalse();
    }

    [Fact]
    public void Released_lease_stops_counting() {
        var leases = new InboundHttpLeases();
        leases.Hold("a", _now.AddMinutes(10));
        leases.Hold("b", _now.AddMinutes(10));

        leases.Release("a");

        leases.AnyActive(_now).Should().BeTrue();
        leases.Release("b");
        leases.AnyActive(_now).Should().BeFalse();
    }

    [Fact]
    public void Holding_again_never_shortens_a_lease() {
        var leases = new InboundHttpLeases();
        leases.Hold("a", _now.AddMinutes(10));
        leases.Hold("a", _now.AddMinutes(1));

        leases.AnyActive(_now.AddMinutes(5)).Should().BeTrue();
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) {
        return new ConfigurationBuilder().AddInMemoryCollection(values.Select(x => new KeyValuePair<string, string?>(x.Key, x.Value))).Build();
    }
}
