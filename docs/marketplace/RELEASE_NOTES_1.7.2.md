# CppPilot 1.7.2

CppPilot now lets you remember selected command approvals for Codex CLI and
Claude Code CLI without repeatedly approving the same executable.

## What's new

- Allow one executable, with any arguments, while working in a specific folder
  or Git repository.
- Keep Codex and Claude approvals separate and store only permission
  fingerprints, never the raw command text.
- Review, revoke, or clear remembered permissions from AI CLI Settings.
- Reuse a tool approval until the current request ends, reducing repeated
  PowerShell prompts during dump analysis.
- Recognize executable paths invoked directly or through a literal PowerShell
  variable such as `& $cdb`.
- Fall back to an exact-request permission when a command is ambiguous or starts
  more than one executable.
- Improve Claude's streamed permission protocol initialization.
- Initialize CppPilot correctly when opening a dump without a solution.

CppPilot 1.7.2 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
