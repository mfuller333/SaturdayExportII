public record AgentStep(string Tool, string Observation, string Reason);
public record AgentTrace(string Goal, AgentStep[] Steps, string StopReason, bool Complete,
    bool? Signal = null, int? Delay = null, Match[]? Matches = null, int? HeadBlocker = null);

public static class Investigators
{
    public static AgentTrace Run(string name, Facts facts, Lesson[] approved, int budget = 6,
        int waitThresholdSeconds = 300, CancellationToken cancellationToken = default,
        Match[]? ranked = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(budget, 6);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(waitThresholdSeconds);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(approved);
        return new Worker(facts, approved, waitThresholdSeconds, ranked).Run(name, budget, cancellationToken);
    }

    // A policy yields exactly one proposed read. The loop checks permission to spend
    // a step before calling the tool. Resuming the policy exposes its typed observation.
    private interface IProbe
    {
        string Tool { get; }
        AgentStep Read();
    }

    private sealed class Probe<T>(string tool, string reason, Func<T> read, Func<T, string> show) : IProbe
    {
        public string Tool => tool;
        public T Value { get; private set; } = default!;
        public AgentStep Read()
        {
            Value = read();
            return new(Tool, show(Value), reason);
        }
    }

    // Per-run state. No shared mutable scratchpad, tool supplied by the user or write capability.
    private sealed class Worker(Facts f, Lesson[] approved, int threshold, Match[]? ranked)
    {
        private bool? signal;
        private int? delay, head;
        private Match[]? matches;
        private string? outcome, gap, context;

        public AgentTrace Run(string name, int budget, CancellationToken token)
        {
            var (goal, policy) = name switch
            {
                "Timing" => ("Separate runtime overrun from start slippage.", Timing()),
                "Locks" => ("Verify a material wait and follow its owners.", Locks()),
                "Plan" => ("Check changed plans for an unusual read count.", Plan()),
                "Load order" => ("Determine whether statistics preceded the load.", LoadOrder()),
                "Memory" => ("Find approved checks related to this case.", Memory()),
                _ => throw new ArgumentException("Unknown investigator.", nameof(name))
            };
            List<AgentStep> steps = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            AgentTrace Stop(string reason, bool complete) =>
                new(goal, steps.ToArray(), reason, complete, signal, delay, matches, head);

            void Observe(IProbe request)
            {
                token.ThrowIfCancellationRequested();
                steps.Add(request.Read());
                token.ThrowIfCancellationRequested();
            }

            foreach (var request in policy)
            {
                if (!seen.Add(request.Tool))
                    return Stop($"Cycle detected at {request.Tool}. Verify the snapshot.", false);
                if (steps.Count == budget)
                    return Stop($"Read budget exhausted before {request.Tool}.", false);
                Observe(request);
            }
            if (gap != null) return Stop(gap, false);
            // A completed factual finding may request relevant background with a spare step.
            // No lesson text is executed, and lookup results cannot change the signal.
            if (context != null && steps.Count < budget)
                Observe(Search(context));
            return Stop(outcome ?? throw new InvalidOperationException("Policy ended without a result."), true);
        }

        private IEnumerable<IProbe> Timing()
        {
            var elapsed = new Probe<int>("run.duration", "Measure this run independently of its schedule.",
                () => f.Minutes, n => $"{n} min elapsed");
            yield return elapsed;
            var normal = new Probe<int>("run.baseline", "Compare with the usual duration.",
                () => f.Baseline, n => $"{n} min expected");
            yield return normal;
            delay = checked(elapsed.Value - normal.Value);

            static string Clock(int? n) => n is >= 0 and < 1440
                ? $"{n / 60:00}:{n % 60:00} (synthetic)" : "Missing or invalid clock";
            var scheduled = new Probe<int?>("schedule.start", "Check the planned start on the same day.",
                () => f.ScheduledStart, Clock);
            yield return scheduled;
            if (scheduled.Value is null or < 0 or >= 1440)
            {
                gap = "Missing schedule. Only runtime can be compared.";
                yield break;
            }
            var actual = new Probe<int?>("run.start", "Check whether the job also started late.",
                () => f.ActualStart, Clock);
            yield return actual;
            if (actual.Value is null or < 0 or >= 1440)
            {
                gap = "Missing actual start. Only runtime can be compared.";
                yield break;
            }
            int slip = actual.Value.Value - scheduled.Value.Value;
            long finishGap = (long)slip + delay.Value;
            outcome = $"Start gap {slip} min, runtime gap {delay} min, synthetic finish gap {finishGap} min.";
            if (finishGap > 0) context = "timing";
        }

