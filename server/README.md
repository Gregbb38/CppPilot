# CppPilot Cloud (prototype)

CppPilot Cloud lets CppPilot users run Codex without their own OpenAI account. The
extension still starts the Codex CLI locally, but passes it a custom model provider:

```
codex -c model_provider="cpppilot-cloud"
      -c model_providers.cpppilot-cloud={name = "CppPilot Cloud", base_url = "<service>/v1",
                                          env_key = "CPPPILOT_CLOUD_TOKEN", wire_api = "responses"}
      app-server ...
```

CppPilot also passes `-c windows.sandbox="elevated"`. A Codex home without a Windows
sandbox setting blocks every shell command. The unelevated sandbox refuses a writable
workspace that contains a protected `.git` folder. The elevated sandbox asks once for
administrator approval (UAC).

Codex keeps its usual home (`~/.codex`). The elevated sandbox creates machine-wide Windows
accounts and stores their passwords in the Codex home that set it up. A separate home for
CppPilot Cloud would reset those passwords for the user's own Codex, and the other way
round, with a new UAC prompt at each switch. The `-c` overrides take precedence over the
user's `config.toml` without changing it; Codex 0.163 activates profiles only through
`--profile`, which CppPilot never passes. CppPilot Cloud conversations therefore appear
in the user's Codex history, and the user's own MCP servers are loaded as usual.

The token is passed in the `CPPPILOT_CLOUD_TOKEN` environment variable, never on the
command line. The user turns the mode on
under **AI CLI Settings > CppPilot Cloud > Sign in...**. The token is encrypted with
DPAPI in `preferences.json`. Changing the service address signs out, so that a token is
never sent to another server.

This service relays OpenAI Responses API requests with the publisher's OpenAI key. For
each request it:

- authenticates the CppPilot token (only its SHA-256 hash is stored);
- refuses the request with `402` once the plan's weekly or monthly allowance, in US dollars, is used up;
- refuses chat turns with `403` when the plan does not include the chat (`Chat: false`).
  CppPilot names the action in the `X-CppPilot-Action` header (`chat` or `task`) of the
  provider it configures, and checks the plan before a chat turn so that nothing is sent;
- replaces the model with the plan's model, applies the plan's reasoning effort, and removes
  `service_tier` so a client cannot request priority pricing;
- limits each account to `MaximumConcurrentRequests` concurrent requests, and the whole
  service to `MaximumDailySpendUsd` (50 USD by default) of provider cost per UTC day: past
  it, requests are refused with `503` until midnight UTC and an error is logged;
- streams the answer back and reads the token usage from the final event, then records its
  cost from `Prices`.

