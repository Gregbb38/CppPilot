# Changelog

All notable changes to CppPilot are documented here.

## 1.14.3 - 2026-12-24

- Fix Codex questions in the chat: since Codex CLI 0.180, which comes with the
  current Codex extension for VS Code, Codex asks its questions without
  waiting for the answer. CppPilot did not recognise them, so the questions
  never appeared and the chat looked busy until the request was cancelled.
  The questions now appear above the chat input again, and your answers, or
  Skip, go back to Codex in the same turn. Older Codex versions still work.
- Show errors even when the CppPilot window is behind another tab: after a
  debugging session, for example, a refused crash dump or a missing symbol
  folder was reported in a window you could not see. CppPilot now brings its
  window to the front before it shows the error.

## 1.14.2 - 2026-12-23

- Show that the AI is working in the chat: while Codex or Claude answers, a
  banner above the action bar reads, for example, "Codex is working… 1:23"
  over a moving bar, with the time elapsed since the message was sent. It
  stays in view wherever the conversation is scrolled, and steps aside while
  a question waits for your answer. Before, the only sign was a thin bar at
  the top of the conversation, which scrolled out of view.

## 1.14.1 - 2026-12-09

- Fix a Visual Studio 18 crash when the mouse moved over a CppPilot result,
  for example a review: WPF could end Visual Studio while looking for the
  text under the mouse. Results and the chat no longer look for it: their
  text can no longer be selected with the mouse or the keyboard, and the
  **Copy** button copies the whole result or conversation. Links still open
  their file or page. Screen readers no longer trigger that search either:
  reading under the mouse gives the paragraph or link under it, and they move
  through results by paragraph instead of by line.
- Add **Report a problem...** to More actions and to Home. Its page shows the
  CppPilot, Visual Studio, Windows and AI CLI versions, and opens either a new
  issue in the GitHub repository or an email to contact@cpppilot.com with
  them filled in. CppPilot copies its diagnostics to the clipboard so they can
  be reviewed before they are pasted into the report.

## 1.14.0 - 2026-12-06

- Offer **Fix with CppPilot** in the light bulb (Ctrl+.) on the lines of the
  warnings of the latest build, not only of its errors. CppPilot fixes the
  warning and rebuilds its project to verify it, as the Fix button of a
  warning card does.
- Warn once per period when 80 % of the CppPilot Cloud allowance is used; on
  the free plan, CppPilot offers to open the account page to upgrade to Pro.
- Explain a used-up CppPilot Cloud allowance in the CppPilot language, with
  its renewal date, instead of Codex's raw "402 Payment Required" error. The
  allowance is checked before Codex starts, so the message appears at once
  instead of after about forty seconds of retries; on the free plan, CppPilot
  offers to open the account page to upgrade to Pro.
- Tell CppPilot Cloud the name of each action it runs (for example
  `fix-build` or `chat`), never its content, to see which features are used.
- Use the newest complete Codex CLI installed, for example the one of the VS
  Code extension, instead of the first one found. A Codex chosen in AI CLI
  Settings stays in use.
- Explain a model Codex refuses, for example one a newer Codex set in
  `config.toml`, instead of showing its raw error. CppPilot offers to download
  the latest Codex it supports, or else to choose another model. A model
  Claude Code refuses is explained the same way, with the offer to choose
  another model.
- The Codex CLI that CppPilot downloads is now version 0.174.0.
- Add **Select an installed CLI...** to the Home card shown when no Codex or
  Claude CLI is found: it accepts codex.exe or claude.exe from any folder,
  checks it, and makes CppPilot use it.
- When Claude is the chosen provider but Claude CLI is missing, offer the same
  choices as for a missing Codex, CppPilot Cloud first, instead of a Yes/No
  message. Choosing CppPilot Cloud runs the action again through it; the chat
  keeps the installation guide and the choice of a claude.exe.
- Offer CppPilot Cloud only for a used-up ChatGPT or Claude plan, no longer for
  a rate limit, which only asks to slow down for a few seconds.

## 1.13.6 - 2026-11-30

- Check the CppPilot Cloud plan again when Cloud is chosen during a chat turn,
  so a plan without the chat shows the usual message instead of a raw error.
- Show "You" and the "Codex model", "Claude model" and "Starting Codex" or
  "Starting Claude" lines of the chat in the CppPilot language.
- Keep the chat on its latest message when the CppPilot window is resized,
  unless the reader had scrolled up.
- Show a disabled Send button like the other disabled buttons, so its text
  stays readable in the Visual Studio 2019 Dark theme.
- Open Home at its top after a chat, without the chat's scroll-to-latest
  button, and open AI CLI Settings at their top instead of at the position
  Home was scrolled to.
- Show the persistent permissions list of AI CLI Settings in the Visual Studio
  theme colors instead of white.
- Say in the Marketplace description that the CppPilot Cloud Free and Pro
  plans include the AI chat, and refresh the Marketplace screenshots.
- Take the Marketplace screenshots without the CppPilot Cloud account e-mail
  and without the light band Visual Studio 2026 draws over a floating window.

## 1.13.5 - 2026-11-27

- Offer **Fix with CppPilot** in the editor's light bulb (Ctrl+.) on a C or
  C++ line with an error of the latest build: CppPilot fixes that error and
  rebuilds its project to verify it, as from the Error List. IntelliSense
  errors are not offered.
- Refresh Home with clearer action cards, vector icons, consistent spacing,
  and settings that fit narrow Visual Studio tool windows.
- Show Codex and Claude tool activity as compact, collapsible cards with
  localized action summaries, provider names, and relevant file names.
  Expand a card to inspect and copy its command or tool details.
- Improve button hover and keyboard focus feedback in light and dark themes.
- Preserve complete C++ file extensions in activity summaries and keep older
  activity cards within the transcript memory budget.
