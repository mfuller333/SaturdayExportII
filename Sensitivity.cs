// Reuse the actual coordinator with invented thresholds. No store or approvals.
public static class Sensitivity
{
    public static async Task Run()
    {
        var sample = Facts.For("today");
        var conflict = Facts.For("both");
        Lesson[] reviewed =
        [
            new("blocking", .8, .6, "Review the blocker.", 1),
            new("plan", 1, 0, "Review the plan.", 1)
        ];
        var cases = new (string Name, Facts Facts, int Limit, string Expected)[]
        {
            ("Short feed", sample with { WaitSeconds = 299 }, 60, "blocking"),
            ("Saturday", sample with { WaitSeconds = 299 }, 300, "insufficient evidence"),
            ("Saturday", sample with { WaitSeconds = 300 }, 300, "blocking"),
            ("Long batch", sample with { WaitSeconds = 300 }, 600, "insufficient evidence"),
            ("No owner", sample with { Blocker = null }, 60, "insufficient evidence"),
            ("No wait sample", sample with { WaitSeconds = null }, 60, "insufficient evidence"),
            ("Both signals", conflict, 300, "blocking")
        };
        Console.WriteLine("One 30-minute overrun under different policies. Thresholds are illustrative.");
        foreach (var row in cases)
        {
            var r = await Investigation.Run(row.Name, row.Facts, reviewed, false, row.Limit);
            Console.WriteLine($"{row.Name,-16} wait {row.Facts.WaitSeconds?.ToString() ?? "unknown",7} s  " +
                $"threshold {row.Limit,3} s  {r.Choice}  {r.Advice}");
            if (r.Choice != row.Expected || r.Evidence.Length != 5 ||
                (row.Facts == conflict && (!r.Advice.Contains("reassess") || !r.Advice.Contains("12 min"))))
                throw new InvalidOperationException($"Unexpected recommendation in {row.Name}.");
        }
        Console.WriteLine($"PASS {cases.Length} policy comparisons.");
    }
}
