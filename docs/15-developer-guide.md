# Guide: building and hosting Atelier

*[Deutsch](15-developer-guide_de.md) · **English***

*Last updated: 2026-11-29 (D-095: recordings and films are not part of the repository; before that on the same day: D-094: the film project of the start page; before that 2026-11-28: D-093: review rounds with advisors and the final style edit as the shipped way, direct path as the way back; before that 2026-11-27: D-092: one baseline migration and the start guard; second addendum to D-087: one setup, "Extra careful" removed; D-091: stage 8d, one pipeline assembler, ten MCP tools and five stubs, old data and later database cleanup; before that research on for everyone and its guards, addendum to D-074; About me on the result, D-083)*

This guide is for developers and for people who host Atelier. It gives the map of the current system and points to the detailed
documents. Setup commands are in the [README](../README.md); the reasons behind every rule are in the
[decisions log](05-decisions-log.md) (most recently D-093, review rounds and the final style edit).

## The system in one picture

Since the rebuild of November 2026 (D-068), the unit a person sees is the **order**. Runs stay underneath as the technical record
(one run per version). The shipped way to write is the **path with review rounds** (`reviewed`, D-093): clarify, look things up
(`Research:Mode`, shipped `On`), a planning advisor, one writing call with the files in full text, several checks, revisions that
the same checks check again, and a final style edit over OpenRouter. The **direct path** (one writing call, checks, at most one
correction) is the way back (`Review:Mode = Off`). The older loop of reviewers and everything only it used were removed in stage
8d (D-091); today's loop is a new design.

```mermaid
flowchart TB
    subgraph Entry["Two ways in, one service"]
        W["Web (Blazor Server)<br/>/start, /orders/{id}, /work"]
        M["MCP server (/mcp)<br/>submit_order, get_order_result …"]
    end
    W --> OS["IOrderService / OrderService"]
    M --> OS
    OS -->|"Orders:IntakeMode = On"| IW["OrderIntakeWorker<br/>LlmClarifier + QuestionGate"]
    IW -->|"questions"| Q["needs_input<br/>(answer_order / web card)"]
    Q --> R
    IW -->|"no questions"| R["Run (Pending)"]
    OS -->|"no clarification"| R
    R --> O["RunOrchestratorService"]
    O --> PA["IPipelineAssemblerSelector<br/>ReviewedPipelineAssembler (shipped)<br/>DirectPipelineAssembler (way back)"]
    PA --> G["grounding<br/>files in full text, research W1, brief"]
    G --> AD["planning advisor (reviewed)"]
    AD --> X["Writer (document mode,<br/>failover only to<br/>the same model)"]
    X --> C["checks; reviewed: facts, rules,<br/>first reader and code"]
    C -->|"revise or repair, checked again<br/>(direct: at most one correction)"| X
    C --> S["final style edit (reviewed)<br/>guard + fidelity"]
    S --> REP["RunReport (Runs.ReportJson)"]
    REP --> RES["OrderCheckLines / OrderResultRules<br/>same sentences for web and MCP"]
```

## Where things live

| Concern | Code |
|---|---|
| Orders, states, versions | `Application/Orders/OrderService.cs`, `Core/Domain/Orders/OrderStateResolver.cs` |
| Questions before the start | `Infrastructure/Intake/LlmClarifier.cs`, `Core/Domain/Intake/QuestionGate.cs`, `Application/Intake/OrderIntakeService.cs` |
| Files | `Infrastructure/Sources/SourceIntakeService.cs` (extraction in a child process), `Infrastructure/Sources/UploadTicketService.cs` |
| Review rounds | `Infrastructure/Pipeline/Review/` (assembler in `Review/Assembly/`), rules without a model in `Core/Domain/Review/`, switches `ReviewOptions`, `StylePassOptions` |
| Final style edit | `Infrastructure/Pipeline/Review/Style/` (prompt `lektorat.de.md`, hash-checked), client `llm-style` in `Infrastructure/Llm/` |
| Direct path | `Infrastructure/Pipeline/Assembly/DirectPipelineAssembler.cs`, `Infrastructure/Pipeline/Direct/` |
| The setup and models | `Core/Domain/Crew/SystemCrew.cs`, `Core/Domain/Crew/Models/ModelMatrix.cs`, `Application/Crew/Models/ModelAssignmentService.cs`, `Infrastructure/Crew/ModelCatalog.cs` |
| Running runs | `Web/Services/RunOrchestratorService.cs` |
| Export | `Application/Orders/IOrderExportService.cs`, `Infrastructure/Orders/` |
| Checks without a model | `Core/Domain/Checks/RequestConstraintExtractor.cs`, `Infrastructure/Pipeline/Direct/DeterministicChecksReviewer.cs` |
| Fact check | `Infrastructure/Pipeline/Direct/FactCheck/SourceFactCheckReviewer.cs` |
| Research | `Infrastructure/Research/OrderResearchService.cs`, `Core/Domain/Research/DossierBuilder.cs` |
| What the person reads | `Application/Orders/OrderCheckLines.cs`, `Application/Orders/OrderResultRules.cs`, `Web/Components/UI/Orders/` |
| MCP tools and instructions | `Mcp/McpToolCatalog.cs`, `Mcp/McpServerInstructions.cs`, `Mcp/Tools/` |
| Explanation page | `Web/Components/Pages/HowItWorks.razor`, `Web/Display/HowItWorksFeatures.cs` |
| About me on the result (“Tell Atelier once”) | `Application/Orders/AboutMeTopics.cs`, `Application/Orders/AboutMeLines.cs`, `Application/Intake/ProfileMemoryResolution.cs`, `Web/Components/UI/Orders/OrderAboutMe.razor`, `Mcp/Tools/ProfileTool.cs` |
| Switches | `Core/Configuration/*Options.cs`, `Web/appsettings.json` |

