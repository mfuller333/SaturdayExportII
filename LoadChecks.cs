using System.Net;

public static class LoadChecks
{
    public static async Task Run(string url)
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(url)
        };
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException($"FAILED load {message}");
            Console.WriteLine($"PASS load {message}");
        }

        var home = await http.GetStringAsync("/Load");
        var css = await http.GetStringAsync("/load.css");
        Check(home.Contains("400 more jobs per minute fit") && home.Contains("1,440 optional summaries")
            && home.Contains("$7.78 with the cap") && home.Contains("43,200")
            && home.Contains("href=\"/\"") && !home.Contains("<script") && !home.Contains("style=")
            && css.Contains("prefers-reduced-motion: no-preference") && css.Contains("@keyframes ripple"),
            "default day, 30-day estimate and CSS-only pulses");

        var full = await http.GetStringAsync("/Load?jobs=500&percent=0");
        Check(full.Contains("No spare capacity") && full.Contains("0 optional summaries")
            && full.Contains("$0.00 with the cap"), "exact single-worker capacity, summaries disabled");

        var rush = await http.GetStringAsync("/Load?jobs=600&percent=5&tier=standard&tokens=3240000");
        Check(rush.Contains("deliberately constrained baseline") && rush.Contains("100 jobs are waiting")
            && rush.Contains("<strong>12 seconds</strong>") && rush.Contains("144,000 jobs waiting") && rush.Contains("720,000")
            && rush.Contains("34,560 requests fall back") && rush.Contains("$103.68 with the cap")
            && rush.Contains("$2,592.00"), "queued jobs are excluded from summary demand");

        var empty = await http.GetStringAsync("/Load?jobs=1000&percent=100&tier=self&tokens=0");
        Check(empty.Contains("720,000 requests fall back") && empty.Contains("$60.00 with the cap")
            && empty.Contains("0 of 0 tokens"), "self-hosted fixed cost at zero allowance");

        var local = await http.GetStringAsync("/Load?tier=none&percent=100");
        Check(local.Contains("Summaries are off") && local.Contains("$0.00 with the cap")
            && local.Contains("0 optional summaries"), "local reporting without a model");

        foreach (string query in new[] { "jobs=-1", "percent=101", "tier=invalid", "tokens=9999999999",
                     "jobs=100&jobs=600", "unknown=arbitrary", "tier=%3Cscript%3E" })
        {
            using var invalid = await http.GetAsync("/Load?" + query);
            if (invalid.StatusCode != HttpStatusCode.BadRequest ||
                !(await invalid.Content.ReadAsStringAsync()).Contains("Reset the simulator"))
                throw new InvalidOperationException("FAILED load input validation");
        }
        Check(true, "reject unknown, duplicate and out-of-range controls");
    }
}
