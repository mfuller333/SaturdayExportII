# Saturday Export II · Five agents, one assistant

**[Play the Part II simulator →](https://mfuller333.github.io/SaturdayExportII/)** · [Read Part II](https://sqlinsider.com/2026/12/22/beyond-bedrock-building-an-ai-assistant-that-learns/) · [Windows download](#windows-download) · [C# demo](#run-it-locally) · [Memory](docs/MEMORY.md) · [Token budget](#budget-the-explanation) · [Full SQL lab](sql/agents/README.md) · [Training](cuda/TRAINING.md) · [CUDA](cuda/README.md) · [Build checks](https://github.com/mfuller333/SaturdayExportII/actions)

[![Try the lab with five detective cats investigating a delayed export](wwwroot/agents-daylight.gif)](https://mfuller333.github.io/SaturdayExportII/)

[Still image](wwwroot/agents.png) · [Midnight edition](wwwroot/agents-midnight.gif) · [Load test and simulator](#how-does-it-handle-a-crowd)

**Perfect vector match. Wrong suspect.**

The job finished successfully and still cost us half an hour. On Saturday the plan changed. Today the plan stayed the same. If a vector search returns Saturday’s answer again, who checks whether it still fits?

This C# lab gives five bounded agents the same synthetic SQL Server incident. Each chooses follow-up tools based on its own observations. The coordinator recommends a next step and tells you how much time it still cannot explain.

In [Part I](https://github.com/mfuller333/SaturdayExport), one assistant learned which checks helped last Saturday. Here, five agents get a vote. Follow the wait from 142 to 208 and see why the best match can still be the wrong answer. The lab starts with its own examples, so you can jump in here.

## Choose your lab

| What you want | How to run it | What survives |
|---|---|---|
| Play the case | [Browser simulator](https://mfuller333.github.io/SaturdayExportII/) | Recorded examples only |
| Test SQL on a GitHub VM | [Run the 15-minute maximum workflow](sql/agents/README.md#use-a-github-vm-for-one-investigation) | Test logs. The temporary database is removed |
| Keep your history | [Full SQL lab](sql/agents/README.md#keep-the-evidence-on-your-own-computer) · [SQL Server 2025 Developer download](https://www.microsoft.com/en-us/sql-server/sql-server-downloads) | Evidence, reports and reviewed lessons in SQL Server |

The full lab runs five C# agents with local Ollama `qwen3-embedding:0.6b` and SQL Server 2025 native 1,024-dimensional vectors. Use the current source and the [SQL setup guide](sql/agents/README.md). SQLite is confined to the portable demo. Its files do not feed the SQL database.

## Play in your browser

[Start the investigation](https://mfuller333.github.io/SaturdayExportII/) with no installation. Choose a lead, open each investigator’s trace and decide what to check next. Approve Saturday’s diagnostic check in the simulation and see why the same advice falls apart today. Try 299 and 300 seconds, withhold one agent’s findings or [test the load and token budget](https://mfuller333.github.io/SaturdayExportII/#budget).

The browser replays nine synthetic cases from the C# engine. The six segments on each row show the tool budget. Animation speed is illustrative. Browser choices are temporary. The load panel uses the same assumptions as the local app and starts on the Standard example. To reproduce the traces, run `dotnet run --file tools/Export.cs` from the repository root with .NET 10. It uses a disposable synthetic database and regenerates [cases.json](docs/cases.json).

## Play in GitHub

[Open the first case](lab/README.md), pick a suspect and see whether your diagnosis survives the second run. The four-step walkthrough uses recorded findings. It runs entirely inside GitHub and saves no answers. To watch real threads overlap and keep your own reviewed check, run the app below.

## Windows download\n\nThis package runs the portable SQLite demo. For the SQL Server lab use the source instructions above.

1. Open [C# investigation checks](https://github.com/mfuller333/SaturdayExportII/actions/workflows/checks.yml). Choose a successful **main** push, then select **SaturdayExportII-win-x64** under **Artifacts**. Sign in with repository access. Each build stays available for 14 days.
2. Extract the whole ZIP into a writable folder. Run **SaturdayExportII.exe** on Windows x64. The package includes the .NET runtime.
3. Open `http://127.0.0.1:8765/` in your browser and choose **Saturday**. Press Ctrl+C in the console when you finish.

## Run it locally

Install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Open a terminal in the folder containing SaturdayExportII.csproj. The first restore downloads the locked NuGet packages. After that the exercise runs locally with no external model, database server or cloud credentials.

```console
dotnet restore --locked-mode
dotnet build -c Release --no-restore -warnaserror
dotnet run -c Release --no-build -- test
dotnet run -c Release --no-build
```

Open `http://127.0.0.1:8765/` on this computer. Choose **Saturday**, review the suggested diagnostic step and select **Approve Saturday’s check and rerun**. Then choose **Today**. Press Ctrl+C to stop. The site listens on loopback and is for local practice only.

## Follow an agent past its first answer

Expand **Locks trace** on Today. The export waits on session 142. The agent checks whether 142 itself is waiting and follows that lead to session 208. The two links describe the same interval. The lab counts the 18 minutes once. Select **Compare with fixed checks** and rerun Today to see where a single check would stop.

Each [C# agent](Agents.cs) keeps its own state. A tool returns a typed observation that determines which read comes next. Each agent gets **up to six read-only tool calls** including optional memory lookups. Each trace records the reasons, observations and stop condition. There is no free-form planner or external inference call.

| Agent | First question | Follow-up and stopping point |
| --- | --- | --- |
| Timing | How much longer did it run? | Compare scheduled and actual start. Keep runtime separate if the schedule is missing. |
| Locks | Did the wait reach the threshold? | Follow owners to the head. Stop on a short wait, cycle, gap or stale row. |
| Plan | How many reads? Did the plan change? | For a change, compare reads with baseline. An unchanged plan ends this lead. |
| Load order | When did statistics run? | For early statistics, check the plan. After-load statistics end the search. |
| Memory | What approved lesson is closest? | Check it against current facts. A contradiction allows one more lead. Missing evidence stays unknown. |

The [MCP memory exercise](docs/MEMORY.md) exposes one tool, `search_reviewed_lessons`. Agents use its implementation locally against the approved snapshot. An external client can call it through standard input and output. No agent can approve a check or change a database server.

After approving Saturday, choose **Today** and expand **When does the closest lesson fit?** to compare reviewed examples for and against the plan check. Then open **Memory trace**. Five calls get the case vector, search, compare the plan, measure the wait and identify the direct owner. The 1.00 match keeps its score. The 0.80 lead fits today's evidence. The separate Locks agent checks the upstream owner.

## Give everyone the same deadline

All five agents share **two seconds** for startup and investigation. In **Investigation mode**, try the following runs.

| Mode | Case | What survives the cutoff |
| --- | --- | --- |
| Delay Locks | Saturday | A plan match cannot fill in the missing wait. Approval is unavailable. |
| Delay Memory | Today | Direct evidence still identifies blocking. The report omits playbook advice. |
| Adaptive agents | Today | Compare the full traces with both partial reports. |

The [deadline tests](DeadlineChecks.cs) hold workers past the cutoff and check that late results stay out. Cancellation is cooperative. A blocked read can finish later. Database setup, persistence and rendering sit outside the investigation timer. A production service also needs transport timeouts, request cancellation and a limit on concurrent cases.

## Budget the explanation

The investigation uses zero LLM tokens. The [C# budget simulator](Budget.cs) asks what one optional plain-English summary would cost. It makes no network calls. After the Release build, run the following command or use `SaturdayExportII.exe budget` in the Windows package.

```console
dotnet run -c Release --no-build -- budget
```

One shared daily balance of 3,240,000 tokens covers 1,440 full requests. Reserve the measured prompt (at most 2,000 tokens) and 250 output tokens before dispatch. A 110-token answer returns 140 to the balance. Unknown usage keeps the reservation. One case gets one attempt. If the request cannot fit, return the local report. The simulation is in memory for one process. A distributed service needs a durable, atomic reservation per case and a separate dollar limit.

At 100 checks per minute over 30 days, compare six model calls on every check with one summary on 1% of checks. These examples assume full prompts and replies, with no other fees.

| Illustrative USD per million input / output tokens | 25,920,000 calls | 43,200 calls |
| --- | ---: | ---: |
| $0.80 / $3.20 | $62,208.00 | $103.68 |
| $0.06 / $0.24 | $4,665.60 | $7.78 |

Set `LAB_STANDARD_INPUT`, `LAB_STANDARD_OUTPUT`, `LAB_ECONOMY_INPUT` and `LAB_ECONOMY_OUTPUT` to your own rates per million. Set `LAB_HOST_MONTHLY_USD` to an all-in monthly cost for your own model including hardware, power, operations and failover. Use decimal amounts without a currency sign. Compare options on identical reviewed cases, peak load, missed evidence and response time. Choose the smallest model that preserves the facts. The C# report is always available.

## How does it handle a crowd?

Choose **Load simulator** in the browser lab. Change arrivals per minute, the percentage of completed cases needing an explanation, the model tier and the daily allowance. Try 600 arrivals per minute. With a deliberately serialized 120 ms service time, capacity is 500 per minute. After one minute 100 jobs are waiting, or about 12 seconds of work. This page does arithmetic only. The redesigned app releases its database connection before investigating.

To measure the real local HTTP path, stop the browser app and run this from the Release build.

```console
dotnet run -c Release --no-build -- benchmark
```

The [C# test client](LoadBenchmark.cs) runs only against a short-lived loopback instance and a disposable store. It warms up, then sends 40 Today requests at each of four concurrency levels. Each client waits for its response before asking again. Read [the before and after measurements](docs/LOAD.md) for the SQLite lesson, limitations and verification steps. Neither exercise calls a hosted model.

The local app lets you switch between the daylight and midnight covers or choose **Still**. Follow the blue pulses to an agent and select its row to inspect the evidence. The animation illustrates the saved result. It does not measure tool latency.

## What should change?

| Case | Nearest approved lesson | Investigate first | Why |
| --- | --- | --- | --- |
| Saturday, fresh database | Blocking, 0.80 | Plan, DBA review | Reads jump from 1.2M to 18M. The replay check is still unapproved. |
| Saturday, after approval | Plan, 1.00 | Plan, test replay | The check now has a reviewed run. |
| Today | Plan, 1.00 | Blocking | Session 142 accounts for 18 minutes. Twelve remain unexplained. |
| Missing evidence | Plan, 1.00 | Collect more data | The similarity score cannot fill in missing waits, plans or load times. |
| Conflicting signals | Plan, 1.00 | Blocking, then review the plan | The wait has priority even when reads also spike. |

The last three rows assume you approved Saturday. The vectors are two illustrative coordinates. The match score measures cosine similarity, never diagnostic certainty. The checks are deterministic. No model is retrained.

![One assistant dispatches five checks, gathers evidence and reports the unexplained time](docs/flow.gif)

## Run the same investigation from the command line

The console and browser have separate local stores. Start with a clean console store for this sequence.

```console
dotnet run -c Release --no-build -- saturday
dotnet run -c Release --no-build -- saturday --approve
dotnet run -c Release --no-build -- today --trace
dotnet run -c Release --no-build -- today --trace --fixed
dotnet run -c Release --no-build -- unknown
dotnet run -c Release --no-build -- both
```

The trace reports managed thread IDs and the overlap across all workers. Each worker waits 100 ms to simulate I/O in trace mode and in the UI. The timing demonstrates concurrency. Do not use it as a speed benchmark.

## Follow the evidence

1. [Investigation.cs](Investigation.cs) gives five workers the same snapshot. Timing measures the delay. Locks identifies a blocker. Plan checks changes and reads. Load order compares statistics with the load. Memory ranks approved checks.
2. The coordinator collects completed findings until all five return or the deadline expires. A named blocker and at least 300 seconds of waiting take priority. Otherwise a changed plan, at least five times the usual reads and statistics collected before the load can justify a plan review. Missing required evidence leaves the case open.
3. A lesson may supply advice only when its name agrees with the decision and its cosine similarity reaches 0.70. These are adjustable teaching thresholds.
4. In the portable demo, [Store.cs](Store.cs) records the investigation in one SQLite transaction. Incident holds the facts and recommendation. Evidence holds five timed results. AgentTrace stores the individual tool paths for adaptive runs. Lesson holds the coordinates, revision, approval and reviewed run. ReviewedExample pairs a lesson revision with supporting and contradicting examples. Workers never write to storage.
5. [The Razor page](Pages/Index.cshtml) displays the comparison, thread activity and expandable evidence. [Program.cs](Program.cs) exposes both the console and local web modes.

For the demo only, open dashboard.sqlite or console.sqlite with a SQLite viewer after a run. To restart, stop the lab and move the corresponding file to a backup folder. Do not commit generated files.

```sql
SELECT i.id, i.label, i.decision, e.agent, e.thread_id, e.result
FROM Incident AS i
JOIN Evidence AS e
    ON e.incident_id = i.id
ORDER BY i.id, e.agent;
```

## Optional SQL Server 2025 exercise

Run [Vector.sql](Vector.sql) separately in a SQL Server 2025 test database. It uses a table variable and no permanent objects. Expect plan at 1.00 and blocking near 0.80. Compare the ordering to Today’s decision. The local app uses C# to perform this calculation and stores evidence in SQLite.

## Why should one second matter?

Run the [sensitivity exercise](Sensitivity.cs) after the Release build. It passes seven synthetic cases through the same coordinator without writing any data.

```console
dotnet run -c Release --no-build -- sensitivity
```

With a named blocker and 299 seconds of waiting, a 60-second policy suggests checking locks. The default 300-second policy asks for more evidence. A 600-second policy still asks at 300. These are illustrative policies. In practice, review comparable runs, normal wait distributions and delivery deadlines before choosing a threshold. If both blocking and a changed plan are present, keep both findings. Confirm whether their intervals overlap before attributing elapsed time.

## Fit the ranking model and try CUDA

The [supervised exercise](cuda/TRAINING.md) fits one weight to six synthetic, reviewed comparisons and tests it on four later examples. The [optional C++/CUDA extension](cuda/README.md) batches cosine calculations and checks the answers against C#. Both are separate source exercises. The Windows web app needs neither CUDA nor an NVIDIA driver.

```console
dotnet run --project cuda -c Release -- --test --fit --count 100000
```

The ranker chooses among eligible lessons. It cannot recover a check the evidence rules excluded. Inspect the losing case in the holdout before proposing a new weight.

[See the RTX 4070 results and replay all 21 CUDA trials](cuda/README.md#did-the-gpu-change-the-answer).

## Extend it

Change the wait in Today to 299 seconds, then 300. Run the tests and explain why one second affects the recommendation. Timing already compares scheduled and actual start. For a sixth agent, investigate file write stalls. Before assigning the missing 12 minutes, check the baseline and exclude intervals that overlap known waits. Update the barrier count, worker list, report, tests and diagram together.

[Decision tests](Checks.cs) exercise approval, missing data, competing signals, boundary cases, thread overlap and rollback. [Web checks](WebChecks.cs) start a temporary server, validate requests and submit four scenarios using an isolated store. The test command also checks agent branches, deadlines, the MCP protocol and token reservations.

See [Contributing](CONTRIBUTING.md), [agent instructions](AGENTS.md), [review roles](docs/REVIEW.md) and [the build workflow](.github/workflows/checks.yml).

## Troubleshooting

| What you see | What to check |
| --- | --- |
| No button to approve Saturday | The browser may already have a reviewed check. Inspect the memory row and the local store. |
| The console and browser rank different lessons | Each has its own database. Review Saturday in the interface you are using. |
| The page will not open | Start the project from its root. Use the exact loopback URL above and check for another process on port 8765. |
| SQL Server rejects the vector type | The optional script targets SQL Server 2025. The C# investigation runs independently. |

## Report an issue

[Choose an issue form](https://github.com/mfuller333/SaturdayExportII/issues/new/choose) for a bug, a proposed lesson, a new agent or an enhancement. The [intake agent](.github/agents/triage.agent.md) helps isolate a reproducible example. The [review agent](.github/agents/reviewer.agent.md) checks the evidence, counterexample and test coverage. A human reviews any new lesson.

[Safety and privacy](SECURITY.md) · [Contributing](CONTRIBUTING.md) · [Agent guide](AGENTS.md)

**Mike Fuller** · Senior Engineer, Database Architect, DBA, AI · SQL Server Insider