All paths are below `src/Geef.Atelier.*`.

## Two setups in code

`SystemCrew` holds two setups that exist only in code: `reviewed` (shipped, [08-crew-system.md](08-crew-system.md#setup-reviewed-review-rounds-d-093))
and `direct` (writer, `DeterministicChecksReviewer`, `SourceFactCheckReviewer`, at most one correction). Every LLM role carries a `ModelSlot`; the concrete model is assigned per run from `ModelMatrix` and the
live catalog (D-066) and frozen in the run's snapshot. The grounding of a run is only `OrderGroundingStep` (the order's files and,
if looked up, the passages) plus the web research (`OrderResearchService` with the Tavily client; `Research:*`, `Tavily:Endpoint`,
`Tavily:ApiKey`). A start without a search key logs a warning, and research then ends without a search.

`PipelineAssemblerSelector` asks the registered assemblers: `ReviewedPipelineAssembler` accepts `reviewed`,
`DirectPipelineAssembler` accepts `direct`.
A run none accepts fails with "This task was set up in a way this version cannot run. Please start it again."

## MCP tools

The server offers `submit_order`, `answer_order`, `get_order_status`, `get_order_result`, `list_orders`, `cancel_order`,
`revise_order`, `export_order` and `profile`, and `prepare_attachment` while `Uploads:Tickets` is `On` (`McpToolCatalog`).
`Mcp/Tools/RetiredTools.cs` keeps `submit_request`, `submit_auto_crew_request`, `get_run_status`, `get_run_result` and
`get_run_details` for one version: optional parameters, a description starting with "Removed: use … instead.", and every call fails
with an error that names the successor.

## Database and migrations

One migration, `Baseline` (D-092), builds the schema from an empty database with the seeds a fresh installation needs; the model
snapshot matches the model (`BaselineMigrationTests`). Add later changes as migrations on top of it, written by hand or generated
with `dotnet ef migrations add`; keep them additive where you can, so that the previous image keeps working. The application
refuses to start on a database that does not start from the baseline (`EnsureStartsFromBaselineAsync`) and changes nothing in it;
an installation from before D-092 has to be converted first.

## The explanation page follows the switches

`/how-it-works` is open without signing in. `HowItWorksFeatureExtensions.FeaturesFor` derives what the page may call available from
the same options and the same exception rules as the application (`OrderOptions.ReviseModeFor`, `ResearchOptions.ModeFor`,
`DirectOptions.FactCheckModeFor`, `ReviewOptions.ModeFor`). The application uses the same helpers for research, the fact check
and the choice of the setup. Rules that are tested (`tests/…/Web/HowItWorks`):

- a feature that is off for the viewer is never shown as available, also when another person has an exception;
- signed out, the page shows the values for everyone; the table with setting names and raw values is rendered for administrators
  only and never shows an exception;
- research counts as available only together with `Orders:IntakeMode = On`: the setup has no grounding source of its own, so the
  only web access is `OrderResearchService`, which searches only for an order whose record of the questions says that research was
  on for the person when the request was read;
- research topics are checked by `ResearchQueryGate` twice: when the order is read, against the About me details the clarifier saw
  (topics held back there are counted in `IntakeRecord.ResearchWithheld`), and at the run against the details of the briefing;
- a fact-check mode the page does not know is described as "points things out" and never as "may fix";
- switching a feature on for everyone needs no change of the page;
- the box "What was checked" in the example uses the fixed sentences of `OrderCheckLines`; the leads of the open points and the
  assumptions are compared with `OrderOpenPoints.razor` and `OrderAssumptions.razor` by a test.

When you add a switch that changes what a person can do, add it to `HowItWorksFeatures` and to the page in the same change.

## Tests and measurements

- **xUnit + Testcontainers:** `dotnet test` needs a Docker daemon. Prefer real Postgres for anything that touches EF queries or
  migrations.
- **End-to-end over the real wiring:** `tests/Geef.Atelier.Tests/EndToEnd` starts the application against Postgres and replaces
  only the HTTP counterparts (D-067). Every new pipeline path gets a test here.
- **Browser:** Playwright tests in `tests/Geef.Atelier.Tests/Web/E2E` (`WebTestHost`); with `ATELIER_SCREENSHOT_DIR` some of them
  store screenshots.
- **Review rounds:** the rules in `Core/Domain/Review` are pure and tested without a model, among them a simulation of the
  acceptance rule, a termination test and the time budget (`RunTimeBudgetTests`: no run with the shipped limits passes the run time
  limit). The end-to-end host runs with the review rounds on, as shipped; unless a test switches them on, it keeps the questions
  before writing, research, the fact check (`Direct:FactCheckMode`) and the writer's notes off. Tests of the direct path switch
  the rounds off with `AtelierEndToEndHost.DirectPath()`, so the way back stays covered.
- **Operation scripts:** `cli-proxy/tests` tests the smoke, watch and self-update scripts against fakes;
  `OperationScriptQueryTests` runs their database queries against the migrated schema.
- **Film of the start page:** `tools/film` (Node, Remotion; [README](../tools/film/README.md)). The web app only serves the
  rendered files. `Web/Film/FilmConsistencyTests` turns red when a sentence or check name the film shows changes, until the film is
  rendered again. Its own tests: `npm test` in `tools/film`. The films, the narration and the music are not in the repository
  (D-095): in a checkout without them the start page has no film section, and the tests that need them are reported as skipped.
- **Measuring tools:** `tools/Eval` (blind pairwise comparison), `tools/IntakeEval` (clarifier), `tools/FactCheckEval` (fact check),
  `tools/ResearchEval` (research). Changing the prompt or schema of the clarifier, the fact check or the passage picker makes the
  stored measurement invalid; for the clarifier and the fact check, tests with input hashes turn red until it is measured again.
- **Drift guards for the documentation:** the tool table in [13-ai-assistant-guide.md](13-ai-assistant-guide.md) and its German
  version is compared with the tools the server offers, without the stubs; every guide must exist in both languages and be listed for `/docs`. Every document
  served under `/docs` is rendered in a test: Mermaid blocks and HTML comments are left out (GitHub draws the diagrams), links to
  allow-listed documents go to `/docs/…`, links to other files of the repository go to GitHub, and links into the unpublished
  working folders become plain text.

## Rules that keep it honest

- Never claim more than was checked; never lose a finding silently. "What was checked" consists of fixed sentences and verbatim
  quotes only, never a model's own words about its work (D-073). What the advisors and checks of the review rounds wrote (plan,
  revision notes, review points) is shown apart from it, in the step-by-step view of the checks (`OrderCheckLines.Review`, D-093).
