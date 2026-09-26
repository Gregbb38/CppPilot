# CppPilot 1.7.1

CppPilot can now present command, file-change, and additional-access requests from
both Codex CLI and Claude Code CLI directly inside Visual Studio.

## What’s new

- Review permission requests in a non-modal Visual Studio notification.
- Allow an action once, allow the same exact request until the current operation
  ends, or deny it.
- Open complete details showing the command, affected files, working directory,
  and reason before deciding.
- Keep simultaneous permission requests queued instead of replacing one another.
- Keep a bounded permission history in memory only; it is never persisted.
- Continue to block file-editing tools during read-only analysis workflows.
- Detect compatible Codex and Claude permission-protocol capabilities and show
  actionable update guidance when a CLI is too old or incompatible.

This release also expands automated coverage for Claude permission round trips,
Codex app-server approvals, exact permission scope, cancellation, request queuing,
and Visual Studio 2019/2022 packaging.

CppPilot 1.7.1 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
