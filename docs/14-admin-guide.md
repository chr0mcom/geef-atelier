# Guide: running Atelier for others

*[Deutsch](14-admin-guide_de.md) · **English***

*Last updated: 2026-11-30 (D-096: dead code removed, MCP stubs gone, shadow mode and measurement switches removed; before that 2026-11-29: the film on the start page and the switches it assumes, D-094; before that 2026-11-28: review rounds and the final style edit with their switches, the OpenRouter requirement, D-093; before that 2026-11-27: "Extra careful" removed with its switch, second addendum to D-087; D-091: stage 8d, workshop editors, older review loop and older MCP tools removed with their switches; before that `Orders:TellOnce = On`, addendum to D-083; `Research:Mode = On`, addendum to D-074)*

This guide is for administrators: people who add accounts, decide which features are on and look after the providers. How
to install and host Atelier is in the [developer and host guide](15-developer-guide.md) and the [README](../README.md); every
variable a host sets is listed [below](#settings-of-an-installation). What version 2.1 changed, and how to upgrade from 2.0.0, is
in [version 2.1: what changed](17-version-2-1.md).

## What administrators can do

| Task | Where |
|---|---|
| Add, change, deactivate or delete accounts | Menu → **User management** (`/admin/users`) |
| Delete registered AI assistants (OAuth clients); registering one is open to every signed-in person | Menu → **OAuth clients** (`/admin/oauth-clients`) |
| Operator details for imprint and privacy pages | Menu → **Site settings** (`/admin/site-settings`) |
| See and stop every request | **My work** with "Show all users"; an order page of another account opens for administrators |
| Runs, the technical records behind the orders | Menu → **Workshop** → **Runs** (`/runs`, menu by default only for administrators) |
| Providers of AI models | Menu → **Workshop** → **Providers** (`/crew/providers`, administrators only) |
| Switch features on or off | Server settings (below) |

Administrators cannot change another person's text ("Change something" and `revise_order` are for the owner only, D-075). They
can export and stop it.

## Switching features

Features that are not meant for everyone have a switch. A switch can be set for everyone and, for four of them, first for single
people (an exception per user name). For the review rounds, the final style edit, questions, changing a text, looking things up, the
fact check, files from an assistant and "Tell Atelier once", the page **How it works** (`/how-it-works`) reads the same settings and
the same exceptions, so it does not show one of these as available that the viewer does not get, and it needs no change when you
switch one on.

| Feature | Setting | Code default | Shipped in `appsettings.json` | Exception per person |
|---|---|---|---|---|
| Several checks, revisions and checking again, with advisors (D-093) | `Review:Mode` (`Off`, `On`) | `On` | `On` (D-093) | `Review:ModeOverrides:<user>` |
| Final style edit of every text with review rounds (D-093) | `StylePass:Mode` (`Off`, `On`) | `On` | `On` (D-093) | – |
| Questions before the start | `Orders:IntakeMode` (`Off`, `On`) | `On` | `On` (D-072, D-096) | – |
| Changing a finished text | `Orders:Revise` (`Off`, `On`) | `Off` | `On` (D-078) | `Orders:ReviseOverrides:<user>` |
| Looking things up on the web | `Research:Mode` (`Off`, `On`) | `Off` | `On` (addendum to D-074) | `Research:ModeOverrides:<user>` |
| Fact check | `Direct:FactCheckMode` (`Off`, `Shadow`, `Report`, `On`) | `Report` | `Report` (D-073) | `Direct:FactCheckModeOverrides:<user>` |
| Files from an AI assistant (upload ticket) | `Uploads:Tickets` (`Off`, `On`) | `Off` | `On` (D-076) | – |
| Workshop menu only for administrators | `Ui:WorkshopForAdminsOnly` | `true` | `true` (D-077) | – |
| Skill "how to use Atelier" for AI assistants | `Mcp:Skills` (`Off`, `On`) | `Off` | `On` (D-088, checked on the real client with Claude Code) | – |
| Questions as a form in the AI assistant | `Mcp:Elicitation` (`Off`, `On`) | `Off` | `On` (D-088, checked on the real client with Claude Code) | – |
| Offer to save missing details under About me (“Tell Atelier once”) | `Orders:TellOnce` (`Off`, `On`, `WithoutPromise`) | `WithoutPromise` | `On` (addendum to D-083, acceptance passed) | – |

**The film on the start page does not follow these switches** (D-094). It shows questions before the start, the four checks with a
revision, the fact check and the final style edit. If you switch one of them off for everyone, the film promises more than your
installation does.

What the values mean:

- **Review rounds:** `On` (shipped and default) sends every new request down the way with a plan, several separate checks,
  revisions that are checked again, and the final style edit. `Off` sends new requests down the simpler way with one writing call
  and at most one correction; a text whose writing is already queued keeps its way. Limits (`Review:MaxVersions` 4,
  `Review:MaxModelCalls` 28, `Review:RunTimeLimit` 55 minutes and others under `Review:*`) are checked at start; a value that cannot
  work stops the start. A request usually takes a few minutes. A text that needs no revision uses 7 model calls, every revision 5
  more; the limit is 28, of which 4 are kept for the final style edit
  ([what it costs](17-version-2-1.md#what-it-costs-time-and-model-calls)).

- **Fact check:** `Off` makes no call; `Shadow` checks and stores, shows nothing; `Report` checks and shows; `On` makes some of
  what it finds blocking (D-073). With review rounds, in `Report` each flagged passage that the fact filter classes as certain goes
  once to the writer, who keeps it if the request or the files support it and otherwise cuts it or leaves a gap; the other flagged
  passages are suggestions the revision plan may leave out with a reason (D-093). Without review rounds, `Report` never changes the
  text and `On` may correct once. The page How it works describes any mode it does not know as "points things out".
- **Research** needs questions (`Orders:IntakeMode = On`), because its search topics come from reading the request. It never runs
  when the order has files, and only for the first version (D-074). Daily limits: `Research:DailyOrderCap`,
  `Research:DailyOrderCapPerUser`; when one is reached, the text is written without looking things up and the result says so. It
  needs a search key (`TAVILY_API_KEY`); without one nothing goes to a search service, but every result with research topics says
  that looking things up did not work, so switch it off (`Research__Mode=Off`, see “How to set a switch” below) if you set no key. The way back for everyone is
  `Research__Mode=Off`, for one person `Research__ModeOverrides__<user>=Off`. The switch counts twice: only a request that was read
  while research was on for the person can search, and only while it is still on; requests read before the switch was turned on
  never search. Atelier tries to hold back search words with an email address, a phone or account number, a date of birth or a
  street address that it recognizes; it does not recognize every form, names and other details in plain words not at all, and the
  person sees the words that went out on the result.
  The search service is set with `Tavily:Endpoint` and `Tavily:ApiKey` (`docker-compose.yml`
  fills the key from `TAVILY_API_KEY`).
- **Workshop menu:** with `true`, only administrators see the menu "Workshop" ("Runs", and "Providers" for administrators) and
  "Technical details" on the order page. The run pages still open for anyone signed in who types their address and show only their
  own runs (D-077); the provider pages are for administrators only, whatever the switch says.
- **Tell Atelier once:** shows the owner of a result one field per topic (sender, signature, form of address, language) that the
  reading of the request had to assume or leave open while About me has nothing on it, and the line “With this request the writer got
  from About me: …”; AI assistants get the same as `aboutMeMissing`/`fromAboutMe` and can save these four fields with `profile`. Saving
  fills only fields that are still empty, in one locked step, and never overwrites. `On` (shipped since the acceptance passed) uses
  the heading “Tell Atelier once – your next requests get it from About me”: every new request gets the detail, and a request that is read first no longer assumes it or asks for it; a change of an existing text keeps the details it was written with. `WithoutPromise` (the code default) uses “Save it
  under About me for your next texts”. `Off` shows none of it, and `profile` is offered read
  only with its earlier description. Administrators never see it on someone else's order, and saving goes only into the own About me
  (D-083). Way back: `Orders__TellOnce=WithoutPromise` (offer without the promise) or `Orders__TellOnce=Off`.

**How to set a switch.** The settings are read at start. Set them as environment variables of the web service, with `__` in place
of `:` (for example `Orders__Revise=On`, `Orders__ReviseOverrides__alice=On`). `docker-compose.yml` passes variables one by one,
so put them under `environment` of the web service in a `docker-compose.override.yml`; an `.env` file alone is not enough. Then
recreate the container. Every switch can be set back the same way.

**Settings that no longer exist** (removed in stage 8d, D-091): `Mcp:LegacyTools`, `Orders:LegacySubmitDefaultMode`,
`Convergence:BestDraft`, `Convergence:WriterBlockingOnly`, `Convergence:StopWithoutProgress` and their `…Overrides`,
`Orders:CarefulOutline` with `Orders:CarefulOutlineOverrides` (second addendum to D-087), and everything under `Learning:`, `Knowledge:`, `Embeddings:` and `Finalizer:`. They do nothing; you can delete them from your environment.

```mermaid
flowchart LR
    S["Server settings<br/>(appsettings.json + environment)"] --> O["Order service and pipeline<br/>(what really happens)"]
    S --> H["How it works page<br/>(what is described)"]
    X["Exceptions per user name"] --> O
    X --> H
```

## The final style edit (OpenRouter)

Every text with review rounds ends with a style edit by the model Kimi K3.1 Pro over OpenRouter (D-093). No other model stands in
for it.

- **An OpenRouter key is required for this last step.** Set `LLM_OPENROUTER_API_KEY` (see `.env.example`). Without a key, texts are
  delivered without the style edit and the result says so; the start logs a warning.
- **Set "ZDR only" in your OpenRouter account.** Atelier sends `zdr: true` and `data_collection: deny` with every request and only
  allows the providers in `StylePass:Providers` (shipped: `deepinfra`, `fireworks`, `together`, `digitalocean`, `morph`, `reka`;
  to change the list from the environment, set every position, `StylePass__Providers__0`, `StylePass__Providers__1` and so on,
  because a position you leave out keeps its shipped entry). The request flag alone does not exclude endpoints with safety retention. We
  recommend turning on "ZDR only" for this model group in the OpenRouter account or in a guardrail for the key, and checking on a
  real request that the provider that answered is on OpenRouter's list of providers without data retention.
- **Credit:** OpenRouter bills each request. When the credit runs out, texts are delivered without the style edit, each result says
  that the service has no credit left, the run gets the warning `style.no_credit`, and `scripts/atelier-watch.sh` alerts at the first
  such run ([ops guide, German](ops/atelier-watch.md)). Top up the credit; the alarm closes with the next run that does the edit. A
  text that only misses the style edit can be given it afterwards by the person who ordered it, on its order page. An administrator
  cannot start that step for someone else's text: it would send their text to OpenRouter again and add a version to their order. The
  button is not offered while the edit is switched off or no key is set.
- **What is sent:** the finished text, the kind of text, fixed extra rules (such as a length, words that must appear and passages
  that must stay word for word) and, on a second try, short lines about what went wrong, which can include a sentence worded by the
  planning step. The request, answers, About me details and files are not sent in this step. The privacy page says this; check that
  your own privacy text under Site settings does not contradict it.
- **Way back:** `StylePass__Mode=Off` leaves the edit out and says so; `Review__Mode=Off` goes back to the way without review rounds.
  Before you change either, check that no request is waiting or being written and that the gateway is healthy.

## Settings of an installation

Everything a host sets, in one place. The values in `.env` reach the services through `docker-compose.yml`; all other settings
are environment variables of the web service in a `docker-compose.override.yml` (see "How to set a switch" above). The defaults
of every setting are in `src/Geef.Atelier.Web/appsettings.json`; the sections are listed in the
[architecture](02-architecture.md#configuration).

| Variable in `.env` | Needed | What for |
|---|---|---|
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | yes | The database of the stack and the connection of the web app and the backup container. |
| `ATELIER_USER`, `ATELIER_PASSWORD_HASH` | yes | The first administrator, created or synchronised at start. Keep the single quotes around the hash. |
| `ATELIER_DOMAIN` | yes | The domain in the Traefik labels and the public address `https://<domain>` used for OAuth and for upload links. |
| `ATELIER_MCP_TOKEN` | for the fixed key | The bearer token AI assistants such as Claude Code send to `/mcp`. Sign-in with OAuth works without it. |
| `ATELIER_INTERNAL_API_TOKEN` | recommended | One secret shared by the web app and the gateway. While it is empty the built-in CLI providers work, own CLI providers do not reach the gateway. |
| `LLM_OPENROUTER_API_KEY` | for the final style edit | The OpenRouter key (see [above](#the-final-style-edit-openrouter)). Without it every text is delivered without that step. |
| `TAVILY_API_KEY` | for looking things up | The key of the web search. Without it set `Research__Mode=Off`, otherwise every result with search topics says that looking things up did not work. |
| `CLI_PROXY_API_KEY` | optional | A bearer token the gateway then requires and the web app sends. Set it when other containers on the network `proxy` must not use your accounts. |
| `OPENAI_API_KEY`, `GEMINI_API_KEY`, `DEEPSEEK_API_KEY`, `XAI_API_KEY`, `GROQ_API_KEY`, `AZURE_OPENAI_API_KEY` | no | Keys of the other built-in HTTP providers. The two shipped setups write and check no text with these providers; leave them out. |

Settings of the web service that a host most often needs (all optional):

| Setting (environment name) | Shipped | What it does |
|---|---|---|
| `Review__Mode`, `Review__ModeOverrides__<user>`, `StylePass__Mode` | `On`, none, `On` | The review rounds and the final style edit (see "Switching features"). |
| `Review__MaxVersions`, `Review__MaxModelCalls`, `Review__RunTimeLimit` | `4`, `28`, `00:55:00` | Limits of one text with review rounds. |
| `Review__MaxConcurrentCalls__<provider>` | `codex-cli` 1, `claude-cli` 3, `openrouter` 2 | How many calls of advisors, checks and the style edit go to one provider at the same time, over all texts being written. |
| `Orchestrator__MaxConcurrentRuns` | `5` | How many texts are written at the same time. |
| `Research__DailyOrderCap`, `Research__DailyOrderCapPerUser` | `50`, `20` | Daily limits of looking things up. |
| `Sources__MaxFilesPerOrder`, `Sources__MaxFileBytes` | `10`, 25 MB | Limits of files per request. |
| `AtelierMcp__StaticTokenUser` | empty | The account that owns requests placed with the fixed key; empty means the first administrator. |
| `OAuth__RegistrationToken` | empty | When set, an AI assistant can register itself as an OAuth client only if it sends this value as a bearer token; while it is empty, registration is open, as MCP clients that register themselves expect. |

The gateway has settings of its own (how many calls per command-line tool run at once, time limits, the second Claude account):
[cli-proxy/README.md](../cli-proxy/README.md).

## Accounts and AI assistants

- The first administrator comes from `ATELIER_USER` and `ATELIER_PASSWORD_HASH` and is created or synchronised at start.
- Every account sees only its own orders; administrators see all.
- An AI assistant connected with OAuth acts as the person who allowed it. Orders placed with the fixed key (bearer token) belong to
  `AtelierMcp:StaticTokenUser`, otherwise to the first administrator; without either, `submit_order` refuses (D-070).
- Deactivating or deleting an account revokes its tokens. Deleting an account deletes its About me details (D-071).

## Providers and models

Atelier writes with setups that exist only in code: the way with review rounds and, while those are off, the simpler direct way.
You do not build teams or edit role descriptions; those editors were removed in stage 8d (D-091).

- **Models** are chosen by role from the model matrix and the live model catalog at the start of each run, not picked by hand
  (D-066). Claude runs through the CLI gateway as `claude-cli`, OpenAI as `codex-cli`.
- **Providers** (`/crew/providers`, administrators only): the HTTP providers come with the system and are read-only; you can add a
  CLI provider.
- **Runs** (`/runs`): every version of an order is one run. The run page shows the setup, the rounds with their decisions and
  reasons, findings, tokens and cost, including what the advisors cost. A failed or stopped run can be resumed there; a run that only
  misses the final style edit offers to make just that step to the person who ordered the text.

## Database

One baseline migration builds the schema (D-092). The application does not start on a database that does not start from it and
changes nothing there; the log says why. There is no automatic upgrade for an installation from before D-092: take a backup and set it up again with an empty
database (accounts, providers and settings have to be entered again), or convert its schema by hand to match the baseline.
To go back to an image from before D-092, restore that backup.

## Things to watch

- `scripts/atelier-watch.sh` alerts when the final style edit, the planning step or a check fails on three runs in a row, when the
  edit returns three texts unchanged, and at once when it had no credit.
- After a deploy, `scripts/atelier-smoke.sh` places a real request and passes only when the checks and the final style edit ran.
- The fact check also points at harmless sentences (closings, signatures) and can miss things (D-075). Tell people to read the open
  points, not to trust a short list.
- A change of the clarifier or fact-check prompt makes the stored measurements invalid (D-072, D-073); such changes need a new
  measurement before they ship.
