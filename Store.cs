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
        cmd.CommandText = "SELECT 1 FROM sqlite_schema WHERE type = 'table' AND name = 'ReviewedExample';";
        return ReadSnapshot(cmd, legacy: cmd.ExecuteScalar() is null).Lessons;
    }

    private sealed record Snapshot(Lesson[] Lessons, long? Reviewed, bool Pending);

    // One SELECT captures the lesson revisions, reviewed examples and any eligible
    // Saturday review together. Only an explicit approval can preview a pending plan.
    private static Snapshot ReadSnapshot(SqliteCommand cmd, string? review = null, bool legacy = false)
    {
        var approved = new List<Lesson>();
        long? reviewed = null;
        bool pending = false;
        cmd.Parameters.Clear();
        cmd.CommandText = legacy ? """
            SELECT name, x, y, next_check, revision, NULL, NULL, NULL, approved, NULL
            FROM Lesson WHERE approved = 1 ORDER BY name;
            """ : """
            WITH Direction(supports) AS (VALUES (1), (0))
            SELECT l.name, l.x, l.y, l.next_check, l.revision,
                   e.case_id, e.supports, e.evidence, l.approved,
                   CASE WHEN @review IS NOT NULL THEN (
                       SELECT MAX(i.id) FROM Incident AS i
                       WHERE i.label = 'saturday' AND i.decision = 'plan' AND i.facts = @review
                         AND (SELECT COUNT(*) FROM Evidence AS x
                              WHERE x.incident_id = i.id AND x.thread_id > 0) = 5
                   ) END
            FROM Lesson AS l
            CROSS JOIN Direction AS d
            LEFT JOIN ReviewedExample AS e ON e.rowid = (
                SELECT r.rowid FROM ReviewedExample AS r
                WHERE r.lesson = l.name AND r.revision = l.revision
                  AND r.reviewed = 1 AND r.supports = d.supports
                ORDER BY r.case_id LIMIT 1
            )
            WHERE l.approved = 1 OR (@review IS NOT NULL AND l.name = 'plan')
            ORDER BY l.name, d.supports DESC;
            """;
        if (!legacy) cmd.Parameters.AddWithValue("@review", (object?)review ?? DBNull.Value);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string name = reader.GetString(0);
            if (name == "plan")
            {
                pending = !reader.GetBoolean(8);
                if (!reader.IsDBNull(9)) reviewed = reader.GetInt64(9);
            }
            if (approved.Count == 0 || approved[^1].Name != name)
                approved.Add(new Lesson(name, reader.GetDouble(1), reader.GetDouble(2),
                    reader.GetString(3), reader.GetInt32(4)));
            if (reader.IsDBNull(5)) continue;
            var example = new ReviewedExample(reader.GetString(5), reader.GetBoolean(6), reader.GetString(7));
            approved[^1] = approved[^1] with { Examples = [.. approved[^1].Examples, example] };
        }
        return new(approved.ToArray(), reviewed, pending);
    }

    // The local web app registers a single Store. Queue its brief SQLite operations
    // asynchronously instead of making concurrent requests spin on a writer lock.
    private readonly SemaphoreSlim access = new(1, 1);
    private bool initialized;
    internal Action<string, CancellationToken>? BeforeChecks { get; init; }

    private async Task<T> Database<T>(Func<SqliteCommand, T> work, bool write = false)
    {
        await access.WaitAsync();
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = file, ForeignKeys = true, Pooling = false
            }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            if (!initialized)
            {
                using var setup = db.BeginTransaction();
                cmd.Transaction = setup;
                Initialize(cmd);
                setup.Commit();
                cmd.Transaction = null;
                initialized = true;
            }
            if (!write) return work(cmd);
            using var tx = db.BeginTransaction();
            cmd.Transaction = tx;
            var value = work(cmd);
            tx.Commit();
            return value;
        }
        finally { access.Release(); }
    }

    private static object? Execute(SqliteCommand cmd, string sql, params object[] values)
    {
        cmd.CommandText = sql;
        cmd.Parameters.Clear();
        for (int i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue($"@p{i}", values[i]);
        return cmd.ExecuteScalar();
    }

    private static void Initialize(SqliteCommand cmd)
    {
        Execute(cmd, Schema);
        Execute(cmd, """
            INSERT OR IGNORE INTO Lesson
                (name, x, y, next_check, revision, approved)
            VALUES
                ('blocking', 0.8, 0.6, 'Inspect the lock owner and transaction age.', 1, 1),
                ('plan', 1, 0, 'Check load order and replay the plan on a test copy.', 1, 0);
            """);
        // Curated synthetic examples, independent of raw incidents. Approval of the
        // lesson and review of the example are separate requirements for retrieval.
        Execute(cmd, """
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
    }

    public async Task<Report> Run(string scenario, bool approve = false,
        bool trace = false, Facts? sample = null, bool fixedChecks = false, string slow = "")
    {
        if (slow is not ("" or "Locks" or "Memory") || (slow != "" && (approve || fixedChecks)))
            throw new ArgumentException("Only adaptive investigations may simulate a delayed read.");
        if (approve && (scenario != "saturday" || sample != null))
            throw new ArgumentException("Approval applies only to Saturday’s sample.");
        var facts = sample ?? Facts.For(scenario);
        var factsJson = JsonSerializer.Serialize(facts);
        var snapshot = await Database(cmd => ReadSnapshot(cmd, approve ? factsJson : null));
        if (approve && snapshot.Reviewed == null) throw new ReviewRequiredException();

        // No queue slot, connection or transaction stays open during the investigation.
        var result = await Investigation.RunCore(scenario, facts, snapshot.Lessons, trace,
            fixedChecks: fixedChecks, beforeChecks: slow == "" ? BeforeChecks : (name, token) =>
            {
                if (name == slow) token.WaitHandle.WaitOne(TimeSpan.FromSeconds(3));
            });
        if (approve && result.Evidence.Any(item => item.TimedOut))
            throw new ReviewRequiredException();

        var approval = approve ? JsonSerializer.Serialize(snapshot) : null;
        var ranking = JsonSerializer.Serialize(result.Ranking);
        var rows = result.Evidence.Select(item =>
            (item, traceJson: item.Trace == null ? null : JsonSerializer.Serialize(item.Trace))).ToArray();
        var id = await Database(cmd =>
        {
            if (approve)
            {
                // The same writer transaction protects revalidation, approval and the
                // full report. A competing review or changed lesson requires a fresh run.
                var current = ReadSnapshot(cmd, factsJson);
                if (JsonSerializer.Serialize(current) != approval) throw new ReviewRequiredException();
                if (current.Pending)
                    Execute(cmd, """
                        UPDATE Lesson SET approved = 1, reviewed_run = @p0
                        WHERE name = 'plan' AND approved = 0;
                        """, current.Reviewed!.Value);
            }
            var incident = (long)Execute(cmd, """
                INSERT INTO Incident (label, facts, decision, recommendation, ranking)
                VALUES (@p0, @p1, @p2, @p3, @p4) RETURNING id;
                """, scenario, factsJson, result.Choice, result.Advice, ranking)!;
            foreach (var (item, traceJson) in rows)
            {
                Execute(cmd, """
                    INSERT INTO Evidence (incident_id, agent, thread_id, start_ms, end_ms, result)
                    VALUES (@p0, @p1, @p2, @p3, @p4, @p5);
                    """, incident, item.Agent, item.ThreadId, item.StartMs, item.EndMs, item.Detail);
                if (traceJson != null)
                    Execute(cmd, """
                        INSERT INTO AgentTrace (incident_id, agent, trace_json)
                        VALUES (@p0, @p1, @p2);
                        """, incident, item.Agent, traceJson);
            }
            return incident;
        }, write: true);
        return result with { Id = id };
    }
}