- Add regression coverage for provider actions, translations, accessibility,
  expanding and collapsing cards, conversation order, and activity eviction.
- Clarify the Marketplace description of personal provider accounts and
  optional CppPilot Cloud plans.

## 1.13.4 - 2026-11-09

- Links from Visual Studio and from the extension's details to cpppilot.com say
  where they come from (`?from=vs`, `?from=listing`), so the site can count
  visits by origin as anonymous daily totals. CppPilot itself still sends
  nothing.

## 1.13.3 - 2026-11-02

- A link to a line the file no longer has opens the file at its last line
  instead of failing with "Paramètre incorrect" (E_INVALIDARG). A link that
  cannot be opened is reported in the status bar and keeps the conversation.

## 1.13.2 - 2026-11-02

- Links of AI answers open their file when the AI names it alone or by part of
  its path, as Visual Studio finds it in the solution or in the workspace. A
  link to a missing file is reported in the status bar and no longer replaces
  the conversation with an error.

## 1.13.1 - 2026-11-02

1.13.0 was not published: 1.13.1 includes its changes.

- The extension's Marketplace page links to cpppilot.com, its getting started
  guide, and its guides to common MSVC errors, and has more search tags.

## 1.13.0 - 2026-10-30

- Add `debugger_evaluate` to the integrated Visual Studio MCP server: while the
  debugger is paused, Codex and Claude read a variable, a member, an array
  element, or a comparison, in the current frame or a caller's frame, with its
  members. Expressions that could change the program (assignments,
  increments, function calls, `new`, `delete`) are refused, and the user's
  current frame is restored.
- Add `breakpoints_list`, `breakpoint_add`, and `breakpoint_remove`: the AI
  lists the breakpoints, and sets or removes one, with an optional read-only
  condition, after the user approves it in Visual Studio.
- Add `code_outline`: the namespaces, classes, structs, enums, functions, and
  variables of a file of the solution, with their lines, from Visual Studio's
  code model.
- Add `resolve_include`: the file an `#include` names, searched as the
  compiler does for the including file's project and the active
  configuration, with the directories searched in order.
- Add `debugger_control`: after the user approves it in Visual Studio, the AI
  continues, steps over, into, or out of the paused program, or breaks into the
  running one, then gets the new location. It never starts or stops debugging.
- Add `debugger_threads` and `debugger_modules`: the threads of the paused
  program with the top of their call stacks, for hangs and deadlocks, and the
  loaded modules with whether their symbols are loaded and the debugger's
  symbol message.

## 1.12.4 - 2026-10-28

1.12.1 to 1.12.3 were not published: 1.12.4 includes their changes.

- Write in AI Chat while the AI works: the input stays open, and a message sent
  during a request joins it. Codex takes it in its running turn; Claude takes
  it at its next step, or answers it right after when it was already writing
  its reply. A message that comes after the request ended starts the next one.
- Answer in AI Chat the questions Codex and Claude ask while they work. The
  questions appear above the chat input with their options and a free answer;
  **Send answers** returns the answers to the AI, which goes on with them, and
  **Skip** lets it continue with its own judgment. Codex's questions used to
  fail the turn, and Claude's were shown as a permission and never answered.
  Outside the chat, the AI is told to continue without an answer.
- Find a Claude Code CLI installed while Visual Studio is open, wherever the
  user or machine PATH points, and start Claude with that PATH, so that a
  `claude.cmd` installed with npm finds a Node.js installed since then. Until
  now, such a Claude was only found after restarting Visual Studio.

## 1.12.0 - 2026-10-28

- Add CppPilot Cloud (preview), for developers without a Codex or Claude
  account: sign in with an email address, and CppPilot runs the official Codex
  CLI through CppPilot Cloud, which provides the AI of the plan and counts its
  use. A free plan includes a small monthly allowance; the Pro plan, sold by
  Paddle, a larger monthly allowance with a weekly limit. The AI chat is not
  included in these plans, and its actions are hidden while they are in use.
- Add the CppPilot Cloud page to the CppPilot window: sign in, turn the service
  on or off, see the plan and the share of the allowance used, open the account
  page to upgrade, manage the subscription, installations, and data, or sign
  out. AI CLI Settings and Home open it; Home offers it prominently when neither
  Codex nor Claude is installed.
- When CppPilot Cloud is first used and no complete Codex CLI is installed, ask
  to download the official Codex package from OpenAI's GitHub releases, check
  it against the checksum built into CppPilot, and extract it under
  `%LocalAppData%\CppPilot\codex`. No installer is run.
- When the user's own Codex or Claude plan reaches its usage limit, offer to
  continue the request with CppPilot Cloud.
- Show AI CLI Settings inside the CppPilot window instead of a separate window,
  where Visual Studio kept keys such as Delete and the arrows from reaching its
  fields.
- Bring the browser to the front when CppPilot opens a page.
- Show the Markdown links of AI answers as links: a file opens in Visual Studio,
  at its line when the link names one, and a web page in the browser. They were
  shown as raw text, such as `[App.vcxproj](/D:/repo/App/App.vcxproj)`. In
  Visual Studio 2019, a location written with forward slashes now opens at its
  line instead of the first one.
- Keep Home from waiting on the chat actions, and from showing the status of an
  earlier refresh.
- Remove **Report issue**, which opened the issue form of a repository that is
  not public; report bugs with **Send feedback** or by email.
- Add `server/CppPilot.Cloud`, the CppPilot Cloud service (ASP.NET Core, SQLite,
  Paddle, deployed on Render), which also serves https://cpppilot.com.

## 1.11.0 - 2026-10-21

- Show review findings whose location the AI wrote as a Markdown link
  (`[file.cpp:6](D:/repo/file.cpp:6)`) with a clean title and a clickable
  location, instead of splitting the link between them.
