# I found the blocker in my own assistant

This benchmark measures the portable SQLite demo. For the full investigation, use the [SQL Server 2025 lab](https://github.com/mfuller333/SaturdayExportII/blob/HEAD/sql/agents/README.md).

Five investigations overlapped inside each case. Twenty clients still waited in line. The first version of [Store.cs](../Store.cs) opened a SQLite write transaction before the workers started and held it through 100 ms of simulated I/O. Waiting for that writer happened **before** the two-second investigation clock started.

The fix loads a snapshot, releases the connection, runs the investigators and commits a short write at the end. For an approval, the store rechecks the reviewed run and lesson snapshot inside that write transaction. A competing change cancels the approval. A failed save cannot leave an approval without a report.

## What changed in a short local test?

We used .NET 10.0.16 in Release mode on Linux, nine logical processors visible, synthetic Today data and a fresh lab store for each version. Only Store.cs and Checks.cs changed in this A/B run. We made five warm-up requests, then measured 40 completed requests per row. Each client had a separate cookie and antiforgery token. Times include the HTTP POST through reading the full response body, excluding initial GETs. Each client issued the next request after reading the last one.

| Clients | Original p95 | Revised p95 | Original reports/s | Revised reports/s |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 119 ms | 131 ms | 8.58 | 8.43 |
| 5 | 2,218 ms | 151 ms | 8.04 | 36.82 |
| 10 | 3,419 ms | 201 ms | 8.61 | 59.13 |
| 20 | 4,022 ms | 256 ms | 6.69 | 84.75 |

Both versions returned all 160 measured reports. The number over two seconds dropped from 28 to zero. The single-client result got slightly slower. The improvement under contention came from shortening the write transaction. At 20 clients there were only two requests per client. These short bursts give no guarantee of sustained throughput, production tail latency or SQL Server performance.

## Run your own measurement

Build the [portable SQLite demo](../README.md#portable-sqlite-demo) and run `dotnet run -c Release --no-build -- benchmark`. Repeat several times. Compare medians and the nearest-rank 95th percentiles. Look for errors and incomplete reports before comparing throughput. The standalone measurement uses the current app, so expect the numbers to differ from this earlier two-version experiment.

Use the **Load simulator** in the interactive app to model a bottleneck and token costs without generating traffic. The simulation assumes one deliberately constrained worker. Its queue estimates and the measured local HTTP results answer different questions.

For a production design, bound the number of cases in flight, apply backpressure before creating workers, time the full request and cancel timed-out SQL and network reads where supported. Test a realistic arrival rate and dependency failures in an isolated environment. The lab uses dedicated threads and a local SQLite database for teaching.

