public static class DeadlineChecks
{
    public static async Task RunAsync()
    {
        static void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException($"FAILED {message}");
            Console.WriteLine($"PASS {message}");
        }

        Lesson[] approved =
        [
            new("plan", 1, 0, "Replay the plan.", 1),
            new("blocking", .8, .6, "Review the lock.", 1)
        ];

        // Hold selected workers until AFTER the coordinator returns. The guard is a
        // test-harness escape hatch, never an assertion about precise scheduler timing.
        async Task<Report> Stall(string scenario, params string[] names)
        {
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var guard = TimeSpan.FromSeconds(15);
            var tokens = new System.Collections.Concurrent.ConcurrentBag<CancellationToken>();
            int started = 0, stopped = 0;
            var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Hold(string name, CancellationToken token)
            {
                tokens.Add(token);
                if (!names.Contains(name)) return;
                Interlocked.Increment(ref started);
                if (!release.Task.Wait(guard)) throw new TimeoutException("Test worker was not released.");
                if (token.IsCancellationRequested && Interlocked.Increment(ref stopped) == names.Length)
                    settled.TrySetResult();
            }

            Report report;
            try
            {
                report = await Investigation.RunCore(scenario, Facts.For(scenario), approved,
                    trace: false, beforeChecks: Hold).WaitAsync(guard);
                Check(tokens.Count == 5 && tokens.Distinct().Count() == 1 && tokens.First().IsCancellationRequested &&
                    started == names.Length && stopped == 0 && report.Evidence.Length == 5 &&
                    report.Evidence.All(f => names.Contains(f.Agent)
                        ? f.TimedOut && f.Trace is { Complete: false, Signal: null, Matches: null }
                            && f.Trace.StopReason.Contains("Timed out")
                        : !f.TimedOut && f.ThreadId > 0),
                    $"One shared deadline returns completed findings before releasing {string.Join(" and ", names)}");
            }
            finally { release.TrySetResult(); }

            await settled.Task.WaitAsync(guard);
            Check(report.Evidence.Count(f => f.TimedOut) == names.Length,
                $"Shared cancellation reaches {string.Join(" and ", names)} and late work stays excluded");
            return report;
        }

        var runs = await Task.WhenAll(Stall("saturday", "Locks"), Stall("today", "Memory"),
            Stall("saturday", "Timing", "Plan"));
        Check(runs[0].Choice == "insufficient evidence" && runs[0].Ranking.First().Lesson.Name == "plan"
            && runs[0].Advice.Contains("wait") && !runs[0].Advice.Contains("Replay"),
            "Missing lock evidence prevents a perfect historical plan match from winning");
        Check(runs[1].Choice == "blocking" && runs[1].Ranking.Length == 0 &&
            runs[1].Advice.Contains("12 min") && !runs[1].Advice.Contains("Review the lock"),
            "A memory timeout keeps direct evidence and omits playbook advice");
        Check(runs[2].Choice == "insufficient evidence" && runs[2].Advice.Contains("runtime"),
            "Two overdue workers leave a single incomplete report without inventing runtime");

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool rejected = false;
        try
        {
            Investigators.Run("Memory", Facts.For("today") with { X = 0 }, approved,
                cancellationToken: canceled.Token);
        }
        catch (OperationCanceledException) { rejected = true; }
        Check(rejected, "Cancellation stops an investigator before reading an invalid query");
    }
}
