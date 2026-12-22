# Saturday Export II · Five agents, one assistant

**[Try the Part II lab →](lab/README.md)** · [Windows download](#windows-download) · [C# app](#run-it-locally) · [SQL](#optional-sql-server-2025-exercise) · [Training](cuda/TRAINING.md) · [CUDA](cuda/README.md) · [Build checks](https://github.com/mfuller333/SaturdayExportII/actions)

[![Try the lab with five detective cats investigating a delayed export](wwwroot/agents.png)](lab/README.md)

**Perfect vector match. Wrong suspect.**

The job finished successfully and still cost us half an hour. On Saturday the plan changed. Today the plan stayed the same. If a vector search returns Saturday’s answer again, who checks whether it still fits?

This C# lab gives five bounded agents the same synthetic SQL Server incident. Each chooses follow-up tools based on its own observations. The coordinator recommends a next step and tells you how much time it still cannot explain. Start here or explore the [original Saturday Export repository](https://github.com/mfuller333/SaturdayExport).

## Play in GitHub

[Open the first case](lab/README.md), pick a suspect and see whether your diagnosis survives the second run. The four-step walkthrough uses recorded findings. It runs entirely inside GitHub and saves no answers. To watch real threads overlap and keep your own reviewed check, run the app below.

## Windows download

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

The [agent policies](Agents.cs) are written in C#. A worker spends at most six read-only tool calls pursuing its goal. It records the reason, observation and stop condition. Missing data, stale records, a cycle or an exhausted budget can stop a branch early. There is no free-form planner and no external model call.

The [MCP memory exercise](docs/MEMORY.md) exposes one tool, `search_reviewed_lessons`. Agents use its implementation locally against the approved snapshot. An external client can call it through standard input and output. No agent can approve a check or change a database server.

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
2. The coordinator waits for all five. A named blocker and at least 300 seconds of waiting take priority. Otherwise a changed plan, at least five times the usual reads and statistics collected before the load can justify a plan review. Missing required evidence leaves the case open.
3. A lesson may supply advice only when its name agrees with the decision and its cosine similarity reaches 0.70. These are adjustable teaching thresholds.
4. [Store.cs](Store.cs) records the investigation in one SQLite transaction. Incident holds the facts and recommendation. Evidence holds five timed results. AgentTrace stores the individual tool paths for adaptive runs. Lesson holds the coordinates, revision, approval and reviewed run. Workers never write to storage.
5. [The Razor page](Pages/Index.cshtml) displays the comparison, thread activity and expandable evidence. [Program.cs](Program.cs) exposes both the console and local web modes.

Open dashboard.sqlite or console.sqlite with a SQLite viewer after a run. To restart, stop the lab and move the corresponding file to a backup folder. Do not commit generated files.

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

## Extend it

Change the wait in Today to 299 seconds, then 300. Run the tests and explain why one second affects the recommendation. For a sixth agent, check scheduled start versus actual start. Before adding 12 minutes to a wait, verify the intervals do not overlap. Update the barrier count, worker list, report, tests and diagram together.

[Decision tests](Checks.cs) exercise approval, missing data, competing signals, boundary cases, thread overlap and rollback. [Web checks](WebChecks.cs) start a temporary server, validate requests and submit the five cases using an isolated store. The test command runs both groups.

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