- Add `scripts/New-MarketplaceScreenshots.ps1`, which takes the Marketplace
  screenshots from the real extension in an experimental instance.
- Remove telemetry: the optional anonymous telemetry, its invitation, the
  **Anonymous telemetry...** menu item, the stored consent, and the build-time
  connection string. CppPilot sends nothing to its publisher.
- Add **Continue in chat** to every finished result: it opens a new AI Chat
  conversation that starts with the result, and the first message hands the
  result to the AI CLI so follow-up questions need no copying.
- Add a button to AI Chat that scrolls to the latest message when you have
  scrolled up in a long conversation.
- Add **Project & Solution** to the CppPilot menu and to the Solution Explorer
  context menus: **Analyze Solution**, **Analyze Selected Project**, and **Build
  Performance and Modernization**. CppPilot reads the `.sln` or `.slnx` and
  `.vcxproj` files with the values Visual Studio evaluates for every
  configuration, finds inconsistent, accidental, slow, or outdated settings at
  their line, and the selected AI CLI confirms and explains them as review
  findings that **Fix review findings** can correct.
- Add `tests/manual/ProjectAnalysis`, a solution with deliberate configuration
  defects, and scenarios 70 to 74.
- Add **Analyze Crash Dump...**: choose a dump file and the folders that contain
  its `.pdb` files; CppPilot opens the dump in the native debugger with these
  symbols and runs the crash analysis on the recorded exception. The debugger
  symbol path is restored when debugging stops, and the folders are remembered.
  The CppPilot window shows itself again in the Debug window layout, so the
  analysis is visible while the dump is open.
  The dump and symbol folder window follows the Visual Studio theme.
- Restore the debugger symbol path at once when a dump cannot be opened, and
  after a Visual Studio crash during a dump session, only for the same Visual
  Studio settings and once that instance has ended.
- Add `tests/manual/CrashDump`, a program that writes its own dump on a null
  pointer read, and scenarios 64 to 69: analysis by argument and from
  the dialog, refusal while debugging, a cancelled dialog, a missing symbol
  folder, and an unreadable dump.

## 1.10.0 - 2026-10-21 (not published)

- Answer in the Visual Studio language: build error and warning explanations
  and crash analyses explicitly asked for English, and fix summaries did not
  name a language. Chat answers keep following the language of the message.
- Show Markdown tables as aligned columns in results and chat instead of raw
  `| a | b |` lines.
- Add the `open_location` MCP tool, so agents can show code in the editor at a
  line and column. It refuses solution, project, and binary files, and keeps
  the position inside the document.
- Let agents read the editor rather than the disk: `document_active` now
  reports unsaved changes and the selected text, and the new `document_text`
  tool reads an open document as the editor shows it, including unsaved
  changes, by line ranges.
- Add the `project_settings` MCP tool: the evaluated include directories,
  preprocessor definitions, C and C++ standards, toolset, warnings, runtime, and
  linked libraries of a C++ project in its active configuration, including
  values inherited from property sheets. Agents no longer have to guess them
  from `.vcxproj` files.
- Explain how to build a folder opened without a solution, such as a CMake
  folder, instead of failing: `solution_info` and `build_status` describe the
  folder workspace, and `build_project` and **Build Solution and Check Errors**
  ask to use **Build > Build All**, then **Check Last Build Errors**.
- Ignore a closed Claude input once its answer has arrived, which made a
  regression test fail intermittently.
- Add `tests/manual/CMakeFolder` and scenario 47 for folder workspaces.
- Extend `scripts/Test-ManualScenarios.ps1` to 63 scenarios: the new MCP tools,
  answer language and tables, Copy result, permission details and revocation,
  provider switching, the Explain selection limit, cancelling a running fix,
  and one approval for several builds in a request.

## 1.9.1 - 2026-10-19

- Keep the user's preferences when several Visual Studio instances or threads
  read and save them at the same time. A failed read used to return defaults
  that the next save wrote over the provider, approvals, and telemetry consent.
  Preferences are now read and replaced under a shared lock, atomically.
- Show Claude review findings as cards with **Fix review findings**: Claude
  writes each finding as a heading (`### [P1] ...`), which CppPilot did not
  recognize, so its reviews could not be fixed.
- Stop waiting for Codex after 60 seconds when it does not answer while
  checking its version or sign-in, or while starting its app-server, for
  example during an update or sign-in prompt. A chat request once waited almost
  15 hours. The whole Codex process tree is now stopped, as for Claude.
- Extend `scripts/Test-ManualScenarios.ps1` to 46 scenarios: Home, error
  locations, **Rebuild again**, **Build Solution and Check Errors**, chat
  cancellation and history, **Explain with CppPilot**, the four reviews,
  fixing review findings, reviewing and undoing AI changes, and disabled crash
  notifications. Each workspace is its own Git repository.

## 1.9.0 - 2026-10-15

- Allow starting the first build after opening a solution without querying
  Visual Studio's unavailable previous build result.
- Support shared external MCP server configuration for Codex and Claude.
- Integrate a local Visual Studio MCP server with nine tools for solution,
  project, document, diagnostics, build, and debugger context. Project builds
  require user approval; the server uses loopback access and bearer authentication.
- Share build, diagnostics, and debugger services between MCP tools and existing
  CppPilot workflows, with checks for changed solution and build configuration.
- Add MCP regression tests and C++ manual test projects for successful builds,
  compiler errors, warnings, linker failures, slow builds, and debugger snapshots.
- Return CppPilot's own build errors to the agent, such as a build already
  running, a debugger session in progress, or an inexact project name, instead
  of a generic failure. A build that cannot start is rejected before the
  approval prompt, and **Allow until this request ends** now covers later builds
  of the same project in that chat request.
