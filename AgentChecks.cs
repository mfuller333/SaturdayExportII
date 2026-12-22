public static class AgentChecks
{
    public static void Run()
    {
        var saturday = Facts.For("saturday");
        var today = Facts.For("today");
        var unknown = Facts.For("unknown");
        Lesson[] approved =
        [
            new("plan", 1, 0, "Test the plan.", 1),
            new("blocking", .8, .6, "Review the lock.", 1)
        ];
        AgentTrace Run(string name, Facts f, int budget = 6) =>
            Investigators.Run(name, f, approved, budget);
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException($"FAILED {message}");
            Console.WriteLine($"PASS {message}");
        }

        var late = Run("Timing", today with { ActualStart = 315 });
        Check(late is { Delay: 30, Complete: true } && late.StopReason.Contains("45 min"),
            "A 15-minute late start changes the finish gap without double-counting runtime");
        Check(Run("Timing", today with { ScheduledStart = null }) is { Delay: 30, Complete: false },
            "Missing schedule preserves the observed runtime gap");
        var brief = Run("Locks", today with { WaitSeconds = 299 });
        var chain = Run("Locks", today with { WaitSeconds = 300 });
        Check(brief is { Signal: false, Steps.Length: 1 } && chain is { Signal: true, Complete: true, HeadBlocker: 208 }
            && chain.Steps.Any(s => s.Tool.Contains("208")),
            "Threshold crossing causes a new owner lookup and a follow-up at session 208");
        Check(Investigators.Run("Locks", today, approved, waitThresholdSeconds: 1200).Signal == false,
            "A custom threshold changes the lock policy");
        Check(Run("Locks", today with { Blocker = null }) is { Signal: false, Complete: false }
            && Run("Locks", unknown) is { Signal: null, Complete: false },
            "A wait without a named owner differs from an absent wait sample");
        foreach (var (owner, reason) in new[] { (301, "cycle"), (404, "missing"), (410, "stale") })
        {
            var trace = Run("Locks", today with { Blocker = owner });
            Check(trace is { Complete: false, Signal: true } &&
                trace.StopReason.Contains(reason, StringComparison.OrdinalIgnoreCase) &&
                trace.Steps.Select(s => s.Tool).Distinct().Count() == trace.Steps.Length,
                $"Upstream stop ({reason}) preserves the direct wait and avoids repeated reads");
        }
        var limited = Run("Locks", today, 1);
        Check(limited is { Complete: false, Signal: null, Steps.Length: 1 } &&
            limited.StopReason.Contains("budget", StringComparison.OrdinalIgnoreCase),
            "Exhausted budget cannot invent an unobserved owner");
        Check(Run("Locks", today, 0) is { Steps.Length: 0, Complete: false, Signal: null } &&
            Run("Locks", today, 4) is { Steps.Length: 4, Complete: true, HeadBlocker: 208 },
            "A zero budget performs no reads and a four-read budget skips optional context");
        foreach (int invalid in new[] { -1, 7 })
        {
            bool rejected = false;
            try { Run("Timing", today, invalid); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected, $"Reject a read budget of {invalid} outside 0 to 6");
        }
        Check(Run("Plan", saturday with { Reads = 6_000_000 }).Signal == true &&
            Run("Plan", saturday with { Reads = 5_999_999 }).Signal == false &&
            Run("Plan", today with { Reads = null }).Signal == null,
            "A changed plan needs five times normal reads and a measured count");
        Check(Run("Plan", today).Steps.Length < Run("Plan", saturday).Steps.Length &&
            Run("Load order", today).Steps.Length < Run("Load order", saturday).Steps.Length,
            "Unchanged plan and after-load statistics avoid unnecessary follow-ups");
        Check(Run("Load order", saturday).Signal == true && Run("Load order", today).Signal == false &&
            Run("Load order", unknown) is { Signal: null, Complete: false },
            "The load investigator distinguishes earlier, later and absent statistics");
        var memory = Run("Memory", today);
        Check(memory.Matches?.SequenceEqual(MemoryMcp.Search(approved, today.X, today.Y)) == true &&
            memory.Signal is null && chain.Signal == true &&
            chain.Steps.Any(s => s.Tool == "search_reviewed_lessons" && s.Observation.Contains("blocking")),
            "Shared memory supplies advisory context without changing the direct finding");
        Check(Investigators.Run("Memory", today, []).Matches is { Length: 0 } &&
            Run("Memory", today, 1).Matches is null,
            "An empty memory differs from a search that never ran");
        Check(memory.Steps[^1].Tool == "plan.compare" && memory.StopReason.Contains("conflicts") &&
            Run("Memory", unknown) is { Complete: false, Signal: null, Matches.Length: 2 },
            "A perfect plan match triggers a comparison and stays advisory when contradicted or unknown");
        var blocking = Investigators.Run("Memory", today, [approved[1]]);
        var shortWait = Investigators.Run("Memory", saturday, [approved[1]]);
        Check(blocking.Steps[^1].Tool == "wait.owner" && shortWait.Steps[^1].Tool == "wait.seconds" &&
            shortWait.StopReason.Contains("conflicts") && blocking.Signal is null,
            "A blocking match checks a named owner only after a material wait");
        Check(Run("Memory", today with { X = -1 }) is { Complete: true, Steps.Length: 2 } &&
            Run("Memory", today, 2) is { Complete: false, Matches.Length: 2, Signal: null },
            "Weak matches need no cross-check while a budget stop preserves the original ranking");
        foreach (string name in new[] { "Timing", "Locks", "Plan", "Load order", "Memory" })
        {
            var t = Run(name, saturday);
            Check(t is { Complete: true, Steps.Length: > 0 and <= 6 } &&
                t.Steps.All(s => s.Tool.Length > 0 && s.Reason.Length > 0 && s.Observation.Length > 0)
                && t.Steps.SequenceEqual(Run(name, saturday).Steps),
                $"{name} records a deterministic, bounded sequence of explained reads");
        }
    }
}
