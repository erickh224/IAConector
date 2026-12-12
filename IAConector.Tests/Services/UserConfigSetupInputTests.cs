using System.Text.Json.Nodes;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class UserConfigSetupInputTests {

    [Fact]
    public void ChooseAllowedRoot_uses_the_suggestion_when_nothing_is_typed_and_refuses_missing_folders() {
        var existing = Path.GetTempPath();
        var missing = Path.Combine(existing, Guid.NewGuid().ToString("N"));

        UserConfigSetupInput.ChooseAllowedRoot("  ", existing).Path.Should().Be(Path.TrimEndingDirectorySeparator(Path.GetFullPath(existing)));
        UserConfigSetupInput.ChooseAllowedRoot($"\"{missing}\"", existing).Problem.Should().Be($"No existe la carpeta {missing}.");
    }

    [Theory]
    [InlineData("", true, null)]
    [InlineData("*", false, null)]
    [InlineData("-", false, "")]
    [InlineData("api, web ,API", false, "api,web")]
    public void ChooseWritableSessions_follows_the_setup_words(string typed, bool keep, string? names) {
        var saved = new UserConfigWritableSessions(false, ["api"]);

        var choice = UserConfigSetupInput.ChooseWritableSessions(typed, saved);

        choice.Keep.Should().Be(keep);
        if(names == null) {
            choice.Names.Should().BeNull();
        } else {
            string.Join(',', choice.Names!).Should().Be(names);
        }
    }

    [Fact]
    public void Without_saved_sessions_an_empty_answer_means_none() {
        UserConfigSetupInput.ChooseWritableSessions("", null).Should().BeEquivalentTo(new SetupWritableChoice(false, []));
    }

    [Fact]
    public void ChooseAssistantName_keeps_the_suggestion_turns_it_off_with_a_dash_and_rejects_bad_names() {
        UserConfigSetupInput.ChooseAssistantName("", "Hermes").Name.Should().Be("Hermes");
        UserConfigSetupInput.ChooseAssistantName("-", "Hermes").Should().Be(new SetupAssistantChoice(null, null));
        UserConfigSetupInput.ChooseAssistantName("no/vale", "Hermes").Problem.Should().Be(UserConfigSetupInput.InvalidAssistantNameMessage);
    }

    [Fact]
    public void Suggestions_come_from_the_saved_config() {
        var config = JsonNode.Parse("""{"Herdr":{"AllowedRootPath":"C:/repos","Controller":{"Enabled":true,"Name":"Hermes"}}}""")!.AsObject();

        UserConfigSetupInput.SuggestedAllowedRoot(config).Should().Be("C:/repos");
        UserConfigSetupInput.SuggestedAssistantName(config).Should().Be("Hermes");
        UserConfigSetupInput.SuggestedAssistantName(new JsonObject()).Should().Be(UserConfigSetupInput.DefaultAssistantName);
    }

    [Fact]
    public void An_empty_Anthropic_key_keeps_the_current_one() {
        UserConfigSetupInput.ChooseAnthropicKey("  ").Should().BeNull();
        UserConfigSetupInput.ChooseAnthropicKey(" sk-ant-1 ").Should().Be("sk-ant-1");
    }
}
