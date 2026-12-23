# Five agents and one very convincing wrong answer

Ask the assistant why the export is late. Approve the plan check that worked on Saturday. Now give it Today’s blocking chain. Would you still update statistics?

[Download the source ZIP](https://github.com/mfuller333/SaturdayExportII/archive/refs/heads/main.zip) for local setup, or run the workflow in your own GitHub copy.

### Use a GitHub VM for one investigation

Run the [SQL Server 2025 lab workflow](../../.github/workflows/sql-lab.yml) in a copy you control. On the default branch, open **Actions → SQL Server 2025 lab → Run workflow**. GitHub requires write access and Actions enabled. Review the workflow before running it. It accepts [Microsoft’s container license](https://aka.ms/useterms) for a disposable Developer instance and downloads the [Qwen3 embedding model](https://ollama.com/library/qwen3-embedding:0.6b) into local Ollama on the runner.

Open the job log to see the assertions. The job has a 15-minute timeout and uses no production credentials or paid inference API. [GitHub runner usage](https://docs.github.com/en/billing/concepts/product-billing/github-actions) may count against your allowance. The VM and its database disappear after the job. To keep the evidence, use the local option below.

### Keep the evidence on your own computer

Use a dedicated [SQL Server 2025 Developer Edition](https://www.microsoft.com/en-us/sql-server/sql-server-downloads) instance for free development and testing, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Ollama](https://ollama.com/download). Start Ollama locally. The lab sends embedding requests to 127.0.0.1 on port 11434. Use synthetic questions only. You do not need a chat model or a GPU.

Use a new, empty lab database. In SSMS, run the following once on your isolated SQL Server 2025 instance. If the name is already in use, stop and choose a different isolated instance.

~~~sql
CREATE DATABASE SaturdayExportII;
~~~

Run PowerShell in the repository root. This example uses Windows integrated authentication to the default instance on your computer. Change localhost for a named instance. TrustServerCertificate is for this isolated local exercise only. Use a trusted certificate outside the lab. Never commit a connection string.

~~~powershell
ollama pull qwen3-embedding:0.6b
$env:II_SQL = 'Server=localhost;Database=SaturdayExportII;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet build sql/agents/Agents.csproj -c Release
$lab = 'sql/agents/bin/Release/net10.0/Agents.dll'
dotnet $lab init
dotnet $lab run saturday
~~~

In a fresh database only blocking advice is approved. Review Saturday’s evidence first. Replace 1 with its report ID if different. The approve command authorizes a diagnostic suggestion. It never changes the database under investigation.

~~~powershell
dotnet $lab show 1
dotnet $lab approve 1
dotnet $lab run saturday
dotnet $lab run today
dotnet $lab run today --fixed
dotnet $lab run both
dotnet $lab run unknown
dotnet $lab history
dotnet $lab reviews
dotnet $lab retire 1
dotnet $lab lessons
dotnet $lab show 1
~~~

Look at Today’s Locks trace. The fixed check stops at 142. The adaptive check follows 142 to 208. Eighteen minutes of blocking leave 12 unexplained. Retirement takes the plan lesson out of future searches. The saved report still shows what was available when it ran.

### Two different rankings

Ollama embeds the two lesson descriptions at setup and a synthetic question for each investigation. SQL Server stores the 1,024 coordinates in native vector columns and ranks approved lessons by cosine similarity. The five agents share that snapshot. The report’s **ranking** contains real model scores. **teachingRanking** shows why the article’s hand-picked two-dimensional example gives plan 1.00 and blocking 0.80. The live scores can differ. Evidence still controls the diagnosis.

To use the SQL-backed read-only MCP search, launch `dotnet $lab mcp` over standard input/output with the same environment. The tool search_reviewed_lessons accepts a scenario such as today and an optional limit. The numeric demo protocol in the root app is a separate exercise.

### Run the checks

Use `dotnet $lab test` only on a fresh, initialized, empty database instead of running the walkthrough first. The test writes synthetic reports and automated review decisions. GitHub starts with a new database every time, then opens separate C# processes to verify history and read a stored report. You can also inspect [the schema](Setup.sql) and [the investigator](Program.cs).

The full path requires SQL Server 2025. A new investigation requires the local model. There is no SQLite or cloud fallback. Init needs schema creation privileges. The hosted test runs the investigations using a dedicated login with SELECT, INSERT and UPDATE only on the ii schema. The demo review process is single-user. Separate reviewer permissions before considering any real deployment. Keep your lab isolated.
