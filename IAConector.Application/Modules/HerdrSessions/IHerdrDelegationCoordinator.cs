namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrDelegationCoordinator {
    Task<string> DescribeDelegationAsync(string session, string instruction, CancellationToken cancellationToken = default);

    Task<HerdrDelegationTicket> DelegateAsync(string session, string instruction, HerdrRequester requester, CancellationToken cancellationToken = default);

    IReadOnlyList<HerdrDelegationSnapshot> ListActive();

    Task TickAsync(CancellationToken cancellationToken = default);

    Task<HerdrButtonOutcome> HandleButtonAsync(string callbackData, string fromUserId, CancellationToken cancellationToken = default);

    Task<string> DescribeCloseAsync(string session, CancellationToken cancellationToken = default);

    Task<string> CloseSessionAsync(string session, CancellationToken cancellationToken = default);

    Task<AgentPermissionMode> GetPermissionModeAsync(string session, CancellationToken cancellationToken = default);

    Task<string> DescribePermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    Task<string> SetPermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    string DescribeCreate(string label, string? cwd, string? instruction);

    Task<HerdrCreatedSession> CreateSessionAsync(string label, string? cwd, string? instruction, HerdrRequester requester, CancellationToken cancellationToken = default);
}
