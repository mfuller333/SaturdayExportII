enum Diagnosis { Plan, Blocking, Insufficient }

readonly record struct Lesson(Diagnosis Kind, bool Approved, int Verified, int Replays)
{
    public double VerifiedReplayRate => (double)Verified / Replays;
}

readonly record struct Evidence(int? WaitSeconds, int? Blocker, bool? PlanSignal, bool? EarlyStats)
{
    // Timing has already established a delay. Here the other agents supply the evidence.
    public Diagnosis InvestigateFirst() => this switch
    {
        { WaitSeconds: >= 300, Blocker: not null } => Diagnosis.Blocking,
        { WaitSeconds: < 300, PlanSignal: true, EarlyStats: true } => Diagnosis.Plan,
        _ => Diagnosis.Insufficient
    };
}

static class Ranking
{
    public const int MaxCount = 1_000_000;

    public static double Score(double similarity, double verifiedReplayRate, double weight)
    {
        if (!double.IsFinite(weight) || weight is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(weight));
        return (1 - weight) * similarity + weight * verifiedReplayRate;
    }

    public static (float[] Xy, Lesson[] Lessons) Batch(int count)
    {
        if (count is < 2 or > MaxCount) throw new ArgumentOutOfRangeException(nameof(count));
        var xy = new float[count * 2];
        var lessons = new Lesson[count];
        void Add(int i, float x, float y, Diagnosis kind, bool approved, int verified, int replays)
        {
            xy[2 * i] = x;
            xy[2 * i + 1] = y;
            lessons[i] = new(kind, approved, verified, replays);
        }

        Add(0, 1, 0, Diagnosis.Plan, true, 20, 20);
        Add(1, 0.8f, 0.6f, Diagnosis.Blocking, true, 12, 20);
        if (count > 2) Add(2, 0.76f, MathF.Sqrt(1 - 0.76f * 0.76f), Diagnosis.Blocking, true, 24, 25);
        if (count > 3) Add(3, 1, 0, Diagnosis.Blocking, false, 25, 25);

        // Extra reproducible candidates exercise the batch path without changing the lesson.
        var random = new Random(42);
        for (int i = 4; i < count; i++)
        {
            float x = random.NextSingle() * 1.74f - 1;
            float y = MathF.Sqrt(Math.Max(0, 1 - x * x));
            Add(i, x, y, i % 2 == 0 ? Diagnosis.Plan : Diagnosis.Blocking,
                i % 7 != 0, random.Next(1, 12), 20);
        }
        return (xy, lessons);
    }

    public static float[] Cpu(float[] xy, float qx = 1, float qy = 0)
    {
        if (xy.Length % 2 != 0) throw new ArgumentException("Provide pairs of coordinates.");
        var result = new float[xy.Length / 2];
        double queryNorm = Math.Sqrt((double)qx * qx + (double)qy * qy);
        for (int i = 0; i < result.Length; i++)
        {
            double x = xy[2 * i], y = xy[2 * i + 1];
            double denominator = queryNorm * Math.Sqrt(x * x + y * y);
            if (denominator == 0 || !double.IsFinite(denominator))
                throw new ArgumentException("Use finite, nonzero vectors.");
            result[i] = (float)((qx * x + qy * y) / denominator);
        }
        return result;
    }

    public static int Select(Lesson[] lessons, float[] similarity, Diagnosis diagnosis, double weight)
    {
        if (lessons.Length != similarity.Length) throw new ArgumentException("Mismatched batch.");
        if (diagnosis == Diagnosis.Insufficient) return -1;
        int best = -1;
        double high = double.NegativeInfinity;
        for (int i = 0; i < lessons.Length; i++)
        {
            Lesson lesson = lessons[i];
            if (!lesson.Approved || lesson.Kind != diagnosis || !float.IsFinite(similarity[i])
                || similarity[i] < 0.70f) continue;
            double score = Score(similarity[i], lesson.VerifiedReplayRate, weight);
            if (score > high) (best, high) = (i, score); // Lower index wins ties.
        }
        return best;
    }
}
