# Investigate blocking first

**Saturday Export II  /  4 of 4  /  Investigation report**

Session 142 blocked the export. Check the lock owner and the age of its transaction. The wait accounts for **18 of the 30 extra minutes**. Leave the other **12 minutes** open until you have more evidence.

![The assistant sends one case to five parallel agents, compares their findings and reports 18 minutes of blocking and 12 unexplained minutes](../docs/flow.gif)

## Try to break the recommendation

Pick a variation. Predict the next check, then expand the answer.

<details>
<summary><strong>Missing evidence</strong> · What if the wait, plan, reads and load order are missing?</summary>

The plan still scores 1.00. The assistant asks for wait, plan and load timestamps. The missing measurements leave the cause open.

</details>

<details>
<summary><strong>Conflicting signals</strong> · What if the 18-minute block and Saturday’s plan change both appear?</summary>

The export was blocked and reads jumped to 18 million after a plan change. Statistics predate the load. Check blocking first, then reassess the plan when the wait clears. The read count alone cannot account for the remaining 12 minutes.

</details>

[Replay from Saturday](README.md) · [Run the C# lab](../README.md#run-it-locally) · [Inspect the tests](../Checks.cs)
