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
            string path = "/", bool duplicate = false, bool json = false, bool wrongMethod = false)
        {
            var fields = new List<KeyValuePair<string, string>> { new("scenario", scenario) };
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
        await Reject(409, "approval before review", approve: "true");
        using var privateStore = await http.GetAsync("/dashboard.sqlite");
        Check(privateStore.StatusCode == HttpStatusCode.NotFound, "Database outside the web root");

        async Task Submit(string scenario, bool approve, string expected, bool fixedChecks = false)
        {
            var fields = new Dictionary<string, string>
            {
                ["scenario"] = scenario, ["__RequestVerificationToken"] = Token()
            };
            if (approve) fields.Add("approve", "true");
            if (fixedChecks) fields.Add("fixedChecks", "true");
            using var request = new HttpRequestMessage(HttpMethod.Post, "/")
            {
                Content = new FormUrlEncodedContent(fields)
            };
            request.Headers.Add("Origin", http.BaseAddress.GetLeftPart(UriPartial.Authority));
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            html = await response.Content.ReadAsStringAsync();
            Check(html.Contains(expected) && Regex.Matches(html, "class=\"row\"").Count == 5
                && Regex.Matches(html, "class=\"agent-trace\"").Count == (fixedChecks ? 0 : 5)
                && Regex.Matches(html, "<svg class=\"rail\"").Count == 5,
                $"Web form {scenario} / {expected}");
        }
        await Submit("saturday", false, "Request a DBA review");
        Check(html.Contains("RUN 1 "), "Rejected submissions created no incidents");
        await Submit("saturday", true, "replay the plan");
        await Submit("today", false, "12 min of delay remain unexplained");
        Check(html.Contains("208") && html.Contains("142") && html.Contains("search_reviewed_lessons"),
            "Adaptive mode shows the blocking chain and memory tool");
        await Submit("unknown", false, "Collect wait, plan and load timestamps");
        await Submit("both", false, "reassess the plan");
        await Submit("today", false, "Fixed checks", fixedChecks: true);
    }
}
