static class Tests
{
    public static float VerifyParity(float[] expected, float[] actual)
    {
        if (expected.Length != actual.Length) throw new InvalidOperationException("Wrong score count.");
        float max = 0;
        for (int i = 0; i < expected.Length; i++)
        {
            float error = MathF.Abs(expected[i] - actual[i]);
            if (!float.IsFinite(error) || error > 0.00001f)
                throw new InvalidOperationException($"Cosine mismatch at index {i}.");
            max = MathF.Max(max, error);
        }
        return max;
    }

    public static void Run()
    {
        void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Console.WriteLine($"PASS {description}");
        }

        var (xy, lessons) = Ranking.Batch(257);
        float[] values = Ranking.Cpu(xy);
        Check(VerifyParity([1, 0.8f, 0.76f], values[..3]) < 0.00001f, "Known cosine scores");
        Check(Ranking.Select(lessons, values, Diagnosis.Plan, 0.3) == 0, "Saturday keeps the plan");
        Check(Ranking.Select(lessons, values, Diagnosis.Blocking, 0) == 1,
            "Unapproved perfect match excluded");
        Check(Ranking.Select(lessons, values, Diagnosis.Blocking, 0.3) == 2,
            "Reviewed outcomes can reorder eligible lessons");
        Check(Ranking.Select(lessons, values, Diagnosis.Insufficient, 1) == -1,
            "Missing evidence vetoes even a perfect match");
        Check(Ranking.Select([lessons[1]], [0.69f], Diagnosis.Blocking, 1) == -1,
            "Replay history cannot bypass the similarity threshold");
        var wait = new Evidence(299, 142, false, false);
        Check(wait.InvestigateFirst() == Diagnosis.Insufficient
            && (wait with { WaitSeconds = 300 }).InvestigateFirst() == Diagnosis.Blocking,
            "Lock wait boundary");
        Check(new Evidence(1080, 142, true, true).InvestigateFirst() == Diagnosis.Blocking,
            "A confirmed blocker takes priority over plan signals");
        bool rejected = false;
        try { VerifyParity([1], [float.NaN]); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Invalid GPU results rejected");
        rejected = false;
        try { Ranking.Cpu([0, 0]); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Zero vector rejected");
    }
}
