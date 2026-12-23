using System.Data.Common;
using System.Text;
using System.Text.Json;

// The internal memory worker and external MCP clients use the same ranking function.
// The only database capability exposed to the protocol is a fresh read of approved lessons.
public static class MemoryMcp
{
    private const string Tool = "search_reviewed_lessons";
    private const string Version = "2025-06-18";
    private const int MaxResults = 5;
    private enum Phase { New, Negotiated, Ready }

    public static Match[] Search(Lesson[] approved, double x, double y, int limit = MaxResults)
    {
        ArgumentNullException.ThrowIfNull(approved);
        if (limit is < 1 or > MaxResults)
            throw new ArgumentOutOfRangeException(nameof(limit));
        // Scaling preserves direction and keeps finite, extreme query values from overflowing.
        double scale = Math.Max(Math.Abs(x), Math.Abs(y));
        if (!double.IsFinite(scale) || scale == 0)
            throw new ArgumentException("Expected a finite nonzero query vector.");
        var query = new Facts(0, 0, null, null, null, 0, null, null, x / scale, y / scale);
        return approved.Select(lesson => new Match(lesson, Investigation.Cosine(query, lesson)))
            .OrderByDescending(match => match.Score)
            .ThenBy(match => match.Lesson.Name, StringComparer.Ordinal)
            .Take(limit).ToArray();
    }

    private static readonly object Descriptor = new
    {
        name = Tool,
        description = "Rank approved synthetic checks by cosine similarity. Each match includes up to two reviewed " +
            "examples for that revision. caseId identifies the sample, supports says whether it favors the check, " +
            "and evidence explains why. Verify the suggestion against current observations.",
        inputSchema = new
        {
            type = "object",
            properties = new
            {
                x = new { type = "number", description = "First coordinate of a nonzero query vector." },
                y = new { type = "number", description = "Second coordinate." },
                limit = new { type = "integer", minimum = 1, maximum = MaxResults, @default = MaxResults }
            },
            required = new[] { "x", "y" },
            additionalProperties = false
        },
        annotations = new { readOnlyHint = true, destructiveHint = false, openWorldHint = false }
    };

    private static readonly object SemanticDescriptor = new
    {
        name = Tool,
        description = "Find approved lessons for a synthetic Part II case using local Qwen3 and SQL Server 2025.",
        inputSchema = new
        {
            type = "object",
            properties = new
            {
                scenario = new { type = "string", @enum = new[] { "saturday", "today", "both", "unknown" } },
                limit = new { type = "integer", minimum = 1, maximum = MaxResults, @default = MaxResults }
            },
            required = new[] { "scenario" }, additionalProperties = false
        },
        annotations = new { readOnlyHint = true, destructiveHint = false, openWorldHint = false }
    };

    public static async Task RunSemanticAsync(Func<string, int, Match[]> semantic)
    {
        using var input = Console.OpenStandardInput();
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        await ServeSearchAsync(null, input, output, semantic);
    }

    public static Task RunAsync(Func<Lesson[]> readApproved) =>
        RunSearchAsync((x, y, limit) => Search(readApproved(), x, y, limit));

    public static async Task RunSearchAsync(Func<double, double, int, Match[]> search)
    {
        using var input = Console.OpenStandardInput();
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        await ServeSearchAsync(search, input, output);
    }

    // A fixed-size frame prevents an unterminated or oversized input from growing without bound.
    internal static Task ServeAsync(Func<Lesson[]> readApproved, Stream input, TextWriter output) =>
        ServeSearchAsync((x, y, limit) => Search(readApproved(), x, y, limit), input, output);

