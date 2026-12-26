# What did the vector actually match?

**Today  /  Check the match**

The lab gives both exports the same two example coordinates, `[1, 0]`. Saturday’s plan lesson uses those coordinates too. A cosine similarity of **1.00** is guaranteed even if the waits change completely.

The [two-coordinate demo](../Vector.sql) reproduces that ranking. In the [SQL Server 2025 lab](https://github.com/mfuller333/SaturdayExportII/blob/HEAD/sql/agents/README.md), the embedding model supplies 1,024 coordinates and the scores can differ. The [C# coordinator](../Investigation.cs) also checks the plan and read count. Today both look normal.

Which session was waiting, and which session held it up?

[Inspect the lock owner →](report.md) · [Compare all five findings](today.md)

