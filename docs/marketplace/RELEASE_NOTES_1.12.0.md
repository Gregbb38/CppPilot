# CppPilot 1.12.0

CppPilot 1.12.0 works without a Codex or Claude account: sign in to CppPilot
Cloud with your email address and start with the free plan.

## What's new

- **CppPilot Cloud (preview).** CppPilot runs the official Codex CLI through
  CppPilot Cloud, which provides the AI of your plan. The free plan includes a
  small monthly allowance to try CppPilot; the Pro plan is for daily use. See
  [plans and prices](https://cpppilot.com/pricing). The AI chat is not included
  in these plans; build fixes, reviews, crash analysis, and project analysis are.
- **Nothing else to install.** The first time you use CppPilot Cloud without a
  complete Codex CLI, CppPilot asks to download the official Codex package from
  OpenAI's GitHub releases, checks it against the checksum built into CppPilot,
  and runs no installer.
- **The CppPilot Cloud page.** In the CppPilot window, see your plan and the
  share of your allowance used, turn CppPilot Cloud on or off, and open your
  account to upgrade, manage your subscription and installations, or delete your
  data.
- **Offered when it helps.** Home offers CppPilot Cloud when neither Codex nor
  Claude is installed, and CppPilot offers it when your own Codex or Claude plan
  reaches its usage limit.

## What's improved

- AI CLI Settings opens inside the CppPilot window. In its own window, Visual
  Studio kept keys such as Delete and the arrows from reaching its fields.
- Pages that CppPilot opens in your browser come to the front instead of staying
  behind Visual Studio.
- Links in AI answers show their text and open the file they name, at its line,
  or the web page; they were shown as raw Markdown.
- **Report issue** is removed; report bugs with **Send feedback**.
- Home no longer waits on the chat actions, and never shows the status of an
  earlier refresh.

CppPilot itself still has no telemetry. With CppPilot Cloud, Codex sends its
requests to CppPilot Cloud, which relays them to OpenAI without storing their
content; see the [privacy policy](https://cpppilot.com/privacy).

CppPilot 1.12.0 supports Visual Studio 2022 and later. A separate package is
available for Visual Studio 2019.
