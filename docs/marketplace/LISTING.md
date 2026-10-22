# CppPilot — Visual Studio Marketplace listing

## Title

CppPilot

## Short description

Codex- or Claude-powered build fixes, Git reviews, crash analysis, and development chat for C++ in Visual Studio.

## Overview

CppPilot brings AI-assisted C++ workflows directly into Visual Studio. Diagnose and fix MSVC build errors, review local Git changes before committing, investigate native crashes from debugger context, and use a persistent development chat without leaving the IDE.

Choose the Codex CLI or Claude Code CLI installed on your computer and use your existing provider authentication. CppPilot detects both CLIs, automatically selects the only available provider, and never downloads or runs an installer.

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

## Fix build errors from Visual Studio

- Open the same build-error page from the Error List, the latest Build output, or a CppPilot build command.
- Fix one diagnostic at a time or use **Fix all errors** for a progressive multi-pass correction.
- Rebuild the relevant C++ project automatically when Visual Studio can identify its build scope.
- Follow each diagnostic through ready, correcting, verifying, resolved, or still-present states.
- Jump directly to supported source, project, props, and targets locations.

CppPilot supports common MSVC compiler, linker, and MSBuild diagnostics, including `Cxxxx`, `LNKxxxx`, and `MSBxxxx` errors.

## Review changes before committing

Start **Review with CppPilot** directly from the Git Changes window. CppPilot reviews staged, unstaged, and untracked changes using the existing current-changes review workflow. File and line references in the result are clickable, and validated findings can be sent back to the selected provider for a focused correction.

CppPilot can also review the current file, changes in the current file, or a branch against its detected parent branch.

## Analyze native crashes

When Visual Studio breaks on a supported native exception, assertion, or debug break, CppPilot can offer a non-modal crash analysis. It captures bounded debugger context—including the active location, call stack, arguments, and local variables—and asks the selected provider to identify the likely root cause.

Crash analysis starts read-only. You decide whether the selected provider should apply the proposed correction. Crash notifications can be disabled from the notification itself or from CppPilot settings.

## Chat with project context

Use the development chat with Codex or Claude for questions, exploration, and implementation work in the current workspace. Right-click selected C++ code to have it explained, with its file and lines included automatically. Conversations persist locally, remain separated by provider, and support text files, source files, logs, and image attachments. CppPilot keeps long-running work cancellable and presents compact progress updates inside its tool window.

## Your provider, language, and model

CppPilot follows the Visual Studio interface language by default and supports English, French, German, Italian, and Spanish, with English as the fallback. You can override the interface language in settings.

Choose Codex or Claude and keep a separate model preference for each provider. The selected provider applies consistently to diagnostics, reviews, crash analysis, fixes, and resumed chats.

## Permissions inside Visual Studio

When a CLI needs to run a command, change files, or request additional access, CppPilot displays a non-modal Visual Studio notification. Review the complete request—including affected paths, working directory, and reason—then allow it once, allow the displayed tool or group until the operation ends, remember it for the current repository or folder, or deny it. PowerShell and Bash permissions explicitly cover every command issued through that shell in the project.

Remembered permissions are manageable from **AI CLI Settings**. CppPilot stores only permission fingerprints and scopes, never raw command text. Requests are queued, closing one denies it, and the bounded decision history remains in memory only.

## Requirements

- Visual Studio 2022 or later with the MSVC C++ x64/x86 build tools. A separate CppPilot package is available for Visual Studio 2019.
- Either Codex CLI authenticated with `codex login`, or Claude Code CLI authenticated with your Claude account.
- A complete Windows Codex bundle is required when using Codex for fix and review actions.
- Git is required for Git review features.

## Privacy and control

CppPilot runs the locally installed Codex or Claude CLI under your own authentication and configuration. Code and context used by an operation may be transmitted by the selected CLI to OpenAI or Anthropic. Optional CppPilot telemetry is disabled by default and never includes source code, prompts, responses, paths, build output, Git data, images, debugger data, account identifiers, or tokens.

CppPilot is open source and distributed under the MIT License.

CppPilot is an independent open-source extension and is not an official Microsoft, OpenAI, or Anthropic product.

## Suggested gallery captions

1. **CppPilot Home** — Access build diagnostics, Git reviews, development chat, and project actions from one Visual Studio tool window.
2. **Fix build errors** — Select an individual MSVC diagnostic or progressively fix all errors, then verify the result with a targeted rebuild.
3. **Review before commit** — Launch the existing current-changes review directly from Visual Studio's Git Changes window.
4. **Analyze native crashes** — Turn bounded debugger context into a focused root-cause analysis and an optional correction.
5. **Configure CppPilot** — Choose Codex or Claude, configure the provider's model, and select the interface language.
