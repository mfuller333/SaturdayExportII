# Saturday Export II · Five agents, one assistant

**[Try the Part II lab →](lab/README.md)** · [Windows download](#windows-download) · [Run the C# app](#run-it-locally) · [SQL exercise](#optional-sql-server-2025-exercise) · [Build checks](https://github.com/mfuller333/SaturdayExportII/actions) · [Report an issue](https://github.com/mfuller333/SaturdayExportII/issues/new/choose)

[![Try the lab with five detective cats investigating a delayed export](wwwroot/agents.png)](lab/README.md)

**Perfect vector match. Wrong suspect.**

The job finished successfully and still cost us half an hour. On Saturday the plan changed. Today the plan stayed the same. If a vector search returns Saturday’s answer again, who checks whether it still fits?

This C# lab sends one synthetic SQL Server incident to five workers. The assistant ranks the evidence, recommends a check and tells you how much time it still cannot explain. Start here or explore the [original Saturday Export repository](https://github.com/mfuller333/SaturdayExport).

## Play in GitHub

[Open the first case](lab/README.md), pick a suspect and see whether your diagnosis survives the second run. The four-step walkthrough uses recorded findings. It runs entirely inside GitHub and saves no answers. To watch real threads overlap and keep your own reviewed check, run the app below.

## Windows download

1. Open the [latest successful main build](https://github.com/mfuller333/SaturdayExportII/actions/workflows/checks.yml?query=branch%3Amain+status%3Asuccess) and select **SaturdayExportII-win-x64** under **Artifacts**. Sign in with repository access. Each build stays available for 14 days.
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
dotnet run -c Release --no-build -- unknown
dotnet run -c Release --no-build -- both
```

The trace reports managed thread IDs and the overlap across all workers. Each worker waits 100 ms to simulate I/O in trace mode and in the UI. The timing demonstrates concurrency. Do not use it as a speed benchmark.

## Follow the evidence

1. [Investigation.cs](Investigation.cs) gives five workers the same snapshot. Timing measures the delay. Locks identifies a blocker. Plan checks changes and reads. Load order compares statistics with the load. Memory ranks approved checks.
2. The coordinator waits for all five. A named blocker and at least 300 seconds of waiting take priority. Otherwise a changed plan, at least five times the usual reads and statistics collected before the load can justify a plan review. Missing required evidence leaves the case open.
3. A lesson may supply advice only when its name agrees with the decision and its cosine similarity reaches 0.70. These are adjustable teaching thresholds.
4. [Store.cs](Store.cs) records the investigation in one SQLite transaction. Incident holds the facts and recommendation. Evidence holds five timed results. Lesson holds the coordinates, revision, approval and reviewed run. Workers never write to storage.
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
