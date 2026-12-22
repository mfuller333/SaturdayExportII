using System.Globalization;

// One simulated day in one process. The five investigators always run locally.
// Only a separate, optional explanation competes for tokens.
public static class Budget
{
    private const int InputCap = 2_000, OutputCap = 250;
    private const int DailyTokens = 3_240_000;
    private const int MonthlyChecks = 100 * 60 * 24 * 30;
    private const int Always = MonthlyChecks * 6, Escalated = MonthlyChecks / 100;
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    private sealed class Day(int allowance)
    {
        private readonly object gate = new();
        private readonly HashSet<int> attempted = [];
        private int remaining = allowance;
        public int Remaining { get { lock (gate) return remaining; } }

        // Input is the measured length of the complete prompt. The simulator receives
        // a hard output limit and returns the actual number of generated tokens.
        public bool TryExplain(int caseId, int input, Func<int, int> simulate)
        {
            if (input is < 1 or > InputCap) return false;
            int reserve = input + OutputCap;
            lock (gate)
            {
                if (remaining < reserve || !attempted.Add(caseId)) return false;
                remaining -= reserve;
            }

            // Never hold the lock during generation. Unknown usage keeps the full
            // reservation and the case stays closed to retries.
            int used = simulate(OutputCap);
            if (used is < 0 or > OutputCap)
                throw new InvalidOperationException("Output usage is outside the reservation.");
            lock (gate) remaining += OutputCap - used;
            return true;
        }
    }

    private sealed record Rates(decimal Input, decimal Output)
    {
        public decimal Cost(int calls) => calls * (InputCap * Input + OutputCap * Output) / 1_000_000m;
    }

    private static decimal? ReadAmount(string key)
    {
        string? raw = Environment.GetEnvironmentVariable(key);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && value is >= 0 and <= 1_000_000_000m) return value;
        throw new ArgumentException($"Set {key} to a nonnegative USD amount up to 1000000000, e.g. 0.80.");
    }

    public static void Run()
    {
        var day = new Day(DailyTokens);
        // The first summary finishes early. The others use the full allowance.
        day.TryExplain(1, InputCap, _ => 110);
        int calls = 1;
        while (day.TryExplain(calls + 1, InputCap, cap => cap)) calls++;
        Console.WriteLine("One simulated day. No model or network calls.");
        Console.WriteLine("One explanation per case. Reserve up to 2,000 input and 250 output tokens.");
        Console.WriteLine(string.Format(Us,
            "{0:N0} of {1:N0} tokens spent on {2:N0} summaries. {3:N0} unused tokens returned.",
            DailyTokens - day.Remaining, DailyTokens, calls, day.Remaining));
        Console.WriteLine("Insufficient budget for the next full request. Keep the local report.");

        try
        {
            var standard = new Rates(ReadAmount("LAB_STANDARD_INPUT") ?? 0.80m,
                ReadAmount("LAB_STANDARD_OUTPUT") ?? 3.20m);
            var economy = new Rates(ReadAmount("LAB_ECONOMY_INPUT") ?? 0.06m,
                ReadAmount("LAB_ECONOMY_OUTPUT") ?? 0.24m);
            decimal? host = ReadAmount("LAB_HOST_MONTHLY_USD");
            Console.WriteLine("\n30 days at 100 checks/minute. Illustrative USD at full token caps.");
            Console.WriteLine(string.Format(Us,
                "A. Six calls per check ({0:N0}). B. One summary on 1% of checks ({1:N0}).", Always, Escalated));
            void Compare(string tier, Rates rates)
            {
                Console.WriteLine(string.Format(Us,
                    "{0} at {1:C2} input / {2:C2} output per million tokens. A {3:C2}   B {4:C2}",
                    tier, rates.Input, rates.Output, rates.Cost(Always), rates.Cost(Escalated)));
                if (host is decimal monthly)
                {
                    decimal delta = rates.Cost(Escalated) - monthly;
                    Console.WriteLine(string.Format(Us,
                        "  Self-hosting at {0:C2}/month versus B. Monthly savings {1:C2} (negative means higher cost).",
                        monthly, delta));
                }
            }
            Compare("Standard", standard);
            Compare("Economy", economy);
            Console.WriteLine("B is the all-in self-hosting break-even price for equivalent quality and capacity.");
            if (host is null)
                Console.WriteLine("Set LAB_HOST_MONTHLY_USD to include hardware, power, maintenance and staff.");
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            Environment.ExitCode = 2;
        }
    }

    public static void Test()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException($"FAILED budget {name}");
            Console.WriteLine($"PASS budget {name}");
        }

        var day = new Day(InputCap + OutputCap);
        Check(!day.TryExplain(1, InputCap + 1, _ => throw new Exception())
            && day.TryExplain(1, InputCap, cap =>
            {
                if (day.Remaining != 0 || cap != OutputCap) throw new InvalidOperationException();
                return 110;
            }) && day.Remaining == 140, "prompt limit, prepayment and unused output refund");

        var repeat = new Day(DailyTokens);
        int accepted = 0;
        Parallel.For(0, 64, _ =>
        {
            if (repeat.TryExplain(7, InputCap, cap => cap)) Interlocked.Increment(ref accepted);
        });
        Check(accepted == 1 && repeat.Remaining == DailyTokens - InputCap - OutputCap,
            "concurrent attempts share one case allowance");

        day = new Day(DailyTokens);
        accepted = 0;
        Parallel.For(0, 2_000, id =>
        {
            if (day.TryExplain(id, InputCap, cap => cap)) Interlocked.Increment(ref accepted);
        });
        Check(accepted == 1_440 && day.Remaining == 0, "concurrent cases cannot exceed one day's balance");

        var failed = new Day(5_000);
        try { failed.TryExplain(3, InputCap, _ => throw new TimeoutException()); }
        catch (TimeoutException) { }
        Check(failed.Remaining == 2_750 && !failed.TryExplain(3, InputCap, cap => cap),
            "uncertain usage keeps the reservation and blocks retries");

        var standard = new Rates(0.80m, 3.20m);
        var economy = new Rates(0.06m, 0.24m);
        Check(standard.Cost(Always) == 62_208m && standard.Cost(Escalated) == 103.68m
            && economy.Cost(Always) == 4_665.60m && economy.Cost(Escalated) == 7.776m,
            "both illustrative workloads and price tiers before rounding");
    }
}
