using System.Diagnostics;
using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const string usage = "Usage: [--count 2..1000000] [--weight 0..1 | --fit] [--test] [--gpu]";
int count = 100_000;
double weight = 0.30;
var flags = new HashSet<string>();
for (int i = 0; i < args.Length; i++)
{
    string flag = args[i];
    bool valid = flags.Add(flag) && (flag switch
    {
        "--count" => ++i < args.Length && int.TryParse(args[i], out count)
            && count is >= 2 and <= Ranking.MaxCount,
        "--weight" => ++i < args.Length && !flags.Contains("--fit")
            && double.TryParse(args[i], out weight) && weight is >= 0 and <= 1,
        "--fit" => !flags.Contains("--weight"),
        "--gpu" or "--test" => true,
        _ => false
    });
    if (!valid)
    {
        Console.Error.WriteLine(usage);
        return 2;
    }
}

if (flags.Contains("--test"))
{
    Tests.Run();
    Calibration.Test();
}
if (flags.Contains("--fit")) weight = Calibration.FitAndReport();
var (xy, lessons) = Ranking.Batch(count);
var watch = Stopwatch.StartNew();
float[] reference = Ranking.Cpu(xy);
watch.Stop();
Console.WriteLine($"C# CPU reference: {count:N0} pairs in {watch.Elapsed.TotalMilliseconds:F3} ms.");
Console.WriteLine($"Plan {reference[0]:F2} | blocking {reference[1]:F2} | replay weight {weight:F2}");
var scores = reference;
if (flags.Contains("--gpu"))
{
    try
    {
        watch.Restart();
        scores = Cuda.Compare(xy);
        watch.Stop();
        float maxError = Tests.VerifyParity(reference, scores);
        Console.WriteLine($"CUDA call including library load, allocation, both transfers and cleanup: " +
            $"{watch.Elapsed.TotalMilliseconds:F3} ms. Max absolute error {maxError:G4}.");
    }
    catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
        or BadImageFormatException or InvalidOperationException or PlatformNotSupportedException)
    {
        string reason = ex is InvalidOperationException ? ex.Message :
            "Build the matching native library beside the app and check its runtime dependencies.";
        Console.Error.WriteLine($"GPU mode failed. {reason} No GPU ranking was used.");
        return 3;
    }
}
else Console.WriteLine("CPU mode only. CUDA was not invoked.");

var cases = new (string Name, Evidence Evidence)[]
{
    ("Saturday", new(4, null, true, true)),
    ("Today", new(1080, 142, false, false)),
    ("Missing", new(null, null, null, null)),
    ("Conflicting", new(1080, 142, true, true))
};
foreach (var (name, evidence) in cases)
{
    Diagnosis diagnosis = evidence.InvestigateFirst();
    int best = Ranking.Select(lessons, scores, diagnosis, weight);
    if (flags.Contains("--gpu") && best != Ranking.Select(lessons, reference, diagnosis, weight))
    {
        Console.Error.WriteLine("CPU and GPU produced different winners. Inspect the score boundary.");
        return 3;
    }
    if (best < 0)
    {
        Console.WriteLine($"{name}: collect evidence. No lesson selected.");
        continue;
    }
    double rate = lessons[best].VerifiedReplayRate;
    Console.WriteLine($"{name}: {diagnosis} #{best + 1} | cosine {scores[best]:F2} | " +
        $"replay {rate:F2} | weighted {Ranking.Score(scores[best], rate, weight):F3}");
}
return 0;
