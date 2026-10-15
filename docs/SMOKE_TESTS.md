# Release smoke tests

For repeatable C++ build, diagnostics, MCP, cancellation, and debugger scenarios,
use [the manual fixtures](../tests/manual/VisualStudioMcp/TESTS.fr.md).
`scripts/New-McpTestWorkspace.ps1` creates a fresh working copy without overwriting
previous corrections. Build only the project required by each scenario.

Run these checks in a clean Visual Studio 2019 instance and a clean Visual
Studio 2022-or-later instance before publishing a stable release.

- Install the matching VSIX and verify all CppPilot submenus are enabled in an
  open C++ solution.
- Open **AI CLI Settings** with Codex selected, rescan, test authentication, and
  verify an incompatible or incomplete CLI produces an actionable message. Repeat
  with Claude selected, then switch back and confirm each provider keeps its model.
- Run at least one build analysis, one review, and one chat turn with each
  provider. Answer a permission request with **Allow once**, remember one approval,
  and revoke it from **AI CLI Settings**.
- Analyze the last successful build, a compiler error, a linker error, and a
  compiler warning; open each source location and apply one targeted fix.
- Build only a selected `.vcxproj` and confirm the solution build is not run.
- Review uncommitted changes, branch changes, the active file patch, and the
  complete active C++ file. Open a finding and apply a review fix.
- In a C++ file, right-click a selection, then a line without selection, and
  choose **Explain with CppPilot**; verify each request starts a new
  conversation, keeps the previous conversation in history, includes the file,
  lines, and code, and is sent immediately. Verify the command is absent from
  non-C++ files.
- Start and resume a chat, press Enter to send, paste and drop an image, switch
  conversations, close the tool window, and reopen it.
- Break on a user breakpoint and verify no crash invitation appears. Then break
  on a native exception or assertion, analyze it, and apply a crash fix.
- Cancel a running AI CLI operation and a running build analysis.
- In Git Changes, generate a commit message, then cancel a second generation
  from the same button.
- Exercise **Copy diagnostics**, **Clear local data**, **Send feedback**, and
  **Report issue**.
- Leave Visual Studio running through several analyses and confirm memory stays
  bounded and ActivityLog.xml contains no CppPilot package or WPF exceptions.
