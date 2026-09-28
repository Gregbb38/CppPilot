# CppPilot 1.7.4

CppPilot 1.7.4 reduces repeated permission prompts while keeping every remembered
approval limited to one AI provider and one Git repository or working folder.

## What's improved

- Remember Claude approvals by tool instead of by each individual argument set.
- Authorize PowerShell and Bash independently for the current project, with an
  explicit label describing the broad command scope.
- Share one project-file approval across Claude Edit, Write, and NotebookEdit
  calls targeting files inside the project.
- Keep file edits outside the project on an exact-request permission scope.
- Group safe read-only Git and project-file inspection commands for Codex.
- Reuse operation-level approval across repeated Codex file changes.
- Wait for terminated Claude command-file processes to release their working
  directory before an operation completes.
- Keep all remembered permissions separated by provider and project, and expose
  them in AI CLI Settings for individual or complete revocation.
- Add regression coverage for generic tools, shell separation, unsafe paths and
  commands, hosted Claude permission round trips, and both VSIX packages.

CppPilot 1.7.4 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
