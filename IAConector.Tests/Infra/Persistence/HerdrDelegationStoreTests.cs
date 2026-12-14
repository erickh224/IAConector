using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;
using IAConector.Domain.Models;
using IAConector.Infra.EntityFramework.Repositories;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Tests.Infra.Persistence;

public class HerdrDelegationStoreTests : IDisposable {

    private static readonly DateTimeOffset _t0 = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Every_saved_delegation_is_marked_direct_so_an_older_version_reads_it_right() {
        await using(var context = _database.CreateContext()) {
            await new HerdrDelegationStore(context).SaveAsync(Delegation("d1"));
        }

        await using var check = _database.CreateContext();
        (await check.HerdrDelegations.SingleAsync(x => x.Id == "d1")).Direct.Should().BeTrue();
    }

    [Fact]
    public async Task A_row_an_older_version_saved_as_not_direct_still_loads() {
        await using(var context = _database.CreateContext()) {
            context.HerdrDelegations.Add(new HerdrDelegationRecord {
                Id = "viejo",
                PaneId = "w1:p2",
                SessionName = "prueba",
                Number = 2,
                Instruction = "revisa",
                Channel = nameof(ChatChannel.Telegram),
                ConversationId = "chat-1",
                UserId = "1001",
                State = "Sent",
                Direct = false,
                CreatedAt = _t0.UtcDateTime
            });
            await context.SaveChangesAsync();
        }

        await using var load = _database.CreateContext();
        var rows = await new HerdrDelegationStore(load).LoadAsync(_t0.AddDays(-1));

        rows.Should().ContainSingle().Which.Instruction.Should().Be("revisa");
    }

    private static StoredHerdrDelegation Delegation(string id) {
        return new StoredHerdrDelegation {
            Id = id,
            PaneId = "w1:p2",
            SessionName = "prueba",
            Number = 2,
            Instruction = "crea hola.txt",
            Channel = ChatChannel.Telegram,
            ConversationId = "chat-1",
            UserId = "1001",
            State = "Sent",
            CreatedAt = _t0
        };
    }
}
