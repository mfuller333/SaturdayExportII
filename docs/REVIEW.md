# Two kinds of agents

The five diagnostic agents execute in [the C# coordinator](../Investigation.cs). They operate on one incident and cannot take action on a server.

The repository also includes two optional read-only profiles for compatible GitHub Copilot environments.

- [Investigation triage](../.github/agents/triage.agent.md) turns a report into an example and a counterexample.
- [Evidence reviewer](../.github/agents/reviewer.agent.md) checks a proposed change against thresholds, time boundaries and historical memory.

A maintainer can select a profile when reviewing an issue or pull request. The profiles do not run automatically. Neither approves lessons.

The [routing workflow](../.github/workflows/triage.yml) applies labels only. Its issue-write permission is scoped to that job. It does not check out code, evaluate issue text as a command or post replies. The [build workflow](../.github/workflows/checks.yml) has read-only repository permission and runs on pushes, pull requests and manual requests. GitHub Actions and the right repository permissions must be available for hosted automation.
