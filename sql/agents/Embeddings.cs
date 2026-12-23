using System.Net.Http.Json;
using System.Text.Json;

// Only this closed list of synthetic text can reach the loopback embedding endpoint.
// No connection string, saved report, user prompt or unreviewed SQL text is sent.
internal static class Embeddings
{
    internal const string Model = "qwen3-embedding:0.6b";
    internal const int Width = 1024;
    internal const string Plan = "SQL Server Saturday export runs 30 minutes late. Its execution plan changed, reads grew fifteenfold and statistics ran before the load. Check load order and replay the plan on a test copy.";
    internal const string Blocking = "SQL Server Saturday export runs 30 minutes late. The execution plan is unchanged. Follow the lock wait from the direct blocker to the sleeping head, then verify the transaction and locks.";
    internal static string Description(string key) => key switch
    {
        "saturday" => "SQL Server Saturday export took 84 minutes instead of 54. A changed query plan caused 18 million logical reads versus 1.2 million. Statistics ran before the load. Four seconds of blocking.",
        "today" => "SQL Server Saturday export took 84 minutes instead of 54. The query waited 18 minutes for a lock on session 142. The execution plan and logical reads are unchanged.",
        "unknown" => "SQL Server Saturday export finished 30 minutes late. The lock wait, query plan, reads and load times are missing.",
        "both" => "SQL Server Saturday export finished 30 minutes late. A long lock wait coincides with a changed execution plan, more logical reads and early statistics.",
        _ => throw new ArgumentException("Unknown synthetic case.")
    };

    private static readonly HttpClient Client = new(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false })
    {
        Timeout = TimeSpan.FromSeconds(100), MaxResponseContentBufferSize = 1024 * 1024
    };
    private sealed record Reply(string Model, float[][] Embeddings);
    internal static async Task<float[][]> Generate(params string[] input)
    {
        if (input.Any(s => s != Plan && s != Blocking &&
            !new[] { "saturday","today","both","unknown" }.Any(k => s == Description(k))))
            throw new ArgumentException("Only the lab fixtures can be embedded.");
        try
        {
            using var response = await Client.PostAsJsonAsync("http://127.0.0.1:11434/api/embed",
                new { model=Model, input, truncate=false });
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<Reply>();
            if (result?.Model != Model || result.Embeddings == null || result.Embeddings.Length != input.Length ||
                result.Embeddings.Any(v => v == null || v.Length != Width || v.Any(x => !float.IsFinite(x)) || v.All(x => x == 0)))
                throw new InvalidDataException("Unexpected model or vector. Require finite, nonzero 1024-dimensional Qwen3 embeddings.");
            return result.Embeddings;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new InvalidDataException("The local embedding request failed. Start Ollama and pull " + Model + ".");
        }
    }
}
