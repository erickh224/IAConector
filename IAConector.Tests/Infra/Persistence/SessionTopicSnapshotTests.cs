using AwesomeAssertions;
using IAConector.Domain.Models;
using IAConector.Infra.EntityFramework;

namespace IAConector.Tests.Infra.Persistence;

public sealed class SessionTopicSnapshotTests {

    [Fact]
    public async Task Only_the_open_topics_of_that_group_are_read() {
        using var file = new SqliteTestFile();
        await using(var context = file.CreateContext()) {
            await context.ApplyMigrationsAsync();
            context.Set<SessionTopic>().AddRange(
                Topic("-1001", 11, "Generic · Soportes", "Open"),
                Topic("-1001", 12, "Generic · Viejo", "Closed"),
                Topic("-2002", 13, "Otro grupo", "Open"));
            await context.SaveChangesAsync();
        }

        var open = SessionTopicSnapshot.ReadOpen(file.DatabasePath, "Telegram", "-1001");

        open.Should().Equal(new OpenSessionTopic(11, "Generic · Soportes"));
    }

    [Fact]
    public void Without_a_database_there_are_no_topics_and_none_is_created() {
        var path = Path.Combine(Path.GetTempPath(), $"iaconector-missing-{Guid.NewGuid():N}.db");

        SessionTopicSnapshot.ReadOpen(path, "Telegram", "-1001").Should().BeEmpty();
        File.Exists(path).Should().BeFalse();
    }

    private static SessionTopic Topic(string chatId, long threadId, string name, string state) {
        return new SessionTopic { Id = Guid.NewGuid(), Channel = "Telegram", ChatId = chatId, PaneId = $"w1:p{threadId}", ThreadId = threadId, Name = name, State = state };
    }
}
