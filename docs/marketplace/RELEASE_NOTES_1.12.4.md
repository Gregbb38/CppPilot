# CppPilot 1.12.4

CppPilot 1.12.4 lets you talk to the AI while it works: write in the chat during
a request, and answer the questions Codex and Claude ask.

## What's new

- **Write while the AI works.** The chat input stays open during a request. A
  message you send joins the work in progress: Codex takes it in its running
  turn, and Claude at its next step, or right after its reply when it was
  already writing it. A message sent after the request ended starts the next
  one.
- **Answer the AI's questions in the chat.** When Codex or Claude needs a
  decision, its question appears above the chat input with its options and a
  field for your own answer. **Send answers** returns them to the AI, which
  goes on with them; **Skip** lets it continue with its own judgment. Your
  answers stay in the conversation. Codex's questions used to stop the
  request, and Claude's were shown as a permission and never answered.

## Fixed

- **Claude installed after Visual Studio started.** CppPilot now also reads the
  user and machine PATH, so a Claude Code CLI installed in any folder of the
  PATH is found without restarting Visual Studio. A `claude.cmd` installed with
  npm also finds a Node.js installed since Visual Studio started.

For everything new in 1.12.0, including CppPilot Cloud (preview), see the
[1.12.0 release notes](RELEASE_NOTES_1.12.0.md).
