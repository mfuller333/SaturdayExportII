# Running this lab safely

Use invented examples on a computer you trust. The C# app starts an HTTP listener at `127.0.0.1:8765` for one local user. Keep the port on loopback. Avoid port forwarding, reverse proxies and shared hosts. Anyone with access to the same user account can inspect the files.

The application checks the host and browser origin, validates form tokens and limits request sizes. It stores incident facts, decisions and reviewed checks in unencrypted local SQLite files outside the web root. Stop the program before moving or deleting these files. A review records advice locally. The program has no production connectors or remediation commands.

## Reporting a problem

Use GitHub's private vulnerability reporting option if available. Otherwise contact the repository owner privately. Include the commit, platform, affected case and a minimal synthetic reproduction. Keep credentials, real traces and sensitive details out of issues, screenshots and attachments.

## Maintainer checks

- Review dependency updates and both lock files together. Inspect each pinned action before changing its commit.
- Require a human review for changes to approval, storage or workflows. Reviewers should verify that rejected requests leave no incident behind.
- Only the issue router may write labels. It never checks out a branch or runs issue text. The build job has read-only repository access. Windows packages are produced on main and expire after 14 days.
- Never add deployment credentials to this lab. The optional SQL exercise uses an isolated SQL Server 2025 test session.
