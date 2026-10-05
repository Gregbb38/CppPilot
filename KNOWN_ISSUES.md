# Known issues

- CppPilot depends on AI CLI capabilities that are discovered at runtime. If a
  Codex CLI or Claude Code CLI update changes or removes a required command,
  option, or protocol, CppPilot reports the missing capability and asks the user
  to update the selected CLI.
- Workspace-writing actions with Codex on Windows require
  `codex-windows-sandbox-setup.exe` next to `codex.exe`. An incomplete editor
  bundle can perform read-only analysis but cannot safely apply fixes.
- CppPilot cannot sign in to Claude Code on the user's behalf. When Claude Code
  is not authenticated, run `claude` in a terminal, complete sign-in, and retry.
- Home displays remaining usage limits only for Codex. Claude Code usage and
  limits are managed by Claude Code and are not shown in Visual Studio.
- An approval request from Codex or Claude pauses the operation until it is
  answered in Visual Studio. CppPilot does not time out unanswered requests; use
  **Deny** or **Cancel** to stop the operation.
- Build analysis reads Visual Studio's **Build** output pane. Custom build tools
  that write diagnostics only to another pane or external log are not detected.
- Debugger crash analysis is intended for native exceptions, assertions, and
  debug breaks. Visual Studio debugger APIs can expose optimized or unavailable
  variable values; CppPilot includes only values the debugger returns.
- Very large build logs, AI CLI output, chats, and images are intentionally
  bounded to protect Visual Studio memory usage.