- Let Codex and Claude call the integrated Visual Studio tools without their own
  MCP approval, which CppPilot could not display and silently declined, so
  `build_project` never reached Visual Studio's approval prompt. External MCP
  servers keep the provider's approvals.
- Keep debugging sessions safe from the agent only: MCP builds are refused while
  debugging, while CppPilot commands let Visual Studio offer to stop debugging,
  as in 1.8.0.
- Present build warnings like build errors: one card per warning with its
  project, status, **Open location** and **Fix**, plus **Fix all warnings**.
  Each fix is verified by rebuilding the warning's project; a warning counts as
  resolved only when its file changed and the warning no longer appears.
- Show linker errors with their LNK code instead of "VS", disable **Open
  location** for binaries such as `.exe` and `.obj`, and let **Fix all** start
  with the unresolved symbol (LNK2019) rather than its LNK1120 count.
- Show how long the verification build has been running and its latest Build
  output line during Fix, Fix all, and Rebuild again.
- Finish waiting for a build when Visual Studio reports it is no longer
  building, even if its completion event is missed.
- Open **Fix with CppPilot** without freezing Visual Studio: the Error List is
  read in short batches, and the Build output is parsed once, in the background.
- Translate the CppPilot commands and submenus of the Extensions menu and the
  **Fix with CppPilot** command of the Error List, which Visual Studio kept
  showing in English.
- Translate about 170 interface texts that still appeared in English: operation
  states, build and fix summaries, error messages, Home status, review scopes,
  chat attachments, confirmation dialogs, the telemetry prompt, and the AI CLI
  test report. A regression test now requires every localized text in all
  supported languages.
- Leave Miscellaneous Files and Solution Items out of `project_list`, and log
  every build CppPilot starts, including MCP requests.
- Keep the integrated MCP port closed once the server stops: its sockets are
  no longer inherited by the Codex and Claude processes CppPilot starts, which
  kept a disabled server's port open and left connections waiting.
- Let screen readers read every result page: the result view no longer swaps
  documents, which left assistive technologies on the first page shown.
- Automate the Visual Studio manual scenarios with
  `scripts/Test-ManualScenarios.ps1`, which drives an experimental instance
  through builds, approvals, cancellation, context changes, the debugger and
  MCP, and writes a results report.
- Report `debugger_context` with the reason of the current break, not of the
  last crash notification.
- Let Codex call external MCP tools: its approval request before each call is
  shown in CppPilot's permission bar, instead of being declined as an
  unsupported form. Other MCP forms and URL requests are still declined.
- Extend `scripts/Test-ManualScenarios.ps1` with MCP HTTP security, persistent
  approvals, warning and linker fixes, debugger reads from chat, external MCP
  servers, and the intentional exception, and `-Provider Codex|Claude`.
- Keep the MCP server accepting connections after a client reset, and remove
  MCP connection files left behind by a Visual Studio crash.

## 1.8.0 - 2026-10-08

- Add **Explain with CppPilot** to the C/C++ editor context menu. It starts a
  new AI Chat conversation with the selected code, or the caret line, and its
  file and lines, and asks for an explanation and potential bugs without
  changing files. The conversation shows a short translated message with the
  file, lines, and code, titled by the file and lines, and the chat history
  keeps only the five most recent explanations that were not continued.
- Show each review finding as a card with a colored, translated priority badge
  such as "P2 · Medium" that explains the P0-P3 scale in its tooltip, a bold
  title, its clickable location on its own line, and the explanation below.
  Results are limited to a readable width, and the review title is no longer
  repeated above the findings.
- Use the Visual Studio theme's link color for source locations, which were
  dark blue and hard to read on dark themes.
- Present every review phase with a single header: the review type as title and
  its scope (branch, file, or AI-changed files) in the details, kept while the
  findings are being fixed.
- Attach files dragged from Solution Explorer as well as File Explorer anywhere
  onto the chat, and accept pasted files and images through Ctrl+V,
  Shift+Insert, and the Paste context menu. A copy that holds text and a picture
  of it, as Office copies do, now pastes the text.
- Show only Codex's final answer in review, analysis, fix, and chat results.
  The progress notes Codex writes while working, such as "I'll review the
  supplied patch", were joined to the answer without spacing and could hide the
  start of the first finding; they now appear in the activity log.
- Accept every Codex CLI version that provides the app-server WebSocket
  transport, instead of also requiring eight `codex exec` options CppPilot no
  longer uses. When Codex rejects a request as an unknown method or parameter,
  explain that the installed version is outdated and must be updated.
- Name the provider actually used when an AI CLI returns nothing. Claude users
  previously saw messages such as "Codex returned no explanation."; these
  messages are now translated as well.
- Show Codex usage limits on Home in the selected interface language, with
  localized limit names, numbers, and reset dates, and translate the messages
  shown when usage is unavailable.
- Translate 36 interface texts that were shown in English in every language,
  including the AI CLI settings title, provider usage, AI change actions, chat
  hints, and More actions tooltips, and complete the German, Italian, and Spanish
  translations of 7 texts that only existed in French.
- Remove the unused `codex exec` request path: every Codex operation already ran
  through app-server. Without a permission handler, Codex now also uses
  app-server and declines approval requests.
- Correct the README, which described Codex reviews and chat as `codex exec`
  commands.
- Reorganize the extension around `AgentCli`, the provider-neutral entry point
  for every AI operation, `AgentPrompts`, and a Codex-only `CodexCli`; split the
  command orchestrator into feature files and rename provider-neutral code that
  still carried Codex names. Command IDs, saved preferences, and telemetry values
  are unchanged, and the requests sent to Codex and Claude are byte-for-byte
  identical to 1.7.8.
