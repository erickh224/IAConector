using System.Text.Json;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;
using IAConector.Domain.Models;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

public sealed class HerdrDelegationStore : IHerdrDelegationStore {

    private readonly IAConectorDbContext _dbContext;

    public HerdrDelegationStore(IAConectorDbContext dbContext) {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<StoredHerdrDelegation>> LoadAsync(DateTimeOffset endedSince, CancellationToken cancellationToken = default) {
        var since = endedSince.UtcDateTime;
        var rows = await _dbContext.Set<HerdrDelegationRecord>()
            .AsNoTracking()
            .Where(x => x.EndedAt == null || x.EndedAt >= since)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        return rows.Select(ToStored).ToList();
    }

    public async Task SaveAsync(StoredHerdrDelegation delegation, CancellationToken cancellationToken = default) {
        var row = await _dbContext.Set<HerdrDelegationRecord>().FirstOrDefaultAsync(x => x.Id == delegation.Id, cancellationToken);
        if(row == null) {
            row = new HerdrDelegationRecord { Id = delegation.Id };
            _dbContext.Set<HerdrDelegationRecord>().Add(row);
        }

        row.TerminalId = string.IsNullOrWhiteSpace(delegation.TerminalId) ? null : delegation.TerminalId;
        row.PaneId = delegation.PaneId;
        row.SessionName = delegation.SessionName;
        row.Number = delegation.Number;
        row.Instruction = delegation.Instruction;
        row.Channel = delegation.Channel.ToString();
        row.ConversationId = delegation.ConversationId;
        row.UserId = delegation.UserId;
        row.ReplyToMessageId = delegation.ReplyToMessageId;
        row.State = delegation.State;
        row.Direct = delegation.Direct;
        row.CreatedAt = delegation.CreatedAt.UtcDateTime;
        row.SentAt = delegation.SentAt?.UtcDateTime;
        row.ResumedAt = delegation.ResumedAt?.UtcDateTime;
        row.SentSeq = delegation.SentSeq;
        row.SawActivity = delegation.SawActivity;
        row.TranscriptFile = delegation.TranscriptFile;
        row.TranscriptMark = delegation.TranscriptMark;
        row.PromptVersion = delegation.PromptVersion;
        row.PermissionSignature = delegation.PermissionSignature;
        row.PermissionChoicesJson = delegation.PermissionChoices.Count == 0 ? null : JsonSerializer.Serialize(delegation.PermissionChoices);
        row.PendingNotice = delegation.PendingNotice;
        row.DeliveryAttempts = delegation.DeliveryAttempts;
        row.EndedAt = delegation.EndedAt?.UtcDateTime;
        try {
            await _dbContext.SaveChangesAsync(cancellationToken);
        } catch {
            _dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task PurgeEndedAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken = default) {
        var before = endedBefore.UtcDateTime;
        await _dbContext.Set<HerdrDelegationRecord>()
            .Where(x => x.EndedAt != null && x.EndedAt < before)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static StoredHerdrDelegation ToStored(HerdrDelegationRecord row) {
        return new StoredHerdrDelegation {
            Id = row.Id,
            TerminalId = row.TerminalId ?? string.Empty,
            PaneId = row.PaneId,
            SessionName = row.SessionName,
            Number = row.Number,
            Instruction = row.Instruction,
            Channel = Enum.TryParse<ChatChannel>(row.Channel, out var channel) ? channel : ChatChannel.Telegram,
            ConversationId = row.ConversationId,
            UserId = row.UserId,
            ReplyToMessageId = row.ReplyToMessageId,
            State = row.State,
            Direct = row.Direct,
            CreatedAt = AsUtc(row.CreatedAt),
            SentAt = row.SentAt is { } sent ? AsUtc(sent) : null,
            ResumedAt = row.ResumedAt is { } resumed ? AsUtc(resumed) : null,
            SentSeq = row.SentSeq,
            SawActivity = row.SawActivity,
            TranscriptFile = row.TranscriptFile,
            TranscriptMark = row.TranscriptMark,
            PromptVersion = row.PromptVersion,
            PermissionSignature = row.PermissionSignature ?? string.Empty,
            PermissionChoices = string.IsNullOrEmpty(row.PermissionChoicesJson)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(row.PermissionChoicesJson) ?? [],
            PendingNotice = row.PendingNotice,
            DeliveryAttempts = row.DeliveryAttempts,
            EndedAt = row.EndedAt is { } ended ? AsUtc(ended) : null
        };
    }

    private static DateTimeOffset AsUtc(DateTime value) {
        return new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
