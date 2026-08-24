# Known issues

- CppPilot depends on Codex CLI capabilities that are discovered at runtime.
  If a CLI update changes or removes a required command, CppPilot reports the
  missing capability and asks the user to update Codex CLI.
- Workspace-writing actions on Windows require
  `codex-windows-sandbox-setup.exe` next to `codex.exe`. An incomplete editor
  bundle can perform read-only analysis but cannot safely apply fixes.
- Build analysis reads Visual Studio's **Build** output pane. Custom build tools
  that write diagnostics only to another pane or external log are not detected.
- Debugger crash analysis is intended for native exceptions, assertions, and
  debug breaks. Visual Studio debugger APIs can expose optimized or unavailable
  variable values; CppPilot includes only values the debugger returns.
- Very large build logs, Codex output, chats, and images are intentionally
  bounded to protect Visual Studio memory usage.
