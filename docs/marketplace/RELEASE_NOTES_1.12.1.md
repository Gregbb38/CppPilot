# CppPilot 1.12.1

CppPilot 1.12.1 finds a Claude Code CLI installed while Visual Studio is open.

## Fixed

- **Claude installed after Visual Studio started.** CppPilot now also reads the
  user and machine PATH, so a Claude Code CLI installed in any folder of the
  PATH is found without restarting Visual Studio. A `claude.cmd` installed with
  npm also finds a Node.js installed since Visual Studio started.

For everything new in 1.12.0, including CppPilot Cloud (preview), see the
[1.12.0 release notes](RELEASE_NOTES_1.12.0.md).