- Remove code that nothing used: twelve obsolete tool-window states, an Error
  List explanation operation and its prompt, two Error List helpers, an unused
  permission parameter, and unnecessary `using` directives.
- Expand the regression suite to 184 tests. Recording stand-ins for both CLIs
  speak the production protocols (Codex app-server and Claude stream-json) to
  check every operation's request against a recorded contract, access levels,
  conversation ownership, sign-in, compatibility, approvals, turn failures,
  cancellation, and status reporting. New tests also require a translation for
  every interface text, and the runner can list tests and run a subset with
  `--list` and `--only`.

## 1.7.9 - 2026-10-06

- Translate the Claude default model label and the Home message explaining that
  Claude Code manages its own usage limits, which were shown in English in every
  interface language.
- Remove 34 obsolete Codex-specific and superseded interface strings from the
  French, German, Italian, and Spanish translations.
- Update the README, Marketplace overview, known issues, support, privacy, and
  release-validation documents to describe Claude Code alongside Codex, including
  AI CLI settings, permissions, and provider-specific behavior.
- Report fixes started from the error and warning pages, selected-project build
  checks, and the error-fix picker under the build telemetry category instead of
  settings, and log readable names for every operation.
- Split the Visual Studio command orchestrator into feature-focused partial files
  without changing its compiled behavior, and cover operation naming and the
  shared-source layout of both packages with regression tests.

## 1.7.8 - 2026-10-01

- Use a tracked remote release branch as the review base when the reviewed
  branch starts at the exact tip of its local counterpart and the remote has
  advanced since then. Keep the ambiguity prompt for branches without that
  explicit Git tracking relationship.
- Attach the branch-parent selection dialog to Visual Studio so it remains
  visible and accessible when the IDE regains focus.
- Add a Generate commit message button beside Review with CppPilot in Git
  Changes. It drafts from staged changes, or current changes when none are
  staged, preserves edits made while generation is running, and supports
  cancellation from the same button.
- Keep Home, New chat, Delete, and the conversation picker visible above the
  scrolling chat transcript.

## 1.7.7 - 2026-09-29

- Offer a parent branch or tag picker in Visual Studio when Git history cannot
  establish a unique branch review base. The picker lists plausible refs and
  accepts another Git reference without changing repository configuration.
- Validate the selected base before starting the review, reject missing refs
  and bases that already contain the current branch tip, and keep the choice
  scoped to the current review.
- Cover ambiguous candidate lists and selected review patches in Git tests.

## 1.7.6 - 2026-09-29

- Reject a renamed default branch by comparing Git commits, while allowing a
  separate branch that happens to share the default branch's name.
- Detect a tagged fork when the tracked remote has only one branch but no
  remote `HEAD` reference, and recover the fork tag after a release branch has
  already been merged into the default branch.
- Stop branch reviews when several remote branches have no default marker, or
  when a tag and a branch at a later merge are indistinguishable from the Git
  graph. The error names the competing refs and explains the explicit override.
- Cover these cases in the 164-test regression suite.

## 1.7.5 - 2026-09-29

- Detect branch review bases from the Git graph and the tracked remote's default
  branch, without relying on branch or tag names.
- Use a tag at the actual fork commit as the review base when a release branch
  has merged topic branches, including topics updated after their merge.
- Refuse to assign a parent to the repository's default branch; preserve explicit
  `cpppilot.baseBranch` overrides and prefer genuinely closer stacked branches.
- Show concise command, path, and search details in Claude and Codex activity
  logs so long-running repository inspections are easier to follow.
- Add a branch-parent diagnostic command and expand the regression suite to 163
  tests, including ref renames, multiple remotes, tags, and missing-parent cases.

## 1.7.4 - 2026-09-28

- Reduce repeated Claude permission prompts by remembering approvals per named
  tool and Git repository or working folder instead of per argument payload.
- Give PowerShell and Bash independent repository-wide permission scopes, with
  labels that explicitly describe the broader command access being granted.
- Group Claude Edit, Write, and NotebookEdit approvals for files inside the
  current project while keeping edits outside the project on an exact scope.
- Group safe Git and project-file inspection commands for Codex approvals, while
  rejecting mutations, external diff execution, output redirection, unsafe
  command chaining, and paths outside the project.
- Reuse operation-level approvals for repeated Codex file changes and keep all
  persistent permissions isolated by provider and project.
- Wait for terminated Claude command-file processes to exit completely before
  releasing their workspace, avoiding intermittent locked-folder failures.
- Expand the regression suite to 157 tests, including hosted Claude permission
  round trips and both Visual Studio package families.

## 1.7.3 - 2026-09-27

- Harden remembered executable permissions so compound PowerShell commands only
  reuse approvals for safe output-processing shapes and reject additional
  commands, substitutions, redirections, or environment mutations.
- Keep Claude and Codex conversations, sessions, models, missing-CLI setup, and
  operation metadata bound to the provider that started the conversation.
- Restore provider-specific model choices when switching providers and keep Codex
  model discovery out of Claude's model selector.
- Move CLI discovery and settings preparation away from Visual Studio's UI thread
  and correct chat restoration after asynchronous provider detection.
- Align Claude compatibility checks with its streamed permission-prompt protocol,
  bound CLI output, terminate command-file child processes, and fail promptly on
  permission-handler or initialization failures.
- Bound Codex app-server console and response memory, and advertise the current
  extension version instead of a hard-coded protocol version.
- Expand the regression suite to 154 tests covering provider isolation, safe
  executable scopes, command approvals, process cleanup, memory limits, and both
  Visual Studio package families.

## 1.7.2 - 2026-09-26

- Add persistent Claude and Codex approvals scoped to one executable and one
  working folder or Git repository, with independent provider scopes and no raw
  command text stored in preferences.
