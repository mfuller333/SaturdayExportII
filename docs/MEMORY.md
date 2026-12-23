# Give the investigators a read-only memory

In the [SQL Server 2025 lab](https://github.com/mfuller333/SaturdayExportII/blob/main/sql/agents/README.md), run the MCP tool with a scenario such as `today`. Local Qwen3 embeddings and SQL Server rank the approved lessons. [Download the source ZIP](https://github.com/mfuller333/SaturdayExportII/archive/refs/heads/main.zip).

## Portable SQLite demo

The five [bounded investigators](../Agents.cs) share a snapshot of approved lessons and call [the same search function](../MemoryMcp.cs) in process. An external MCP client can use that function over standard input and output. The web app never connects to a remote MCP service.

## Watch one approval change the answer

Build the [portable demo](../README.md#portable-sqlite-demo). From the repository root, use a fresh console store. The browser and console deliberately have separate stores.

```console
dotnet bin/Release/net10.0/SaturdayExportII.dll saturday
```

Configure your local MCP client to launch the command below from that same directory. Keep the working directory fixed. This server negotiates MCP version 2025-06-18 and reads `console.sqlite` only. Avoid `dotnet run` in a client configuration because build messages can interfere with the protocol.

```console
dotnet bin/Release/net10.0/SaturdayExportII.dll mcp
```

After initialization, call **search_reviewed_lessons** with `x = 1`, `y = 0`, `limit = 2`. Expect blocking at 0.80. Inspect Saturday’s console output before approving its diagnostic check in another terminal.

```console
dotnet bin/Release/net10.0/SaturdayExportII.dll saturday --approve
dotnet bin/Release/net10.0/SaturdayExportII.dll today --trace
```

Repeat the search on the same server. The plan now leads at 1.00. Blocking remains second at 0.80. The lock investigation follows session 142 to 208 and the coordinator prioritizes blocking. A search result is a suggestion, never an instruction or authority to run a fix.

## What would make a familiar answer wrong?

Each match can include two reviewed examples for that lesson revision. These synthetic pairs are prepared teaching data. They do not come from replaying today's incident into its own search.

| Lesson | Example supporting the check | Example challenging it |
| --- | --- | --- |
| Plan | Saturday’s changed plan and 15-fold rise in reads | Today’s unchanged plan and normal reads |
| Blocking | Today’s 18-minute wait on session 142 | Saturday’s four seconds with no named blocker |

Inspect `result.structuredContent.matches[0].examples`. Each item has `caseId`, `supports` and `evidence`. Only reviewed examples for the current approved revision are visible. Older stores may return an empty array until the next normal lab run. No MCP call can approve, change or execute a lesson.

Run Today with `--trace` after approval. The Memory investigator spends **five of six calls** on `case.vector`, `search_reviewed_lessons`, `plan.compare`, `wait.seconds` and `wait.owner`. The unchanged plan contradicts the first lead, so it checks the next qualifying candidate. If the plan comparison is missing, it stops with a gap. It never treats missing evidence as a contradiction. Only typed observations choose the next tool. The reviewed text and the search scores cannot trigger an action.

## Try the protocol without a client

Start the server and send each JSON object on its own line. Wait for the initialization response before sending the initialized notification. That notification has no reply.

```jsonl
{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"lab","version":"1"}}}
{"jsonrpc":"2.0","method":"notifications/initialized"}
{"jsonrpc":"2.0","id":2,"method":"tools/list"}
{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_reviewed_lessons","arguments":{"x":1,"y":0,"limit":2}}}
```

Read `result.structuredContent.matches` for the lesson name, revision, similarity and advice. The server returns one to five candidates when available. It rejects zero vectors, unknown tools and extra arguments. No SQL string, database path or approval method is accepted. Without a console database the tool reports a missing store and creates nothing. Stop with Ctrl+C or close standard input.

[Protocol tests](../MemoryMcpChecks.cs) exercise framing, initialization, malformed requests, missing stores, visibility before and after approval, and read-only behavior. Keep all cases synthetic. This small local server has no network endpoint and no multi-user authentication.