        // Illustrative session snapshots. The direct wait comes from Facts. A missing
        // or stale upstream row cannot disprove that wait or establish a head blocker.
        private record Owner(int? Next, string? Gap = null);
        private static Owner Lookup(int session) => session switch
        {
            142 => new(208),
            208 => new(null),
            301 => new(302),
            302 => new(301),
            410 => new(null, "Stale session snapshot"),
            _ => new(null, "Missing session snapshot")
        };

        private Probe<int?> Wait(string reason) => new("wait.seconds", reason,
            () => f.WaitSeconds, n => n.HasValue ? $"{n} s" : "Missing wait sample");

        private Probe<int?> DirectOwner() => new("wait.owner", "A material wait needs a named direct blocker.",
            () => f.Blocker, id => id.HasValue ? $"Session {id}" : "No named blocker");

        private IEnumerable<IProbe> Locks()
        {
            var wait = Wait($"Compare the recorded wait with {threshold} s.");
            yield return wait;
            if (wait.Value is null) { gap = "Missing wait sample. Request a fresh capture."; yield break; }
            if (wait.Value < threshold)
            {
                signal = false;
                outcome = "Wait below threshold. No owner lookup needed.";
                yield break;
            }
            var direct = DirectOwner();
            yield return direct;
            signal = direct.Value.HasValue;
            if (direct.Value is not int session) { gap = "Missing direct blocker."; yield break; }
            while (true)
            {
                var row = new Probe<Owner>($"session[{session}]", "Check whether this owner also waits.",
                    () => Lookup(session), r => r.Gap ?? (r.Next is int id
                        ? $"Synthetic owner waits on session {id}" : "Synthetic head of chain"));
                yield return row;
                if (row.Value.Gap != null)
                {
                    gap = $"{row.Value.Gap} for session {session}. Head unresolved.";
                    yield break;
                }
                if (row.Value.Next is not int next)
                {
                    head = session;
                    outcome = $"Chain ends at synthetic session {head}.";
                    context = "blocking";
                    yield break;
                }
                session = next;
            }
        }

        private Probe<bool?> ComparePlan(string reason) => new("plan.compare", reason,
            () => f.ChangedPlan, v => v switch { true => "Changed", false => "Unchanged", _ => "Missing" });

        private IEnumerable<IProbe> Plan()
        {
            var reads = new Probe<long?>("query.reads", "Require an observed logical read count.",
                () => f.Reads, n => n.HasValue ? $"{n:N0} reads" : "Missing read count");
            yield return reads;
            if (reads.Value is null) { gap = "Missing read count."; yield break; }
            var plan = ComparePlan("Determine whether the plan changed.");
            yield return plan;
            if (plan.Value is null) { gap = "Missing plan comparison."; yield break; }
            if (!plan.Value.Value)
            {
                signal = false;
                outcome = "Plan unchanged. No changed-plan check needed.";
                yield break;
            }
            var normal = new Probe<long>("query.baseline", "A changed plan needs a fivefold rise in reads.",
                () => f.NormalReads, n => $"{n:N0} usual reads");
            yield return normal;
            if (normal.Value <= 0) { gap = "Missing positive read baseline."; yield break; }
            signal = reads.Value >= 5m * normal.Value;
            outcome = signal.Value ? "Changed plan with at least five times the reads."
                : "Read count below the fivefold threshold.";
            if (signal.Value) context = "plan";
        }

