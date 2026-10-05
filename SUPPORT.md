# CppPilot support

CppPilot is currently maintained for Visual Studio 2019 and Visual Studio
2022 or later on Windows, with the MSVC C++ workload and an authenticated Codex
CLI or Claude Code CLI installation.

Before reporting a problem:

1. Open **Extensions > CppPilot > AI CLI Settings**, check the selected provider,
   and run **Test CLI**.
2. Reproduce the problem with the smallest possible solution or project.
3. In the CppPilot tool window, select **Copy diagnostics**.
4. Remove source code, paths, or account information you do not want to share.

Report reproducible bugs through the CppPilot **Report issue** button or at
<https://github.com/Gregbb38/CppPilot/issues>. Product suggestions and general
comments can be sent with **Send feedback**.

CppPilot's optional anonymous telemetry is disabled until explicit consent and
contains only coarse usage, sanitized failure, and AI CLI status events. Logs,
conversations, code, prompts, paths, and build content remain local unless the user
explicitly includes them in a report. See [PRIVACY.md](PRIVACY.md).
