using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Setup;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Desktop;

public sealed class SetupViewModelTests {

    private const string _token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

    private readonly FakeSetupService _service = new();
    private readonly FakeServiceController _controller = new();

    private SetupViewModel Create() {
        var setup = new SetupViewModel(_service, _controller);
        setup.Load();
        return setup;
    }

    [Fact]
    public void Load_shows_the_saved_suggestions_and_the_tools() {
        var setup = Create();

        setup.Folder.Should().Be("C:/repos");
        setup.AssistantName.Should().Be("controlador");
        setup.Tools.Should().HaveCount(2);
        setup.ToolsNote.Should().Be("Puedes seguir: la configuración se guarda igual y el bot los usa cuando estén en el PATH.");
        setup.AskForToken.Should().BeTrue();
        setup.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task The_token_is_validated_through_the_shared_service_and_not_kept_in_the_screen() {
        var setup = Create();
        setup.Token = _token;

        await setup.ValidateTokenCommand.ExecuteAsync(null);

        _service.TokensChecked.Should().Equal(_token);
        setup.Token.Should().BeEmpty();
        setup.BotUsername.Should().Be("MiConectorBot");
        setup.BotMessage.Should().Be("Listo: el bot es @MiConectorBot.");
        setup.SearchChatsCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_rejected_token_shows_why_and_blocks_the_next_steps() {
        _service.TokenCheck = new TelegramTokenCheck(null, "Telegram no reconoce ese token. Cópialo de nuevo desde @BotFather.");
        var setup = Create();
        setup.Token = "123:malo";

        await setup.ValidateTokenCommand.ExecuteAsync(null);

        setup.BotFailed.Should().BeTrue();
        setup.BotMessage.Should().StartWith("Telegram no reconoce");
        setup.SearchChatsCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_saved_bot_is_reused_without_showing_its_token() {
        _service.Snapshot = _service.Snapshot with { HasSavedToken = true };
        var setup = Create();

        await setup.KeepSavedBotCommand.ExecuteAsync(null);

        setup.AskForToken.Should().BeFalse();
        _service.TokensChecked.Should().Equal("(saved)");
        setup.Token.Should().BeEmpty();
        setup.BotReady.Should().BeTrue();
    }

    [Fact]
    public async Task The_found_group_must_be_confirmed_before_saving_and_the_shared_setup_receives_every_answer() {
        var setup = Create();
        setup.Token = _token;
        await setup.ValidateTokenCommand.ExecuteAsync(null);
        await setup.SearchChatsCommand.ExecuteAsync(null);

        setup.ChatQuestionPending.Should().BeTrue();
        setup.ChatMessage.Should().Be("Encontré el grupo «Equipo» (-1001) y a ti como Ana (5005). ¿Es correcto?");
        setup.SaveCommand.CanExecute(null).Should().BeFalse();

        setup.AcceptChatCommand.Execute(null);
        setup.WritableSessions = "*";
        setup.AssistantName = "Hermes";
        setup.AnthropicKey = "sk-ant-secreta";
        await setup.SaveCommand.ExecuteAsync(null);

        _service.Saved.Should().Equal(new SetupForm(5005, "Ana", -1001, "C:/repos", "*", "Hermes", "sk-ant-secreta"));
        setup.Saved.Should().BeTrue();
        setup.AnthropicKey.Should().BeEmpty();
        setup.SaveMessage.Should().Contain("reinícialo");
    }

    [Fact]
    public async Task Rejecting_the_group_forgets_the_messages_seen() {
        var setup = Create();
        setup.Token = _token;
        await setup.ValidateTokenCommand.ExecuteAsync(null);
        await setup.SearchChatsCommand.ExecuteAsync(null);

        setup.RejectChatCommand.Execute(null);

        _service.Forgets.Should().Be(1);
        setup.ChosenChat.Should().BeNull();
    }

    [Fact]
    public async Task An_anonymous_admin_must_type_a_numeric_user_id() {
        _service.Search = new TelegramChatSearchResult(new TelegramSetupDetection(null, null, new TelegramSetupChat(-1001, "Equipo"), null, false, 3), null);
        var setup = Create();
        setup.Token = _token;
        await setup.ValidateTokenCommand.ExecuteAsync(null);
        await setup.SearchChatsCommand.ExecuteAsync(null);

        setup.NeedsOwnerId.Should().BeTrue();
        setup.OwnerIdText = "abc";
        setup.AcceptChatCommand.Execute(null);
        setup.ChosenChat.Should().BeNull();
        setup.ChatMessage.Should().StartWith("Tu id de usuario tiene que ser un número");

        setup.OwnerIdText = "777";
        setup.AcceptChatCommand.Execute(null);
        setup.ChosenOwnerId.Should().Be(777);
    }

    [Fact]
    public async Task A_conflict_while_searching_is_explained() {
        _service.Search = new TelegramChatSearchResult(null, TelegramChatSearch.ConflictMessage);
        var setup = Create();
        setup.Token = _token;
        await setup.ValidateTokenCommand.ExecuteAsync(null);

        await setup.SearchChatsCommand.ExecuteAsync(null);

        setup.ChatMessage.Should().Be(TelegramChatSearch.ConflictMessage);
        setup.ChatQuestionPending.Should().BeFalse();
    }

    [Fact]
    public async Task A_save_problem_is_shown_and_the_bot_is_restarted_only_on_request() {
        _service.SaveResult = new SetupSaveResult(false, "No existe la carpeta C:/nada.");
        var setup = Create();
        setup.Token = _token;
        await setup.ValidateTokenCommand.ExecuteAsync(null);
        await setup.SearchChatsCommand.ExecuteAsync(null);
        setup.AcceptChatCommand.Execute(null);

        await setup.SaveCommand.ExecuteAsync(null);

        setup.SaveFailed.Should().BeTrue();
        setup.SaveMessage.Should().Be("No existe la carpeta C:/nada.");
        setup.RestartBotCommand.CanExecute(null).Should().BeFalse();
        _controller.Runs.Should().BeEmpty();

        _service.SaveResult = new SetupSaveResult(true, null);
        await setup.SaveCommand.ExecuteAsync(null);
        await setup.RestartBotCommand.ExecuteAsync(null);

        _controller.Runs.Should().Equal(ServiceAction.Restart);
    }
}