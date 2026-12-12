using IAConector.Abstractions.Chat;
using IAConector.Application.Modules.SessionTopics;

namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrDelegationCoordinator {
    Task<string> DescribeDelegationAsync(string session, string instruction, CancellationToken cancellationToken = default);

    Task<HerdrDelegationTicket> DelegateAsync(string session, string instruction, HerdrRequester requester, CancellationToken cancellationToken = default);

    /// <summary>Mensaje escrito en el tema de la sesión: va al agente sin aprobación ni indicaciones extra.</summary>
    Task<HerdrDelegationTicket> DelegateDirectAsync(string session, string text, HerdrRequester requester, CancellationToken cancellationToken = default);

    IReadOnlyList<HerdrDelegationSnapshot> ListActive();

    Task<bool> PresentBlockedAsync(HerdrSession session, ChatChannel channel, string conversationId, CancellationToken cancellationToken = default);

    Task TickAsync(CancellationToken cancellationToken = default);

    Task PersistPendingAsync(CancellationToken cancellationToken = default);

    Task<HerdrButtonOutcome> HandleButtonAsync(string callbackData, string fromUserId, ChatRecipient? pressedIn = null, CancellationToken cancellationToken = default);

    Task<string?> AnswerWithTextAsync(ChatChannel channel, string conversationId, string userId, string text, CancellationToken cancellationToken = default);

    Task<string> DescribeCloseAsync(string session, CancellationToken cancellationToken = default);

    Task<string> CloseSessionAsync(string session, CancellationToken cancellationToken = default);

    Task<AgentPermissionMode> GetPermissionModeAsync(string session, CancellationToken cancellationToken = default);

    Task<string> DescribePermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    Task<string> SetPermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    string DescribeCreate(string label, string? cwd, string? instruction);

    Task<HerdrCreatedSession> CreateSessionAsync(string label, string? cwd, string? instruction, HerdrRequester requester, CancellationToken cancellationToken = default);
}
