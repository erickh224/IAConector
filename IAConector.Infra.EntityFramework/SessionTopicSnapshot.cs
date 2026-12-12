using Microsoft.Data.Sqlite;

namespace IAConector.Infra.EntityFramework;

public sealed record OpenSessionTopic(long ThreadId, string Name);

public static class SessionTopicSnapshot {

    public static IReadOnlyList<OpenSessionTopic> ReadOpen(string databasePath, string channel, string chatId) {
        if(!File.Exists(databasePath)) {
            return [];
        }

        var connectionString = new SqliteConnectionStringBuilder {
            DataSource = Path.GetFullPath(databasePath),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT thread_id, name FROM session_topics WHERE channel = $channel AND chat_id = $chat AND state = 'Open' ORDER BY name";
        command.Parameters.AddWithValue("$channel", channel);
        command.Parameters.AddWithValue("$chat", chatId);
        var topics = new List<OpenSessionTopic>();
        try {
            using var reader = command.ExecuteReader();
            while(reader.Read()) {
                topics.Add(new OpenSessionTopic(reader.GetInt64(0), reader.GetString(1)));
            }
        } catch(SqliteException ex) when(ex.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase)) {
            return [];
        }

        return topics;
    }
}
