# CppPilot

**[Website](https://cpppilot.com/?from=github)** ·
**[Install from the Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot)** ·
[Get started](https://cpppilot.com/get-started?from=github) ·
[MSVC error guides](https://cpppilot.com/errors?from=github) ·
[Videos on YouTube](https://www.youtube.com/@CppPilot)

CppPilot is a Visual Studio extension that assists C++ development with a locally
installed AI CLI: OpenAI's Codex CLI or Anthropic's Claude Code CLI. It provides
build diagnostics and fixes, Git reviews, commit-message drafts, crash analysis,
project and solution configuration checks, and a persistent AI chat inside Visual
Studio. Website: [cpppilot.com](https://cpppilot.com/?from=github).

Choose the provider under **Extensions > CppPilot > AI CLI Settings...**. Every
CppPilot feature works with either provider; this document says "AI CLI" when a
behavior applies to both, and names Codex or Claude only where they differ.

If the selected CLI is missing, CppPilot offers CppPilot Cloud first, then its
provider's official installation guide, or lets the user select an existing
executable. CppPilot never runs an installer. Codex selections are stored in
`CPPPILOT_CODEX_PATH`; Claude selections are stored in `CPPPILOT_CLAUDE_PATH`.

Before every Codex operation, CppPilot runs `codex login status`, except with
CppPilot Cloud. It reports missing and incomplete installations separately. If
credentials are missing, the user can confirm **Sign In** to start the official
`codex login` browser flow, or choose CppPilot Cloud instead;
CppPilot verifies authentication again before continuing. Claude Code
authentication is managed by Claude Code itself: when it reports that it is not
signed in, CppPilot asks you to run `claude` in a terminal, complete sign-in, and
retry.

Long-running builds, Git inspections, reviews, fixes, chat turns, setup, and
sign-in operations display a **Cancel** button. Cancellation terminates the active
AI CLI or Git process, stops waiting work, and also requests **Build.Cancel** when
Visual Studio is building.

## Guides to common MSVC errors

The website explains common Visual Studio C++ errors: what each one means, all its
usual causes, broken code next to its correction, a downloadable example to build
before and after the fix, and for most of them a short video filmed in Visual Studio.
All guides: [cpppilot.com/errors](https://cpppilot.com/errors?from=github).

Compiler errors:
[C1004 unexpected end-of-file found](https://cpppilot.com/errors/c1004?from=github) ·
[C1010 unexpected end of file while looking for precompiled header](https://cpppilot.com/errors/c1010?from=github) ·
[C1083 cannot open include file](https://cpppilot.com/errors/c1083?from=github) ·
[C2001 newline in constant](https://cpppilot.com/errors/c2001?from=github) ·
[C2011 type redefinition](https://cpppilot.com/errors/c2011?from=github) ·
[C2027 use of undefined type](https://cpppilot.com/errors/c2027?from=github) ·
[C2039 is not a member of](https://cpppilot.com/errors/c2039?from=github) ·
[C2061 syntax error: identifier](https://cpppilot.com/errors/c2061?from=github) ·
[C2065 undeclared identifier](https://cpppilot.com/errors/c2065?from=github) ·
[C2084 function already has a body](https://cpppilot.com/errors/c2084?from=github) ·
[C2143 syntax error: missing ';'](https://cpppilot.com/errors/c2143?from=github) ·
[C2259 cannot instantiate abstract class](https://cpppilot.com/errors/c2259?from=github) ·
[C2280 attempting to reference a deleted function](https://cpppilot.com/errors/c2280?from=github) ·
[C2440 cannot convert](https://cpppilot.com/errors/c2440?from=github) ·
[C2512 no appropriate default constructor available](https://cpppilot.com/errors/c2512?from=github) ·
[C2664 cannot convert argument](https://cpppilot.com/errors/c2664?from=github) ·
[C3861 identifier not found](https://cpppilot.com/errors/c3861?from=github)

Compiler warnings:
[C4244 conversion, possible loss of data](https://cpppilot.com/errors/c4244?from=github) ·
[C4267 conversion from size_t, possible loss of data](https://cpppilot.com/errors/c4267?from=github) ·
[C4430 missing type specifier](https://cpppilot.com/errors/c4430?from=github) ·
[C4996 function may be unsafe or deprecated](https://cpppilot.com/errors/c4996?from=github)

Linker errors:
[LNK1104 cannot open file](https://cpppilot.com/errors/lnk1104?from=github) ·
[LNK1112 module machine type conflicts with target machine type](https://cpppilot.com/errors/lnk1112?from=github) ·
[LNK1120 unresolved externals](https://cpppilot.com/errors/lnk1120?from=github) ·
[LNK1168 cannot open for writing](https://cpppilot.com/errors/lnk1168?from=github) ·
[LNK1181 cannot open input file](https://cpppilot.com/errors/lnk1181?from=github) ·
[LNK2001 unresolved external symbol](https://cpppilot.com/errors/lnk2001?from=github) ·
[LNK2005 already defined](https://cpppilot.com/errors/lnk2005?from=github) ·
[LNK2019 unresolved external symbol referenced in function](https://cpppilot.com/errors/lnk2019?from=github) ·
[LNK2026 module unsafe for SAFESEH image](https://cpppilot.com/errors/lnk2026?from=github) ·
[LNK2038 mismatch detected for RuntimeLibrary](https://cpppilot.com/errors/lnk2038?from=github) ·
[LNK4098 defaultlib conflicts with use of other libs](https://cpppilot.com/errors/lnk4098?from=github)

MSBuild errors:
[MSB3073 command exited with code](https://cpppilot.com/errors/msb3073?from=github) ·
[MSB6006 exited with code](https://cpppilot.com/errors/msb6006?from=github) ·
[MSB8020 build tools cannot be found](https://cpppilot.com/errors/msb8020?from=github) ·
[MSB8036 Windows SDK version was not found](https://cpppilot.com/errors/msb8036?from=github)

Guides:
[speed up C++ builds](https://cpppilot.com/guides/speed-up-cpp-builds?from=github) ·
[precompiled headers](https://cpppilot.com/guides/precompiled-headers?from=github) ·
[vcpkg in Visual Studio](https://cpppilot.com/guides/vcpkg-visual-studio?from=github) ·
[upgrade a C++ project](https://cpppilot.com/guides/upgrade-cpp-project?from=github) ·
[analyze a crash dump](https://cpppilot.com/guides/analyze-crash-dump?from=github)

## CppPilot Cloud (preview)

CppPilot Cloud runs Codex without an OpenAI account: the user signs in with an email
link, and the AI included in the CppPilot Cloud plan answers (a free plan, and a paid
Pro plan). CppPilot offers it when:

- no Codex CLI is installed (**Codex CLI Setup > Use CppPilot Cloud**);
- Codex is installed but not signed in to ChatGPT (**No** in the sign-in prompt);
- the user's own ChatGPT or Claude plan reports that its usage limit is reached. When
  the user accepts, CppPilot runs the same request again through CppPilot Cloud.

When no complete Codex CLI is installed, CppPilot asks before downloading the official
Codex CLI from OpenAI's GitHub releases (about 170 MB, into
`%LOCALAPPDATA%\CppPilot\codex\<version>`). The version and the SHA-256 of the
package are fixed in CppPilot (`CodexDownload.cs`): OpenAI's complete Codex package,
with its code-mode host, ripgrep, and sandbox helpers. A package that does not match is
rejected, extraction stays inside its folder, and no installer runs. A Codex the user installed stays preferred.

The account, plans, and the service are described in [server/README.md](server/README.md).
Settings: **AI CLI Settings > CppPilot Cloud** (sign in, upgrade or manage, account,
sign out).

## Release validation

Run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-Release.ps1`
to restore locked dependencies, build both the Visual Studio 2022+ and Visual
Studio 2019 VSIX packages, run the regression suite, and inspect both generated
packages. See [the release validation matrix](docs/RELEASE-VALIDATION.md) for the
coverage added by each release and the small set of Visual Studio smoke tests that cannot be
replaced by headless automation.

## MCP servers

CppPilot includes its own Visual Studio MCP server. No second extension or
manual server configuration is needed. **AI CLI Settings > MCP servers > Enable
the integrated Visual Studio MCP server** is enabled by default. The server starts
on the first AI operation and connects that operation to the Visual Studio
instance hosting CppPilot. Disable the checkbox to stop it and remove its
temporary connection files.

The integrated tools are `solution_info`, `project_list`, `project_settings`,
`document_active`, `document_text`, `errors_list`, `build_status`, `build_output`,
`code_outline`, `resolve_include`, `debugger_status`, `debugger_context`,
`debugger_evaluate`, `debugger_threads`, `debugger_modules`, `debugger_control`,
`breakpoints_list`, `breakpoint_add`, `breakpoint_remove`, `open_location`, and
`build_project`. `code_outline` lists the classes, functions,
and other elements of a file of the solution with their lines, as IntelliSense
reads them. `resolve_include` finds the file an `#include` names with the
including project's evaluated include directories, in the compiler's order.
`open_location` opens a file in the editor at a line and column so the agent can show
you code; it does not change files and refuses solution, project, and binary files. `document_active` reports
the active document, cursor, unsaved state, and selected text (up to 20000
characters). `document_text` reads an open document as the editor shows it,
including unsaved changes, 2000 lines at most per call; it never reads files that
are not open in Visual Studio. `project_settings` reads one C++ project in the
configuration the active solution configuration builds, as its property pages evaluate it:
include directories, preprocessor definitions, C and C++ standards, toolset, warnings,
runtime, precompiled header, and linked libraries, with property sheets and macros
resolved. Lists are limited to 200 entries. The debugger tools read bounded snapshots.
`debugger_threads` lists the threads of the paused program with the top of
their call stacks, and `debugger_modules` the loaded modules with their symbol
status. `debugger_control` continues, steps over, into, or out, or breaks into
the running program, after you approve it in CppPilot's permission UI; it never
starts or stops debugging. `debugger_evaluate` reads a value while the
debugger is paused, in the current frame or a caller's frame, with up to 50
members; it refuses expressions that could change the program, such as
assignments, increments, function calls, `new`, and `delete`, and restores your
current frame. `breakpoint_add` and `breakpoint_remove` set or remove a
breakpoint at a line, with an optional read-only condition, after you approve
the change in CppPilot's permission UI. `build_project`
requires an exact project unique name from `project_list`, asks for approval through
CppPilot's permission UI, and starts only that project in the active configuration.
Use `build_status` and `build_output` afterward to inspect progress and results.
There is no full-solution build tool. Approved project builds can build their
dependencies according to Visual Studio's normal behavior.

Folders opened without a solution (**File > Open > Folder**, for example CMake)
are supported only for reading. Visual Studio reports neither their targets nor
their build state to extensions, so `solution_info` and `build_status` describe the
folder workspace, `build_project` and **Build Solution and Check Errors** explain how
to build instead, and fixes need a manual rebuild. After **Build > Build All**,
`errors_list`, `build_output`, **Check Last Build Errors**, and **Fix with CppPilot**
work as with a solution.

MCP and guided correction share the Error List reader. MCP displays up to 200
entries of all severities; correction uses all error entries and deduplicates
identical occurrences within a project. Crash analysis and MCP also share the
debugger reader and formatting. Debugger snapshots are limited to 32000 characters
with an omission marker, and are discarded if execution resumes during collection.

The server uses Streamable HTTP with JSON responses on `127.0.0.1`, a randomly
assigned port, and a random bearer token per instance. It checks HTTP Host and
Origin headers, bounds requests, and stops when the package is disposed. Immutable
temporary JSON snapshots combine the integrated server with the optional file
below; they are removed when the server is disabled or Visual Studio shuts down
normally. Snapshots left by an abnormal process exit are deleted the next time
Visual Studio starts CppPilot; their old endpoint and token are never reused. The server
name `cpppilot_visualstudio` is reserved. Native CLI MCP configurations still apply.

For example, in CppPilot chat ask: "Use the Visual Studio MCP tools to list this
solution's projects and read its current errors. Do not build anything."

After building the test project in Release, run
`powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-IntegratedMcp.ps1`
for an optional compatibility check with the installed Codex client. It starts the
integrated HTTP server with a test backend and checks discovery of all nine tools,
without a model turn or Visual Studio build. IDE actions still require a smoke
test inside Visual Studio.

Under **Extensions > CppPilot > AI CLI Settings... > MCP servers**, select an
existing JSON file with an `mcpServers` object. The file is shared by Codex and
Claude Code and is validated before saving and read again for each operation.
CppPilot stores only its path in local preferences. Clear the field to stop
passing this extra configuration; the CLI's own MCP configuration still applies.
Start with [the example file](docs/mcp.example.json) for OpenAI documentation.
Servers with the same name are overridden for the CppPilot process, without editing
the provider's configuration files.

```json
{
  "mcpServers": {
    "documentation": {
      "type": "http",
      "url": "https://developers.openai.com/mcp"
    },
    "localTools": {
      "type": "stdio",
      "command": "C:\\Tools\\my-mcp-server.exe",
      "args": ["--stdio"],
      "env": { "LOG_LEVEL": "error" }
    }
  }
}
```

Supported fields are `command`, `args`, and `env` for STDIO, or `type: "http"`,
`url`, and `headers` for Streamable HTTP. STDIO's `type` can be omitted. Server names
use letters, digits, underscores, and hyphens (1–64 characters). Unsupported fields,
duplicate keys, and files larger than 64 KB are rejected. Large configurations may
also exceed the Windows command-line limit for Codex; use native CLI configuration
in that case. The selected file remains user-owned and is not deleted by
**Clear local data**.

Codex receives TOML overrides via `-c`; Claude receives the file via `--mcp-config`.
The provider manages discovery, connections, and tool permissions. CppPilot does
not automatically approve external MCP tools: when Codex or Claude asks before
calling one, CppPilot shows the request in its permission bar, with the server,
tool, and arguments. Only the integrated `cpppilot_visualstudio` tools are
pre-approved, because `build_project` is approved in Visual Studio. The CLI's filesystem sandbox does not imply
that an external MCP server is read-only. Configure server permissions for the
operations you intend to allow. OAuth setup stays in the provider CLI. Other Codex MCP
requests for interactive forms or URLs are declined with a setup message; CppPilot
does not yet provide a form editor or OAuth browser flow for MCP.

See the official [Codex MCP documentation](https://developers.openai.com/codex/mcp)
and [Claude CLI reference](https://code.claude.com/docs/en/cli-reference).

## Interface languages

CppPilot follows the interface language configured in Visual Studio. The
extension UI is available in English, French, German, Italian, and Spanish. If
Visual Studio uses another language, CppPilot remains in English. Changing the
Visual Studio language takes effect the next time the extension package loads.
Under **AI CLI Settings**, **Interface language** can override this behavior with
one of the five supported languages. **Automatic (Visual Studio)** remains the
default. Restart Visual Studio after changing this setting.

## CppPilot Home

Run **Extensions > CppPilot > Home** to open a themed starting page. Home shows
the active solution, current Git branch, and the selected AI CLI's readiness
without displaying account details or the configured executable path. With Codex,
Home also shows the remaining Codex usage limits; Claude Code usage remains
managed by Claude Code. Home provides direct shortcuts to check the latest build,
review current or branch changes, open the AI chat, and build the selected C++
project.

Home is offered once for each installed CppPilot version when the package first
loads with a solution open and Visual Studio is not debugging. It remains
available from the Extensions menu afterward. If Visual Studio restores an open
CppPilot tool window after a restart, that window returns to Home and refreshes
the current solution context instead of showing an empty previous-operation view.
**Clear local data** resets the
local Home display state.

## Chat history

AI chat conversations are persisted per user in
`%LocalAppData%\CppPilot\chat-history.json`. The chat history selector shows
conversations for the current workspace at the top of the chat, ordered by recent
activity, and stays visible above the scrolling transcript together with **Home**,
**New chat**, and **Delete**. Chat works for solutions outside Git; Git context is
used when available. Selecting a conversation restores its displayed messages and
resumes its session with the provider that started it, so a Codex conversation is
never resumed through Claude and vice versa. **New Chat** starts a separate thread, while **Delete** removes the selected
entry after confirmation. CppPilot keeps at most 50 conversations. For attached
image, text, and code files, only their original local paths are stored. Images pasted as bitmap
content are copied to `%LocalAppData%\CppPilot\chat-images` and removed after they
are no longer referenced by a saved conversation.

Use **Clear local data** in the CppPilot tool window to delete every saved
conversation, pasted image, preference, and CppPilot diagnostic log after confirmation.

Conversation titles update immediately from the first user message. Chat messages
use distinct user and AI blocks for easier scanning. Press **Enter** to send and
**Shift+Enter** to insert a new line. Images and text, code, configuration, or log
files can be selected with **Attach files**, dragged from File Explorer or Solution
Explorer anywhere onto the chat, or pasted from the clipboard with **Ctrl+V**,
**Shift+Insert**, or the **Paste** context menu. Pasting also supports bitmap content
such as screenshots; when the clipboard holds text together with a picture of it, as
Office copies do, the text is pasted. Text attachments are limited to 512 KB each, 1 MB in total,
and 10 files per message; binary files are rejected. The transcript automatically follows the latest
message. Closing the tool window does not end the conversation; use
**Extensions > CppPilot > AI Chat...** to reopen it, including while the AI CLI
is still working. The composer uses a full-width editor with compact attachment and
conversation actions; primary actions use a consistent Visual Studio-friendly
button style.

With Codex, chat uses the `workspace-write` sandbox with the `on-request`
approval policy. Explicit CppPilot actions proceed without an additional
workspace-access dialog, while access beyond the workspace boundary can still
require approval. With Claude, chat may edit files and run commands; requests
that need approval are shown in Visual Studio as described under
[Permissions](#permissions).
Exploratory commands that return a non-zero exit code are summarized once as an
inconclusive check while the AI CLI continues; only a failed operation is shown
as an error.
Progress messages include concise filenames, command summaries, paths, searches,
and activity types when the CLI provides structured details, without displaying the
submitted prompt. Detailed activities are capped per turn to keep the transcript
readable.

## Crash analysis

When Visual Studio enters break mode in an active C++ source file because of a
thrown or unhandled exception,
a breakpoint, or a native debug break such as `__debugbreak()`, CppPilot displays
a non-modal InfoBar at the top of Visual Studio, with an **Analyze Crash** action
and a close button. The action captures the active source
location, up to 12 call-stack frames, 20 arguments, and 40 local variables from
the current frame. Names, types, and values are truncated before being sent to
the AI CLI. The complete snapshot is also limited to 32000 characters, with an
omission marker when necessary. Step operations and manual debugger pauses do not
trigger the notification.
Breakpoints explicitly configured by the developer in Visual Studio do not
trigger crash analysis.

Crash analysis is read-only: the AI CLI explains the likely root cause and suggests a
minimal fix without modifying files. Locations returned in the analysis remain
clickable in the CppPilot result window. After a successful analysis, **Fix Crash**
asks for confirmation and lets the AI CLI apply a minimal workspace-scoped correction
using both the debugger snapshot and the analysis. CppPilot does not resume the
debugger or run a build afterward; the developer rebuilds and restarts the affected
target to verify the correction.

### Crash dumps

**Extensions > CppPilot > Analyze Crash Dump...** asks for a dump file (`.dmp`,
`.mdmp`, or `.hdmp`) and the folders that contain the `.pdb` files of the program and
its DLLs, one per line. CppPilot adds these folders in front of the debugger symbol
path, opens the dump in the native debugger, waits until Visual Studio stops on the
recorded exception, and runs the same crash analysis from the dump's call stack,
arguments, and local variables. The symbol path is restored when debugging stops,
including the enabled state of each existing entry, and the folders are offered
again next time. The integrated MCP debugger tools also work on the open dump. Stop
any debugging session before analyzing a dump.

For automation, the command accepts `dump|folder;folder` as an argument, for example
`Extensions.CppPilot.AnalyzeCrashDump "C:\dumps\app.dmp|C:\build\bin"`.

CppPilot can analyze a manual project or library build without starting another
build:

1. build the desired C++ project or library in Visual Studio;
2. run **Extensions > CppPilot > Build & Check > Check Last Build Errors**;
3. CppPilot reads the latest section of **Output > Build** without building;
4. read the explanation in the non-modal **CppPilot Build Check** tool window.

Use **Extensions > CppPilot > Build & Check > Build Solution and Check Errors**
when CppPilot should
build the entire solution first. If a build is already running, CppPilot waits for
it instead of starting another one.

Use **Extensions > CppPilot > Build & Check > Build Selected Project and Check
Errors** after
selecting a project in Solution Explorer to build only that project. CppPilot
remembers its solution, unique project name, configuration, and platform, so a fix
is verified by rebuilding the same target rather than the entire solution.
If the solution, configuration, or platform changes before verification, CppPilot
refuses the rebuild and asks you to restore the original context. Guided build
correction and the integrated MCP tools use the same build service for launching,
waiting, cancellation, status, and reading the Build output pane. MCP project
builds still require approval; the build service does not grant permissions.

Every error-checking build automatically falls through to warning analysis when no
MSVC errors are found. The same transition happens after CppPilot rebuilds a target
to verify an error fix. A clean result is shown only when the latest Build output
contains neither errors nor supported warnings.

CppPilot keeps MSVC errors (`Cxxxx`, `LNKxxxx`, and `MSBxxxx`) with a few context
lines, then asks the AI CLI to identify the root error and suggest a fix.
The tool window streams structured AI CLI output while it works and replaces that
live log with the final explanation or fix summary when the operation completes.
The activity log is intentionally compact: prompts, diagnostics, complete
commands, command output, detailed reasoning, and intermediate model messages are
not displayed. CppPilot shows short high-level updates such as planning, reading
relevant code, examining Git changes, running targeted validation, applying
changes, and preparing the result, plus useful errors. It can also show up to
three short, single-line contextual summaries emitted by the AI CLI for the
current operation.

Navigable MSVC locations are inserted directly into the matching points of the
AI summary. Select a linked `file (line,column)` reference to open the source at
that position. Diagnostics not mentioned in the summary are appended as clickable
bullets, while linker errors without a source location remain text-only.

## Project and solution analysis

**Extensions > CppPilot > Project & Solution** checks how a solution and its C++
projects are configured. The same commands are under **CppPilot** in the Solution
Explorer context menu of the solution and of a project.

- **Analyze Solution** checks the whole solution: solution configurations that skip
  a project or build another configuration of it (Release building Debug), static
  libraries linked with a different runtime library (LNK2038), projects with
  different toolsets, character sets, C++ standards, or Windows SDKs, two projects
  writing the same output file or sharing an intermediate directory, references
  to projects outside the solution, and the project checks below for every project.
- **Analyze Selected Project** checks one project: list settings such as
  `AdditionalIncludeDirectories` that drop inherited values because they do not end
  with `%(AdditionalIncludeDirectories)`, `IncludePath` or `LibraryPath` replacing
  the Visual Studio directories, absolute paths, files compiled with their own
  runtime library or standard, Release builds with the debug runtime or `_DEBUG`,
  precompiled headers used but never created, settings that differ between
  configurations, and low warning levels. Solution findings that concern the
  project are included.
- **Build Performance and Modernization** looks for settings that slow the build
  down (no `/MP`, no precompiled header in a large project, whole program
  optimization or no incremental linking in Debug, unoptimized Release) and
  outdated ones (toolsets older than v142, Windows 8.1 SDK, C++14, conformance mode
  off, `/Gm`, multi-byte character set). From the Solution Explorer context menu it
  checks the selected projects; otherwise the whole solution.

CppPilot reads the `.sln` or `.slnx` file and the `.vcxproj` files, together with
the values Visual Studio evaluates for every configuration, so settings inherited
from property sheets count. These deterministic checks give each candidate its
file and line; the selected AI CLI then verifies them against the files, drops
intentional ones, explains the others, and may add what the checks missed. Results
are review findings: open their location, and use **Fix review findings** to let
the AI CLI correct the project files. The analysis itself never changes a file.

`tests/manual/ProjectAnalysis` is a solution with deliberate defects for trying the
commands.

## Visual Studio Error List

Click **Fix with CppPilot** directly in the Visual Studio **Error List** toolbar.
CppPilot opens a page containing the current errors with a dedicated **Fix**
button beside each one, so no prior Error List selection is required. The command
is also available from the Error List context menu, but is intentionally omitted
from the Extensions menu. After you choose an error, CppPilot captures its
description and source location together with the owning project and active build
configuration, then immediately asks the AI CLI to apply a minimal scoped correction.

The same error page is used after **Build Solution and Check Errors**, **Build
Selected Project and Check Errors**, and **Check Last Build Errors**. Every route
offers both a scoped **Fix** button on each error and **Fix all errors** for the
complete set. **Open location** jumps to diagnostics backed by a source or build
file. Duplicate Build/IntelliSense entries are collapsed, and the first diagnostic
in each file is used internally to form independent fix batches without adding
root or secondary labels to the interface. Error cards display the owning project name
rather than its `.vcxproj` path. The page also states whether verification will
rebuild the solution, one project, or several projects.

After a fix, CppPilot automatically rebuilds when the owning project or original
build scope is known. **Fix all errors** requires confirmation and rebuilds every
affected C++ project when the errors span multiple projects. The global action is
progressive: each pass fixes up to eight independent errors, taking the first error
from each source or build file, then rebuilds and recalculates the next batch. It
runs for at most eight passes and stops early when the diagnostics no longer change.
The confirmation presents **Fix all errors** as the primary action while keeping
**Cancel** as the safe Enter/Escape keyboard default.
CppPilot waits for Visual Studio's Error List to stabilize, then marks each row as
ready, correcting, verifying, resolved, still present, new, or not verified.
Resolved rows remain visible in the result without changing the whole card color.
Use **Rebuild again** when errors remain or an attempted fix made no useful change.
The entire operation page owns the vertical scrollbar, which remains usable while
a fix is running; the error list does not introduce a disabled nested scrollbar.
A dedicated right gutter keeps card and panel borders clear of Visual Studio's
overlay scrollbar.
On build-error pages, the actionable error cards are placed before the detailed
AI analysis so row fixes remain available without scrolling through the report.

Before starting a row fix or **Fix all errors**, CppPilot verifies that the Error
List, active build configuration, and source-file timestamps still match the page.
If that context changed, the page is refreshed and the user must review the current
diagnostics before starting a correction.

When Visual Studio can identify the owning C++ project for a row-level fix,
CppPilot rebuilds only that project and reports whether the selected diagnostic
remains. Other diagnostics do not expand the requested fix scope. Project-system
errors such as `MSB3073` are supported through their `.targets`, `.props`, solution,
or project location.

## Build warnings

Run **Extensions > CppPilot > Build & Check > Check Last Build Warnings** to list
supported MSVC warnings from the latest Build output without starting another
build. The page works like the build-error page: one card per warning with its
project, status, **Open location**, and **Fix**, plus **Fix all warnings**.

The AI CLI applies a minimal correction with file edits enabled. The warning
prompt explicitly forbids global `/wd` options, `#pragma warning(disable)`, and
casts whose only purpose is to silence the diagnostic. CppPilot then rebuilds the
warning's project and shows its duration and latest Build output line. A warning
counts as resolved only when its file changed and the warning no longer appears.

## AI Chat

Run **Extensions > CppPilot > AI Chat...** for free-form development work.
CppPilot opens a persistent conversation backed by a Codex app-server thread
that is resumed for each message, or by a Claude Code session resumed with
`--resume`. The AI CLI can inspect the repository, run commands, and modify
files; with Codex this happens inside its `workspace-write` sandbox. Use
**New Chat** to discard the current conversation context and start another
session. Use **Attach files** to send PNG, JPEG, WebP, GIF, or BMP images, or to
include the contents of text, code, configuration, and log files with the next
message. Attachments also work on resumed sessions. Codex CLI provides native
image input; with Claude, CppPilot grants access to the attachment folders so
Claude can open the images. CppPilot adds text-file contents to the prompt sent
through standard input. When you scroll up in a long conversation, the arrow
button at the bottom right brings you back to the latest message.

Every finished result (build error and warning explanations, reviews, crash and
dump analyses, project analyses, fix summaries, and errors) offers **Continue in
chat**. It opens a new conversation that starts with the result and keeps its
title; the first message you send gives the result to the AI CLI, which can also
read the code and use the Visual Studio tools for details the result leaves out.

After a chat turn or fix action changes repository files, CppPilot offers
**Review AI changes**. Files that were clean before the action are reviewed as
an isolated patch. If the AI CLI also touched files that already had local
changes, CppPilot identifies those files as mixed and excludes them from the
isolated review so user work is not attributed to the AI.
Use **Undo AI changes** to restore the isolated files. CppPilot first verifies
that none of them changed again, never touches mixed files, and moves new files
to a recoverable backup under the local CppPilot data directory instead of
deleting them permanently.

## Explain selected code

Right-click selected code in a C/C++ editor and choose **Explain with CppPilot**
at the top of the context menu. Without a selection, CppPilot uses the line under
the caret.

CppPilot starts a new AI Chat conversation for the workspace and immediately asks
the selected AI CLI to explain the code: what it does, how it fits with the
surrounding code it may read in the repository, and any bugs, undefined
behavior, or risky constructs. The request names the file and lines, forbids
file changes, and asks for an answer in the interface language. The
conversation shows only a short message, such as "Explain src/widget.cpp, lines
12-15", followed by the code, and uses that message as its title in the chat
history. You can then continue the conversation with your own questions.

So that explanations do not crowd out other conversations, the chat history
keeps only the five most recent explanations you did not continue. An
explanation you continued with your own questions is kept like any other
conversation.

A selection is limited to 400 lines and 40,000 characters; CppPilot asks you to
select less instead of truncating the code.

## Git review

Run **Extensions > CppPilot > Review > Review Entire Current File** to audit the
saved active file as a whole. The AI CLI may inspect related repository context, but
the complete review response is displayed without post-filtering. This mode
can report pre-existing correctness, safety, lifetime, concurrency, resource,
portability, API-contract, and MSVC build issues.

Run **Extensions > CppPilot > Review > Review Changes in Current File** to review
only the active file's staged, unstaged, or untracked Git changes. The AI CLI may read
the complete file and related code for context. CppPilot displays the complete
review response without removing findings by source location.

Run **Extensions > CppPilot > Review > Review Current Changes** to review staged,
unstaged, and untracked changes in the current Git repository. The same review is
available from **Review with CppPilot** in Visual Studio's Git Changes commit area.
The adjacent **Generate commit message** button drafts a message in the commit
field without committing. It describes staged changes when present; otherwise
it describes current tracked and untracked changes. You can edit the result
before committing, or click the button again while it is running to cancel.

Run **Extensions > CppPilot > Review > Review Branch Changes** to review the
current branch against its detected base branch. CppPilot checks, in order:

1. the repository-specific `cpppilot.baseBranch` Git setting;
2. a tag pointing exactly to the branch point shared with the tracked remote's
   default branch, unless a closer unambiguous branch exists on the current
   branch's first-parent history;
3. all local and remote branches in the Git graph, selecting the branch whose
   merge base is closest to `HEAD`;
4. when candidates share the same branch point, the tracked remote's default
   branch is preferred, then an ancestor branch, then a local branch over its
   remote counterpart.

Git does not record which branch another branch was created from, so this is a
topological heuristic. It supports stacked branches and avoids automatically
falling back to `master` when an intermediate parent branch is present.
If the remote has no `HEAD` reference, CppPilot uses its sole remote branch when
there is exactly one; with several remote branches it asks you to choose a base.
If the current branch has already been merged into the default branch, CppPilot
looks for a tag at their earlier first-parent fork. A later merge can make a
tagged fork and another branch equally plausible. In these uncertain cases,
CppPilot opens a dialog with the candidate branches and tags. You can select a
candidate or enter another Git reference. Git validates the choice before the
review starts, and the choice applies only to that review.
When the current branch starts at the exact tip of a local branch that tracks
an advanced remote counterpart, CppPilot uses that tracked remote as the base.
The review window displays both resolved names as
`Current: <branch> | Parent: <branch>`.

Override an incorrect detection with:

```text
git config cpppilot.baseBranch <branch>
```

Current-change reviews ask the AI CLI to review the repository's staged,
unstaged, and untracked changes in a read-only session.
For branch reviews, CppPilot generates a zero-context `<base>...HEAD` patch and
includes it in the review instructions. The AI CLI may inspect related files,
declarations, and call sites to understand the change, but every final finding
must be caused by that patch. CppPilot does not post-filter branch-review
findings by their displayed source location, so the AI CLI may point to an affected
unchanged line when it better explains the defect.
Reviews run in read-only mode, and file-and-line references are clickable.

CppPilot does not post-filter findings returned by any review mode. Review scope
is controlled by the instructions sent to the AI CLI rather than by removing parts of
its response afterward.

The tool-window tab reflects the active feature: **CppPilot Review**,
**CppPilot Chat**, **CppPilot Crash Analysis**, or **CppPilot Build Check**.

When validated review findings are present, the result window displays
**Fix Review Findings**. After confirmation, the AI CLI applies only the corrections
required by the displayed findings, with file edits enabled. CppPilot does not
run a build afterward; run the same review again to verify the updated diff.

CppPilot intentionally reads only the **Build** output pane. It does not inspect or
explain IntelliSense diagnostics.

When build errors are found, the result window displays a **Fix Build Errors**
button below the explanation. After explicit confirmation, the AI CLI can modify files
inside the solution workspace (with Codex, in a `workspace-write` sandbox). After a
CppPilot-initiated solution build, CppPilot rebuilds the solution and hides the
button when no MSVC build errors remain. If errors remain, the button stays
available for another attempt.

For a manually initiated project or library build, CppPilot applies the requested
fix but does not build the whole solution afterward. Rebuild the same target
manually, then run **Check Last Build Errors** again.

## Requirements

- Visual Studio 2019, or Visual Studio 2022 or later, with MSVC C++ x64/x86
  build tools;
- either Codex CLI (authenticated with `codex login`) or Claude Code CLI
  (authenticated through `claude`);
- `codex.exe`, `claude.exe`, or `claude.cmd` available in `PATH`.

CppPilot checks the CLI features it uses at runtime rather than requiring an
undocumented minimum version. For Codex, that is the app-server WebSocket
transport (`codex app-server --listen`); if Codex later rejects a request as an
unknown method or parameter, CppPilot reports that the installed version is too
old. For Claude, it is the set of features listed below. In both cases, update
the selected CLI and retry.

CppPilot is distributed as two separate packages:

- `CppPilot.vsix` targets 64-bit Visual Studio 2022 and later;
- `CppPilot.VS2019.vsix` targets 32-bit Visual Studio 2019 versions 16.x.

Both packages share the same feature code. Their VSIX identities are deliberately
different so each version can be published and updated independently.

## AI CLI settings

**Extensions > CppPilot > AI CLI Settings...** selects the provider (Codex or
Claude), shows the selected installation's path, source, version, and sign-in
status, and lets you test, rescan, or change it. The same dialog holds the model
choice, the interface language, the crash-notification setting, and the
remembered permissions. Codex and Claude model choices are stored separately, so
switching providers restores each one's last model.

When only one supported CLI is installed, CppPilot selects it automatically. Once
you have chosen a provider, CppPilot keeps that choice even if the CLI is
temporarily unavailable.

### Codex CLI

CppPilot searches for Codex in `CPPPILOT_CODEX_PATH`, the process/user/machine
`PATH`, the native Windows installer, WinGet and npm locations, and the official
OpenAI extension bundles installed in VS Code, VS Code Insiders, or Cursor. Invalid
saved paths are ignored, and a complete installation is preferred automatically.
The settings dialog also reports sandbox-helper availability. You can choose a
model advertised by the signed-in Codex account or enter an exact model ID; the
choice applies to every CppPilot operation, including resumed chats. Select
**Codex default** to follow the normal local Codex configuration again.
Fix and review actions require a complete Windows Codex bundle containing
`codex-windows-sandbox-setup.exe`; CppPilot selects such a bundle and prepends its
directory to the child process `PATH`.

### Claude Code CLI

CppPilot searches for `claude.exe` or `claude.cmd` in `CPPPILOT_CLAUDE_PATH`,
`PATH`, the native Windows and WinGet installation locations, and the per-user npm
executable directory. Select **Claude default** to use Claude Code's own model
configuration, or enter a model ID. Authentication and usage limits remain
managed by Claude Code.

Before sending a request, CppPilot checks that Claude supports the
non-interactive print mode, streamed JSON, session resume, model selection,
permission modes, and tool allow/deny lists used by the integration. Read-only
operations deny file-editing tools and only pre-authorize read tools plus
read-only Git inspection commands (`git diff`, `git status`, `git ls-files`).
Fix and chat operations request any other command or edit through CppPilot's
approval UI.

### Permissions

When a Claude or Codex operation needs a command, file change, or additional
permission, CppPilot displays the request in a non-modal Visual Studio InfoBar,
with the complete details available in a separate window. You can allow it once,
for the current operation, or remember it for the current repository or working
folder. Depending on the request, a remembered approval covers one safe
executable, a group of safe inspection commands, file edits inside the current
project, or only that exact request. Approvals are kept separate per provider and
project, and no raw command text is stored. Review and revoke remembered
approvals in **AI CLI Settings**. Denying or cancelling a request fails closed.

## Development

Open `CppPilot.sln`, select `CppPilot` as the startup project, then start debugging.
Visual Studio opens an experimental instance in which the command is available.

The Visual Studio 2022+ package can be built with:

```text
dotnet build src\CppPilot\CppPilot.csproj -c Release
```

The Visual Studio 2019 package uses SDK 16.x packaging tasks and must be built
with full-framework MSBuild from a current Visual Studio installation rather
than `dotnet build`:

```text
MSBuild.exe src\CppPilot.VS2019\CppPilot.VS2019.csproj /t:Build /p:Configuration=Release
```

Every operation goes through the selected CLI's interactive approval protocol, so
command and file-change requests reach Visual Studio:

- with Codex, CppPilot starts `codex app-server --listen ws://127.0.0.1:<port>`
  and opens an ephemeral thread (`approvalPolicy: on-request`) in the `read-only`
  sandbox for checks, explanations, crash analysis, reviews, and commit messages,
  or in the `workspace-write` sandbox for fixes. Chat threads use
  `workspace-write`, persist, and are resumed with `thread/resume`;
- with Claude, CppPilot runs
  `claude -p --input-format stream-json --output-format stream-json --permission-prompt-tool stdio --permission-mode manual`
  with read tools and read-only Git commands pre-authorized. Read-only operations
  add `--disallowedTools Edit Write NotebookEdit`; every operation except chat adds
  `--no-session-persistence`, and chat resumes with `--resume`.

The request that each operation sends to each CLI is recorded in
`tests/CppPilot.Tests/Golden/agent-cli-requests.txt` and checked by the
regression suite against recording stand-ins for both CLIs. After an
intentional change, run the suite with `CPPPILOT_UPDATE_GOLDEN=1` and review the
diff of that file.

## Privacy

CppPilot has no telemetry: it sends nothing to its publisher. A user signed in
to CppPilot Cloud talks to the service, which also counts, as anonymous daily
totals, whether the Codex download was offered, declined, completed, or failed,
and records the name of each action run with CppPilot Cloud (for example
`fix-build` or `chat`) with the account, never its content.

CppPilot starts the locally installed AI CLI under the user's own authentication
and configuration. Prompts, build diagnostics, Git changes, source context,
debugger variables, call stacks, and explicitly attached images or files may
therefore be transmitted by Codex CLI to OpenAI, or by Claude Code to Anthropic,
to perform the requested operation.

Conversation history, pasted chat images, local preferences, and diagnostic logs are stored locally
under `%LocalAppData%\CppPilot`. **Copy diagnostics** copies environment details
and recent CppPilot log entries to the clipboard; nothing is uploaded
automatically. **Send feedback** only opens a Google Form in the default browser.
Information is submitted to the form only when the user chooses to submit it.

To report a bug, use **Send feedback** or see [SUPPORT.md](SUPPORT.md).
Current limitations are listed in [KNOWN_ISSUES.md](KNOWN_ISSUES.md), and the
manual release matrix is in [docs/SMOKE_TESTS.md](docs/SMOKE_TESTS.md).

Do not include credentials, secrets, confidential source code, or other sensitive
information in feedback. See [PRIVACY.md](PRIVACY.md) for the complete notice.

## License

CppPilot is available under the [MIT License](LICENSE). Third-party components
redistributed in the VSIX are documented in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Development requirements

Building CppPilot itself requires the Visual Studio extension development
workload and the .NET Framework 4.7.2 targeting pack.
