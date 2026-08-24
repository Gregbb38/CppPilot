# Release smoke tests

Run these checks in a clean Visual Studio 2019 instance and a clean Visual
Studio 2022-or-later instance before publishing a stable release.

- Install the matching VSIX and verify all CppPilot submenus are enabled in an
  open C++ solution.
- Open **Codex CLI Settings**, rescan, test authentication, and verify an
  incompatible or incomplete CLI produces an actionable message.
- Analyze the last successful build, a compiler error, a linker error, and a
  compiler warning; open each source location and apply one targeted fix.
- Build only a selected `.vcxproj` and confirm the solution build is not run.
- Review uncommitted changes, branch changes, the active file patch, and the
  complete active C++ file. Open a finding and apply a review fix.
- Start and resume a chat, press Enter to send, paste and drop an image, switch
  conversations, close the tool window, and reopen it.
- Break on a user breakpoint and verify no crash invitation appears. Then break
  on a native exception or assertion, analyze it, and apply a crash fix.
- Cancel a running Codex operation and a running build analysis.
- Exercise **Copy diagnostics**, **Clear local data**, **Send feedback**, and
  **Report issue**.
- Leave Visual Studio running through several analyses and confirm memory stays
  bounded and ActivityLog.xml contains no CppPilot package or WPF exceptions.
