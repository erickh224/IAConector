using AwesomeAssertions;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Application.Options;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.LocalAdmin;

public class AdminSessionsTests {

    private readonly ManualTimeProvider _time = new();
    private readonly AdminSessions _sessions;

    public AdminSessionsTests() {
        _sessions = new AdminSessions(_time, MsOptions.Create(new LocalControlOptions { SessionIdleMinutes = 15 }));
    }

    [Fact]
    public void A_session_is_a_long_random_token_that_expires_after_the_idle_time() {
        var session = _sessions.Open("stamp");

        session.Token.Should().HaveLength(64);
        session.ExpiresAt.Should().Be(_time.GetUtcNow() + TimeSpan.FromMinutes(15));
        _sessions.Validate(session.Token, "stamp").Should().BeTrue();
        _time.Advance(TimeSpan.FromMinutes(15));
        _sessions.Validate(session.Token, "stamp").Should().BeFalse();
    }

    [Fact]
    public void Using_a_session_keeps_it_alive_up_to_the_maximum_lifetime() {
        var session = _sessions.Open("stamp");
        for(var i = 0; i < 34; i++) {
            _time.Advance(TimeSpan.FromMinutes(14));
            _sessions.Validate(session.Token, "stamp").Should().BeTrue();
        }

        _time.Advance(TimeSpan.FromMinutes(5));

        _sessions.Validate(session.Token, "stamp").Should().BeFalse("eight hours passed since the PIN was entered");
    }

    [Fact]
    public void A_session_opened_with_another_PIN_is_not_valid() {
        var session = _sessions.Open("old");

        _sessions.Validate(session.Token, "new").Should().BeFalse();
        _sessions.Validate(session.Token, null).Should().BeFalse();
        _sessions.DropOtherThan("new").Should().Be(1);
        _sessions.Count.Should().Be(0);
    }

    [Fact]
    public void Unknown_or_ended_tokens_are_not_valid() {
        var session = _sessions.Open("stamp");

        _sessions.Validate(null, "stamp").Should().BeFalse();
        _sessions.Validate("", "stamp").Should().BeFalse();
        _sessions.Validate(session.Token.ToUpperInvariant(), "stamp").Should().BeFalse();
        _sessions.End(session.Token).Should().BeTrue();
        _sessions.Validate(session.Token, "stamp").Should().BeFalse();
    }

    [Fact]
    public void Only_a_few_sessions_stay_open_and_the_oldest_goes_first() {
        var first = _sessions.Open("stamp");
        _time.Advance(TimeSpan.FromSeconds(1));
        for(var i = 0; i < AdminSessions.MaxOpen; i++) {
            _sessions.Open("stamp");
        }

        _sessions.Count.Should().Be(AdminSessions.MaxOpen);
        _sessions.Validate(first.Token, "stamp").Should().BeFalse();
    }
}