The service never logs or stores prompts, code, or answers. It logs only token counts and
cost per account.

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/v1/responses` | Relayed to OpenAI (streamed or not) |
| `POST` | `/v1/responses/compact` | Relayed to OpenAI (context compaction) |
| `GET` | `/v1/cpppilot/account` | Email, plan, model, subscription status, `used_usd`, `limit_usd`, `requests`, `resets_at`; shown in CppPilot Home and Settings |
| `POST` | `/v1/cpppilot/auth/start` | Starts a sign-in: session secret (polled), user code, page URL |
| `POST` | `/v1/cpppilot/auth/poll` | `202` while pending, then the token once, then `410` |
| `POST` | `/v1/cpppilot/auth/revoke` | Revokes the calling token (sign out) |
| `GET`/`POST` | `/signin/{id}`, `/signin/confirm` | Browser pages: email form, emailed link confirmation |
| `POST` | `/v1/cpppilot/billing/link` | Checkout link for a free account, Paddle customer portal link for a subscriber |
| `GET` | `/checkout/{ticket}`, `/checkout-complete` | Paddle.js checkout page (ticket valid 15 minutes) |
| `POST` | `/paddle/webhook` | Paddle subscription events (signature verified) |

## Website

The service also serves the public website: `/` (what CppPilot does and how CppPilot Cloud
works), `/pricing`, `/terms` (terms of sale, with Paddle as reseller and Merchant of
Record), `/refunds` (full refund within `RefundDays`, 14 by default, of the first
payment), and `/privacy`. Paddle reviews these pages before it allows live sales.

The legal details come from `Cloud:Site` (`SellerName`, `SellerAddress`, `ContactEmail`,
`ProPrice`, `MarketplaceUrl`). Missing ones are highlighted on the pages as
`[to be completed]`. The policies are drafts: have them checked, in particular the terms
and the privacy policy, before selling.

## Sign-in

Sign-in works like a device authorization (`gh auth login`, `az login`):

1. CppPilot calls `auth/start`. It shows the user code and opens the page in the browser.
2. The page asks for an email address and sends a one-time link (valid for 15 minutes, at
   most 3 emails per sign-in and 1 per minute per address).
3. The link opens a confirmation page. Mail scanners that open links therefore cannot sign
   in on their own. The page shows the same code as Visual Studio, so a sign-in link sent
   by someone else is recognized.
4. CppPilot polls `auth/poll` and receives a new token for this installation. Signing in
   with a new address creates a free account.

Sign-in sessions live in memory: restarting the service cancels sign-ins in progress,
not accounts or tokens.

## Paddle

1. In Paddle (sandbox first), create the product **CppPilot Cloud Pro** with a monthly
   price. Set `Cloud:Paddle:ProPriceId` to its `pri_...` ID.
2. Create a client-side token and set `Cloud:Paddle:ClientToken` (`test_...` in sandbox,
   `live_...` in production). Set `Cloud:Paddle:Environment` to `sandbox` or `live`.
3. Create an API key with the `customer_portal_session.write` permission (subscription
   management link) and the `subscription.write` permission (an account deleted with a
   running subscription cancels it). Put it in the `PADDLE_API_KEY` environment variable.
4. Create a notification destination for `<PublicUrl>/paddle/webhook` with the
   `subscription.*` events. Put its secret key (`pdl_ntfset_...`) in
   `PADDLE_WEBHOOK_SECRET`.
5. Set `Cloud:PublicUrl` to the public HTTPS address of the service, and approve that
   domain in Paddle for checkouts.

The checkout passes the account ID in `custom_data`. Subscription events set the plan:
`active`, `trialing`, and `past_due` give **pro**; `canceled` and `paused` give **free**.
Events older than the last one applied are ignored, because Paddle does not guarantee
their order.

## Email

`Cloud:Email:Mode` is `console` in Development: sign-in links are written to the service
log. In production, set `Mode` to `smtp` with `Host`, `Port`, `Username`, and `From`, and
put the password in `SMTP_PASSWORD`.

Brevo adds an unsubscribe header to every email, sign-in links included, and blocks later
emails to an address that used it. With a Brevo API key in `BREVO_API_KEY`, the service
releases such an address when it asks for a sign-in link again, which is a new request for
that email. It does so only for blocks with the `unsubscribedViaEmail` reason, never after a
bounce, a spam complaint, or a manual block. Without the key, the block stays, and the
address must be released in Brevo (Transactional > Blocked contacts).

## Running locally without spending

```powershell
cd server
python -I tools/fake_openai.py              # fake Responses API on 127.0.0.1:5090
cd CppPilot.Cloud
dotnet run                                   # Development: http://127.0.0.1:5080
```

In Visual Studio, open **AI CLI Settings**, select Codex, enter `http://127.0.0.1:5080/v1`
as the CppPilot Cloud address, and choose **Sign in...**. In Development, the emailed
link is written to the service log. Plain HTTP is accepted only on the loopback
interface. `dotnet run -- create-account <email> <plan>` still issues a token directly,
for scripts.

The service tests run with `dotnet test CppPilot.Cloud.Tests`.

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

## Plans

| Plan | Price (incl. VAT) | Model | Monthly allowance | Weekly allowance | Chat |
|---|---|---|---|---|---|
| free | 0 EUR | `gpt-6-luna`, low effort | 0.10 USD (about 40 actions) | none | no |
| pro | 10 EUR per month | `gpt-6-luna`, medium effort | 4.00 USD (several hundred actions) | 1.40 USD | no |

The weekly allowance (`WeeklyLimitUsd`) covers the last seven UTC days, today included, so
that a month's allowance is not spent in a day or two. It frees up progressively: each day
leaves the window at midnight UTC seven days later. A request is refused with `402` when
either allowance is used up, and the message says which one. Users see only percentages:
CppPilot shows the weekly and the monthly share used.

10 EUR including 20 % VAT nets about 7.45 EUR (about 8 USD) after Paddle's fee, so a
pro subscriber who uses the whole allowance leaves about half. The price is set in Paddle;
the model, allowance, and chat flag in `appsettings.json`.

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

On a 645,000-line C++ solution (2,612 files), with the complete Codex 0.164 package:

| Action | free | pro |
|---|---|---|
| Explain build errors | $0.0015 | $0.031 |
| Fix build errors | $0.0030 | $0.080 |
| Review current changes | $0.0025 | $0.070 |
| Commit message | $0.0014 | $0.028 |
| Chat question | $0.0031 | $0.080 |

