# CppPilot 1.7.3

CppPilot 1.7.3 is a stability and safety update for the Claude Code and Codex CLI
integrations.

## What's improved

- Keep every chat attached to the provider and model that started it, even after
  changing the global AI CLI setting.
- Restore independent Claude and Codex model selections correctly.
- Run CLI discovery and settings preparation outside Visual Studio's UI thread.
- Route a missing Claude executable to the Claude setup flow instead of Codex.
- Reuse remembered executable permissions only for safe PowerShell command shapes.
- Reject persistent executable scopes containing extra commands, dynamic
  substitutions, unsafe redirections, or environment changes.
- Stop Claude promptly when permission handling fails or initialization stalls,
  including child processes launched through `claude.cmd`.
- Bound Claude error output and Codex app-server output to protect Visual Studio
  from excessive memory use.
- Expand automated coverage to 154 regression tests and validate both VSIX
  packages.

CppPilot 1.7.3 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
