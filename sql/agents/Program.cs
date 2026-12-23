using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;

try
{
    long Id(string s) => long.TryParse(s, out var n) && n > 0 ? n : throw new ArgumentException("Positive run ID required.");
    var lab = new SqlLab(Environment.GetEnvironmentVariable("II_SQL"));
    switch (args)
    {
        case ["init"]:
            await lab.Initialize();
            Console.WriteLine("Part II SQL Server 2025 lab ready.");
            break;
        case ["run", var sample]:
            Console.WriteLine(SqlLab.Json(await lab.Run(sample)));
            break;
        case ["run", var comparison, "--fixed"]:
            Console.WriteLine(SqlLab.Json(await lab.Run(comparison, true)));
            break;
        case ["approve", var approved]:
            lab.Review(Id(approved), true);
            Console.WriteLine("Approved the plan check for the next investigation.");
            break;
        case ["retire", var retired]:
            lab.Review(Id(retired), false);
            Console.WriteLine("Retired the plan check. Earlier reports remain intact.");
            break;
        case ["show", var run]:
            Console.WriteLine(lab.Show(Id(run)));
            break;
        case ["history"]: Console.WriteLine(lab.History()); break;
        case ["lessons"]: Console.WriteLine(lab.Lessons()); break;
        case ["reviews"]: Console.WriteLine(lab.Reviews()); break;
        case ["mcp"]: await MemoryMcp.RunSemanticAsync(lab.Search); break;
        case ["test"]: await IntegrationChecks.Run(lab); break;
        default: throw new ArgumentException("Use init, run saturday|today|both|unknown [--fixed], approve ID, retire ID, history, show ID, lessons, reviews, mcp or test.");
    }
    return 0;
}
catch (SqlException ex)
{
    Console.Error.WriteLine($"SQL error {ex.Number} on line {ex.LineNumber}. Check SQL Server 2025, access and lab setup.");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex is ArgumentException or InvalidDataException ? ex.Message : ex.GetType().Name);
    return 1;
}

internal sealed class SqlLab
{
    private readonly string connection;
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    internal static string Json(object value) => JsonSerializer.Serialize(value, Web);

    internal SqlLab(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Set II_SQL for the dedicated SaturdayExportII database.");
        SqlConnectionStringBuilder config;
        try { config = new(value); }
        catch (ArgumentException) { throw new ArgumentException("Invalid II_SQL connection string."); }
        if (config.InitialCatalog != "SaturdayExportII")
            throw new ArgumentException("Specify Database=SaturdayExportII in II_SQL.");
        connection = config.ConnectionString;
    }

