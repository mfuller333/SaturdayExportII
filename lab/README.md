# Where did the extra 30 minutes go?

[Open the interactive simulator →](https://mfuller333.github.io/SaturdayExportII/) · [Read Part II](https://sqlinsider.com/2026/12/22/beyond-bedrock-building-an-ai-assistant-that-learns/)

**SQL Server Insider  /  Saturday Export II  /  1 of 4**

![Five detective cats compare clues from one export](../wwwroot/agents.png)

The export finished successfully. Your coffee got cold waiting for it. You have time to investigate one lead before the next run.

| Agent | Saturday’s evidence |
| --- | --- |
| Timing | 84 minutes against a 54-minute baseline |
| Locks | 4 seconds waiting, no blocker identified |
| Plan | A different plan and 18 million reads, up from 1.2 million |
| Load order | Statistics were updated before the load |
| Memory | The only approved lesson is blocking, with a similarity of 0.80 |

**Which lead do you follow first?**

- [A · Check for blocking. The assistant has seen this before.](wait.md)
- [B · Review the plan and the order of the load.](review.md)

---

This guided case uses synthetic evidence. Choose links to play in GitHub. Your choices stay in the walkthrough. Run the [SQL Server 2025 lab](https://github.com/mfuller333/SaturdayExportII/blob/main/sql/agents/README.md) to start five C# agents and save reviewed checks. [Download the source ZIP](https://github.com/mfuller333/SaturdayExportII/archive/refs/heads/main.zip).

