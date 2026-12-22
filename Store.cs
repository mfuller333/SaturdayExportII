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
        CREATE TABLE IF NOT EXISTS ReviewedExample (
            lesson TEXT NOT NULL REFERENCES Lesson(name),
            revision INTEGER NOT NULL CHECK (revision > 0),
            case_id TEXT NOT NULL CHECK (length(case_id) BETWEEN 1 AND 64),
            supports INTEGER NOT NULL CHECK (supports IN (0, 1)),
            evidence TEXT NOT NULL CHECK (length(evidence) BETWEEN 1 AND 360),
            reviewed INTEGER NOT NULL DEFAULT 0 CHECK (reviewed IN (0, 1)),
            PRIMARY KEY (lesson, revision, case_id)
        );
        CREATE INDEX IF NOT EXISTS ReviewedExample_Search
            ON ReviewedExample (lesson, revision, supports, case_id) WHERE reviewed = 1;
        CREATE TABLE IF NOT EXISTS AgentTrace (
            incident_id INTEGER NOT NULL, agent TEXT NOT NULL,
            trace_json TEXT NOT NULL, PRIMARY KEY (incident_id, agent),
            FOREIGN KEY (incident_id, agent) REFERENCES Evidence(incident_id, agent)
        );
        """;

    public Lesson[] ReadApproved()
    {
        if (!File.Exists(file))
            throw new FileNotFoundException("Run the Saturday case before requesting lessons.");
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        return ApprovedSnapshot(cmd);
    }

    private static Lesson[] ApprovedSnapshot(SqliteCommand cmd)
    {
        var approved = new List<Lesson>();
        cmd.Parameters.Clear();
        // A read-only MCP session can use an older lab database without migrating it.
        // A normal lab run creates the new table. Each lookup reads at most one
        // reviewed example per direction for the lesson's current revision.
        cmd.CommandText = "SELECT 1 FROM sqlite_schema WHERE type = 'table' AND name = 'ReviewedExample';";
        cmd.CommandText = cmd.ExecuteScalar() is null ? """
            SELECT name, x, y, next_check, revision, NULL, NULL, NULL
            FROM Lesson WHERE approved = 1 ORDER BY name;
            """ : """
            WITH Direction(supports) AS (VALUES (1), (0))
            SELECT l.name, l.x, l.y, l.next_check, l.revision,
                   e.case_id, e.supports, e.evidence
            FROM Lesson AS l
            CROSS JOIN Direction AS d
            LEFT JOIN ReviewedExample AS e ON e.rowid = (
                SELECT r.rowid FROM ReviewedExample AS r
                WHERE r.lesson = l.name AND r.revision = l.revision
                  AND r.reviewed = 1 AND r.supports = d.supports
                ORDER BY r.case_id LIMIT 1
            )
            WHERE l.approved = 1
            ORDER BY l.name, d.supports DESC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string name = reader.GetString(0);
            if (approved.Count == 0 || approved[^1].Name != name)
                approved.Add(new Lesson(name, reader.GetDouble(1), reader.GetDouble(2),
                    reader.GetString(3), reader.GetInt32(4)));
            if (reader.IsDBNull(5)) continue;
            var example = new ReviewedExample(reader.GetString(5), reader.GetBoolean(6), reader.GetString(7));
            approved[^1] = approved[^1] with { Examples = [.. approved[^1].Examples, example] };
        }
        return approved.ToArray();
    }

    public async Task<Report> Run(string scenario, bool approve = false,
        bool trace = false, Facts? sample = null, bool fixedChecks = false, string slow = "")
    {
        if (slow is not ("" or "Locks" or "Memory") || (slow != "" && (approve || fixedChecks)))
            throw new ArgumentException("Only adaptive investigations may simulate a delayed read.");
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
        // Curated synthetic examples, independent of raw incidents. Approval of the
        // lesson and review of the example are separate requirements for retrieval.
        Execute("""
            INSERT OR IGNORE INTO ReviewedExample
                (lesson, revision, case_id, supports, evidence, reviewed)
            VALUES
                ('plan', 1, 'saturday', 1,
                 'The plan changed and reads rose from 1.2M to 18M. Check the plan and load order.', 1),
                ('plan', 1, 'today', 0,
                 'The plan stayed the same and reads held at 1.2M. Look for other evidence.', 1),
                ('blocking', 1, 'today', 1,
                 'The export waited 18 minutes on session 142. Inspect the lock chain.', 1),
                ('blocking', 1, 'saturday', 0,
                 'The wait lasted four seconds and no blocker was identified.', 1);
            """);
        if (approve)
        {
            var reviewed = Execute("""
                SELECT MAX(id) FROM Incident AS i
                WHERE label = 'saturday' AND decision = 'plan' AND facts = @p0
                  AND NOT EXISTS (SELECT 1 FROM Evidence AS e
                                  WHERE e.incident_id = i.id AND e.thread_id = 0);
                """, JsonSerializer.Serialize(facts));
            if (reviewed is null or DBNull)
                throw new ReviewRequiredException();
            Execute("""
                UPDATE Lesson SET approved = 1, reviewed_run = @p0
                WHERE name = 'plan' AND approved = 0;
                """, reviewed);
        }

        var result = await Investigation.RunCore(scenario, facts, ApprovedSnapshot(cmd), trace,
            fixedChecks: fixedChecks, beforeChecks: slow == "" ? null : (name, token) =>
            {
                if (name == slow) token.WaitHandle.WaitOne(TimeSpan.FromSeconds(3));
            });
        var id = (long)Execute("""
            INSERT INTO Incident (label, facts, decision, recommendation, ranking)
            VALUES (@p0, @p1, @p2, @p3, @p4) RETURNING id;
            """, scenario, JsonSerializer.Serialize(facts), result.Choice, result.Advice,
            JsonSerializer.Serialize(result.Ranking))!;
        foreach (var item in result.Evidence)
        {
            Execute("""
                INSERT INTO Evidence (incident_id, agent, thread_id, start_ms, end_ms, result)
                VALUES (@p0, @p1, @p2, @p3, @p4, @p5);
                """, id, item.Agent, item.ThreadId, item.StartMs, item.EndMs, item.Detail);
            if (item.Trace != null)
                Execute("""
                    INSERT INTO AgentTrace (incident_id, agent, trace_json)
                    VALUES (@p0, @p1, @p2);
                    """, id, item.Agent, JsonSerializer.Serialize(item.Trace));
        }

        tx.Commit();
        return result with { Id = id };
    }
}
