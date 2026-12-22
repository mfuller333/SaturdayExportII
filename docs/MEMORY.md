# Give the investigators a read-only memory

The five [bounded investigators](../Agents.cs) share a snapshot of approved lessons and call [the same search function](../MemoryMcp.cs) in process. An external MCP client can use that function over standard input and output. The web app never connects to a remote MCP service.

## Watch one approval change the answer

Build the [main app](../README.md#run-it-locally). From the repository root, use a fresh console store. The browser and console deliberately have separate stores.

```console
dotnet bin/Release/net10.0/SaturdayExportII.dll saturday
```

Configure your local MCP client to launch the command below from that same directory. A published Windows package can use `SaturdayExportII.exe mcp` instead. Keep the working directory fixed. This server negotiates MCP version 2025-06-18 and reads `console.sqlite` only. Avoid `dotnet run` in a client configuration because build messages can interfere with the protocol.

```console
dotnet bin/Release/net10.0/SaturdayExportII.dll mcp
```

After initialization, call **search_reviewed_lessons** with `x = 1`, `y = 0`, `limit = 2`. Expect blocking at 0.80. Inspect Saturday’s console output before approving its diagnostic check in another terminal.

```console
dotnet bin/Release/net10.0/SaturdayExportII.dll saturday --approve
dotnet bin/Release/net10.0/SaturdayExportII.dll today --trace
```

Repeat the search on the same server. The plan now leads at 1.00. Blocking remains second at 0.80. The lock investigation follows session 142 to 208 and the coordinator prioritizes blocking. A search result is a suggestion, never an instruction or authority to run a fix.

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
