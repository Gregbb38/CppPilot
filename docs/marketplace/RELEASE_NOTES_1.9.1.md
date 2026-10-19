# CppPilot 1.9.1

CppPilot 1.9.1 connects Codex and Claude to Visual Studio itself through an
integrated MCP server, brings the build-error workflow to warnings, and makes
the interface faster, fully translated, and readable by screen readers.

## What's new

- **Integrated Visual Studio MCP server.** Codex and Claude can read the open
  solution, its projects, the active document, the Error List, the Build output,
  and bounded debugger snapshots, and can ask to build one project. No second
  extension or configuration is needed; disable it in **AI CLI Settings**.
- **You approve every build.** A project build requested by the AI shows an
  approval bar in Visual Studio: allow once, until the request ends, or always
  for the project. CppPilot refuses a build that cannot start, such as while
  another build runs or while you are debugging, and refuses an approved build if
  the solution, configuration, or platform changed in the meantime.
- **Shared external MCP servers.** Choose one MCP JSON file in **AI CLI
  Settings**; CppPilot passes it to both Codex and Claude.
- **Warnings work like errors.** **Check Last Build Warnings** shows one card per
  warning with **Open location** and **Fix**, plus **Fix all warnings**. Each fix
  is verified by rebuilding the warning's project, without disabling the warning.

## What's improved

- See how long a verification build has run and its latest Build output line,
  so a long build is never mistaken for a stuck one.
- **Fix with CppPilot** opens immediately, without freezing Visual Studio on
  large Error Lists or Build outputs.
- Linker errors show their LNK code, binaries such as `.exe` and `.obj` can no
  longer be opened as source, and **Fix all** starts with the unresolved symbol.
- The Extensions menu, dialogs, notifications, and about 170 interface messages
  are now translated into French, German, Italian, and Spanish.
- Screen readers can read every result page, not only the first one.

## Fixes

- The first build after opening a solution no longer waits forever.
- A build is detected as finished even when Visual Studio misses its completion
  event.
- The AI receives CppPilot's actual reason when a build is refused, instead of
  a generic error.
- Codex and Claude no longer decline the integrated Visual Studio tools on their
  own; external MCP servers keep the providers' approvals.
- The MCP server stops accepting connections when it is disabled, even while a
  Codex or Claude process is still running, and connection files left by a
  Visual Studio crash are removed at the next start.
- Settings are no longer lost when several Visual Studio instances use CppPilot
  at the same time. A rare conflict could reset the provider, saved approvals,
  and telemetry choice.
- Reviews by Claude now show their findings as cards that **Fix review
  findings** can correct.
- CppPilot no longer waits forever for a Codex CLI that does not start, for
  example while it waits for an update or a sign-in. It stops after 60 seconds
  and explains what to do.

CppPilot 1.9.1 supports Visual Studio 2022 and later. A separate package is
available for Visual Studio 2019.
