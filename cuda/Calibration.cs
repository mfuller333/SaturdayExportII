// A tiny supervised ranking lesson. Each pair passed the evidence gate already.
// Rates describe reviewed outcomes PRIOR to the case being predicted.
internal static class Calibration
{
    private readonly record struct Candidate(double Similarity, double Replay);
    private readonly record struct Pair(string Id, Candidate A, Candidate B, char Reviewed);

    // The order represents time. Never move holdout examples into the search.
    private static readonly Pair[] Earlier =
    [
        new("01", new(.94, .60), new(.84, .88), 'B'),
        new("02", new(.77, .93), new(.82, .70), 'A'),
        new("03", new(.96, .71), new(.83, .88), 'A'),
        new("04", new(.74, .97), new(.91, .70), 'B'),
        new("05", new(.90, .57), new(.87, .84), 'B'),
        new("06", new(.89, .91), new(.87, .81), 'A')
    ];
    private static readonly Pair[] Later =
    [
        new("07", new(.80, .60), new(.76, .96), 'B'),
        new("08", new(.94, .87), new(.73, .95), 'A'),
        new("09", new(.89, .90), new(.95, .70), 'A'),
        new("10", new(.92, .65), new(.86, .95), 'A')
    ];

    private static char Predict(Pair pair, double weight)
    {
        double a = Ranking.Score(pair.A.Similarity, pair.A.Replay, weight);
        double b = Ranking.Score(pair.B.Similarity, pair.B.Replay, weight);
        // Preserve the first candidate on ties.
        return a >= b - 1e-12 ? 'A' : 'B';
    }

    private static int Correct(Pair[] rows, double weight) =>
        rows.Count(row => Predict(row, weight) == row.Reviewed);

    private static double Fit() =>
        Enumerable.Range(0, 21)
            .Select(step => step / 20.0)
            .OrderByDescending(weight => Correct(Earlier, weight))
            .ThenBy(weight => weight)
            .First();

    public static double FitAndReport()
    {
        double w = Fit();
        Console.WriteLine(FormattableString.Invariant(
            $"Synthetic training: replay weight {w:F2}. Earlier cases {Correct(Earlier, w)}/{Earlier.Length}."));
        Console.WriteLine($"Later cases: cosine alone {Correct(Later, 0)}/{Later.Length}, fitted {Correct(Later, w)}/{Later.Length}.");
        foreach (var pair in Later)
            Console.WriteLine($"Case {pair.Id}  cosine {Predict(pair, 0)}  fitted {Predict(pair, w)}  reviewed {pair.Reviewed}");
        return w;
    }

    public static void Test()
    {
        double w = Fit();
        if (Math.Abs(w - .30) > 1e-12 || Correct(Earlier, w) != 6 ||
            Correct(Later, 0) != 2 || Correct(Later, w) != 3 ||
            Predict(Later[^1], w) == Later[^1].Reviewed ||
            Earlier.Select(p => p.Id).Intersect(Later.Select(p => p.Id)).Any())
            throw new InvalidOperationException("Expected fixed split, fitted weight and deliberate counterexample.");
        Console.WriteLine("PASS supervised fit, later outcomes and counterexample");
    }
}
