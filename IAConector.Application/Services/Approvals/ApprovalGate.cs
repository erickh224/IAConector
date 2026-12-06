using System.Collections.Concurrent;
using Maxxa.Shared.Abstractions.Chat;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Services.Approvals;

internal sealed class ApprovalGate : IApprovalGate {

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private readonly IEnumerable<IChatApprovalPrompt> _prompts;
    private readonly ILogger<ApprovalGate> _logger;
    private readonly ConcurrentDictionary<Guid, PendingApproval> _pending = new();

    public ApprovalGate(IEnumerable<IChatApprovalPrompt> prompts, ILogger<ApprovalGate> logger) {
        _prompts = prompts;
        _logger = logger;
    }

    public async Task<ApprovalDecision> RequestApprovalAsync(string channel, string conversationId, string toolName, string argumentsSummary, string? requesterId = null, CancellationToken cancellationToken = default) {
        var prompt = _prompts.FirstOrDefault(p => p.Channel.ToString().Equals(channel, StringComparison.OrdinalIgnoreCase));
        if(prompt == null) {
            _logger.LogWarning("El canal '{Channel}' no soporta botones de aprobación; se rechaza '{Tool}' por defecto.", channel, toolName);
            return ApprovalDecision.Unavailable;
        }

        var approvalId = Guid.NewGuid();
        var tcs = new TaskCompletionSource<ApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[approvalId] = new PendingApproval(tcs, requesterId);

        try {
            await prompt.SendAsync(conversationId, approvalId, toolName, argumentsSummary, cancellationToken);
        } catch(Exception ex) {
            _pending.TryRemove(approvalId, out _);
            _logger.LogError(ex, "No se pudo mandar el pedido de aprobación de '{Tool}'.", toolName);
            return ApprovalDecision.Unavailable;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(Timeout);
        await using var registration = timeoutCts.Token.Register(() => tcs.TrySetResult(ApprovalDecision.TimedOut));

        try {
            return await tcs.Task;
        } finally {
            _pending.TryRemove(approvalId, out _);
        }
    }

    public bool TryResolve(Guid approvalId, bool approved, string? fromUserId = null) {
        if(!_pending.TryGetValue(approvalId, out var pending)) {
            return false;
        }

        if(pending.RequesterId != null && !string.Equals(pending.RequesterId, fromUserId, StringComparison.Ordinal)) {
            _logger.LogWarning("Intento de resolver la aprobación {ApprovalId} desde un usuario distinto al que la pidió.", approvalId);
            return false;
        }

        return _pending.TryRemove(approvalId, out _)
            && pending.Completion.TrySetResult(approved ? ApprovalDecision.Approved : ApprovalDecision.Rejected);
    }

    private sealed record PendingApproval(TaskCompletionSource<ApprovalDecision> Completion, string? RequesterId);
}
