# CppPilot 1.14.3

Use Codex or Claude in Visual Studio for C++ build diagnostics, Git reviews, crash and dump analysis, project checks, and development chat.

CppPilot is a free extension that connects your chosen AI to your code, build output, project settings, and debugger. Choose one of these options:

- **Your Codex account:** use the Codex CLI installed on your computer with your existing sign-in.
- **Your Claude account:** use the Claude Code CLI installed on your computer with your existing sign-in.
- **Neither account? CppPilot Cloud (preview):** sign in with your email address. We provide AI access through Cloud, without a separate Codex or Claude account. CppPilot downloads and verifies the official Codex CLI.

With your own Codex or Claude account, **no CppPilot subscription is required**. Your provider's pricing and usage limits apply. You only need one provider; CppPilot detects the installed CLIs and selects the only available one automatically.

CppPilot Cloud is optional. Its Free and Pro plans include an AI allowance for build fixes, reviews, crash analysis, project checks, and AI chat. See [usage options and Cloud plans](https://cpppilot.com/pricing?from=marketplace).

See the [setup instructions](https://cpppilot.com/get-started?from=marketplace), or visit [cpppilot.com](https://cpppilot.com?from=marketplace).

![CppPilot lists the build errors with Fix buttons and explains their causes beside the code in Visual Studio](https://cpppilot.com/images/marketplace-build-errors.png)

## New in 1.14

- **Codex questions are back.** With Codex CLI 0.180, which comes with the current Codex extension for VS Code, the questions Codex asks in the chat appear above the input again, and your answers go back to Codex. Before, they never appeared and the chat looked busy until the request was cancelled.
- **See when the AI is working.** While Codex or Claude answers in the chat, a banner such as "Codex is working… 1:23" stays in view above the action bar, wherever the conversation is scrolled.
- **Visual Studio 2026 crash fixed.** Moving the mouse over a CppPilot result, such as a review, could close Visual Studio 2026. The text of results and of the chat can no longer be selected; **Copy** copies the whole result, and links still open their file or page.
- **Report a problem.** **Report a problem...**, in More actions and on Home, opens a GitHub issue or an email with the CppPilot, Visual Studio, Windows and AI CLI versions filled in, and copies the diagnostics to the clipboard for you to review and paste.
- **Fix warnings from the editor.** On a line with a warning of the latest build, the light bulb (Ctrl+.) offers **Fix with CppPilot**: CppPilot fixes the warning and rebuilds its project to verify it.
- **The newest Codex on your computer.** When several Codex CLIs are installed, for example yours and the one of the VS Code extension, CppPilot uses the newest complete one.
- **Refused models explained.** When Codex or Claude Code refuses the configured model, CppPilot explains it in its interface language and offers a newer Codex or another model.
- **CppPilot Cloud allowance.** A warning when 80 % of the allowance is used, and a clear message with the renewal date when it is used up.
- **An installed CLI in one click.** When CppPilot finds neither Codex nor Claude, Home offers to select an installed codex.exe or claude.exe, next to CppPilot Cloud. A missing Claude CLI now offers CppPilot Cloud too.

## New in 1.13: debug with the AI

With your own Codex or Claude account, the selected AI can use the Visual Studio debugger and code model through CppPilot's integrated MCP server:

- **Read values while paused.** The AI evaluates a variable, a member, an array element, or a comparison in the current frame or a caller's, with its members. Expressions that could change the program are refused.
- **Breakpoints.** The AI lists the breakpoints, and sets or removes one, with an optional condition, after you approve it.
- **Step through the program.** After you approve it, the AI continues, steps over, into, or out of a function, or breaks into the running program, then sees where it stopped. It never starts or stops debugging.
- **Threads and modules.** The AI reads the threads of the paused program with their call stacks, for hangs and deadlocks, and the loaded modules with whether their symbols are loaded, when a breakpoint is not hit.
- **Code outline and includes.** The AI gets the classes, functions, and variables of a file with their lines, and finds the file an `#include` names, searched as the compiler does for the project and configuration.

## New in 1.12.4

- **Write while the AI works.** The chat input stays open during a request: send a message, and the AI takes it into the work in progress.
- **Answer the AI's questions in the chat.** When Codex or Claude asks you a question while it works, the question appears above the chat input with its options. Choose an answer or type your own, and the AI goes on with it; **Skip** lets it continue with its own judgment.
- A Claude Code CLI installed while Visual Studio is open is found without restarting Visual Studio.

## New in 1.12.0: CppPilot Cloud (preview)

CppPilot Cloud is an optional way to use the extension if you have neither a Codex nor a Claude account. Sign in with your email address to use the AI allowance in your plan: CppPilot downloads the official Codex CLI from OpenAI's GitHub releases, checks it against the checksum built into CppPilot, and runs no installer.

- **Plans and limits:** Free includes a small monthly AI allowance. Pro has a larger monthly allowance and a rolling seven-day limit. See [plans and prices](https://cpppilot.com/pricing?from=marketplace).
- **Account and usage:** the CppPilot Cloud page shows your plan and the share of your allowance used, and opens your account to upgrade, manage your subscription and installations, or delete your data.
- **Availability:** Home offers CppPilot Cloud when neither Codex nor Claude is installed, and CppPilot offers it when your own Codex or Claude plan reaches its usage limit.
- **Switching accounts:** turn CppPilot Cloud off at any time to use your own CLI again.

The Cloud Free and Pro plans cover build fixes, reviews, crash analysis, project analysis, and AI chat. Each chat message uses part of the plan's AI allowance, like the other actions.

AI CLI Settings now opens inside the CppPilot window.

## New in 1.11.0

### Analyze crash dumps

Choose **Analyze Crash Dump...**, pick a `.dmp` file and the folders that contain the program's `.pdb` files. CppPilot opens the dump in the native debugger with these symbols and explains the crash from the recorded call stack, arguments, and local variables.

Your debugger symbol path is restored when debugging stops, even if the dump cannot be opened, and the symbol folders are remembered for next time.

### Analyze your solution and projects

Right-click the solution or a project in Solution Explorer and choose **CppPilot > Analyze Solution**, **Analyze Selected Project**, or **Build Performance and Modernization**. The same commands are under **Extensions > CppPilot > Project & Solution**.

CppPilot reads the `.sln` or `.slnx` file and the `.vcxproj` files, together with the values Visual Studio evaluates for every configuration, including property sheets. It finds settings that are:

- inconsistent: a Release configuration that builds a Debug project, static libraries linked with a different runtime library (LNK2038), different toolsets or C++ standards, two projects sharing an intermediate directory or writing the same output;
- accidental: include directories or definitions that drop inherited values, absolute paths, files compiled with their own settings, `_DEBUG` in Release;
- slow: no parallel compilation, no precompiled header in a large project, whole program optimization or no incremental linking in Debug;
- outdated: old toolsets, the Windows 8.1 SDK, C++14, conformance mode off.

Each finding points to the line to change. The AI reviews and explains it, and **Fix review findings** can correct the project files. The analysis itself never changes a file.

![Project analysis findings: runtime library mismatches and shared intermediate directories, each with the project file line to change](https://cpppilot.com/images/marketplace-project-analysis.png)

### Continue any result in chat

Every result—an error explanation, a review, a crash analysis, a project analysis—now offers **Continue in chat**. It opens a new conversation that already knows the result, so you can ask follow-up questions without copying anything.

### The AI sees more of Visual Studio

- **Project settings:** Codex and Claude read the include directories, preprocessor definitions, C and C++ standards, toolset, warning settings, runtime, and linked libraries of a C++ project as Visual Studio evaluates them, including values inherited from property sheets.
- **The editor, not just the disk:** the AI sees whether the active document has unsaved changes and what you have selected, and reads open documents as the editor shows them.
- **Show me the code:** ask the AI to show you a function or an error, and it opens the file at the right line. It never changes files this way.

### Also improved

- Build error and warning explanations, crash analyses, and fix summaries are written in the language of Visual Studio.
- Tables in AI answers are shown as aligned columns in results and in the chat.
- In a folder opened without a solution, such as a CMake folder, CppPilot explains how to build with **Build > Build All** and then check the errors.
- A button in AI Chat brings you back to the latest message in a long conversation.
- Review findings whose location the AI writes as a Markdown link are shown with a clean title and a clickable location.
- **CppPilot no longer includes telemetry**, not even optional.

## Visual Studio integration for Codex and Claude

An integrated MCP server gives both providers access to the open solution, its projects and their build settings, the active document and selection, the Error List, Build output, bounded debugger snapshots, threads, and modules, and the outline of a file and the resolution of its includes. While the debugger is paused, the AI can evaluate read-only expressions. The AI can open a file at a given line, and, after your approval, request a build of one project, set or remove a breakpoint, or step through the program.

No additional extension or configuration is required. You can disable the integrated server in AI CLI Settings, and select one external MCP JSON configuration file shared between Codex and Claude.

![AI CLI Settings: provider, model, interface language, crash notifications, and the integrated Visual Studio MCP server](https://cpppilot.com/images/marketplace-settings.png)

AI-requested project builds use CppPilot's approval controls: allow a build once, until the current request ends, or always for that project. CppPilot refuses builds that cannot start, such as while another build is running or while you are debugging, and checks that the solution, configuration, and platform have not changed before starting an approved build.

## Build diagnostics and fixes

Open the same diagnostic workflow from the Error List, the latest Build output, or a CppPilot build command.

On a C or C++ line with an error of the latest build, the editor's light bulb (Ctrl+.) offers **Fix with CppPilot** for that error.

Fix one diagnostic at a time or use **Fix all errors** for progressive, multi-pass correction. CppPilot rebuilds the relevant C++ project when Visual Studio can identify its build scope and tracks each diagnostic through ready, correcting, verifying, resolved, or still-present states.

**Check Last Build Warnings** displays one card per warning, with **Open location** and **Fix** actions, plus **Fix all warnings**. Each fix is verified by rebuilding the warning's project, and the AI is instructed to correct the underlying issue without disabling the warning.

Supported diagnostics include common MSVC compiler, linker, and MSBuild errors, including `Cxxxx`, `LNKxxxx`, and `MSBxxxx`. Supported source, project, props, and targets locations are clickable.

The [guides to common MSVC errors](https://cpppilot.com/errors?from=marketplace) include downloadable examples you can build before and after the correction. Reproduce [C1010 (precompiled header)](https://cpppilot.com/errors/c1010?from=marketplace#reproduce), [C1083 (missing include path)](https://cpppilot.com/errors/c1083?from=marketplace#reproduce), [C2065 (undeclared identifier)](https://cpppilot.com/errors/c2065?from=marketplace#reproduce), [LNK2001 (undefined static member)](https://cpppilot.com/errors/lnk2001?from=marketplace#reproduce), or [LNK2019 (source file omitted from the build)](https://cpppilot.com/errors/lnk2019?from=marketplace#reproduce).

## Git reviews

Start **Review with CppPilot** directly from the Git Changes window to review staged, unstaged, and untracked changes.

You can also review the current file, changes in the current file, or a branch against its detected parent branch.

Findings appear as cards with a translated priority, a clear title, a clickable location, and an explanation. Use **Fix review findings** to send validated findings back to the selected provider for focused correction.

![A review finding card: an out-of-bounds loop bound, with its priority, location, explanation, and fix](https://cpppilot.com/images/marketplace-review.png)

## Native crash analysis

When Visual Studio breaks on a supported native exception, assertion, or debug break, CppPilot can offer a non-modal crash analysis. The same analysis runs on crash dumps.

It captures bounded debugger context—including the active location, call stack, arguments, and local variables—and asks the selected provider to identify the likely root cause.

Analysis starts read-only. You decide whether to apply the proposed correction. Crash notifications can be disabled from the notification itself or from settings.

![Crash analysis of a dump in the Visual Studio debugger: a null-pointer dereference, its evidence, and the minimal fix](https://cpppilot.com/images/marketplace-crash-analysis.png)

## Development chat

Use Codex or Claude for questions, exploration, and implementation work in the current workspace, with your own account or a CppPilot Cloud plan.

- Right-click C++ code and choose **Explain with CppPilot** to open an explanation and potential bugs in a new conversation.
- Continue any CppPilot result in a new conversation.
- Drag files from Solution Explorer into chat, or paste files and images.
- Resume conversations saved locally and kept separate by provider.
- Keep a separate model preference for Codex and Claude.
- Follow compact progress updates and cancel long-running work.

![Explain with CppPilot in the AI chat: the files Codex read, shown as activity cards, and its answer with clickable locations](https://cpppilot.com/images/marketplace-chat.png)

## Permissions you control

When a CLI requests permission to run commands, change files, or access additional resources, CppPilot displays a non-modal Visual Studio notification.

Review the affected paths, working directory, and reason, then allow once, allow until the operation ends, remember the permission for the current repository or working folder, or deny.

Remembered permissions are manageable from AI CLI Settings. CppPilot stores permission fingerprints and scopes, never raw command text. The integrated Visual Studio tools do not trigger unnecessary provider approval prompts; external MCP servers retain each provider's approval controls.

## Languages and requirements

![CppPilot Home with its quick actions: check the latest build, review the current changes, and open the AI chat](https://cpppilot.com/images/marketplace-home.png)

CppPilot follows the Visual Studio interface language and supports English, French, German, Italian, and Spanish. English is the fallback, and you can override the language in settings.

Requirements:

- Visual Studio 2022 or later with the MSVC C++ x64/x86 build tools.
- Codex CLI authenticated with `codex login`, Claude Code CLI authenticated with your Claude account, or a CppPilot Cloud account (free plan available).
- A complete Windows Codex bundle for Codex fix and review actions.
- Git for Git review features.

A separate CppPilot package is available for Visual Studio 2019.

## Privacy and licensing

CppPilot runs your locally installed Codex or Claude CLI under your own authentication and configuration, or Codex through CppPilot Cloud when you choose it. Code and context used by an operation may be transmitted by the selected CLI to OpenAI or Anthropic.

The extension has no telemetry. With your own Codex or Claude account, requests go to your provider without passing through CppPilot Cloud. Conversations, preferences, and logs stay on your computer.

With CppPilot Cloud, Codex sends its requests to CppPilot Cloud, which relays them to OpenAI without storing their content and counts their cost against your plan. It also counts, as anonymous daily totals, whether the Codex download was offered, declined, completed, or failed. See the [CppPilot Cloud privacy policy](https://cpppilot.com/privacy?from=marketplace).

CppPilot is an independent extension and is not an official Microsoft, OpenAI, or Anthropic product.