    internal static async Task ServeSearchAsync(Func<double, double, int, Match[]>? search,
        Stream input, TextWriter output, Func<string,int,Match[]>? semantic = null)
    {
        var phase = Phase.New;
        var buffer = new byte[4096];
        var frame = new byte[16 * 1024];
        int used = 0;
        bool oversized = false;
        int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                if (buffer[i] != '\n')
                {
                    if (used < frame.Length) frame[used++] = buffer[i];
                    else oversized = true;
                    continue;
                }

                object? response;
                try
                {
                    response = oversized ? Error(null, -32600, "Message exceeds 16 KiB.")
                        : Dispatch(JsonElement.Parse(frame.AsSpan(0, used),
                            new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false }),
                            ref phase, search, semantic);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                {
                    response = Error(null, -32700, "Invalid JSON.");
                }
                used = 0;
                oversized = false;
                if (response is null) continue;
                await output.WriteLineAsync(JsonSerializer.Serialize(response));
                await output.FlushAsync();
            }
        }
    }

    private static object Error(object? id, int code, string message) =>
        new { jsonrpc = "2.0", id, error = new { code, message } };

    private static JsonElement Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) ? value : default;

    private static string? Text(JsonElement obj, string name) =>
        Field(obj, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static object? Dispatch(JsonElement request, ref Phase phase, Func<double, double, int, Match[]>? search,
        Func<string, int, Match[]>? semantic)
    {
        if (Text(request, "jsonrpc") != "2.0" || Text(request, "method") is not string method)
            return Error(null, -32600, "Invalid JSON-RPC request.");
        var id = Field(request, "id");
        var parameters = Field(request, "params");
        bool hasParams = parameters.ValueKind == JsonValueKind.Object;
        if (id.ValueKind == JsonValueKind.Undefined)
        {
            if (method == "notifications/initialized" && phase == Phase.Negotiated
                && (hasParams || parameters.ValueKind == JsonValueKind.Undefined))
                phase = Phase.Ready;
            return null; // Never reply to notifications.
        }
        // Decode the ID before echoing it so bad UTF-8 is caught at the protocol boundary.
        if (id.ValueKind == JsonValueKind.String) _ = id.GetString();
        else if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out _))
            return Error(null, -32600, "Expected a string or integer request ID.");

        object Ok(object result) => new { jsonrpc = "2.0", id, result };
        object Invalid(string message) => Error(id, -32602, message);
        if (!hasParams && parameters.ValueKind != JsonValueKind.Undefined)
            return Invalid("Expected an object for params.");
        if (method == "ping") return Ok(new { });
        if (method == "initialize")
        {
            if (phase != Phase.New) return Error(id, -32600, "Already initialized.");
            var client = Field(parameters, "clientInfo");
            if (string.IsNullOrWhiteSpace(Text(parameters, "protocolVersion"))
                || Field(parameters, "capabilities").ValueKind != JsonValueKind.Object
                || string.IsNullOrWhiteSpace(Text(client, "name"))
                || string.IsNullOrWhiteSpace(Text(client, "version")))
                return Invalid("Expected protocolVersion, capabilities and clientInfo with name and version.");
            phase = Phase.Negotiated;
            return Ok(new
            {
                protocolVersion = Version,
                capabilities = new { tools = new { listChanged = false } },
                serverInfo = new { name = "saturday-export-memory", version = "1.0.0" }
            });
        }
        if (phase != Phase.Ready) return Error(id, -32002, "Complete the initialization handshake first.");
        if (method == "tools/list") return Ok(new { tools = new[] { semantic == null ? Descriptor : SemanticDescriptor } });
        if (method != "tools/call") return Error(id, -32601, "Method not found.");
        if (Text(parameters, "name") != Tool) return Invalid("Unknown tool.");

        var args = Field(parameters, "arguments");
        var x = Field(args, "x");
        var y = Field(args, "y");
        var size = Field(args, "limit");
        int limit = MaxResults;
        if ((size.ValueKind != JsonValueKind.Undefined
                && (size.ValueKind != JsonValueKind.Number || !size.TryGetInt32(out limit)))
            || limit is < 1 or > MaxResults)
            return Invalid("Provide an integer limit from 1 to 5.");
        double qx = 0, qy = 0;
        var scenario = Text(args, "scenario");
        if (semantic == null)
        {
            if (x.ValueKind != JsonValueKind.Number || y.ValueKind != JsonValueKind.Number
                || !x.TryGetDouble(out qx) || !y.TryGetDouble(out qy)
                || !double.IsFinite(qx) || !double.IsFinite(qy) || (qx == 0 && qy == 0)
                || args.EnumerateObject().Any(p => p.Name is not ("x" or "y" or "limit")))
                return Invalid("Provide finite x and y, not both zero, and optionally an integer limit from 1 to 5.");
        }
        else if (scenario is not ("saturday" or "today" or "unknown" or "both")
            || args.EnumerateObject().Any(p => p.Name is not ("scenario" or "limit")))
            return Invalid("Choose a named Part II scenario and optional limit.");

        object Failure(string text) => Ok(new { isError = true, content = new[] { new { type = "text", text } } });
        try
        {
            var matches = (semantic != null ? semantic(scenario!, limit) : search!(qx, qy, limit)).Select(m => new
            {
                name = m.Lesson.Name, score = m.Score, revision = m.Lesson.Revision, advice = m.Lesson.Advice,
                examples = m.Lesson.Examples.Select(e => new
                {
                    caseId = e.CaseId, supports = e.Supports, evidence = e.Evidence
                }).ToArray()
            }).ToArray();
            var data = new { matches };
            return Ok(new
            {
                isError = false,
                structuredContent = data,
                content = new[] { new { type = "text", text = JsonSerializer.Serialize(data) } }
            });
        }
        catch (FileNotFoundException)
        {
            return Failure("No console memory yet. Run the Saturday console case in the lab folder first.");
        }
        catch (Exception ex) when (ex is DbException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or InvalidCastException or OverflowException
            or FormatException)
        {
            return Failure("Could not read reviewed lessons. Check the local lab database.");
        }
    }
}
