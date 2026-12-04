# CppPilot Privacy Notice

Last updated: December 4, 2026

CppPilot is a Visual Studio extension that runs a locally installed Codex CLI or
Claude Code CLI selected by the user, or, when the user chooses it, the official
Codex CLI connected to CppPilot Cloud.
CppPilot has no telemetry: it sends no usage, failure, or status data to its
publisher or to any other service. Earlier versions offered optional anonymous
telemetry; it was removed in version 1.11.0. Only a user who signs in to
CppPilot Cloud sends data to its publisher, as described below. Links that
CppPilot opens in the browser to cpppilot.com carry a `from` parameter naming
their origin (for example `?from=vs`); the site counts these visits only as
anonymous daily totals.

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

## CppPilot Cloud (preview)

CppPilot Cloud is optional. It is used only after the user signs in with an
email address and chooses **Use CppPilot Cloud**, and it can be turned off at any
time from the CppPilot Cloud page in Visual Studio.

While it is on, the Codex CLI sends its requests to CppPilot Cloud instead of
OpenAI directly. CppPilot Cloud relays them to OpenAI, which produces the answers
under its API terms, and records how much each request cost to apply the plan's
allowance. CppPilot Cloud does not store or log the content of the requests.

CppPilot Cloud stores the account's email address, plan, and subscription
status; for each signed-in installation, the computer name, the sign-in date,
the date of last use, and an irreversible fingerprint of its access token; per
month, the number of requests, the tokens they used, and their cost; and per day,
the cost, to apply weekly allowances. When an action runs with CppPilot Cloud,
CppPilot also sends its name (for example `fix-build` or `chat`); the service
writes it with the account in its logs and adds it to daily totals, to see which
features are used. It never receives the code, prompt, or answer this way. Payments are processed by Paddle as Merchant of Record; CppPilot Cloud never
sees card details. The service is hosted by Render in the European Union
(Frankfurt), and sign-in emails are sent through Brevo.

Users can see their plan, usage, and installations, sign an installation out,
change their email address, or delete their account from the account page at
https://cpppilot.com/account. The full privacy policy of the service is at
https://cpppilot.com/privacy.

When CppPilot Cloud is first used and no complete Codex CLI is installed,
CppPilot asks for permission, then downloads the official Codex CLI package from
OpenAI's GitHub releases, verifies it against a checksum built into CppPilot, and
extracts it under `%LocalAppData%\CppPilot\codex`. It runs no installer.
CppPilot tells CppPilot Cloud whether the download was offered, declined,
completed, or failed. The service adds these steps to anonymous daily totals and
records neither the account nor any other detail.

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
Tokens are not stored in preferences.

CppPilot stores the following data under `%LocalAppData%\CppPilot`:

- up to 50 chat conversation records in `chat-history.json`, including local paths
  of explicitly attached files, with an atomic backup;
- bitmap images pasted into chat in the `chat-images` directory;
- a small `preferences.json` file containing the Home display state, the selected AI CLI provider and models, the interface language, the
  crash-notification setting, and remembered permissions (provider, project
  folder, a short action label, and a hash of the approved request, without the
  raw command text);
- for CppPilot Cloud, the signed-in email address, whether the service is on,
  and the access token, encrypted for the current Windows user;
- the Codex CLI downloaded for CppPilot Cloud, in the `codex` directory;
- diagnostic logs in the `logs` directory, retained for up to 14 days.

Logs may contain exception messages, stack traces, versions, and local file paths.
They do not intentionally record submitted prompts, source files, complete build
output, or AI CLI command output. Unreferenced pasted images are deleted after a
minimum 24-hour safety period. Users can remove all locally stored CppPilot data
with **Clear local data** in the CppPilot tool window, except the downloaded Codex
CLI. They can also close Visual Studio and delete `%LocalAppData%\CppPilot`
manually. Clearing local data forgets the CppPilot Cloud sign-in without signing
the installation out of the service; **Sign out** in Visual Studio, or the
account page, does.

## Diagnostics and feedback

The **Copy diagnostics** button places the extension version, environment details,
and recent log entries on the clipboard. It does not upload them. Users should
review the copied content before sharing it.

The **Send feedback** button opens a Google Form in the default browser. CppPilot
does not prefill or automatically submit the form. Information entered and
submitted by the user is processed through Google Forms and received by the form
owner. Users should not submit credentials, secrets, confidential source code,
build output, or other sensitive information.

## Contact

Questions or privacy requests can be submitted through the CppPilot feedback form:

https://docs.google.com/forms/d/e/1FAIpQLSeJ_lBQPY8MFeDWjjE6A1LLe7bRgrH3avQFnCLajmIimGiIrQ/viewform?hl=en
