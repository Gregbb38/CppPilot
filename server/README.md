# CppPilot Cloud (prototype)

CppPilot Cloud lets CppPilot users run Codex without their own OpenAI account. The
extension still starts the Codex CLI locally, but passes it a custom model provider:

```
codex -c model_provider="cpppilot-cloud"
      -c model_providers.cpppilot-cloud={name = "CppPilot Cloud", base_url = "<service>/v1",
                                          env_key = "CPPPILOT_CLOUD_TOKEN", wire_api = "responses"}
      app-server ...
```

CppPilot also passes `-c windows.sandbox="elevated"`. The separate Codex home has no
Windows sandbox setting. Without one, Codex blocks every shell command. The unelevated
sandbox refuses a writable workspace that contains a protected `.git` folder. The elevated
sandbox asks once for administrator approval (UAC) for that Codex home.

The token is passed in the `CPPPILOT_CLOUD_TOKEN` environment variable, never on the
command line. `CODEX_HOME` is set to `%LOCALAPPDATA%\CppPilot\cloud-codex-home`, so the
user's own Codex configuration and sign-in are left alone. The user turns the mode on
under **AI CLI Settings > CppPilot Cloud**. The token is encrypted with DPAPI in
`preferences.json`.

This service relays OpenAI Responses API requests with the publisher's OpenAI key. For
each request it:

- authenticates the CppPilot token (only its SHA-256 hash is stored);
- refuses the request with `402` once the plan's monthly allowance, in US dollars, is used up;
- replaces the model with the plan's model, applies the plan's reasoning effort, and removes
  `service_tier` so a client cannot request priority pricing;
- limits each account to `MaximumConcurrentRequests` concurrent requests;
- streams the answer back and reads the token usage from the final event, then records its
  cost from `Prices`.

The service never logs or stores prompts, code, or answers. It logs only token counts and
cost per account.

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/v1/responses` | Relayed to OpenAI (streamed or not) |
| `POST` | `/v1/responses/compact` | Relayed to OpenAI (context compaction) |
| `GET` | `/v1/cpppilot/account` | Plan, model, `used_usd`, `limit_usd`, `requests`, `resets_at`; shown in CppPilot Home and Settings |

## Running locally without spending

```powershell
cd server
python -I tools/fake_openai.py              # fake Responses API on 127.0.0.1:5090
cd CppPilot.Cloud
dotnet run -- create-account me@example.com pro   # prints the token once
dotnet run                                   # Development: http://127.0.0.1:5080
```

In Visual Studio, open **AI CLI Settings**, select Codex, check **Use CppPilot Cloud**,
enter `http://127.0.0.1:5080/v1` and the token, and save. Plain HTTP is accepted only
on the loopback interface.

## Running against OpenAI

1. Set `OPENAI_API_KEY` in the service environment. Never put the key in a file that is
   committed.
2. In `appsettings.json`, set each plan's `Model` to a model available to the API key.
   Fill in `Prices` for each of these models from OpenAI's current price list. Without a
   price, the service refuses requests for that model (`503`) instead of serving them
   unmetered. The prices in `appsettings.json` are OpenAI's Standard-tier prices for
   requests of up to 272K input tokens, as published on 2026-10-23
   (https://developers.openai.com/api/docs/pricing). Longer requests cost more.
3. Run it behind HTTPS.

## Measured cost per action (2026-10-23)

These costs were measured with Codex 0.163 and CppPilot's own prompts, on a 6-file C++
project with build errors. Each action is one Codex turn; a turn can make several
requests.

| Action | free (`gpt-6-luna`, low effort) | pro (`gpt-6.1-sol`) |
|---|---|---|
| Explain build errors | $0.0014 (1 request) | $0.027 (1 request) |
| Fix build errors | $0.0022 (5 requests) | $0.037 (4 requests) |
| Review current changes | $0.0021 (4 requests) | $0.033 (4 requests) |
| Commit message | $0.0011 (1 request) | $0.023 (1 request) |
| Chat question | $0.0016 (3 requests) | $0.029 (3 requests) |

Each request carries about 11.4K input tokens of Codex instructions. In a multi-request
turn, most of that input is cached. Both models found both injected review bugs. The free
model guessed an ambiguous fix, against CppPilot's instructions; the pro model asked for
the decision. Real solutions are larger than this test project, so expect higher costs.

## Prototype limits / next steps

- Storage is two JSON files (`data/accounts.json`, `data/usage.json`). Replace them with a
  database before production use.
- Accounts are created from the command line. Next steps: sign-up with email
  verification, browser sign-in from CppPilot (instead of pasting a token), and payment
  through a merchant of record (Paddle or Lemon Squeezy) that updates the plan through a
  webhook.
- The allowance is checked before each request, so the last request can exceed it
  slightly.
- When the service answers `402`, Codex retries 5 times before showing the message.
- Measure the real cost per CppPilot action (fix, review, chat turn) with the `usage` logs
  before setting plan prices.
- `PRIVACY.md`, terms of service, and terms of sale must describe this mode before release:
  code is then sent through the publisher's service.
