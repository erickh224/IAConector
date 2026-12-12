using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Modules.Workspaces;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.ChatCommands;

internal sealed class NoUnboundTopics : IUnboundTopicManager {
    public Task<ChatCommandResult?> TryHandleAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        return Task.FromResult<ChatCommandResult?>(null);
    }

    public Task<ChatCommandResult?> TryCreateHereAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
        return Task.FromResult<ChatCommandResult?>(null);
    }

    public bool Handles(string callbackData) => false;

    public Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
        throw new InvalidOperationException("No se esperaba un botón de tema sin sesión.");
    }
}

internal sealed class RecordingSessionCreator : IAgentSessionCreationManager {
    public List<string> Arguments { get; } = [];

    public List<(string Arguments, ForumTopicTarget Topic)> InTopic { get; } = [];

    public Func<ForumTopicTarget, Task>? OnCreateInTopic { get; set; }

    public Task<ChatCommandResult> CreateAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
        Arguments.Add(arguments);
        return Task.FromResult(ChatCommandResult.Text("✅ Abrí"));
    }

    public async Task<ChatCommandResult> CreateInTopicAsync(string arguments, ForumTopicTarget topic, CancellationToken cancellationToken = default) {
        InTopic.Add((arguments, topic));
        if(OnCreateInTopic != null) {
            await OnCreateInTopic(topic);
        }

        return ChatCommandResult.Text("✅ Abrí aquí");
    }
}

internal sealed class UnboundTopicFixture {
    public const string ForumChatId = "-1009876543210";

    public InMemorySessionTopicMap Map { get; init; } = new();

    public Mock<IHerdrSessionManager> Sessions { get; init; } = new();

    public Mock<IHerdrTopicSynchronizer> Topics { get; } = new();

    public Mock<IWorkspaceCatalogManager> Workspaces { get; } = new();

    public RecordingSessionCreator Creator { get; init; } = new();

    public ChatCommandButtons Buttons { get; } = new();

    public UnboundTopicMemory Memory { get; } = new();

    public ManualTimeProvider Time { get; } = new();

    public HerdrSessionsOptions Options { get; } = new() { Enabled = true, AllowCreateSessions = true };

    public TelegramForumOptions Forum { get; } = new() { Mode = TelegramMode.Forum, ForumChatId = ForumChatId };

    public string Role { get; set; } = ChatRoles.Owner;

    public UnboundTopicFixture() {
        Sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        Workspaces.Setup(x => x.ListRepositories()).Returns([]);
    }

    public UnboundTopicManager Create() {
        var user = new Mock<ICurrentChatUser>();
        user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns((string role) => ChatRoles.Rank(Role) >= ChatRoles.Rank(role));
        return new UnboundTopicManager(
            Map,
            Sessions.Object,
            Topics.Object,
            Creator,
            Workspaces.Object,
            Buttons,
            Memory,
            new StaticOptions<HerdrSessionsOptions>(Options),
            new StaticOptions<TelegramForumOptions>(Forum),
            user.Object,
            Time,
            NullLogger<UnboundTopicManager>.Instance);
    }
}
