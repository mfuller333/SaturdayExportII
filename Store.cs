using Microsoft.Data.Sqlite;
using System.Text.Json;

public sealed class ReviewRequiredException() : InvalidOperationException(
    "Run Saturday and review its findings first.");

public sealed class Store(string file)
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS Incident (
            id INTEGER PRIMARY KEY, label TEXT NOT NULL, facts TEXT NOT NULL,
            decision TEXT NOT NULL, recommendation TEXT NOT NULL,
            ranking TEXT NOT NULL, created_utc TEXT DEFAULT CURRENT_TIMESTAMP
        );
        CREATE TABLE IF NOT EXISTS Evidence (
            incident_id INTEGER REFERENCES Incident(id),
            agent TEXT NOT NULL, thread_id INTEGER NOT NULL,
            start_ms REAL NOT NULL, end_ms REAL NOT NULL, result TEXT NOT NULL,
            PRIMARY KEY (incident_id, agent)
        );
        CREATE TABLE IF NOT EXISTS Lesson (
            name TEXT PRIMARY KEY, x REAL NOT NULL, y REAL NOT NULL,
            next_check TEXT NOT NULL, revision INTEGER NOT NULL,
            approved INTEGER NOT NULL CHECK (approved IN (0, 1)),
            reviewed_run INTEGER REFERENCES Incident(id)
        );
        """;

    public async Task<Report> Run(string scenario, bool approve = false,
        bool trace = false, Facts? sample = null)
    {
        if (approve && (scenario != "saturday" || sample != null))
            throw new ArgumentException("Approval applies only to Saturday’s sample.");
        var facts = sample ?? Facts.For(scenario);
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file, ForeignKeys = true, Pooling = false
        }.ToString());
        db.Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;

        object? Execute(string sql, params object[] values)
        {
            cmd.CommandText = sql;
            cmd.Parameters.Clear();
            for (int i = 0; i < values.Length; i++)
                cmd.Parameters.AddWithValue($"@p{i}", values[i]);
            return cmd.ExecuteScalar();
        }

        Execute(Schema);
        Execute("""
            INSERT OR IGNORE INTO Lesson
                (name, x, y, next_check, revision, approved)
            VALUES
                ('blocking', 0.8, 0.6, 'Inspect the lock owner and transaction age.', 1, 1),
                ('plan', 1, 0, 'Check load order and replay the plan on a test copy.', 1, 0);
            """);
        if (approve)
        {
            var reviewed = Execute("""
                SELECT MAX(id) FROM Incident
                WHERE label = 'saturday' AND decision = 'plan' AND facts = @p0;
                """, JsonSerializer.Serialize(facts));
            if (reviewed is null or DBNull)
                throw new ReviewRequiredException();
            Execute("""
                UPDATE Lesson SET approved = 1, reviewed_run = @p0
                WHERE name = 'plan' AND approved = 0;
                """, reviewed);
        }

        var approved = new List<Lesson>();
        cmd.Parameters.Clear();
        cmd.CommandText = "SELECT name, x, y, next_check, revision FROM Lesson WHERE approved = 1;";
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
                approved.Add(new Lesson(reader.GetString(0), reader.GetDouble(1),
                    reader.GetDouble(2), reader.GetString(3), reader.GetInt32(4)));
        }

        var result = await Investigation.Run(scenario, facts, approved.ToArray(), trace);
        var id = (long)Execute("""
            INSERT INTO Incident (label, facts, decision, recommendation, ranking)
            VALUES (@p0, @p1, @p2, @p3, @p4) RETURNING id;
            """, scenario, JsonSerializer.Serialize(facts), result.Choice, result.Advice,
            JsonSerializer.Serialize(result.Ranking))!;
        foreach (var item in result.Evidence)
            Execute("""
                INSERT INTO Evidence (incident_id, agent, thread_id, start_ms, end_ms, result)
                VALUES (@p0, @p1, @p2, @p3, @p4, @p5);
                """, id, item.Agent, item.ThreadId, item.StartMs, item.EndMs, item.Detail);

        tx.Commit();
        return result with { Id = id };
    }
}