- Recognize direct executable calls, calls embedded in PowerShell scripts, and
  literal executable paths invoked through variables such as `& $cdb`, while
  falling back to exact-request approval for ambiguous or multi-executable cases.
- Add settings actions to inspect, revoke, or clear remembered permissions, and
  distinguish exact-request and executable-wide approval labels.
- Let one operation-level approval cover repeated requests for the same tool,
  reducing repeated PowerShell prompts during dump analysis.
- Initialize Claude's streamed control protocol before sending prompts so hosted
  permission requests work with current Claude Code CLI releases.
- Restore and hydrate CppPilot Home when a dump is open without a solution or
  while Visual Studio is outside normal design mode.
- Expand regression coverage for both CLI permission protocols, persistent
  scopes, PowerShell executable detection, dump workflows, and settings UI.

## 1.7.1 - 2026-09-25

- Route Claude and Codex command, file-change, and elevated-permission requests
  through a non-modal Visual Studio InfoBar instead of leaving unattended CLI
  sessions unable to request approval.
- Add one-time approval, exact-request approval for the current operation, denial,
  queued prompts, and fail-closed cancellation behavior.
- Show complete permission details in a non-modal window, including the exact
  request, affected files, working directory, reason, and an in-memory-only
  bounded decision history.
- Use Claude's hosted `stream-json` permission protocol and Codex `app-server`
  approval protocol, with capability-based compatibility checks and actionable
  errors when either protocol is unsupported.
- Keep repeated Claude and Codex command approvals scoped to identical requests,
  and use Codex's native same-files approval scope for file changes.
- Add process-level Claude permission round-trip tests, Codex approval protocol
  tests, compatibility matrices, concurrency and cancellation coverage, and
  localized permission UI in French, German, Italian, and Spanish.

## 1.7.0 - 2026-09-25

- Add Claude Code CLI as an alternative to Codex CLI for build diagnostics,
  reviews, crash analysis, fixes, and persistent chat.
- Add an AI provider selector with independent model preferences and detect
  `claude.exe` or `claude.cmd` from `CPPPILOT_CLAUDE_PATH`, `PATH`, and npm's
  per-user executable directory.
- Keep chat session identifiers separated by provider so Codex and Claude
  conversations are never resumed through the wrong CLI.
- Automatically fall back to Claude when it is the only installed supported CLI,
  and symmetrically to Codex when Claude is unavailable.
- Validate Claude CLI capabilities before use, cache installation detection, and
  turn authentication failures into actionable sign-in guidance.
- Attribute chat responses and file changes to the active AI provider, use
  provider-neutral UI labels, and record only a coarse Codex/Claude provider value
  in optional status telemetry.
- Add process-level regression coverage for a Windows `claude.cmd`, streamed JSON,
  session resume, permission arguments, and paths containing spaces.
- Preserve an explicitly selected Codex or Claude provider even when that CLI is
  temporarily unavailable; automatic fallback now applies only before the user
  makes a provider choice.
- Keep Visual Studio usable while AI CLI settings are open, and attach the
  modeless settings window to the IDE so it restores with its owner.
- Offer the official Anthropic installation guide when Claude CLI is selected
  but not detected, while keeping downloads and installer execution user-controlled.
- Split the AI CLI settings actions into two spaced rows for improved readability.
- Detect native Windows and WinGet Claude Code installations even when Visual
  Studio was opened before the installer updated the user's PATH.
- Add direct Codex discovery for the native Windows installer, WinGet, per-user
  installation, and npm package paths in addition to existing PATH/editor discovery.
- Align Claude request arguments with current unattended CLI behavior: deterministic
  read-only permissions, non-interactive denial, ephemeral one-shot sessions, and
  explicit access to chat attachment directories.
- Cover the Codex and Claude analysis, correction, review, new-chat, and resumed-chat
  command profiles with regression tests.
- Display the selected provider's default model immediately, then replace it with the
  concrete model reported or configured by its CLI.
- Keep Visual Studio responsive while restoring Home and capturing Git state by moving
  provider discovery and file fingerprinting off the UI thread, and log build-fix phase
  durations for targeted performance diagnosis.

## 1.6.1 - 2026-09-14

- Keep package startup file I/O and localization initialization off Visual
  Studio's UI thread.
- Load chat history lazily in the background when Codex Chat is first opened
  instead of while Visual Studio restores a solution or the CppPilot Home page.

## 1.6.0 - 2026-09-09

- Add a themed **Review with CppPilot** button to Visual Studio's Git Changes
  commit area.
- Reuse the existing current-changes review workflow for staged, unstaged, and
  untracked files, including its repository context and read-only guarantees.
- Disable the Git-window action while another CppPilot operation is running.
- Produce review headings, findings, explanations, and summaries in CppPilot's
  selected interface language while preserving code and diagnostic text.
- Keep native uncommitted reviews compatible with current Codex CLI versions by
  passing the selected response language as invocation configuration rather than
  as a positional review prompt.
- Add a setting to disable automatic crash-analysis notifications during debugging;
  existing installations keep notifications enabled by default.
- Allow crash notifications to be disabled immediately with **Don't show again**
  directly from the notification banner.
- Start **Fix all errors** immediately without an additional confirmation dialog.
- Restore an open CppPilot tool window to Home after Visual Studio restarts instead
  of showing the obsolete empty build-check state.

## 1.5.0 - 2026-09-09

- Localize the CppPilot interface in French, German, Italian, and Spanish.
- Select the language from Visual Studio's configured UI locale.
- Add an **Interface language** setting with Automatic, English, French, German,
  Italian, and Spanish choices.
- Keep English as the fallback for unsupported locales and untranslated runtime content.
- Localize tool-window actions, build-fix statuses, generated diagnostic controls,
  setup and model dialogs, and extension commands.

## 1.4.0 - 2026-09-08

