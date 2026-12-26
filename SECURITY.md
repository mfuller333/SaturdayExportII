# Running this lab safely

Use invented examples on a computer you trust. The portable C# demo starts an HTTP listener at `127.0.0.1:8765` for one local user. Keep the port on loopback. Avoid port forwarding, reverse proxies and shared hosts. Anyone with access to the same user account can inspect the files.

The application checks the host and browser origin, validates form tokens and limits request sizes. It stores incident facts, decisions and reviewed checks in unencrypted local SQLite files outside the web root. Stop the program before moving or deleting these files. A review records advice locally. The program has no production connectors or remediation commands.

## Reporting a problem

Use GitHub's private vulnerability reporting option if available. Otherwise contact the repository owner privately. Include the commit, platform, affected case and a minimal synthetic reproduction. Keep credentials, real traces and sensitive details out of issues, screenshots and attachments.

## Maintainer checks

- Review dependency updates and both lock files together. Inspect each pinned action before changing its commit.
- Require a human review for changes to approval, storage or workflows. Reviewers should verify that rejected requests leave no incident behind.
- Only the issue router may write labels. It never checks out a branch or runs issue text. The build job has read-only repository access. Windows packages are produced on main and expire after 14 days.
- Never add deployment credentials to this lab. The full SQL lab uses an isolated SQL Server 2025 test session.

## Agent and memory boundaries

Each agent can make at most six permitted read-only calls on the same synthetic snapshot. The portable demo’s [MCP tool](docs/MEMORY.md) uses local standard input and output with a fixed, read-only SQLite connection. Any local client you configure can see approved suggestions. Only connect clients you trust. A tool call cannot approve a lesson, issue SQL or request a different file. Keep local database files under the control of one trusted account.

The optional [CUDA exercise](cuda/README.md) runs native code only with explicit GPU selection. Compile it from a reviewed checkout. The app loads the matching native module from the application directory. Never place an untrusted binary beside it.

## SQL Server 2025 investigations

Use the [dedicated lab](https://github.com/mfuller333/SaturdayExportII/blob/HEAD/sql/agents/README.md) only on an isolated test instance. It persists synthetic evidence and review history. Fixed synthetic descriptions go to the local Ollama embedding service. Keep database access private and separate from production. The GitHub workflow accepts the Developer license for a disposable instance, generates temporary credentials and publishes no database or model artifacts.