    private SqlConnection Open()
    {
        var db = new SqlConnection(connection);
        try
        {
            db.Open();
            using var guard = new SqlCommand("""
                IF DB_NAME() <> N'SaturdayExportII' OR CONVERT(int,SERVERPROPERTY('ProductMajorVersion')) <> 17
                    THROW 51100,'SQL Server 2025 and the SaturdayExportII lab database are required.',1;
                """, db);
            guard.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal async Task Initialize()
    {
        var vectors = await Embeddings.Generate(Embeddings.Plan, Embeddings.Blocking);
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var setup = new StreamReader(typeof(SqlLab).Assembly.GetManifestResourceStream("Setup.sql")!);
        using var cmd = new SqlCommand(setup.ReadToEnd(), db, tx);
        cmd.Parameters.Add("@plan", SqlDbType.NVarChar, -1).Value = Json(vectors[0]);
        cmd.Parameters.Add("@blocking", SqlDbType.NVarChar, -1).Value = Json(vectors[1]);
        cmd.Parameters.AddWithValue("@planText", Embeddings.Plan);
        cmd.Parameters.AddWithValue("@blockingText", Embeddings.Blocking);
        cmd.Parameters.AddWithValue("@model", Embeddings.Model);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    // One read-only query supplies the same ranked snapshot to every worker.
    // The agents receive no connection, write capability or unapproved examples.
    internal Match[] Search(string scenario, int limit)
    {
        var question = Embeddings.Description(scenario);
        var query = Embeddings.Generate(question).GetAwaiter().GetResult()[0];
        return ReadSnapshot(query, limit).Semantic;
    }

    private static Match[] Sort(List<Match> lessons) => lessons.OrderByDescending(x => x.Score)
        .ThenBy(x => x.Lesson.Name, StringComparer.Ordinal).ToArray();

    private (Match[] Semantic, Match[] Teaching) ReadSnapshot(float[] query, int limit)
    {
        if (limit is < 1 or > 5) throw new ArgumentException("Invalid result limit.");
        using var db = Open();
        using var cmd = new SqlCommand("""
            DECLARE @question vector(1024) = CAST(@query AS vector(1024));
            DECLARE @demo vector(2) = CAST('[1,0]' AS vector(2));
            SELECT TOP (@limit) l.LessonName, l.Advice, l.Revision, CAST(l.TeachingVector AS varchar(max)),
                   1.0 - VECTOR_DISTANCE('cosine',l.Embedding,@question) AS Similarity,
                   (SELECT e.CaseId, e.Supports, e.Evidence
                    FROM ii.ReviewedExample e
                    WHERE e.LessonName=l.LessonName AND e.Revision=l.Revision AND e.Reviewed=1
                    ORDER BY e.Supports DESC, e.CaseId FOR JSON PATH),
                   1.0 - VECTOR_DISTANCE('cosine',l.TeachingVector,@demo) AS TeachingScore
            FROM ii.Lesson l
            WHERE l.ReviewState='approved' AND l.ModelName=@model
            ORDER BY Similarity DESC, l.LessonName;
            """, db);
        cmd.Parameters.Add("@query", SqlDbType.NVarChar, -1).Value = Json(query);
        cmd.Parameters.AddWithValue("@model",Embeddings.Model);
        cmd.Parameters.Add("@limit", SqlDbType.Int).Value = limit;
        using var rows = cmd.ExecuteReader();
        var result = new List<Match>();
        var teaching = new List<Match>();
        while (rows.Read())
        {
            var coords = JsonSerializer.Deserialize<double[]>(rows.GetString(3))!;
            var examples = JsonSerializer.Deserialize<ReviewedExample[]>(rows.GetString(5))!;
            var lesson = new Lesson(rows.GetString(0), coords[0], coords[1], rows.GetString(1), rows.GetInt32(2))
            {
                Examples = examples.DistinctBy(e => e.Supports).ToArray()
            };
            result.Add(new Match(lesson, Convert.ToDouble(rows.GetValue(4))));
            teaching.Add(new Match(lesson, Convert.ToDouble(rows.GetValue(6))));
        }
        return (result.ToArray(), Sort(teaching));
    }

    internal async Task<Report> Run(string scenario, bool fixedChecks = false)
    {
        var facts = Facts.For(scenario);
        var question = Embeddings.Description(scenario);
        var vector = (await Embeddings.Generate(question))[0];
        var (snapshot, teaching) = ReadSnapshot(vector, 5);
        var report = await Investigation.RunCore(scenario, facts, snapshot.Select(x => x.Lesson).ToArray(),
            trace: false, fixedChecks: fixedChecks, ranked: snapshot);
        if (report.Evidence.Length != 5) throw new InvalidDataException("Expected five findings.");
        // No writer transaction remains open during the investigation. Insert the
        // incident and complete point-in-time JSON report in one short transaction.
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var insert = new SqlCommand("""
            INSERT ii.Incident(Scenario,FactsJson,Choice,EligibleForReview,QueryEmbedding,QueryText,ModelName)
            OUTPUT inserted.Id VALUES (@name,@facts,@choice,@eligible,CAST(@embedding AS vector(1024)),@text,@model);
            """, db, tx);
        insert.Parameters.AddWithValue("@name", scenario);
        insert.Parameters.Add("@embedding",SqlDbType.NVarChar,-1).Value = Json(vector);
        insert.Parameters.AddWithValue("@text", question);
        insert.Parameters.AddWithValue("@model", Embeddings.Model);
        insert.Parameters.AddWithValue("@facts", Json(facts));
        insert.Parameters.AddWithValue("@choice", report.Choice);
        insert.Parameters.AddWithValue("@eligible", !fixedChecks && scenario=="saturday" && report.Choice=="plan"
            && report.Evidence.All(e => !e.TimedOut && e.Trace is { Complete: true }));
        var saved = report with
        {
            Id = (long)insert.ExecuteScalar()!, TeachingRanking = teaching,
            EmbeddingModel = Embeddings.Model, EmbeddingDimensions = Embeddings.Width,
            EmbeddedQuestion = question
        };
        using var write = new SqlCommand("INSERT ii.Report(IncidentId,Body) VALUES (@id,@body)", db, tx);
        write.Parameters.AddWithValue("@id", saved.Id);
        write.Parameters.Add("@body", SqlDbType.NVarChar, -1).Value = Json(saved);
        write.ExecuteNonQuery();
        tx.Commit();
        return saved;
    }

    internal void Review(long id, bool approve)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(IsolationLevel.Serializable);
        // Revalidate the exact adaptive Saturday case. The same report cannot
        // authorize another approval after retirement. Do a fresh investigation.
        using var cmd = new SqlCommand("""
            UPDATE l SET ReviewState=@action, ApprovedRun=CASE WHEN @approve=1 THEN @id END
            FROM ii.Lesson AS l
            WHERE l.LessonName='plan' AND (
              (@approve=1 AND l.ReviewState IN ('pending','retired')
               AND EXISTS (SELECT 1 FROM ii.Incident i JOIN ii.Report r ON r.IncidentId=i.Id
                   WHERE i.Id=@id AND i.EligibleForReview=1 AND i.Scenario='saturday'
                     AND i.Choice=N'plan' AND i.FactsJson=@facts)
               AND NOT EXISTS (SELECT 1 FROM ii.Review v WHERE v.LessonName=l.LessonName AND v.IncidentId=@id))
              OR (@approve=0 AND l.ReviewState='approved' AND l.ApprovedRun=@id));
            SELECT @@ROWCOUNT;
            """, db, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@approve", approve);
        cmd.Parameters.AddWithValue("@action", approve ? "approved" : "retired");
        cmd.Parameters.AddWithValue("@facts", Json(Facts.For("saturday")));
        if ((int)cmd.ExecuteScalar()! != 1) throw new ArgumentException("Review requires an eligible Saturday run and a valid state change.");
        using var audit = new SqlCommand("""
            INSERT ii.Review(LessonName,Revision,IncidentId,Decision)
            SELECT LessonName,Revision,@id,ReviewState FROM ii.Lesson WHERE LessonName='plan';
            """, db, tx);
        audit.Parameters.AddWithValue("@id", id);
        audit.ExecuteNonQuery();
        tx.Commit();
    }

    private string Read(string query, long? id = null)
    {
        using var db = Open();
        using var cmd = new SqlCommand(query, db);
        if (id is long n) cmd.Parameters.AddWithValue("@id", n);
        return cmd.ExecuteScalar() as string ?? throw new ArgumentException("Unknown investigation ID.");
    }
    internal string Rescore(long id) => Read("""
        SELECT ISNULL(CONVERT(nvarchar(max), (SELECT l.LessonName AS name,1.0-VECTOR_DISTANCE('cosine',i.QueryEmbedding,l.Embedding) AS score
            FROM ii.Incident i CROSS JOIN ii.Lesson l
            WHERE i.Id=@id AND i.ModelName=l.ModelName AND l.ReviewState='approved'
            ORDER BY score DESC,l.LessonName FOR JSON PATH)), N'[]');
        """,id);
    internal string Show(long id) => Read("SELECT Body FROM ii.Report WHERE IncidentId=@id", id);
    internal string History() => Read("""
        SELECT ISNULL(CONVERT(nvarchar(max), (SELECT TOP(100) Id AS id,Scenario AS scenario,Choice AS choice,CreatedUtc AS createdUtc
                FROM ii.Incident ORDER BY Id DESC FOR JSON PATH)), N'[]');
        """);
    internal string Lessons() => Read("""
        SELECT ISNULL(CONVERT(nvarchar(max), (SELECT LessonName AS name,Revision AS revision,ReviewState AS [state],ApprovedRun AS approvedRun,Advice AS advice
                FROM ii.Lesson ORDER BY LessonName FOR JSON PATH)), N'[]');
        """);
    internal string Reviews() => Read("""
        SELECT ISNULL(CONVERT(nvarchar(max), (SELECT LessonName AS name,Revision AS revision,IncidentId AS id,Decision AS decision,
                       ReviewedBy AS reviewer,ReviewedUtc AS reviewedUtc FROM ii.Review ORDER BY ReviewId FOR JSON PATH)), N'[]');
        """);
}
