# CppPilot 1.14.3 for Visual Studio 2019

Use Codex or Claude in Visual Studio 2019 for C++ build diagnostics, Git reviews, crash and dump analysis, project checks, and development chat.

This is the Visual Studio 2019 (16.x) edition of CppPilot. It has the same features as the [CppPilot package for Visual Studio 2022 and later](https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot), and the two are released together.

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
- **Report a problem.** **Report a problem...**, in More actions and on Home, opens a GitHub issue or an email with the CppPilot, Visual Studio, Windows and AI CLI versions filled in, and copies the diagnostics to the clipboard for you to review and paste.
- **Results and chat.** The text of results and of the chat can no longer be selected, a change made to fix a Visual Studio 2026 crash: **Copy** copies the whole result, and links still open their file or page.
- **Fix warnings from the editor.** On a line with a warning of the latest build, the light bulb (Ctrl+.) offers **Fix with CppPilot**: CppPilot fixes the warning and rebuilds its project to verify it.
- **The newest Codex on your computer.** When several Codex CLIs are installed, CppPilot uses the newest complete one.
- **Refused models explained.** When Codex or Claude Code refuses the configured model, CppPilot explains it in its interface language and offers a newer Codex or another model.
- **CppPilot Cloud allowance.** A warning when 80 % of the allowance is used, and a clear message with the renewal date when it is used up.
- **An installed CLI in one click.** When CppPilot finds neither Codex nor Claude, Home offers to select an installed codex.exe or claude.exe, next to CppPilot Cloud. A missing Claude CLI now offers CppPilot Cloud too.

## Build diagnostics and fixes

Open the same diagnostic workflow from the Error List, the latest Build output, or a CppPilot build command. On a C or C++ line with an error or warning of the latest build, the editor's light bulb (Ctrl+.) offers **Fix with CppPilot**.

Fix one diagnostic at a time or use **Fix all errors** for progressive, multi-pass correction. CppPilot rebuilds the relevant C++ project and tracks each diagnostic through ready, correcting, verifying, resolved, or still-present states.

**Check Last Build Warnings** displays one card per warning, with **Open location** and **Fix** actions, plus **Fix all warnings**. The AI is instructed to correct the underlying issue without disabling the warning.

Supported diagnostics include common MSVC compiler, linker, and MSBuild errors (`Cxxxx`, `LNKxxxx`, `MSBxxxx`). The [guides to common MSVC errors](https://cpppilot.com/errors?from=marketplace) include downloadable examples you can build before and after the correction.

## Git reviews

Start **Review with CppPilot** from the Git Changes window to review staged, unstaged, and untracked changes. You can also review the current file, changes in the current file, or a branch against its detected parent branch.

Findings appear as cards with a priority, a title, a clickable location, and an explanation. **Fix review findings** sends them back to the selected provider for focused correction.

![A review finding card: an out-of-bounds loop bound, with its priority, location, explanation, and fix](https://cpppilot.com/images/marketplace-review.png)

## Crashes and crash dumps

When Visual Studio breaks on a supported native exception, assertion, or debug break, CppPilot can offer a crash analysis. It captures bounded debugger context (location, call stack, arguments, local variables) and asks the selected provider for the likely root cause. Analysis starts read-only; you decide whether to apply the proposed correction.

**Analyze Crash Dump...** opens a `.dmp` file in the native debugger with the symbol folders you choose and explains the crash. Your debugger symbol path is restored afterward.

![Crash analysis of a dump in the Visual Studio debugger: a null-pointer dereference, its evidence, and the minimal fix](https://cpppilot.com/images/marketplace-crash-analysis.png)

## Solution and project analysis

Right-click the solution or a project in Solution Explorer and choose **CppPilot > Analyze Solution**, **Analyze Selected Project**, or **Build Performance and Modernization**. CppPilot reads the `.sln` and `.vcxproj` files with the values Visual Studio evaluates for every configuration, including property sheets, and finds inconsistent, accidental, slow, or outdated settings: mismatched runtime libraries (LNK2038), shared intermediate directories, `_DEBUG` in Release, no parallel compilation, old toolsets, and more.

Each finding points to the line to change. The analysis itself never changes a file; **Fix review findings** can correct the project files.

## Debug with the AI

With your own Codex or Claude account, the AI can use the Visual Studio debugger and code model through CppPilot's integrated MCP server:

- **Read values while paused:** variables, members, array elements, or comparisons, in the current frame or a caller's. Expressions that could change the program are refused.
- **Breakpoints and stepping:** after you approve it, the AI sets or removes a breakpoint, continues, steps, or breaks into the program. It never starts or stops debugging.
- **Threads and modules:** call stacks of every thread for hangs and deadlocks, and loaded modules with their symbol status.
- **Code outline and includes:** the classes and functions of a file, and the file an `#include` resolves to for the project and configuration.

The same server gives both providers the open solution, project settings, the active document and selection, the Error List, and Build output. You can disable it in AI CLI Settings, or add an external MCP configuration file.

## Development chat

Use Codex or Claude for questions, exploration, and implementation work in the current workspace.

- Right-click C++ code and choose **Explain with CppPilot**.
- Continue any CppPilot result (error explanation, review, crash or project analysis) in a new conversation with **Continue in chat**.
- Write while the AI works, and answer its questions directly in the chat.
- Drag files from Solution Explorer into chat, or paste files and images.
- Resume conversations saved locally, separately for each provider.

![Explain with CppPilot in the AI chat: the files Codex read, shown as activity cards, and its answer with clickable locations](https://cpppilot.com/images/marketplace-chat.png)

## Permissions you control

When a CLI requests permission to run commands, change files, or access additional resources, CppPilot shows a non-modal notification with the affected paths, working directory, and reason. Allow once, allow until the operation ends, remember the permission for the current repository or folder, or deny. Remembered permissions are manageable from AI CLI Settings; CppPilot stores fingerprints and scopes, never raw command text.

## Languages and requirements

CppPilot follows the Visual Studio interface language and supports English, French, German, Italian, and Spanish. You can override the language in settings.

Requirements:

- Visual Studio 2019 (16.x) Community, Professional, or Enterprise, with the MSVC C++ x64/x86 build tools. For Visual Studio 2022 or later, install the [CppPilot package for Visual Studio 2022 and later](https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot) instead.
- Codex CLI authenticated with `codex login`, Claude Code CLI authenticated with your Claude account, or a CppPilot Cloud account (free plan available).
- A complete Windows Codex bundle for Codex fix and review actions.
- Git for Git review features.

## Privacy and licensing

CppPilot runs your locally installed Codex or Claude CLI under your own authentication and configuration, or Codex through CppPilot Cloud when you choose it. Code and context used by an operation may be transmitted by the selected CLI to OpenAI or Anthropic.

The extension has no telemetry. With your own Codex or Claude account, requests go to your provider without passing through CppPilot Cloud. Conversations, preferences, and logs stay on your computer.

With CppPilot Cloud, Codex sends its requests to CppPilot Cloud, which relays them to OpenAI without storing their content and counts their cost against your plan. See the [CppPilot Cloud privacy policy](https://cpppilot.com/privacy?from=marketplace).

CppPilot is an independent extension and is not an official Microsoft, OpenAI, or Anthropic product.