Both models fixed both build errors and found both review bugs on that solution.

## Pro on gpt-6-luna (2026-10-28)

Pro moved from `gpt-6.1-sol` to `gpt-6-luna` with medium effort after a comparison through
the live service, with Codex started by CppPilot 1.12.0:

| Action | `gpt-6-luna`, medium effort | `gpt-6.1-sol` |
|---|---|---|
| Fix build errors (two, BrokenBuild) | correct, $0.005 | correct, $0.09 the same morning |
| Fix the linker error (LinkerFailure) | correct, $0.003 | |
| Analyze `tests/manual/ProjectAnalysis` | 9 of 11 defects, 1 extra valid finding, no false positive, $0.005 | 9 of 11 defects, no false positive, $0.097 |

Both missed Tools' conformance mode; Luna missed the Legacy reference and Sol the character
set of Core. Sol's cards name the Visual Studio property page of each change. To go back,
set `Cloud__Plans__pro__Model` to `gpt-6.1-sol` on Render; its price may rise after its
promotional rate ends.

## Statistics

`/stats` shows daily totals, kept in the `event_counts` table: the pages opened from a link
of the extension (`?from=vs`), of its manifest (`?from=listing`, shown in the Extensions
dialog and the Marketplace sidebar) or of the Marketplace description (`?from=marketplace`),
the clicks on the website's links to the Marketplace, by page (they go through `/install`,
which counts them and redirects), and the steps toward a subscription (sign-ins started and completed, checkout links given and
opened, subscriptions started and ended). It asks for the `STATS_PASSWORD` password with any
user name; without that variable the page does not exist. Cloudflare Web Analytics cannot
make these distinctions: it ignores query strings, and a browser opened by Visual Studio
sends no referrer.

## Deploying on Render

The service runs as one Docker web service with a persistent disk, described by
[render.yaml](../render.yaml) at the repository root (Frankfurt, Starter instance, 1 GB disk
mounted on `/var/data`, health check `/healthz`).

1. Push the branch to GitHub. In Render, choose **New > Blueprint**, select the repository
   and the branch, and apply `render.yaml`.
2. Render asks for each secret marked `sync: false`:
   - `Cloud__PublicUrl`: the public address, for example `https://cloud.example.com`, without
     a trailing slash (first the `https://cpppilot-cloud.onrender.com` address Render gives,
     then the custom domain);
   - `OPENAI_API_KEY`;
   - Paddle: `Cloud__Paddle__ClientToken`, `Cloud__Paddle__ProPriceId`, `PADDLE_API_KEY`,
     `PADDLE_WEBHOOK_SECRET` (set `Cloud__Paddle__Environment` to `live` with the live values);
   - email: `Cloud__Email__Host`, `Cloud__Email__Username`, `Cloud__Email__From`,
     `SMTP_PASSWORD`;
   - legal details: `Cloud__Site__SellerName`, `Cloud__Site__SellerAddress`,
     `Cloud__Site__ContactEmail`.
   - optionally `STATS_PASSWORD`, the password of the statistics page (see below).
3. Optionally add a custom domain in Render (it provides the HTTPS certificate), then update
   `Cloud__PublicUrl`.
4. In Paddle, point the notification destination to `<PublicUrl>/paddle/webhook`, and
   approve the domain for checkouts.
5. In CppPilot, set the CppPilot Cloud address to `<PublicUrl>/v1` (the default address in
   `CppPilotCloudSettings.DefaultEndpoint` must match the production one before release).

A disk keeps the service to one instance, and a deploy stops it for a few seconds. Render
snapshots the disk daily for seven days, but a snapshot of a live SQLite file may be
inconsistent: restore from the copies in `/var/data/backups` (`cloud-<date>.db`, the
latest `BackupsKept`, 14 by default), by stopping the service and replacing `cloud.db`.

## Prototype limits / next steps

- Accounts, devices, and usage are stored in SQLite (`data/cloud.db`). Amounts are whole
  nano-dollars. JSON files of the earlier prototype storage are imported once and renamed
  `.imported`. Back up `cloud.db` regularly; a single server instance is assumed.
- Not yet tested against a real Paddle sandbox account.
- The allowance is checked before each request, so the last request can exceed it
  slightly.
- When the service answers `402`, Codex retries 5 times before showing the message.
- Measure the real cost per CppPilot action (fix, review, chat turn) with the `usage` logs
  before setting plan prices.
- `PRIVACY.md`, terms of service, and terms of sale must describe this mode before release:
  code is then sent through the publisher's service.
