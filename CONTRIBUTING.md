# From a report to a reviewed check

1. Open a bug, lesson or agent proposal. Use synthetic values only. Supply a reproducible case and one counterexample.
2. The issue routing workflow labels new and reopened issues. A maintainer verifies the case, removes the triage label and decides whether it belongs in the lab. No issue can directly change the lesson store.
3. Create a branch from main. Add a failing test before the change. Preserve the original decision path for unrelated cases.
4. Follow the [README](README.md) build and test instructions. Include before and after output in the pull request. Identify any assumptions and skipped SQL validation.
5. Ask for a human review. Resolve conflicting evidence, check the negative case, and merge only after the expected tests pass. Close the issue with a reference to the reviewed change.

Use C# on .NET 10 and T-SQL for database exercises. Never commit local stores, credentials or production details. For a possible security issue, use private reporting if enabled. Do not put sensitive details in a public issue.
