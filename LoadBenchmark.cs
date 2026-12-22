using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

// Command line only. The host supplies its own ephemeral loopback address.
internal static class LoadBenchmark
{
    private const int Cases = 40;
    private enum Outcome { Complete, Partial, Error }
    private readonly record struct Sample(double Milliseconds, Outcome Result);
    private sealed record Session(HttpClient Http, string Token);

    public static async Task<bool> RunAsync(string url)
    {
        var origin = new Uri(url);
        if (origin.Scheme != Uri.UriSchemeHttp || origin.Host != IPAddress.Loopback.ToString())
            throw new InvalidOperationException("Benchmark requires the local lab server.");

        int[] levels = [1, 5, 10, 20];
        var clients = new List<Session>();
        var seen = new ConcurrentDictionary<long, byte>();
        try
        {
            // Each session receives its own cookie and form token outside the timed sweep.
            for (int i = 0; i < levels.Max(); i++)
            {
                var http = new HttpClient(new HttpClientHandler
                {
                    UseProxy = false, AllowAutoRedirect = false, CookieContainer = new CookieContainer()
                }) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(40) };
                try
                {
                    string form = await http.GetStringAsync("/");
                    var token = Regex.Match(form, """name="__RequestVerificationToken"[^>]*value="([^"]+)""");
                    if (!token.Success) throw new InvalidOperationException("Form token missing.");
                    clients.Add(new Session(http, token.Groups[1].Value));
                }
                catch
                {
                    http.Dispose();
                    throw;
                }
            }

            Console.WriteLine($"Local Razor POST · Today · adaptive · .NET {Environment.Version} · " +
                $"{Environment.ProcessorCount} logical CPUs");
            Console.WriteLine("Five warmups excluded. Each level runs 40 requests with no think time.");
            Console.WriteLine("Latency includes the full response. Percentiles use nearest rank in ms.");
            var warmup = await Exercise(clients[0], 5, seen);
            if (warmup.Any(s => s.Result != Outcome.Complete))
            {
                Console.Error.WriteLine("Warmup failed. Verify the adaptive Today report.");
                return false;
            }

            Console.WriteLine("Clients   OK  Partial  Errors   OK/s   p50 ms   p95 ms   max ms   >2s");
            bool valid = true;
            foreach (int count in levels)
            {
                // Closed loop. Each client starts its next request after validating the last one.
                var clock = Stopwatch.StartNew();
                var groups = await Task.WhenAll(clients.Take(count).Select(c => Exercise(c, Cases / count, seen)));
                clock.Stop();
                var results = groups.SelectMany(group => group).OrderBy(s => s.Milliseconds).ToArray();
                int complete = results.Count(s => s.Result == Outcome.Complete);
                int partial = results.Count(s => s.Result == Outcome.Partial);
                int errors = results.Count(s => s.Result == Outcome.Error);
                int slow = results.Count(s => s.Milliseconds > 2000);
                double rate = complete / clock.Elapsed.TotalSeconds;
                double P(double p) => results[(int)Math.Ceiling(p * results.Length) - 1].Milliseconds;
                Console.WriteLine(FormattableString.Invariant(
                    $"{count,7} {complete,4} {partial,8} {errors,7} {rate,6:F2} {P(.50),8:F1} {P(.95),8:F1} {P(1),8:F1} {slow,5}"));
                valid &= complete == Cases;
            }
            Console.WriteLine("Short local sample with 100 ms simulated I/O per agent. Results vary by machine.");
            return valid;
        }
        finally
        {
            foreach (var client in clients) client.Http.Dispose();
        }
    }

    private static async Task<Sample[]> Exercise(Session client, int count, ConcurrentDictionary<long, byte> seen)
    {
        var samples = new Sample[count];
        for (int i = 0; i < count; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["scenario"] = "today", ["mode"] = "adaptive", ["__RequestVerificationToken"] = client.Token
                })
            };
            request.Headers.Add("Origin", client.Http.BaseAddress!.GetLeftPart(UriPartial.Authority));
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            long start = Stopwatch.GetTimestamp();
            try
            {
                using var response = await client.Http.SendAsync(request);
                string html = await response.Content.ReadAsStringAsync();
                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                samples[i] = new(ms, response.StatusCode == HttpStatusCode.OK ? Validate(html, seen) : Outcome.Error);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                samples[i] = new(Stopwatch.GetElapsedTime(start).TotalMilliseconds, Outcome.Error);
            }
        }
        return samples;
    }

    private static Outcome Validate(string html, ConcurrentDictionary<long, byte> seen)
    {
        if (html.Contains("TIMEOUT") || html.Contains("Stopped early")) return Outcome.Partial;
        return long.TryParse(Regex.Match(html, @"RUN (\d+) ").Groups[1].Value, out long id)
            && id > 0 && seen.TryAdd(id, 0)
            && html.Contains("Session 208 heads the blocking chain")
            && html.Contains("12 min of delay remain unexplained")
            && html.Contains("<h2>Blocking</h2>")
            && Regex.Count(html, "class=\"agent-trace\"") == 5
            && double.TryParse(Regex.Match(html, @"intervals overlap for (\S+) ms").Groups[1].Value,
                out double overlap) && overlap > 0
            ? Outcome.Complete : Outcome.Error;
    }
}
