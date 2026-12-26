# Would you keep this check?

**Saturday Export II  /  2 of 4  /  DBA review**

The new plan made **15 times** the usual number of reads. The load ran after statistics maintenance. That gives the DBA a reason to investigate the plan. It still leaves open whether stale statistics caused the delay.

> **Proposed diagnostic check**
>
> Check load order and replay the plan on a test copy.

| Saturday | Closest approved lesson | Assistant’s next step |
| --- | --- | --- |
| Before review | Blocking · 0.80 | Ask a DBA to review the plan |
| If approved and rerun | Plan · 1.00 | Suggest the test replay |

The [SQL Server 2025 lab](https://github.com/mfuller333/SaturdayExportII/blob/HEAD/sql/agents/README.md) links approval to the reviewed run. It saves a suggestion. It never executes a fix or retrains a model.

**Your call**

- [Approve the diagnostic check in this simulation and open Today →](today.md)
- [Hold approval and reread Saturday’s evidence](README.md)

