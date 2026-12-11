using IAConector.Abstractions.Chat;
using IAConector.Application.Modules.SessionTopics;

namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrDelegationCoordinator {
    Task<string> DescribeDelegationAsync(string session, string instruction, CancellationToken cancellationToken = default);

    Task<HerdrDelegationTicket> DelegateAsync(string session, string instruction, HerdrRequester requester, CancellationToken cancellationToken = default);

    /// <summary>Mensaje escrito en el tema de la sesión: va al agente sin aprobación ni indicaciones extra.</summary>
    Task<HerdrDelegationTicket> DelegateDirectAsync(string session, string text, HerdrRequester requester, CancellationToken cancellationToken = default);

    IReadOnlyList<HerdrDelegationSnapshot> ListActive();

    /// <summary>
    /// Sesión bloqueada que nadie delegó: manda su diálogo con botones a <paramref name="conversationId"/> (su tema).
    /// No hace nada si una delegación de esa sesión ya lo muestra. True si quedó mostrado.
    /// </summary>
    Task<bool> PresentBlockedAsync(HerdrSession session, ChatChannel channel, string conversationId, CancellationToken cancellationToken = default);

    Task TickAsync(CancellationToken cancellationToken = default);

    /// <summary>Guarda en la base los cambios que aún no se escribieron (al apagar el bot).</summary>
    Task PersistPendingAsync(CancellationToken cancellationToken = default);

    /// <param name="pressedIn">Dónde se apretó el botón: ahí se pide el texto de «Otro…». Null: en la conversación de la delegación.</param>
    Task<HerdrButtonOutcome> HandleButtonAsync(string callbackData, string fromUserId, ChatRecipient? pressedIn = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Texto que escribe quien tocó «Otro…» en una pregunta del agente, en esa conversación y antes de 5 minutos: se
    /// escribe en la terminal como su respuesta. Null si nadie esperaba un texto suyo ahí; si no, lo que hay que contestarle.
    /// </summary>
    Task<string?> AnswerWithTextAsync(ChatChannel channel, string conversationId, string userId, string text, CancellationToken cancellationToken = default);

    Task<string> DescribeCloseAsync(string session, CancellationToken cancellationToken = default);

    Task<string> CloseSessionAsync(string session, CancellationToken cancellationToken = default);

    Task<AgentPermissionMode> GetPermissionModeAsync(string session, CancellationToken cancellationToken = default);

    Task<string> DescribePermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    Task<string> SetPermissionModeAsync(string session, AgentPermissionMode target, CancellationToken cancellationToken = default);

    string DescribeCreate(string label, string? cwd, string? instruction);

    Task<HerdrCreatedSession> CreateSessionAsync(string label, string? cwd, string? instruction, HerdrRequester requester, CancellationToken cancellationToken = default);
}
