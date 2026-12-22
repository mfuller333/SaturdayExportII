using System.Text;
using System.Text.Json;

public static class MemoryMcpChecks
{
    private const string Initialize = """
        {"jsonrpc":"2.0","method":"initialize","id":1,"params":{"protocolVersion":"2025-06-18","clientInfo":{"name":"lab","version":"1"},"capabilities":{}}}
        """;
    private const string Ready = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";
    private const string List = """{"jsonrpc":"2.0","id":"catalog","method":"tools/list"}""";
    private const string Ping = """{"jsonrpc":"2.0","id":9,"method":"ping"}""";

    private static string Call(int id, object arguments, string name = "search_reviewed_lessons") =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method = "tools/call", @params = new { name, arguments } });

    private static async Task<JsonElement[]> Exchange(Store store, params string[] lines)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n"));
        using var output = new StringWriter();
        await MemoryMcp.ServeAsync(store.ReadApproved, input, output);
        return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonElement.Parse(line)).ToArray();
    }

    public static async Task RunAsync()
    {
        static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception($"FAILED MCP {name}");
            Console.WriteLine($"PASS MCP {name}");
        }

        static int Code(JsonElement response) => response.GetProperty("error").GetProperty("code").GetInt32();
        static JsonElement Matches(JsonElement response) =>
            response.GetProperty("result").GetProperty("structuredContent").GetProperty("matches");

        string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sqlite");
        var store = new Store(file);
        var vector = new { x = 1, y = 0 };
        try
        {
            var hello = await Exchange(store, Initialize, Ready, Ping, List, Call(10, vector));
            Check(hello.Length == 4
                && hello[0].GetProperty("result").GetProperty("protocolVersion").GetString() == "2025-06-18"
                && hello[1].GetProperty("id").GetInt32() == 9
                && hello[2].GetProperty("id").GetString() == "catalog"
                && hello[2].GetProperty("result").GetProperty("tools").GetArrayLength() == 1
                && hello[2].GetProperty("result").GetProperty("tools")[0].GetProperty("annotations")
                    .GetProperty("readOnlyHint").GetBoolean(), "Handshake, notifications, ping and a single read-only tool");
            Check(!File.Exists(file) && hello[3].GetProperty("result").GetProperty("isError").GetBoolean()
                && !hello[3].GetRawText().Contains(Path.GetFileName(file)), "Missing store stays absent and paths stay private");

            var errors = await Exchange(store, "{", new string('x', 16385), Initialize, List, Ready,
                Call(2, vector, "approve"), Call(3, new { x = 0, y = 0 }), Call(4, new { x = 1, y = 0, limit = 6 }),
                Call(5, new { x = 1, y = 0, sql = "forbidden" }), Call(6, new { x = "1", y = 0 }), Ping);
            Check(Code(errors[0]) == -32700 && Code(errors[1]) == -32600 && Code(errors[3]) == -32002
                && errors[4..9].All(response => Code(response) == -32602)
                && errors[9].GetProperty("id").GetInt32() == 9 && !File.Exists(file),
                "Invalid requests fail safely and the next frame still works");

            await store.Run("saturday");
            var before = await Exchange(store, Initialize, Ready, Call(2, vector));
            var initial = Matches(before[1]);
            Check(initial.GetArrayLength() == 1 && initial[0].GetProperty("name").GetString() == "blocking"
                && Math.Abs(initial[0].GetProperty("score").GetDouble() - 0.8) < 1e-9
                && !before[1].GetRawText().Contains("replay"), "Unapproved plan is hidden");

            await store.Run("saturday", approve: true);
            byte[] snapshot = File.ReadAllBytes(file);
            var after = await Exchange(store, Initialize, Ready, Call(2, vector), Call(3, new { x = 1, y = 0, limit = 1 }));
            var result = after[1].GetProperty("result");
            var reviewed = Matches(after[1]);
            Check(reviewed.GetArrayLength() == 2 && reviewed[0].GetProperty("name").GetString() == "plan"
                && reviewed[0].GetProperty("score").GetDouble() == 1 && Matches(after[2]).GetArrayLength() == 1
                && result.GetProperty("content")[0].GetProperty("text").GetString()
                    == result.GetProperty("structuredContent").GetRawText()
                && snapshot.SequenceEqual(File.ReadAllBytes(file)), "Reviewed plan appears first with no database changes");

            Lesson[] tie = [new("z", 1, 0, "Last", 1), new("a", 1, 0, "First", 1)];
            Check(MemoryMcp.Search(tie, double.MaxValue, 0, 1).Single().Lesson.Name == "a"
                && MemoryMcp.Search([], 1, 0).Length == 0, "Stable ties, extreme query and empty memory");
        }
        finally { File.Delete(file); }
    }
}
