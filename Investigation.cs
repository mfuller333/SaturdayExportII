using System.Diagnostics;

public record Facts(int Minutes, int Baseline, int? WaitSeconds, int? Blocker,
    long? Reads, long NormalReads, bool? ChangedPlan, bool? StatsBeforeLoad,
    double X = 1, double Y = 0)
{
    public int? ScheduledStart { get; init; } = 300;
    public int? ActualStart { get; init; } = 300;

    public static Facts For(string scenario)
    {
        var saturday = new Facts(84, 54, 4, null, 18_000_000, 1_200_000, true, true);
        var blocked = saturday with { WaitSeconds = 1080, Blocker = 142 };
        return scenario switch
        {
            "saturday" => saturday,
            "today" => blocked with
            {
                Reads = 1_200_000, ChangedPlan = false, StatsBeforeLoad = false
            },
            "unknown" => saturday with
            {
                WaitSeconds = null, Reads = null, ChangedPlan = null, StatsBeforeLoad = null
            },
            "both" => blocked,
            _ => throw new ArgumentException("Unknown case.")
        };
    }
}

public record Lesson(string Name, double X, double Y, string Advice, int Revision);
public record Match(Lesson Lesson, double Score);
public record Finding(string Agent, int ThreadId, double StartMs, double EndMs, string Detail)
{
    public AgentTrace? Trace { get; init; }
}
public record Report(long Id, string Scenario, Facts Facts, Finding[] Evidence,
    Match[] Ranking, string Choice, string Advice)
{
    public double Overlap => Math.Max(0,
        Evidence.Min(e => e.EndMs) - Evidence.Max(e => e.StartMs));
}

public static class Investigation
{
    public static double Cosine(Facts f, Lesson lesson)
    {
        double length = Math.Sqrt(f.X * f.X + f.Y * f.Y)
            * Math.Sqrt(lesson.X * lesson.X + lesson.Y * lesson.Y);
        if (length == 0 || !double.IsFinite(length))
            throw new ArgumentException("Expected finite nonzero vectors.");
        return (f.X * lesson.X + f.Y * lesson.Y) / length;
    }

    public static async Task<Report> Run(string scenario, Facts f, Lesson[] approved, bool trace,
        int waitThresholdSeconds = 300, bool fixedChecks = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(waitThresholdSeconds);
        // Dedicated workers make the five managed thread IDs visible in the lesson.
        using var gate = new Barrier(5);
        var clock = Stopwatch.StartNew();
        Task<(T Value, Finding Log)> Agent<T>(string name, Func<T> baseline,
            Func<AgentTrace, T> result, Func<T, string> explain)
        {
            return Task.Factory.StartNew(() =>
            {
                if (!gate.SignalAndWait(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException("Workers could not start together.");
                double start = clock.Elapsed.TotalMilliseconds;
                if (trace) Thread.Sleep(100); // Simulated I/O, never used as a benchmark.
                var path = fixedChecks ? null : Investigators.Run(name, f, approved,
                    waitThresholdSeconds: waitThresholdSeconds);
                T value = path is null ? baseline() : result(path);
                var log = new Finding(name, Environment.CurrentManagedThreadId,
                    start, clock.Elapsed.TotalMilliseconds, explain(value)) { Trace = path };
                return (value, log);
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        var timing = Agent("Timing", () => f.Minutes - f.Baseline,
            path => path.Delay ?? throw new InvalidOperationException("Missing duration."),
            n => $"{f.Minutes} min vs {f.Baseline} min baseline ({n:+0;-0;0} min)");
        var locks = Agent<bool?>("Locks",
            () => f.WaitSeconds is null ? null :
                f.WaitSeconds >= waitThresholdSeconds && f.Blocker != null,
            path => path.Signal,
            _ => f.WaitSeconds is null ? "Missing wait data" : f.Blocker is int id
                ? $"Session {id} blocked the export for {f.WaitSeconds} seconds"
                : $"{f.WaitSeconds} seconds, no named blocker");
        var plan = Agent<bool?>("Plan",
            () => f.Reads is null || f.ChangedPlan is null
                ? null : f.ChangedPlan.Value && f.Reads >= 5 * f.NormalReads,
            path => path.Signal,
            flag => flag is null ? "Missing plan or reads"
                : $"{(f.ChangedPlan == true ? "Changed" : "Same")} plan, {f.Reads:N0} reads");
        var load = Agent("Load order", () => f.StatsBeforeLoad,
            path => path.Signal,
            v => v switch { true => "Statistics before load", false => "Statistics after load",
                null => "Missing load time" });
        var memory = Agent("Memory", () => MemoryMcp.Search(approved, f.X, f.Y),
            path => path.Matches ?? [],
            list => string.Join(" · ", list.Select(m => $"{m.Lesson.Name} {m.Score:F2}")));

        await Task.WhenAll(timing, locks, plan, load, memory);
        var (delay, a) = await timing;
        var (blocked, b) = await locks;
        var (changed, c) = await plan;
        var (early, d) = await load;
        var (ranking, e) = await memory;

        string choice = (delay, blocked, changed, early) switch
        {
            (<= 0, _, _, _) => "on time",
            (_, true, _, _) => "blocking",
            (_, false, true, true) => "plan",
            _ => "insufficient evidence"
        };
        var match = ranking.FirstOrDefault(m => m.Lesson.Name == choice && m.Score >= 0.70);
        string advice = choice switch
        {
            "on time" => "No delay to investigate.",
            "insufficient evidence" => "Collect wait, plan and load timestamps.",
            _ => match?.Lesson.Advice ?? "Request a DBA review. No approved playbook yet."
        };
        if (choice == "blocking")
        {
            if (b.Trace is { Complete: false })
                advice += " The upstream chain is incomplete. Confirm the owner before acting.";
            if (changed == true && early == true)
                advice += " Then reassess the plan after the wait clears.";
            double gap = delay - f.WaitSeconds!.Value / 60.0;
            if (gap > 0) advice += $" {gap:0.##} min of delay remain unexplained.";
        }
        return new Report(0, scenario, f, [a, b, c, d, e], ranking, choice, advice);
    }
}
