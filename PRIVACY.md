# CppPilot Privacy Notice

Last updated: October 5, 2026

CppPilot is a Visual Studio extension that runs a locally installed Codex CLI or
Claude Code CLI selected by the user.
CppPilot includes optional, publisher-operated anonymous telemetry. It is disabled
by default and sends nothing unless the user explicitly selects **Enable anonymous
telemetry**. Builds without a configured telemetry endpoint do not show the choice
and cannot send telemetry.

## Optional anonymous telemetry

When enabled, CppPilot sends small custom events to Microsoft Application Insights:

- operation category (`build`, `review`, `chat`, `crash`, or `settings`), completion
  outcome, coarse duration range, extension version, and coarse Visual Studio family
  (`vs2019`, `vs2022`, `vs2026`, or `unknown`);
- technical failure category and HRESULT, without the exception message or stack;
- selected AI CLI provider (`codex` or `claude`) and coarse state: found, missing,
  or incomplete; signed in, sign-in required, or unknown; supported or unsupported;
  and sandbox helper available, missing, or not required.

CppPilot does not attach a stable user or device identifier. It does not send
prompts, AI CLI responses, source code, diffs, build output, file paths, branch,
project or solution names, images, call stacks, variables, model names, AI CLI
installation paths, account details, email addresses, organizations, credentials,
or tokens. Standard network metadata such as IP address may be processed by
Microsoft while delivering telemetry, subject to Microsoft Azure's terms.

The one-time consent choice is stored in the local preferences file. It can be
changed at any time under **More > Anonymous telemetry...**. **Clear local data**
also removes the choice and disables further telemetry until consent is given
again. Telemetry delivery failures are ignored and never block a CppPilot action.
Event retention is controlled by the publisher's Application Insights resource
and will be kept no longer than necessary to measure adoption and diagnose defects.

## Data processed by the selected AI CLI

When a user starts an AI operation, CppPilot passes the information required for
that operation to the locally installed Codex or Claude CLI. Depending on the selected
feature, this may include prompts, MSVC build diagnostics, Git diffs, source-code
context, file paths, debugger call stacks, local variable names and values, images,
and the contents of text or code files explicitly attached by the user.

The selected CLI communicates with OpenAI or Anthropic under the user's own
authentication, account, organization policies, and local configuration. The
selected provider's applicable terms and privacy policies govern that processing.
CppPilot does not receive a separate copy of the data sent by the CLI.

## Data stored locally

CppPilot's integrated Visual Studio MCP server lets the selected AI CLI request
solution/project details, active editor location, Error List entries, build output,
and bounded debugger snapshots. Those results become context for the selected AI
provider. Project builds require approval through CppPilot's existing permissions.
The server can be disabled in AI CLI Settings.

The server listens only on `127.0.0.1`, on a random port, and authenticates with
a random token per instance. Temporary connection JSON files are stored in a
`CppPilot-MCP-*` folder under the user's temporary directory. They may include the
optional external MCP configuration as well as this temporary token. They are
deleted when the server is disabled, local data is cleared, or Visual Studio
shuts down normally. Files left behind by a Visual Studio crash are deleted the
next time CppPilot starts, and their old endpoint and token are never reused.
Tokens are not stored in preferences or telemetry.

CppPilot stores the following data under `%LocalAppData%\CppPilot`:

- up to 50 chat conversation records in `chat-history.json`, including local paths
  of explicitly attached files, with an atomic backup;
- bitmap images pasted into chat in the `chat-images` directory;
- a small `preferences.json` file containing local telemetry consent, Home display
  state, the selected AI CLI provider and models, the interface language, the
  crash-notification setting, and remembered permissions (provider, project
  folder, a short action label, and a hash of the approved request, without the
  raw command text);
- diagnostic logs in the `logs` directory, retained for up to 14 days.

Logs may contain exception messages, stack traces, versions, and local file paths.
They do not intentionally record submitted prompts, source files, complete build
output, or AI CLI command output. Unreferenced pasted images are deleted after a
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