        private IEnumerable<IProbe> LoadOrder()
        {
            var order = new Probe<bool?>("load.stats_order", "Compare statistics timing with the load.",
                () => f.StatsBeforeLoad, v => v switch
                { true => "Before load", false => "After load", _ => "Missing order" });
            yield return order;
            signal = order.Value;
            if (signal is null) { gap = "Missing load order. Request both timestamps."; yield break; }
            if (!signal.Value) { outcome = "Statistics followed the load."; yield break; }
            var plan = ComparePlan("Early statistics warrant checking plan context.");
            yield return plan;
            outcome = "Statistics preceded the load. This alone cannot establish a plan regression.";
            if (plan.Value == true) context = "plan";
        }

        private Probe<Match[]> Search(string? topic = null) => new("search_reviewed_lessons",
            topic == null ? "Rank approved checks by cosine similarity."
                : $"Look for advisory context about {topic} after collecting evidence.",
            () => ranked ?? MemoryMcp.Search(approved, f.X, f.Y),
            items =>
            {
                var relevant = items.Where(m => topic == null ||
                    (m.Lesson.Name == topic && m.Score >= 0.70)).ToArray();
                return relevant.Length == 0 ? "No matching reviewed check."
                    : "Advisory only · " + string.Join("\n", relevant.Select(m =>
                        $"{m.Lesson.Name} v{m.Lesson.Revision} {m.Score:F2}" +
                        string.Concat(m.Lesson.Examples.Select(e =>
                            $"\n{(e.Supports ? "For" : "Against")} ({e.CaseId}) {e.Evidence}"))));
            });

        private IEnumerable<IProbe> Memory()
        {
            var query = new Probe<(double X, double Y)>("case.vector",
                "Require a finite, nonzero query before searching.", () => (f.X, f.Y),
                q => ranked == null ? $"[{q.X}, {q.Y}]" : "SQL Server · 1024-dimensional case embedding");
            yield return query;
            var (x, y) = query.Value;
            if (!double.IsFinite(x) || !double.IsFinite(y) || (x == 0 && y == 0))
                throw new ArgumentException("Expected a finite nonzero query vector.");
            var search = Search();
            yield return search;
            matches = search.Value;
            if (matches.Length == 0) { gap = "No approved lessons available."; yield break; }
            if (matches[0].Score < 0.70)
            {
                outcome = "No match reached the advisory threshold.";
                yield break;
            }
            // Keep the original ranking. Only a contradiction opens a second lead.
            // Example text is context. Only observed facts drive these branches.
            var conflicts = new List<string>();
            foreach (var candidate in matches.Where(m => m.Score >= 0.70).Take(2))
            {
                string previous = conflicts.Count == 0 ? "" : string.Join(" ", conflicts) + " ";
                switch (candidate.Lesson.Name)
                {
                    case "plan":
                        var plan = ComparePlan(previous + "Does the plan lesson fit the current run?");
                        yield return plan;
                        if (plan.Value is null)
                        {
                            gap = previous + "Missing plan comparison. Leave the lesson unverified.";
                            yield break;
                        }
                        if (!plan.Value.Value)
                        {
                            conflicts.Add("The plan lesson conflicts with an unchanged plan.");
                            continue;
                        }
                        outcome = previous + "The plan changed. Verify reads and load order before using the lesson.";
                        yield break;
                    case "blocking":
                        var wait = Wait(previous + $"Does the blocking lesson fit a wait of at least {threshold} s?");
                        yield return wait;
                        if (wait.Value is null)
                        {
                            gap = previous + "Missing wait evidence for the blocking lesson.";
                            yield break;
                        }
                        if (wait.Value < threshold)
                        {
                            conflicts.Add("The blocking lesson conflicts with a short wait.");
                            continue;
                        }
                        var direct = DirectOwner();
                        yield return direct;
                        if (direct.Value is null) gap = previous + "Missing direct blocker. Leave the lesson unverified.";
                        else outcome = previous + "The blocking lesson fits the recorded wait and named blocker.";
                        yield break;
                    default:
                        gap = previous + "No cross-check is defined for this lesson. Request review.";
                        yield break;
                }
            }
            outcome = string.Join(" ", conflicts) + " No tested lesson fits.";
        }
    }
}