- Add **Fix with CppPilot** only to the Visual Studio Error List toolbar and its
  context menu, keeping the Extensions menu focused on build workflows.
- Open a CppPilot error picker containing Visual Studio's current errors, with a
  dedicated **Fix** action beside every diagnostic.
- Use the same picker after solution builds, selected-project builds, last-build
  checks, and the Error List command, with **Fix all errors** available everywhere.
- Capture the chosen diagnostic, source location, owning project, and active
  configuration, then start the scoped correction immediately.
- Rebuild only the owning project when available,
  and verify whether the selected diagnostic remains without treating unrelated
  diagnostics as part of the requested fix.
- Reload the shared error page after automatic verification so every remaining
  error can be fixed individually or through **Fix all errors**.
- Add **Open location**, collapse duplicate Build/IntelliSense diagnostics, and
  use likely root errors internally without adding classification noise to cards.
- Display the verification scope, confirm **Fix all errors**, and rebuild every
  affected C++ project when a global fix spans multiple projects.
- Wait for Visual Studio's Error List to stabilize after verification and expose
  **Rebuild again** whenever errors remain.
- Make **Fix all errors** progressive: correct batches of up to eight independent
  file-level errors, rebuild and recalculate, with an eight-pass safety limit and
  no-progress stop.
- Replace the ambiguous Yes/No prompt with a themed confirmation where **Fix all
  errors** is primary and **Cancel** remains the safe keyboard default.
- Track row-level states for correcting, verifying, resolved, persistent, new, and
  unverified diagnostics while keeping the cards visually passive.
- Keep the operation header on **Running** during fixes and verification, and show
  the owning project name instead of a `.vcxproj` path on each card.
- Move error-list scrolling to the whole operation page so headings remain
  reachable in small windows and scrolling still works while a fix is running.
- Place actionable error cards before the detailed analysis and inset the lower
  action bar so **More actions** no longer touches the tool-window edge.
- Reserve a right-side gutter so Visual Studio's overlay scrollbar does not cover
  panel and card borders.
- Refresh instead of fixing when diagnostics, source timestamps, or the active
  build configuration changed after the page was loaded.

## 1.3.0 - 2026-09-08

- Add a persistent model selector to Codex Settings, populated from the models
  available to the signed-in Codex account and editable for custom model IDs.
- Apply the selected model consistently to build diagnostics, fixes, reviews,
  crash analysis, new chats, and resumed conversations.
- Keep **Codex default** as the safe initial and reset option so existing local
  Codex configuration continues to work unchanged.
- Give secondary actions a distinct Visual Studio-themed surface and reserve the
  faded treatment for controls that are actually disabled.

## 1.2.0 - 2026-09-08

- Unify Home and Codex dialog styling, reduce competing primary actions, and use
  consistent sentence-case labels across the tool window.
- Add persistent navigation back to CppPilot Home from every operation view and
  display the installed extension version on Home.
- Keep narrow tool windows usable by stacking Home card actions, moving secondary
  result actions into **More actions**, and simplifying the Chat composer.

## 1.1.0 - 2026-09-08

- Detect files changed during Codex Chat and fix actions and offer an isolated
  review of files that were clean before the action.
- Keep files with pre-existing local changes out of the isolated Codex review and
  identify them explicitly as mixed changes.
- Add a guarded **Undo Codex Changes** action. It refuses to overwrite files that
  changed again and moves newly created files to a recoverable local backup.

## 1.0.1 - 2026-09-01

- Prevent reopening a long conversation from reusing a detached WPF document
  section, which could stop Codex Chat before it was displayed.
- Add a regression test that opens two bounded long-chat transcripts in sequence.

## 1.0.0 - 2026-09-01

CppPilot 1.0 is the first stable release. It promotes the tested 0.10 feature set
without changing the established Marketplace identities or local-data formats.

- Add **CppPilot Home**, a themed starting page with workspace, Git branch, and
  Codex CLI readiness status.
- Add direct Home shortcuts for checking the latest build, reviewing current or
  branch changes, opening Codex Chat, and building the selected C++ project.
- Show Home once for each installed CppPilot version and keep it available from
  **Extensions > CppPilot > Home**.
- Preserve Home display state in the existing local preferences and reset it with
  **Clear local data**.
- Keep Visual Studio responsive during long chats by rendering new messages
  incrementally, coalescing automatic scrolling, limiting the visible transcript,
  and serializing chat-history writes on a background thread.
- Add regression coverage for transcript limits and background, serialized
  history persistence.
- Make the **Codex Settings** action clearly visible on Home in Visual Studio's
  light theme.
- Allow Codex Chat to attach images and bounded text, code, configuration, or log
  files through the picker, drag and drop, or clipboard file paste.
- Keep Codex activity traces in chronological chat order so the final conclusion
  appears after the work that produced it.
- Add WPF regression tests for trace ordering and safe trace trimming, plus an
  attachment-history round-trip test.
- Display available Codex quota windows and reset times on Home through the
  official Codex App Server interface, with a short cache, manual refresh, and
  graceful fallback for unsupported CLI versions or authentication modes.
- Allow Codex Chat to open for solutions outside Git and select the solution,
  active-document, or selected-project directory when no repository root exists.
- Extend the regression suite to cover Codex usage parsing, unsupported usage
  responses, and non-Git Home chat availability.
## 0.9.0 Release Candidate - 2026-08-24

- Remove empty checkmark/icon gutters from the **More** menu in Visual Studio's
  dark theme.
- Remove the automatic feedback-questionnaire invitation while retaining the
  user-initiated **Send feedback** menu action.
- Add optional, explicit-consent anonymous telemetry for coarse feature usage,
  sanitized technical failures, and Codex CLI installation, authentication,
  compatibility, and sandbox-helper status.
