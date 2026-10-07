# CppPilot

CppPilot brings AI-assisted C++ development workflows directly into Microsoft
Visual Studio, powered by the Codex CLI or Claude Code CLI installed on your
computer.

## Features

- Start from a Home page with the workspace, Git branch, and AI CLI readiness.
- Build the solution or selected project and analyze MSVC errors.
- Fix one diagnostic at a time from the Error List, or progressively fix all
  errors with automatic verification rebuilds.
- Analyze the latest Build output without starting another build.
- Explain and fix individual MSVC warnings.
- Review current Git changes, branch changes, or the active file, including
  **Review with CppPilot** directly in the Git Changes window.
- Generate a commit message from Git Changes.
- Analyze debugger exceptions using a bounded call stack and local-variable snapshot.
- Right-click C++ code to have it explained or to ask about it in AI Chat.
- Use a persistent AI chat inside or outside Git, with image and bounded
  text/code file attachments.
- Navigate from findings to source locations and apply fixes after confirmation.
- Approve commands and file changes requested by the AI CLI from non-modal Visual
  Studio notifications, and manage remembered permissions in settings.

## Requirements

- Visual Studio 2022 or later with MSVC C++ x64/x86 build tools. A separate
  CppPilot package is available for Visual Studio 2019.
- Either Codex CLI authenticated with `codex login`, or Claude Code CLI
  authenticated with your Claude account.
- A complete Windows Codex bundle when using Codex for fix and review actions.
- Git for review features.

Select the provider under **Extensions > CppPilot > AI CLI Settings...**. When
only one supported CLI is installed, CppPilot selects it automatically. If the
selected CLI is missing, CppPilot can open the provider's official installation
guide; it never downloads or executes an installer itself. CppPilot verifies the
CLI capabilities it needs and displays an actionable update message if the
installed CLI is incompatible.

## Security and privacy

CppPilot offers minimal anonymous telemetry only after explicit opt-in. It reports
coarse feature usage, sanitized technical failures, Visual Studio family
(`vs2019`, `vs2022`, `vs2026`, or `unknown`), and the selected AI CLI provider
and status, never code, prompts, responses, paths, build output, Git or debugger
data, images, files, or account identifiers. The choice is available under
**More > Anonymous telemetry...** and **Clear local data** removes it. Builds
without a configured endpoint send nothing. Requested task context is passed to
the locally installed AI CLI and may be transmitted to OpenAI (Codex) or
Anthropic (Claude) under the user's account and configuration. Conversation
history, pasted images, preferences, and diagnostic logs are stored locally
under `%LocalAppData%\CppPilot`. They can be deleted from the tool window with
**Clear local data**.

The feedback button opens a Google Form but does not submit anything automatically.
The **Report issue** button opens the public GitHub issue form.
See the complete privacy notice included with the project before using CppPilot
with confidential repositories.

## Important behavior

Read-only analysis and review operations cannot modify files: Codex runs in its
read-only sandbox, and Claude runs with file-editing tools denied. File
modifications require an explicit fix action or a chat request, and any command
or change that needs approval is shown in Visual Studio first.
CppPilot does not analyze IntelliSense diagnostics; build features use the Visual
Studio **Build** output pane.

CppPilot is an independent open-source extension and is not an official
Microsoft, GitHub, OpenAI, or Anthropic product.
