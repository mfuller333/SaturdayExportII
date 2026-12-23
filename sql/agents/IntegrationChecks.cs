using System.Text;
using System.Text.Json;

internal static class IntegrationChecks
{
    internal static async Task Run(SqlLab lab)
    {
        static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidDataException("FAILED " + why);
            Console.WriteLine("PASS " + why);
        }
        static void Reject(Action change, string why)
        {
            try { change(); }
            catch (ArgumentException) { Check(true, why); return; }
            throw new InvalidDataException("FAILED " + why);
        }
        static JsonElement Parse(string data) => JsonSerializer.Deserialize<JsonElement>(data);
        static bool Near(double a, double b) => Math.Abs(a-b) < 0.00001;
        static bool Full(Report r) => r.Evidence.Length == 5 &&
            r.Evidence.All(e => !e.TimedOut && e.Trace is { Steps.Length: <= 6 });
        if (Parse(lab.History()).GetArrayLength() != 0 || Parse(lab.Reviews()).GetArrayLength() != 0 ||
            !Parse(lab.Lessons()).EnumerateArray().Any(x => x.GetProperty("state").GetString()=="pending"))
            throw new ArgumentException("Integration tests need a newly initialized empty lab.");
        Reject(() => lab.Review(1, true), "approval cannot precede an investigation");
        var first = await lab.Run("saturday");
        Check(Full(first) && first.Choice == "plan" && first.Advice.Contains("DBA review") &&
            first.Ranking.Single().Lesson.Name == "blocking", "unapproved plan advice withheld");
        lab.Review(first.Id, true);
        Reject(() => lab.Review(first.Id, true), "duplicate approval rejected");
        var after = await lab.Run("saturday");
        Check(Full(after) && after.Ranking.Any(m => m.Lesson.Name == "plan"), "approved plan now available to the agents");
        var today = await lab.Run("today");
        Check(Full(today) && today.TeachingRanking is { Length: 2 } demo &&
            demo[0].Lesson.Name == "plan" && Near(demo[0].Score, 1) &&
            demo[1].Lesson.Name == "blocking" && Near(demo[1].Score, 0.8),
            "separate 2D illustration remains plan 1.00 and blocking 0.80");
        var again = Parse(lab.Rescore(today.Id));
        var memory = today.Evidence.Single(e => e.Agent=="Memory").Trace!;
        Check(today.EmbeddingModel==Embeddings.Model && today.EmbeddingDimensions==1024 &&
            today.Ranking.Length==2 && again.GetArrayLength()==2 && memory.Matches is { Length: 2 } &&
            memory.Steps.Any(s => s.Tool=="search_reviewed_lessons") &&
            today.Ranking.Select((m,i) => again[i].GetProperty("name").GetString()==m.Lesson.Name &&
                Near(m.Score, again[i].GetProperty("score").GetDouble()) &&
                memory.Matches[i].Lesson.Name==m.Lesson.Name && Near(memory.Matches[i].Score,m.Score)).All(x=>x),
            "five-agent memory used the SQL Server vector(1024) ranking rechecked from saved Qwen3 vectors");
        foreach(var m in today.Ranking)
            Console.WriteLine($"Measured Qwen3 cosine {m.Lesson.Name} {m.Score:F6}");
        Check(today.Choice == "blocking" && today.Advice.Contains("12 min") &&
            today.Evidence.Single(e => e.Agent=="Locks").Trace!.HeadBlocker == 208,
            "follow 142 to 208 and leave 12 minutes unresolved regardless of semantic rank");
        Check(today.Ranking.All(m => m.Lesson.Examples.Length==2 &&
            m.Lesson.Examples[0].Supports && !m.Lesson.Examples[1].Supports),
            "approved revisions supply evidence for and against both lessons");
        var unknown = await lab.Run("unknown");
        var both = await lab.Run("both");
        Check(Full(unknown) && unknown.Choice=="insufficient evidence" && Full(both) &&
            both.Choice=="blocking" && both.Advice.Contains("reassess"), "unknown and competing evidence");
        var fixedRun = await lab.Run("today",true);
        Check(fixedRun.Evidence.All(e => !e.TimedOut && e.Trace==null) &&
            fixedRun.Choice=="blocking" && fixedRun.Ranking.Length==2, "fixed checks use the same SQL ranking");
        Reject(() => lab.Review(today.Id, false), "retirement requires the approving run");
        lab.Review(first.Id, false);
        Reject(() => lab.Review(first.Id, true), "retired approval cannot be reused");
        var retired = await lab.Run("saturday");
        Check(Full(retired) && retired.Advice.Contains("DBA review") &&
            Parse(lab.Show(today.Id)).GetProperty("ranking").GetArrayLength()==2,
            "retirement hides the lesson while preserving historical evidence");
        Check(Parse(lab.History()).GetArrayLength()==7 && Parse(lab.Reviews()).GetArrayLength()==2,
            "seven reports and two review events persisted in the lab database");
        // A complete MCP exchange, backed by the same SQL-only search used above.
        const string messages = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","clientInfo":{"name":"integration","version":"1"},"capabilities":{}}}
            {"jsonrpc":"2.0","method":"notifications/initialized"}
            {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"search_reviewed_lessons","arguments":{"scenario":"today"}}}
            """;
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(messages + "\n"));
        using var output = new StringWriter();
        await MemoryMcp.ServeSearchAsync(null,input,output,lab.Search);
        var matches = Parse(output.ToString().Trim().Split('\n').Last()).GetProperty("result")
            .GetProperty("structuredContent").GetProperty("matches");
        Check(matches.GetArrayLength()==1 && matches[0].GetProperty("name").GetString()=="blocking",
            "read-only MCP sees only the remaining approved SQL lesson");
    }
}
