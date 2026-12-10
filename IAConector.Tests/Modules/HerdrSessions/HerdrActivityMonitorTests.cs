using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Herdr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrActivityMonitorTests {

    private const string Root = @"C:\Users\dev\source";
    private const string Owner = "1001";

    private readonly Mock<IHerdrClient> _herdrClientMock = new();
    private readonly Mock<IHerdrDelegationCoordinator> _delegationsMock = new();
    private readonly Mock<IChatButtonPrompt> _buttonsMock = new();
    private readonly HerdrSessionsOptions _options = new() { Enabled = true, AllowedRootPath = Root };
    private readonly ChatAccessOptions _accessOptions = new() {
        Owners = [new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = Owner }]
    };

    private readonly List<(string ConversationId, string Text, IReadOnlyList<ChatButton> Buttons)> _sent = [];
    private HerdrAgent _agent = new("w1:p1", "w1", "w1:t1", "claude", "working", "Claude Code", Root, false, "", 5);

    public HerdrActivityMonitorTests() {
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_agent]);
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrTab("w1:t1", "w1", "Soportes")]);
        _delegationsMock.Setup(x => x.ListActive()).Returns([]);
        _buttonsMock.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<ChatButton>, CancellationToken>((conversation, text, buttons, _) => _sent.Add((conversation, text, buttons)))
            .Returns(Task.CompletedTask);
    }

    private IHerdrActivityMonitor CreateSut() {
        var services = new ServiceCollection();
        services.AddSingleton(_herdrClientMock.Object);
        services.AddSingleton(new HerdrCreatedSessionRegistry());
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(_options));
        services.AddScoped<IHerdrSessionManager, HerdrSessionManager>();
        var provider = services.BuildServiceProvider();

        return new HerdrActivityMonitor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            _herdrClientMock.Object,
            _delegationsMock.Object,
            [],
            [_buttonsMock.Object],
            new StaticOptionsMonitor<HerdrSessionsOptions>(_options),
            new StaticOptionsMonitor<ChatAccessOptions>(_accessOptions),
            NullLogger<HerdrActivityMonitor>.Instance);
    }

    [Fact]
    public async Task TickAsync_SessionFinishes_SendsItsLastReplyToTheOwnerWithAViewButton() {
        var sut = CreateSut();
        await sut.TickAsync();
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("❯ revisa el ticket\n● Read(ticket.md)\n● Listo: el ticket quedó en Diagnóstico.\n✻ Cooked for 4s");

        _agent = _agent with { Status = "done", StateSeq = 6 };
        await sut.TickAsync();

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ConversationId.Should().Be(Owner);
        sent.Text.Should().StartWith("✅ Soportes (#1) terminó").And.Contain("el ticket quedó en Diagnóstico");
        sent.Buttons.Should().ContainSingle().Which.CallbackData.Should().Be("ha:v:w1:p1");
    }

    [Fact]
    public async Task TickAsync_SessionAsksForPermission_SendsTheQuestionAndItsOptions() {
        var sut = CreateSut();
        await sut.TickAsync();
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bash command\n  rm -rf bin\nDo you want to proceed?\n❯ 1. Yes\n  2. No");

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        await sut.TickAsync();

        var text = _sent.Should().ContainSingle().Subject.Text;
        text.Should().StartWith("⏸️ Soportes (#1) espera tu respuesta").And.Contain("Do you want to proceed?").And.Contain("1. Yes").And.Contain("2. No");
    }

    [Fact]
    public async Task TickAsync_WithoutOwners_SendsNothing() {
        _accessOptions.Owners = [];
        var sut = CreateSut();
        await sut.TickAsync();

        _agent = _agent with { Status = "done", StateSeq = 6 };
        await sut.TickAsync();

        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task HandleButtonAsync_ViewFromTheOwner_ReturnsTheScreen() {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("● Listo: el ticket quedó en Diagnóstico.");

        var outcome = await CreateSut().HandleButtonAsync("ha:v:w1:p1", Owner);

        outcome.Reply.Should().StartWith("👀 Soportes (#1)").And.Contain("el ticket quedó en Diagnóstico");
    }

    [Fact]
    public async Task HandleButtonAsync_FromSomeoneElse_DoesNotReadTheSession() {
        var outcome = await CreateSut().HandleButtonAsync("ha:v:w1:p1", "999");

        outcome.Reply.Should().BeNull();
        _herdrClientMock.Verify(x => x.ReadAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleButtonAsync_SessionAlreadyClosed_SaysSo() {
        var outcome = await CreateSut().HandleButtonAsync("ha:v:w9:p9", Owner);

        outcome.Reply.Should().Contain("ya no está abierta");
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T> {
        public T CurrentValue => value;

        public T Get(string? name) => value;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
