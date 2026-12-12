using AwesomeAssertions;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Infra;

public sealed class TelegramTopicResolverTests {

    private static readonly IReadOnlyList<TelegramTopic> _topics = [
        new(11, "Generic · Soportes"),
        new(12, "Generic · Pagos"),
        new(13, "Garantías · Pagos BNPL"),
        new(14, "Personal · Sesión de prueba")
    ];

    [Theory]
    [InlineData("general")]
    [InlineData(" General ")]
    public void General_is_the_general_topic_without_a_thread(string query) {
        var choice = TelegramTopicResolver.Resolve(query, _topics);

        choice.Found.Should().BeTrue();
        choice.ThreadId.Should().BeNull();
        choice.Name.Should().Be("General");
    }

    [Theory]
    [InlineData("Generic · Soportes", 11)]
    [InlineData("generic · soportes", 11)]
    [InlineData("soportes", 11)]
    [InlineData("Pagos", 12)]
    [InlineData("bnpl", 13)]
    [InlineData("sesion de prueba", 14)]
    public void A_topic_is_found_by_its_name_its_tab_or_a_unique_part(string query, long expected) {
        var choice = TelegramTopicResolver.Resolve(query, _topics);

        choice.Found.Should().BeTrue();
        choice.ThreadId.Should().Be(expected);
    }

    [Fact]
    public void A_part_that_matches_several_topics_is_not_guessed() {
        var choice = TelegramTopicResolver.Resolve("Generic", _topics);

        choice.Found.Should().BeFalse();
        choice.Error.Should().Contain("varios temas").And.Contain("«Generic · Soportes»").And.Contain("«Generic · Pagos»");
    }

    [Fact]
    public void An_unknown_topic_lists_the_open_ones() {
        var choice = TelegramTopicResolver.Resolve("deploy", _topics);

        choice.Found.Should().BeFalse();
        choice.Error.Should().Contain("«deploy»").And.Contain("«Personal · Sesión de prueba»");
    }

    [Fact]
    public void Without_open_topics_it_suggests_general() {
        TelegramTopicResolver.Resolve("Soportes", []).Error.Should().Contain("«general»");
    }

    [Fact]
    public void An_empty_topic_is_rejected() {
        TelegramTopicResolver.Resolve("  ", _topics).Found.Should().BeFalse();
    }
}
