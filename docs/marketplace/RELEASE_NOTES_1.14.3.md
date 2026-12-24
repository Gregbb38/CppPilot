# CppPilot 1.14.3

CppPilot 1.14.3 brings back the questions Codex asks in the chat, and always shows its errors.

- **Codex questions are back.** Codex CLI 0.180, which comes with the
  current Codex extension for VS Code, asks its questions without waiting
  for the answer. CppPilot did not recognise them, so they never appeared
  and the chat looked busy until the request was cancelled. The questions
  now appear above the chat input again, and your answers, or Skip, go back
  to Codex in the same turn. Older Codex versions still work.
- **Errors are always shown.** When the CppPilot window was behind another
  tab, for example after a debugging session, an error such as a missing
  symbol folder was written in a window you could not see. CppPilot now
  brings its window to the front first.

Available for Visual Studio 2022+ and Visual Studio 2019.