- Distinguish Visual Studio 2019, 2022, and 2026 usage with a coarse telemetry
  dimension without collecting the exact IDE build number.
- Keep telemetry inactive when no Application Insights endpoint is embedded,
  expose the choice under **More**, and clear consent with all other local data.
- Add regression tests for consent, endpoint validation, coarse classification,
  duration buckets, and the minimal event payload.
- Freeze the feature set validated in 0.8 for final release-candidate testing.
- Align both Visual Studio packages and their update-contract tests on 0.9.0.
- Enter stabilization mode: changes between this release candidate and 1.0 are
  limited to verified defect fixes, regressions, packaging corrections, release
  documentation, and this explicitly approved pre-1.0 telemetry addition.

## 0.8.0 - 2026-08-24

- Verify the installed Codex CLI through the exact capabilities used by build,
  review, chat-resume, sandbox, JSON-event, and image workflows instead of an
  undocumented minimum version number.
- Accept both long and short Codex image-option declarations while requiring
  image support for new and resumed conversations.
- Add update-contract tests that protect both Marketplace identities and keep
  project and VSIX manifest versions synchronized.
- Add migration tests proving existing conversations, messages, image lists,
  operation counts, and local preferences survive an extension update.
- Cover Codex session identifiers, corrupt local preferences, null legacy chat
  fields, the complete capability list, and Visual Studio installation ranges.
- Keep Visual Studio 2019 and Visual Studio 2022-or-later packages on the same
  release number.

## 0.7.0 - 2026-08-24

- Add a one-time, local feedback invitation after five successful operations;
  no usage information is transmitted automatically.
- Add a direct GitHub issue link and public support and known-issues guidance.
- Group diagnostics, local-data, feedback, and support utilities under a themed
  **More** menu so result-specific actions remain prominent.
- Expand regression coverage for MSVC diagnostics, latest-build selection, and
  feedback preference persistence.
- Publish both VSIX files automatically when a `v*` Git tag is pushed.

## 0.6.29 / 0.6.24 - 2026-08-03

- Bound Build, Codex, Git, untracked-file, and chat-history memory usage to
  protect Visual Studio on unusually large workspaces and conversations.
- Render only the recent bounded portion of long chats and remove synchronous
  WPF layout forcing while preserving automatic scrolling.
- Reject oversized attached or pasted images before encoding or sending them.
- Contain transient DTE selection failures and debugger notification errors.

## 0.6.28 / 0.6.23 - 2026-08-03

- Apply Visual Studio's native themed ComboBox style to the warning and chat
  selectors so their text remains readable in dark and light themes.

## 0.6.27 / 0.6.22 - 2026-08-03

- Fix the warning selector's WPF bindings so read-only diagnostic properties
  no longer trigger a repeated layout exception.
- Rate-limit repeated WPF exception logging and cap the local diagnostic log at
  5 MB to prevent a rendering failure from consuming disk space.

## 0.6.26 / 0.6.21 - 2026-08-03

- Wait for an active Visual Studio build to finish before reading its Build
  output in the last-build analysis commands.
- Retry transient COM failures while Visual Studio finalizes the Build output
  pane after build completion.

## 0.6.25 / 0.6.20 - 2026-08-03

- Capture unhandled WPF, task, and AppDomain exceptions with their managed stack
  before Visual Studio terminates.
- Contain only exceptions attributed to CppPilot at the WPF dispatcher boundary.

## 0.6.24 / 0.6.19 - 2026-08-03

- Prevent delayed Codex progress callbacks from updating the result view after
  their operation has completed.
- Marshal activity updates to the WPF dispatcher and contain rendering errors
  so they cannot terminate Visual Studio.

## 0.6.23 / 0.6.18 - 2026-08-03

- Add an explicit warning selector with code, location, message, and an Open
  Location action before fixing a warning.
- Automatically select the first detected warning so a single warning can be
  fixed immediately.

## 0.6.22 / 0.6.17 - 2026-08-03

- Keep solution-level build commands enabled in Visual Studio 2026 without
  depending on legacy VC++ project GUID enumeration.
- Recognize selected C++ projects by their `.vcxproj` path as well as their
  project-kind GUID.

## 0.6.21 / 0.6.16 - 2026-08-03

- Show friendly Build & Check and Review submenu labels in Visual Studio 2026.

## 0.6.20 / 0.6.15 - 2026-08-03

- Keep the active conversation selector readable with Visual Studio 2026 dark
  themes.

## 0.6.19 / 0.6.14 - 2026-08-03

- Fix command routing in Visual Studio 2022/2026 after adding the separate
  Visual Studio 2019 package.
- Log Codex Chat command activation before opening the tool window.

## 0.6.18 - 2026-08-02

- Add a separately packaged Visual Studio 2019 VSIX built against SDK 16.x from
  the shared feature code.
- Register the VS2019 package independently, attach it to the visible Extensions
  menu, and bundle Newtonsoft.Json for compatibility with the older host.

## 0.6.13 - 2026-08-02

- Add Codex CLI settings with path, source, version, authentication, test, rescan,
  and change controls.
- Ignore invalid saved CLI paths, prefer complete Windows bundles, and cache editor
  extension discovery away from the Visual Studio UI thread.

## 0.6.12 - 2026-08-01

- Limit crash suggestions and current-file reviews to active C++ source files.
- Show build and review commands only when their required Visual Studio context is available.
- Use Visual Studio theme brushes throughout the tool window, including high-contrast themes.
- Add a confirmed **Clear local data** action for conversations, pasted images, and logs.
- Add deterministic NuGet restore, release automation, and regression tests for C++ context and data cleanup.

## 0.6.11 - 2026-08-01

- Prepare the VSIX and Marketplace metadata for preview publication.
- Add the CppPilot icon and privacy notice.
- Direct missing Codex CLI users to the official installation guide.
