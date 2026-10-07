# CppPilot 1.8.0

CppPilot 1.8.0 lets you ask about code straight from the editor, broadens Codex
CLI compatibility, completes the interface translations, and includes the
improvements from 1.7.9.

## What's new

- Right-click selected C++ code, or a line, and choose **Explain with
  CppPilot** to get an explanation and potential bugs in AI Chat without any file
  being changed, or **Ask CppPilot...** to write your own question about it. The
  file and lines are included automatically.

## What's improved

- Accept every Codex CLI version that provides the app-server WebSocket
  transport CppPilot uses. When Codex rejects a request as an unknown method or
  parameter, CppPilot explains that the installed version must be updated.
- Translate the whole interface into English, French, German, Italian, and
  Spanish, including the AI CLI settings, provider usage, AI change actions, chat
  hints, and Codex usage limits on Home, with dates and numbers in the selected
  language.
- Name the provider actually used when Claude or Codex returns no answer, in the
  interface language.
- Describe Claude Code alongside Codex throughout the documentation.

The requests CppPilot sends to Codex and Claude are unchanged, and the
regression suite now checks them for every operation against both CLIs.

CppPilot 1.8.0 supports Visual Studio 2022 and later. A separate package is
available for Visual Studio 2019.
