# CppPilot

CppPilot brings Codex-powered C++ development workflows directly into Microsoft
Visual Studio.

> **1.0 stable:** CppPilot provides stabilized build diagnostics, Git reviews,
> crash analysis, and Codex Chat workflows for Visual Studio C++ development.

## Features

- Start from a Home page with workspace, Git branch, Codex readiness, and available usage.
- Build the solution or selected project and analyze MSVC errors.
- Analyze the latest Build output without starting another build.
- Explain and fix individual MSVC warnings.
- Review current Git changes, branch changes, or the active file.
- Analyze debugger exceptions using a bounded call stack and local-variable snapshot.
- Use persistent Codex Chat inside or outside Git, with image and bounded text/code file attachments.
- Navigate from findings to source locations and apply fixes after confirmation.

## Requirements

- Visual Studio 2022 or later with MSVC C++ x64/x86 build tools.
- A complete Codex CLI installation authenticated with the user's own account.
- Git for review features.

CppPilot can open the official OpenAI Codex CLI installation guide when Codex is
missing. It never downloads or executes the installer itself.
CppPilot verifies the CLI capabilities it needs and displays an actionable update
message if the installed CLI is incompatible.

## Security and privacy

CppPilot offers minimal anonymous telemetry only after explicit opt-in. It reports
coarse feature usage, sanitized technical failures, Visual Studio family
(`vs2019`, `vs2022`, `vs2026`, or `unknown`), and Codex CLI status, never
code, prompts, responses, paths, build output, Git or debugger data, images, files, or
account identifiers. The choice is available under **More > Anonymous telemetry...**
and **Clear local data** removes it. Builds without a configured endpoint send
nothing. Requested task context is
passed to the locally installed Codex CLI and may be transmitted to OpenAI under
the user's account and configuration. Conversation history, pasted images, and
diagnostic logs are stored locally under `%LocalAppData%\CppPilot`. They can be
deleted from the tool window with **Clear local data**.

The feedback button opens a Google Form but does not submit anything automatically.
The **Report issue** button opens the public GitHub issue form.
See the complete privacy notice included with the project before using CppPilot
with confidential repositories.

## Important behavior

Read-only analysis and review operations use the Codex read-only sandbox. File
modifications require an explicit fix action and use the workspace-write sandbox.
CppPilot does not analyze IntelliSense diagnostics; build features use the Visual
Studio **Build** output pane.

CppPilot is an independent extension and is not affiliated with or endorsed by
Microsoft, GitHub, or OpenAI.
