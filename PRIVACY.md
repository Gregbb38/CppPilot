# CppPilot Privacy Notice

Last updated: August 24, 2026

CppPilot is a Visual Studio extension that runs a locally installed Codex CLI.
CppPilot does not include publisher-operated telemetry and does not automatically
send usage or diagnostic data to the CppPilot publisher.

## Data processed by Codex

When a user starts a Codex operation, CppPilot passes the information required for
that operation to the locally installed Codex CLI. Depending on the selected
feature, this may include prompts, MSVC build diagnostics, Git diffs, source-code
context, file paths, debugger call stacks, local variable names and values, and
images explicitly attached by the user.

The Codex CLI communicates with OpenAI under the user's own Codex authentication,
account, organization policies, and local configuration. OpenAI's applicable
terms and privacy policies govern that processing. CppPilot does not receive a
separate copy of the data sent by Codex CLI.

## Data stored locally

CppPilot stores the following data under `%LocalAppData%\CppPilot`:

- up to 50 chat conversation records in `chat-history.json`, with an atomic backup;
- bitmap images pasted into chat in the `chat-images` directory;
- a small `preferences.json` file containing only local UI preferences and the
  successful-operation count used to show the feedback invitation once;
- diagnostic logs in the `logs` directory, retained for up to 14 days.

Logs may contain exception messages, stack traces, versions, and local file paths.
They do not intentionally record submitted prompts, source files, complete build
output, or Codex command output. Unreferenced pasted images are deleted after a
minimum 24-hour safety period. Users can remove all locally stored CppPilot data
with **Clear local data** in the CppPilot tool window. They can also close Visual
Studio and delete `%LocalAppData%\CppPilot` manually.

## Diagnostics and feedback

The **Copy diagnostics** button places the extension version, environment details,
and recent log entries on the clipboard. It does not upload them. Users should
review the copied content before sharing it.

The **Send feedback** button opens a Google Form in the default browser. CppPilot
does not prefill or automatically submit the form. Information entered and
submitted by the user is processed through Google Forms and received by the form
owner. Users should not submit credentials, secrets, confidential source code,
build output, or other sensitive information.

The **Report issue** button opens GitHub's public issue form. CppPilot does not
prefill or submit an issue. Users choose what to enter and whether to publish it.

## Contact

Questions or privacy requests can be submitted through the CppPilot feedback form:

https://docs.google.com/forms/d/e/1FAIpQLSeJ_lBQPY8MFeDWjjE6A1LLe7bRgrH3avQFnCLajmIimGiIrQ/viewform?hl=en
