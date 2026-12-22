using System.Net;
using System.Text.RegularExpressions;

public static class WebChecks
{
    public static async Task Run(string url)
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            BaseAddress = new Uri(url)
        };
        int count = 12;
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception($"FAILED {name}");
            Console.WriteLine($"PASS {++count}  {name}");
        }

        using var home = await http.GetAsync("/");
        home.EnsureSuccessStatusCode();
        string html = await home.Content.ReadAsStringAsync();
        string css = await http.GetStringAsync("/lab.css");
        byte[] image = await http.GetByteArrayAsync("/agents.png");
        Check(css.Contains("@media") && image.Length >= 10000 && html.Contains("#report"),
            "Lab home, CSS and artwork");
        foreach (var path in new[] { "/agents-daylight.gif", "/agents-midnight.gif", "/agents-midnight.png" })
        {
            byte[] cover = await http.GetByteArrayAsync(path);
            Check(html.Contains(path) && cover.Length >= 10000 &&
                (path.EndsWith(".gif") ? cover.AsSpan().StartsWith("GIF89a"u8) : cover[0] == 137),
                $"Daylight and midnight artwork served locally {path}");
        }
        bool Flow(int replies) => Regex.Matches(html, "class=\"outgoing\"").Count == 5
            && Regex.Matches(html, "class=\"incoming\"").Count == replies
            && html.Contains("Animate flow") && !html.Contains("<script") && !html.Contains(" style=");
        Check(Flow(5) && html.Contains("Illustrative preview") && html.Contains("href=\"/Load\"")
            && css.Contains("prefers-reduced-motion: no-preference") && css.Contains("@keyframes send-case")
            && css.Contains("@keyframes send-finding"), "Five outgoing and five returning preview pulses without scripts");
        bool Selected(string mode) => html.Contains($"<option value=\"{mode}\" selected=\"selected\"")
            && Regex.Matches(html, "<option [^>]*selected=").Count == 1;
        Check(Selected("adaptive") && html.Contains("Investigation mode") &&
            html.Contains("Compare with fixed checks") && html.Contains("Delay Locks") && html.Contains("Delay Memory"),
            "One investigation selector defaults to adaptive agents");
        Check(IPAddress.Parse(http.BaseAddress.Host).Equals(IPAddress.Loopback)
            && home.Headers.CacheControl?.NoStore == true && !home.Headers.Contains("Server")
            && home.Headers.GetValues("Content-Security-Policy").Single().Contains("default-src 'none'")
            && home.Headers.GetValues("X-Frame-Options").Single() == "DENY"
            && home.Headers.GetValues("X-Content-Type-Options").Single() == "nosniff",
            "Loopback binding and browser protections");
        string cookie = home.Headers.GetValues("Set-Cookie").Single();
        Check(cookie.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase)
            && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase), "Strict form cookie");

        string Token()
        {
            var token = Regex.Match(html, """name="__RequestVerificationToken"[^>]*value="([^"]+)" """.Trim());
            if (!token.Success) throw new Exception("Form token missing.");
            return token.Groups[1].Value;
        }

        async Task Reject(int expected, string name, string scenario = "saturday", string? approve = null,
            string? token = null, string? origin = null, string? site = null, string? host = null,
            string path = "/", bool duplicate = false, bool json = false, bool wrongMethod = false,
            string? mode = "adaptive", string? secondMode = null, string? legacyDelay = null)
        {
            var fields = new List<KeyValuePair<string, string>> { new("scenario", scenario) };
            if (mode != null) fields.Add(new("mode", mode));
            if (secondMode != null) fields.Add(new("mode", secondMode));
            if (legacyDelay != null) fields.Add(new("slow", legacyDelay));
            if (approve != null) fields.Add(new("approve", approve));
            if (duplicate) fields.Add(new("scenario", "both"));
            if (token != "") fields.Add(new("__RequestVerificationToken", token ?? Token()));
            using var request = new HttpRequestMessage(wrongMethod ? HttpMethod.Delete : HttpMethod.Post, path);
            request.Content = json ? new StringContent("{}", null, "application/json")
                : new FormUrlEncodedContent(fields);
            if (host != null) request.Headers.Host = host;
            if (origin != null) request.Headers.Add("Origin", origin);
            if (site != null) request.Headers.Add("Sec-Fetch-Site", site);
            using var response = await http.SendAsync(request);
            Check((int)response.StatusCode == expected, $"Reject {name}, HTTP {(int)response.StatusCode}");
        }

        await Reject(400, "missing token", token: "");
        await Reject(400, "invalid token", token: "invalid");
        await Reject(400, "wrong host", host: "example.invalid");
        await Reject(400, "wrong local port", host: "127.0.0.1:1");
        await Reject(403, "cross-origin form", origin: "https://example.invalid");
        await Reject(403, "cross-site form", site: "cross-site");
        await Reject(405, "unsupported method", wrongMethod: true);
        await Reject(415, "non-form payload", json: true);
        await Reject(413, "oversized form", scenario: new string('a', 9000));
        await Reject(400, "unknown scenario", scenario: "other");
        await Reject(400, "duplicate scenario", duplicate: true);
        await Reject(400, "query override", path: "/?approve=true");
        await Reject(400, "invalid approval value", approve: "yes");
        await Reject(400, "wrong case approval", scenario: "today", approve: "true");
        await Reject(400, "missing investigation mode", mode: null);
        await Reject(400, "unknown delay target", mode: "Plan");
        await Reject(400, "duplicate delay", mode: "Memory", secondMode: "Memory");
        await Reject(400, "fixed checks combined with delay", mode: "fixed", secondMode: "Locks");
        await Reject(400, "legacy delay override", mode: "fixed", legacyDelay: "Memory");
        await Reject(400, "approval with a delay", mode: "Locks", approve: "true");
        await Reject(409, "approval before review", approve: "true");
        using var privateStore = await http.GetAsync("/dashboard.sqlite");
        Check(privateStore.StatusCode == HttpStatusCode.NotFound, "Database outside the web root");

        async Task Submit(string scenario, bool approve, string expected, string mode = "adaptive")
        {
            var fields = new Dictionary<string, string>
            {
                ["scenario"] = scenario, ["mode"] = mode, ["__RequestVerificationToken"] = Token()
            };
            if (approve) fields.Add("approve", "true");
            using var request = new HttpRequestMessage(HttpMethod.Post, "/")
            {
                Content = new FormUrlEncodedContent(fields)
            };
            request.Headers.Add("Origin", http.BaseAddress.GetLeftPart(UriPartial.Authority));
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            html = await response.Content.ReadAsStringAsync();
            Check(Selected(mode) && html.Contains(expected) && Regex.Matches(html, "class=\"row\"").Count == 5
                && Flow(mode is "Memory" or "Locks" ? 4 : 5)
                && Regex.Matches(html, "href=\"#finding-[0-4]\"").Count == 5
                && Regex.Matches(html, "id=\"finding-[0-4]\"").Count == 5
                && Regex.Matches(html, "class=\"agent-trace\"").Count == (mode == "fixed" ? 0 : 5)
                && Regex.Matches(html, "<svg class=\"rail\"").Count == 5,
                $"Web form {scenario} / {mode} / {expected}");
        }
        // A partial Saturday can suggest the plan, but cannot authorize a reviewed lesson.
        await Submit("saturday", false, "Lookup timed out", mode: "Memory");
        Check(html.Contains("4 of 5 replies") && html.Contains(">Timed out</span>"),
            "Replay identifies a timed-out worker and suppresses its return pulse");
        Check(html.Contains("RUN 1 "), "Rejected submissions created no incidents");
        Check(html.Contains("Plan regression") && !html.Contains("name=\"approve\""),
            "Incomplete Saturday keeps the plan finding and hides approval");
        await Reject(409, "approval after incomplete Saturday", approve: "true");
        await Submit("saturday", false, "Request a DBA review");
        Check(html.Contains("name=\"approve\"") && html.Contains("name=\"mode\" value=\"adaptive\""),
            "Complete Saturday enables approval and preserves mode");
        await Submit("saturday", true, "replay the plan");
        await Submit("today", false, "12 min of delay remain unexplained");
        Check(html.Contains("142 → 208") && html.Contains("5 of 5 replies") && html.Contains(">5 tool calls</span>"),
            "Replay reports actual tool counts and the upstream lock owner");
        Check(html.Contains("When does the closest lesson fit?") && html.Contains("Challenges the check")
            && html.Contains("Supports the check") && html.Contains("The blocking lesson fits")
            && html.Contains("5 / 6 tool calls"), "Reviewed examples and a second lead appear in the adaptive report");
        Check(html.Contains("208") && html.Contains("142") && html.Contains("search_reviewed_lessons"),
            "Adaptive mode shows the blocking chain and memory tool");
        await Submit("unknown", false, "Collect wait, plan and load timestamps");
        await Submit("both", false, "reassess the plan");
        await Submit("today", false, "Fixed checks", mode: "fixed");
        Check(Regex.Matches(html, ">Fixed check</span>").Count == 5 && !html.Contains("142 → 208"),
            "Fixed replay avoids invented agent calls and upstream evidence");
        await Submit("today", false, "No playbook was applied", mode: "Memory");
        Check(html.Contains("4 of five workers returned in time") && html.Contains("12 min")
            && html.Contains("Lookup timed out") && !html.Contains("<h2>No match</h2>")
            && html.Contains("local lessons independently") && html.Contains("blocking v1"),
            "Memory timeout separates an unavailable ranking from a local advisory match");
        await Submit("saturday", false, "Collect the wait duration", mode: "Locks");
    }
}
