#:project ../SaturdayExportII.csproj
#:property PublishAot=false

// Run from the repository root with dotnet run --file tools/Export.cs
using System.Globalization;
using System.Text.Json;

if (!File.Exists("SaturdayExportII.csproj"))
    throw new InvalidOperationException("Run the exporter from the repository root.");

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
var scratch = Directory.CreateTempSubdirectory("saturday-replay-");
try
{
    // The simulated review applies only to this disposable synthetic store.
    var store = new Store(Path.Combine(scratch.FullName, "example.sqlite"));
    var cases = new Dictionary<string, object>();
    async Task Record(string key, string scenario, bool review = false, int? wait = null, string slow = "")
    {
        var sample = wait.HasValue ? Facts.For(scenario) with { WaitSeconds = wait } : null;
        var report = await store.Run(scenario, approve: review, sample: sample, slow: slow);
        if (report.Evidence.Length != 5 || report.Evidence.Any(f =>
            f.Trace is null || f.TimedOut != (f.Agent == slow) ||
            (f.TimedOut ? f.Trace.Steps.Length != 0 : f.Trace.Steps.Length is < 1 or > 6)))
            throw new InvalidOperationException($"Unexpected agent results for {key}.");

        cases.Add(key, new
        {
            report.Choice,
            report.Advice,
            Agents = report.Evidence.Select(f => new
            {
                Name = f.Agent,
                f.Detail,
                f.Trace!.Goal,
                Stop = f.Trace.StopReason,
                Steps = f.Trace.Steps.Select(s => new { s.Tool, s.Reason, s.Observation })
            })
        });
    }

    await Record("saturday", "saturday");
    await Record("approved", "saturday", review: true);
    await Record("today", "today");
    await Record("unknown", "unknown");
    await Record("both", "both");
    await Record("below", "today", wait: 299);
    await Record("threshold", "today", wait: 300);
    await Record("slowLocks", "today", slow: "Locks");
    await Record("slowMemory", "today", slow: "Memory");

    var json = JsonSerializer.Serialize(cases, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n"
    });
    File.WriteAllText(Path.Combine("docs", "cases.json"), json + "\n");
}
finally
{
    scratch.Delete(recursive: true);
}
