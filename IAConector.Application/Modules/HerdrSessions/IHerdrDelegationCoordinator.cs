namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrDelegationCoordinator {
    Task<string> DescribeDelegationAsync(string session, string instruction, CancellationToken cancellationToken = default);

    Task<HerdrDelegationTicket> DelegateAsync(string session, string instruction, HerdrRequester requester, CancellationToken cancellationToken = default);

    /// <summary>Mensaje escrito en el tema de la sesión: va al agente sin aprobación ni indicaciones extra.</summary>
    Task<HerdrDelegationTicket> DelegateDirectAsync(string session, string text, HerdrRequester requester, CancellationToken cancellationToken = default);

    IReadOnlyList<HerdrDelegationSnapshot> ListActive();

    Task TickAsync(CancellationToken cancellationToken = default);

    /// <summary>Guarda en la base los cambios que aún no se escribieron (al apagar el bot).</summary>
    Task PersistPendingAsync(CancellationToken cancellationToken = default);

    Task<HerdrButtonOutcome> HandleButtonAsync(string callbackData, string fromUserId, CancellationToken cancellationToken = default);

    Task<string> DescribeCloseAsync(string session, CancellationToken cancellationToken = default);

    Task<string> CloseSessionAsync(string session, CancellationToken cancellationToken = default);

    Task<AgentPermissionMode> GetPermissionModeAsync(string session, CancellationToken cancellationToken = default);

    Task<string> DescribePermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    Task<string> SetPermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    string DescribeCreate(string label, string? cwd, string? instruction);

    Task<HerdrCreatedSession> CreateSessionAsync(string label, string? cwd, string? instruction, HerdrRequester requester, CancellationToken cancellationToken = default);
}
