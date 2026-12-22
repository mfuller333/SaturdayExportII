using Microsoft.Data.Sqlite;

public static class Checks
{
    public static async Task Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception($"FAILED {name}");
            Console.WriteLine($"PASS {++count}  {name}");
        }

        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sqlite");
        var db = new Store(file);
        try
        {
            bool declined = false;
            try { await db.Run("saturday", approve: true); }
            catch (InvalidOperationException) { declined = true; }
            Check(declined, "Review required before Saturday approval");
            var first = await db.Run("saturday");
            Check(first.Choice == "plan" && first.Advice.Contains("DBA review")
                && first.Ranking.Single().Lesson.Name == "blocking", "No unapproved advice");
            // Abort the final insert after approval was staged. Both must roll back.
            using (var probe = new SqliteConnection($"Data Source={file};Pooling=False"))
            {
                probe.Open();
                using var query = probe.CreateCommand();
                query.CommandText = """
                    CREATE TRIGGER fail_save BEFORE INSERT ON AgentTrace
                    BEGIN SELECT RAISE(ABORT, 'Test trace write failure'); END;
                    """;
                query.ExecuteNonQuery();
                bool rolledBack = false;
                try { await db.Run("saturday", approve: true); }
                catch (SqliteException e) when (e.SqliteErrorCode == 19) { rolledBack = true; }
                query.CommandText = """
                    SELECT (SELECT COUNT(*) FROM Incident) = 1
                       AND (SELECT COUNT(*) FROM Evidence) = 5
                       AND (SELECT COUNT(*) FROM AgentTrace) = 5
                       AND (SELECT approved FROM Lesson WHERE name = 'plan') = 0;
                    """;
                Check(rolledBack && (long)query.ExecuteScalar()! == 1,
                    "A failed trace insert rolls back approval, incident and evidence together");
                query.CommandText = "DROP TRIGGER fail_save;";
                query.ExecuteNonQuery();
            }
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var parked = new Store(file)
            {
                BeforeChecks = (name, token) =>
                {
                    if (name != "Locks") return;
                    entered.TrySetResult();
                    resume.Task.Wait(token);
                }
            };
            var pending = parked.Run("saturday", approve: true);
            Report second;
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Check(db.ReadApproved().All(l => l.Name != "plan"),
                    "A pending approval stays private while the agent is parked");
                second = await db.Run("saturday", approve: true);
                Check(!pending.IsCompleted && second.Id == 2,
                    "A competing report can commit while another investigation waits");
            }
            finally { resume.TrySetResult(); }
            declined = false;
            try { await pending; }
            catch (ReviewRequiredException) { declined = true; }
            Check(declined, "The stale approval cannot overwrite the winning review or append a report");
            Check(second.Advice.Contains("replay"), "Approved check becomes available");
            var today = await new Store(file).Run("today", trace: true);
            Check(today.Choice == "blocking" && today.Ranking.First().Score == 1
                && today.Ranking.First().Lesson.Name == "plan"
                && today.Advice.Contains("12 min"), "Current evidence overrides the vector");
            Check(today.Overlap > 0 && today.Evidence.Select(e => e.ThreadId).Distinct().Count() == 5,
                "Five distinct workers overlap in trace mode");
            Check((await db.Run("unknown")).Choice == "insufficient evidence", "Missing evidence");
            Check((await db.Run("both")).Advice.Contains("reassess"), "Conflicting evidence");
            var f = Facts.For("today");
            Check((await db.Run("today", sample: f with { WaitSeconds = 299 })).Choice
                == "insufficient evidence", "299 seconds falls below threshold");
            Check((await db.Run("today", sample: f with { WaitSeconds = 300 })).Choice
                == "blocking", "300 seconds reaches threshold");
            Check((await db.Run("today", sample: f with { Minutes = 54 })).Choice
                == "on time", "Facts override label");
            declined = false;
            try { await db.Run("today", approve: true); }
            catch (ArgumentException) { declined = true; }
            Check(declined, "No other case can approve Saturday");
            bool invalid = false;
            try { await db.Run("today", sample: f with { X = 0, Y = 0 }); }
            catch (ArgumentException) { invalid = true; }
            using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT (SELECT COUNT(*) FROM Incident) = 8
                   AND (SELECT COUNT(*) FROM Evidence) = 40
                   AND (SELECT COUNT(*) FROM AgentTrace) = 40
                   AND (SELECT reviewed_run FROM Lesson WHERE name = 'plan') = 1;
                """;
            Check(invalid && (long)cmd.ExecuteScalar()! == 1, "Rollback and review provenance");
            var baseline = await db.Run("today", fixedChecks: true);
            if (baseline.Choice != today.Choice || baseline.Evidence.Any(e => e.Trace != null)
                || today.Evidence.Any(e => e.Trace == null || e.Trace.Steps.Length is < 1 or > 6))
                throw new Exception("Adaptive and fixed traces diverged unexpectedly.");
            cmd.CommandText = "SELECT COUNT(*) FROM AgentTrace WHERE incident_id = $id;";
            cmd.Parameters.AddWithValue("$id", baseline.Id);
            if ((long)cmd.ExecuteScalar()! != 0) throw new Exception("Fixed mode stored agent activity.");
            Console.WriteLine("PASS baseline comparison and persistent agent traces");
        }
        finally { File.Delete(file); }
    }
}
