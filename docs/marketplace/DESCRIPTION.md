# CppPilot

**Codex or Claude-powered C++ workflows, directly inside Visual Studio.**

CppPilot brings build diagnostics, Git reviews, native crash analysis, and a persistent development chat together in one Visual Studio extension. Choose a locally installed **Codex CLI** or **Claude Code CLI** and use your existing account and configuration without leaving the IDE.

CppPilot detects both CLIs, automatically selects the only available provider, and keeps your provider and model preferences separate when both are installed.

## New in 1.11.0

- Analyze crash dumps: choose a dump and the folders of its `.pdb` files, and CppPilot opens it in the native debugger and explains the crash.
- Continue any result in AI Chat: ask follow-up questions about an error, a review, or a crash analysis without copying it.
- Analyze your solution and projects: right-click them to find inconsistent, accidental, slow, or outdated build settings, each with the line to change, explained and fixable by the AI.
- Codex and Claude can read the settings your C++ projects are built with: include directories, definitions, C++ standard, toolset, and libraries, including values inherited from property sheets.
- The AI reads code as it is in the editor, including unsaved changes and your selection.
- Ask the AI to show you code: it opens the file in the editor at the right line.
- Build error and warning explanations, crash analyses, and fix summaries are written in the language of Visual Studio.
- Tables in AI answers are shown as aligned columns.
- Folders opened without a solution, such as CMake folders, explain how to build instead of showing an internal error.

## Fix C++ build errors

Turn Visual Studio build diagnostics into focused corrections:

- Open the same error workspace from the **Error List**, the latest **Build** output, or a CppPilot build command.
- Review every detected compiler, linker, or MSBuild error on one page.
- Fix a single diagnostic with its dedicated **Fix** button.
- Use **Fix all errors** for a progressive, multi-pass correction.
- Automatically rebuild the relevant C++ project when Visual Studio can determine the build scope.
- Follow each error through its ready, correcting, verifying, resolved, or still-present state.
- Open supported source, project, `.props`, and `.targets` locations directly.

CppPilot supports common MSVC diagnostics such as `Cxxxx`, `LNKxxxx`, and `MSBxxxx` errors.

## Review changes before committing

Run **Review with CppPilot** directly from the Visual Studio **Git Changes** window. CppPilot examines staged, unstaged, and untracked changes with repository context, then presents concise findings with clickable file and line references.

When a review identifies an actionable issue, you can ask the selected AI provider to correct the findings using a dedicated fix action. You can also review the current file, the changes in the current file, or a branch against its detected parent branch.

## Analyze native crashes

When Visual Studio breaks on a supported native exception, assertion, or debug break, CppPilot can display a non-modal analysis notification. The analysis uses bounded debugger context, including the active location, call stack, arguments, and local variables, to help identify the likely root cause.

Crash analysis starts in read-only mode. You remain in control and explicitly choose whether the selected provider should apply a proposed correction. Notifications can be disabled directly from the notification or from CppPilot settings.

## Chat with project context

Use the persistent development chat with Codex or Claude to explore code, ask technical questions, investigate logs, or implement a feature in the current workspace. Right-click selected C++ code to have it explained, with its file and lines included automatically. Conversation sessions remain separated by provider.

- Resume conversations across Visual Studio sessions.
- Attach source files, text files, logs, and images with the file picker.
- Drag files from Windows Explorer directly into the chat.
- Paste images from the clipboard.
- Cancel long-running operations and follow compact progress updates.

## Choose your provider, language, and model

Select **Codex** or **Claude** in CppPilot settings. If only one compatible CLI is installed, CppPilot selects it automatically. If a CLI is missing, CppPilot links to the provider's official installation instructions or lets you locate an existing executable; it never downloads or runs an installer.

CppPilot follows the Visual Studio interface language by default. The interface is available in:

- English
- French
- German
- Italian
- Spanish

Unsupported languages fall back to English, and a manual language override is available in settings.

Codex can use its configured default, a model advertised by the signed-in account, or an exact model ID. Claude can use its default or a separately configured model ID. The active provider and model apply consistently to build diagnostics, reviews, crash analysis, fixes, and chat.

## Approve actions without leaving Visual Studio

When Codex or Claude needs to run a command, change files, or request additional access, CppPilot displays a non-modal Visual Studio notification. You can:

- review the complete command, affected paths, working directory, and reason;
- allow the action once;
- allow the same request until the current operation ends; or
- remember the displayed tool, tool group, executable, or exact request in the current repository or working folder; or
- deny it.

Remembered permissions can be reviewed, revoked individually, or cleared from **AI CLI Settings**. CppPilot stores only a permission fingerprint and its scope, never the raw command text. Permission requests are queued, closing a request denies it, and the bounded decision history stays in memory only. Read-only workflows continue to block file edits.

## Safety, privacy, and control

- Analysis workflows remain read-only and deny file-editing tools.
- File modifications require an explicit write-capable action and any requested approval.
- CLI actions that require additional access are presented for approval inside Visual Studio.
- CppPilot runs your locally installed Codex or Claude CLI with your own authentication and configuration.
- Code and context required by an operation may be transmitted by the selected CLI to OpenAI or Anthropic.
- Optional CppPilot telemetry is disabled by default.
- Telemetry never includes source code, prompts, responses, file paths, build output, Git data, images, debugger data, account identifiers, or authentication tokens.

CppPilot is open source and distributed under the [MIT License](https://github.com/Gregbb38/CppPilot/blob/main/LICENSE).

## Requirements

- Visual Studio 2022 or later with the **MSVC C++ x64/x86 build tools**.
- For Visual Studio 2019, install the separate **CppPilot for Visual Studio 2019** package.
- Either a compatible [Codex CLI](https://learn.chatgpt.com/docs/codex/cli) installation authenticated with `codex login`, or a compatible [Claude Code CLI](https://code.claude.com/docs/en/overview) installation authenticated with your Claude account.
- Git for Git review features.

CppPilot validates the CLI capabilities it needs instead of requiring one exact CLI version. A complete Windows Codex bundle is required for Codex fix and review actions.

## Get started

1. Install the CppPilot VSIX that matches your Visual Studio version.
2. Open **Extensions > CppPilot > Home**.
3. Select Codex or Claude and verify the detected CLI in **AI CLI Settings**.
4. Open a C++ solution and choose a build check, Git review, crash analysis, or chat workflow.

## Source code and support

CppPilot is developed in the open. View the source code, report a problem, or suggest a feature on [GitHub](https://github.com/Gregbb38/CppPilot).

> CppPilot is an independent open-source extension and is not an official Microsoft, OpenAI, or Anthropic product.
