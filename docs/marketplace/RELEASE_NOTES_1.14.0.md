# CppPilot 1.14.0

CppPilot 1.14.0 fixes build warnings from the editor, uses the newest Codex on
your computer, and explains refused models and CppPilot Cloud limits in plain
words instead of raw errors.

- **Fix warnings from the editor.** On a line with a warning of the latest
  build, the light bulb (Ctrl+.) now offers **Fix with CppPilot**, as it
  already did for errors. CppPilot fixes the warning and rebuilds its project
  to verify it.
- **The newest Codex on your computer.** When several Codex CLIs are
  installed, for example your own and the one of the VS Code extension,
  CppPilot uses the newest complete one instead of the first one found. A
  Codex chosen in AI CLI Settings stays in use.
- **Refused models explained.** When Codex or Claude Code refuses the
  configured model, CppPilot says which model and why, in its interface
  language, instead of showing the raw error. For Codex, it offers to download
  a newer Codex that supports more models; otherwise it offers to choose
  another model in AI CLI Settings.
- **CppPilot Cloud allowance.** CppPilot warns once when 80 % of your Cloud
  allowance is used. When it is used up, CppPilot says so at once, with the
  date it renews, instead of a "402 Payment Required" error after about forty
  seconds; on the Free plan, it offers to open your account to upgrade to Pro.
- **Codex 0.174.0.** The official Codex CLI that CppPilot downloads for
  CppPilot Cloud is now version 0.174.0, checked against its checksum built
  into CppPilot.
- **Privacy.** With CppPilot Cloud, CppPilot tells the service the name of
  each action it runs, for example `fix-build` or `chat`, never its content.

Available for Visual Studio 2022+ and Visual Studio 2019.