- Fail loud: a missing registration fails at start, a skipped source or failed reviewer becomes a run warning (D-067).
- A hand-written migration needs `[DbContext]` and `[Migration]`, otherwise EF skips it silently; keep the model snapshot in step
  (`BaselineMigrationTests` fails when model and migrations differ).
- The repository is public: no secrets, no operating details, no account names, no real orders in tests or examples.
- UI texts are English only (D-062); documentation is bilingual (English primary, German `_de.md`).
- About me is strictly per account: the result fields `TellOnce` and `FromAboutMe` are filled only for the owner of the order, the
  web component is rendered only for the owner, and `IProfileService.SavePartAsync` and `profile` write only into the profile of
  the signed-in user, and only into empty fields, in one locked statement (`IUserProfileRepository.FillEmptyAsync`); name, role and
  organization are one line without special characters, and no signature line may start with a field name of `ProfilePrompt.Labels`. The topics come from the stored reading of the request (`IntakeRecord`) and the profile block of the stored
  briefing, never from words in the text; the clarifier prompt and the briefing of orders without such a topic stay unchanged (D-083).

## Hosting

- Docker Compose with the web service, Postgres, the backup container and the CLI gateway `cli-proxy`; see the README for the first
  setup, backups and restore. The Compose files use a `pgvector` Postgres image; the schema needs no extension (D-092).
- Deploy order when both change: first `cli-proxy`, then `web` (D-064, D-066).
- Deploy only when no run is `Pending` or `Running` (D-077).
- After every deploy run `scripts/atelier-smoke.sh` ([ops/atelier-smoke.md](ops/atelier-smoke.md)); `scripts/atelier-watch.sh`
  reports stuck runs, unhealthy services and repeated problems of runs with review rounds
  ([ops/atelier-watch.md](ops/atelier-watch.md)).
- Switches: see the [admin guide](14-admin-guide.md#switching-features); every variable of `.env` and the settings a host most
  often needs: [Settings of an installation](14-admin-guide.md#settings-of-an-installation).
- Upgrading from 2.0.0 to 2.1 (in place, one additive migration, the OpenRouter key):
  [version 2.1](17-version-2-1.md#upgrading-from-200).
