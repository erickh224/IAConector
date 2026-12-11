using IAConector.Abstractions.Persistence;
using IAConector.Domain.Models;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

public sealed class HerdrTranscriptMarkStore : IHerdrTranscriptMarkStore {

    private readonly IAConectorDbContext _dbContext;

    public HerdrTranscriptMarkStore(IAConectorDbContext dbContext) {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<StoredTranscriptMark>> LoadAsync(CancellationToken cancellationToken = default) {
        var rows = await _dbContext.Set<HerdrTranscriptMarkRecord>().AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(ToStored).ToList();
    }

    public async Task SaveAsync(StoredTranscriptMark mark, CancellationToken cancellationToken = default) {
        if(mark.TerminalId.Length > StoredTranscriptMark.MaxTerminalIdChars || mark.TranscriptFile.Length > StoredTranscriptMark.MaxTranscriptFileChars) {
            return;
        }

        var row = await _dbContext.Set<HerdrTranscriptMarkRecord>().FirstOrDefaultAsync(x => x.TerminalId == mark.TerminalId, cancellationToken);
        if(row == null) {
            row = new HerdrTranscriptMarkRecord { TerminalId = mark.TerminalId };
            _dbContext.Set<HerdrTranscriptMarkRecord>().Add(row);
        }

        row.TranscriptFile = mark.TranscriptFile;
        row.Mark = mark.Mark;
        row.ClaimFrom = mark.ClaimFrom;
        row.ClaimTo = mark.ClaimTo;
        row.ClaimedAt = mark.ClaimedAt?.UtcDateTime;
        row.UpdatedAt = mark.UpdatedAt.UtcDateTime;
        try {
            await _dbContext.SaveChangesAsync(cancellationToken);
        } catch {
            _dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task PurgeAsync(DateTimeOffset updatedBefore, CancellationToken cancellationToken = default) {
        var before = updatedBefore.UtcDateTime;
        await _dbContext.Set<HerdrTranscriptMarkRecord>()
            .Where(x => x.UpdatedAt < before)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static StoredTranscriptMark ToStored(HerdrTranscriptMarkRecord row) {
        return new StoredTranscriptMark {
            TerminalId = row.TerminalId,
            TranscriptFile = row.TranscriptFile,
            Mark = row.Mark,
            ClaimFrom = row.ClaimFrom,
            ClaimTo = row.ClaimTo,
            ClaimedAt = row.ClaimedAt is { } claimed ? AsUtc(claimed) : null,
            UpdatedAt = AsUtc(row.UpdatedAt)
        };
    }

    private static DateTimeOffset AsUtc(DateTime value) {
        return new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
