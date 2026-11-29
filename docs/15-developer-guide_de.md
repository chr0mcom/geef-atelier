# Leitfaden: Atelier entwickeln und betreiben

***Deutsch** · [English](15-developer-guide.md)*

*Letzte Aktualisierung: 2026-11-29 (D-095: Tonaufnahmen und Filme gehören nicht ins Repository; davor am selben Tag: D-094: das Filmprojekt der Startseite; davor 2026-11-28: D-093: Prüfrunden mit Beratern und Abschluss-Lektorat als ausgelieferter Weg, Direktweg als Rückweg; davor 2026-11-27: D-092: eine Baseline-Migration und der Startschutz; zweiter Zusatz zu D-087: eine Aufstellung, „Extra careful“ entfernt; D-091: Stufe 8d, ein Pipeline-Assembler, zehn MCP-Werkzeuge und fünf Stummel, Altdaten und spätere Datenbankbereinigung; davor Recherche für alle eingeschaltet und ihre Sperren, Zusatz zu D-074; About me am Ergebnis, D-083)*

Dieser Leitfaden ist für Entwicklerinnen und Entwickler und für alle, die Atelier selbst betreiben. Er gibt die Karte des heutigen
Systems und verweist auf die ausführlichen Dokumente. Die Einrichtungsbefehle stehen im [README](../README_de.md); die Gründe
hinter jeder Regel im [Entscheidungslog](05-decisions-log_de.md) (zuletzt D-093, Prüfrunden und Abschluss-Lektorat).

## Das System in einem Bild

Seit dem Umbau im November 2026 (D-068) ist der **Auftrag** die Einheit, die eine Person sieht. Läufe bleiben darunter das
technische Protokoll (ein Lauf je Version). Ausgeliefert ist der **Weg mit Prüfrunden** (`reviewed`, D-093): klären,
nachschlagen (`Research:Mode`, ausgeliefert `On`), ein Planungsberater, ein Schreibaufruf mit den Dateien im Volltext, mehrere
Prüfungen, Überarbeitungen, die dieselben Prüfungen erneut prüfen, und ein Abschluss-Lektorat über OpenRouter. Der
**Direktweg** (ein Schreibaufruf, Prüfungen, höchstens eine Korrektur) ist der Rückweg (`Review:Mode = Off`). Die ältere
Prüfschleife und alles, was nur sie nutzte, wurden in Stufe 8d entfernt (D-091); die heutige Schleife ist ein neuer Entwurf.

```mermaid
flowchart TB
    subgraph Entry["Zwei Eingänge, ein Dienst"]
        W["Web (Blazor Server)<br/>/start, /orders/{id}, /work"]
        M["MCP-Server (/mcp)<br/>submit_order, get_order_result …"]
    end
    W --> OS["IOrderService / OrderService"]
    M --> OS
    OS -->|"Orders:IntakeMode = On"| IW["OrderIntakeWorker<br/>LlmClarifier + QuestionGate"]
    IW -->|"Fragen"| Q["needs_input<br/>(answer_order / Karte im Web)"]
    Q --> R
    IW -->|"keine Fragen"| R["Lauf (Pending)"]
    OS -->|"ohne Klärung"| R
    R --> O["RunOrchestratorService"]
    O --> PA["IPipelineAssemblerSelector<br/>ReviewedPipelineAssembler (ausgeliefert)<br/>DirectPipelineAssembler (Rückweg)"]
    PA --> G["Grounding<br/>Dateien im Volltext, Recherche W1, Briefing"]
    G --> AD["Planungsberater (reviewed)"]
    AD --> X["Schreiber (Dokumentmodus,<br/>Failover nur auf<br/>dasselbe Modell)"]
    X --> C["Prüfungen; reviewed: Fakten, Vorgaben,<br/>Erstleser und Code"]
    C -->|"überarbeiten oder reparieren, erneut geprüft<br/>(direct: höchstens eine Korrektur)"| X
    C --> S["Abschluss-Lektorat (reviewed)<br/>Wächter + Inhaltstreue"]
    S --> REP["RunReport (Runs.ReportJson)"]
    REP --> RES["OrderCheckLines / OrderResultRules<br/>dieselben Sätze für Web und MCP"]
```

## Wo was liegt

| Thema | Code |
|---|---|
| Aufträge, Zustände, Versionen | `Application/Orders/OrderService.cs`, `Core/Domain/Orders/OrderStateResolver.cs` |
| Fragen vor dem Start | `Infrastructure/Intake/LlmClarifier.cs`, `Core/Domain/Intake/QuestionGate.cs`, `Application/Intake/OrderIntakeService.cs` |
| Dateien | `Infrastructure/Sources/SourceIntakeService.cs` (Extraktion im Kindprozess), `Infrastructure/Sources/UploadTicketService.cs` |
| Prüfrunden | `Infrastructure/Pipeline/Review/` (Assembler in `Review/Assembly/`), Regeln ohne Modell in `Core/Domain/Review/`, Schalter `ReviewOptions`, `StylePassOptions` |
| Abschluss-Lektorat | `Infrastructure/Pipeline/Review/Style/` (Prompt `lektorat.de.md`, per Hash geprüft), Client `llm-style` in `Infrastructure/Llm/` |
| Direktweg | `Infrastructure/Pipeline/Assembly/DirectPipelineAssembler.cs`, `Infrastructure/Pipeline/Direct/` |
| Die Aufstellung und die Modelle | `Core/Domain/Crew/SystemCrew.cs`, `Core/Domain/Crew/Models/ModelMatrix.cs`, `Application/Crew/Models/ModelAssignmentService.cs`, `Infrastructure/Crew/ModelCatalog.cs` |
| Läufe ausführen | `Web/Services/RunOrchestratorService.cs` |
| Export | `Application/Orders/IOrderExportService.cs`, `Infrastructure/Orders/` |
| Prüfungen ohne Modell | `Core/Domain/Checks/RequestConstraintExtractor.cs`, `Infrastructure/Pipeline/Direct/DeterministicChecksReviewer.cs` |
| Faktenprüfung | `Infrastructure/Pipeline/Direct/FactCheck/SourceFactCheckReviewer.cs` |
| Recherche | `Infrastructure/Research/OrderResearchService.cs`, `Core/Domain/Research/DossierBuilder.cs` |
| Was die Person liest | `Application/Orders/OrderCheckLines.cs`, `Application/Orders/OrderResultRules.cs`, `Web/Components/UI/Orders/` |
| MCP-Werkzeuge und -Anweisungen | `Mcp/McpToolCatalog.cs`, `Mcp/McpServerInstructions.cs`, `Mcp/Tools/` |
| Erklärseite | `Web/Components/Pages/HowItWorks.razor`, `Web/Display/HowItWorksFeatures.cs` |
| About me am Ergebnis („Tell Atelier once“) | `Application/Orders/AboutMeTopics.cs`, `Application/Orders/AboutMeLines.cs`, `Application/Intake/ProfileMemoryResolution.cs`, `Web/Components/UI/Orders/OrderAboutMe.razor`, `Mcp/Tools/ProfileTool.cs` |
| Schalter | `Core/Configuration/*Options.cs`, `Web/appsettings.json` |

Alle Pfade liegen unter `src/Geef.Atelier.*`.

## Zwei Aufstellungen im Code

`SystemCrew` enthält zwei Aufstellungen, die nur im Code stehen: `reviewed` (ausgeliefert,
[08-crew-system_de.md](08-crew-system_de.md#aufstellung-reviewed-prüfrunden-d-093)) und `direct` (Schreiber,
`DeterministicChecksReviewer`, `SourceFactCheckReviewer`, höchstens eine Korrektur). Jede LLM-Rolle trägt einen `ModelSlot`; das konkrete Modell wird je Lauf aus
`ModelMatrix` und dem Live-Katalog zugewiesen (D-066) und im Snapshot des Laufs eingefroren. Das Grounding eines Laufs ist nur
`OrderGroundingStep` (die Dateien des Auftrags und, falls nachgeschlagen wurde, die Stellen) und die Web-Recherche
(`OrderResearchService` mit dem Tavily-Client; `Research:*`, `Tavily:Endpoint`, `Tavily:ApiKey`). Ein Start ohne Suchschlüssel
schreibt eine Warnung ins Log, und die Recherche endet dann ohne Suche.

`PipelineAssemblerSelector` fragt die registrierten Assembler: `ReviewedPipelineAssembler` nimmt `reviewed` an,
`DirectPipelineAssembler` nimmt `direct` an. Ein Lauf, den keiner annimmt, scheitert mit „This task was set up in a way this version cannot run. Please start it again.“

## MCP-Werkzeuge

Der Server bietet `submit_order`, `answer_order`, `get_order_status`, `get_order_result`, `list_orders`, `cancel_order`,
`revise_order`, `export_order` und `profile` an sowie `prepare_attachment`, solange `Uploads:Tickets` `On` ist (`McpToolCatalog`).
`Mcp/Tools/RetiredTools.cs` behält `submit_request`, `submit_auto_crew_request`, `get_run_status`, `get_run_result` und
`get_run_details` für eine Version: optionale Parameter, eine Beschreibung, die mit „Removed: use … instead.“ beginnt, und jeder
Aufruf scheitert mit einer Fehlermeldung, die den Nachfolger nennt.

## Datenbank und Migrationen

Eine Migration, `Baseline` (D-092), baut das Schema aus einer leeren Datenbank auf, mit den Seeds, die eine frische Installation
braucht; der Modell-Snapshot passt zum Modell (`BaselineMigrationTests`). Spätere Änderungen kommen als Migrationen darauf, von
Hand geschrieben oder mit `dotnet ef migrations add` erzeugt; wo es geht additiv, damit das vorige Image weiterläuft. Auf einer
Datenbank, die nicht von der Baseline ausgeht, startet die Anwendung nicht (`EnsureStartsFromBaselineAsync`) und ändert nichts
daran; eine Installation von vor D-092 muss erst umgestellt werden.

## Die Erklärseite folgt den Schaltern

`/how-it-works` ist ohne Anmeldung erreichbar. `HowItWorksFeatureExtensions.FeaturesFor` leitet ab, was die Seite als verfügbar
bezeichnen darf – aus denselben Optionen und denselben Ausnahmeregeln wie die Anwendung (`OrderOptions.ReviseModeFor`,
`ResearchOptions.ModeFor`, `DirectOptions.FactCheckModeFor`, `ReviewOptions.ModeFor`). Die Anwendung nutzt dieselben Hilfen
für Recherche, Faktenprüfung und die Wahl der Aufstellung. Getestete Regeln (`tests/…/Web/HowItWorks`):

- eine Funktion, die für die betrachtende Person aus ist, erscheint nie als verfügbar, auch wenn eine andere Person eine Ausnahme
  hat;
- abgemeldet zeigt die Seite die Werte für alle; die Tabelle mit Einstellungsnamen und Rohwerten erscheint nur für Administratoren
  und zeigt nie eine Ausnahme;
- Recherche gilt nur zusammen mit `Orders:IntakeMode = On` als verfügbar: Die Aufstellung hat keine eigene Grounding-Quelle, der
  einzige Webzugang ist `OrderResearchService`, und er sucht nur für einen Auftrag, in dessen Verlauf der Rückfragen steht, dass die
  Recherche beim Lesen der Anfrage für die Person eingeschaltet war;
- Suchthemen prüft `ResearchQueryGate` zweimal: beim Lesen des Auftrags gegen die About-me-Angaben, die der Klärer sah (dort
  zurückgehaltene Themen zählt `IntakeRecord.ResearchWithheld`), und im Lauf gegen die Angaben des Briefings;
- einen unbekannten Modus der Faktenprüfung beschreibt die Seite als „meldet“, nie als „korrigiert“;
- Einschalten für alle braucht keine Änderung an der Seite;
- der Kasten „What was checked“ im Beispiel nutzt die festen Sätze aus `OrderCheckLines`; die Einleitungen der offenen Punkte und
  der Annahmen vergleicht ein Test mit `OrderOpenPoints.razor` und `OrderAssumptions.razor`.

Wer einen Schalter ergänzt, der ändert, was eine Person tun kann, nimmt ihn in derselben Änderung in `HowItWorksFeatures` und in
die Seite auf.

## Tests und Messungen

- **xUnit + Testcontainers:** `dotnet test` braucht einen Docker-Daemon. Für alles, was EF-Abfragen oder Migrationen berührt,
  echtes Postgres bevorzugen.
- **Ende-zu-Ende über die echte Verdrahtung:** `tests/Geef.Atelier.Tests/EndToEnd` startet die Anwendung gegen Postgres und
  ersetzt nur die HTTP-Gegenstellen (D-067). Jeder neue Pipeline-Weg bekommt hier einen Test.
- **Browser:** Playwright-Tests in `tests/Geef.Atelier.Tests/Web/E2E` (`WebTestHost`); mit `ATELIER_SCREENSHOT_DIR` legen einige
  davon Bildschirmfotos ab.
- **Prüfrunden:** Die Regeln in `Core/Domain/Review` sind rein und ohne Modell getestet, darunter eine Simulation der
  Annahmeregel, ein Terminierungstest und die Zeitrechnung (`RunTimeBudgetTests`: Kein Lauf mit den ausgelieferten Grenzen
  überschreitet die Laufzeitgrenze). Der Ende-zu-Ende-Host läuft wie ausgeliefert mit Prüfrunden; solange ein Test sie nicht
  einschaltet, bleiben Rückfragen vor dem Schreiben, Recherche, Faktenprüfung (`Direct:FactCheckMode`) und Notizen des
  Schreibers aus. Tests des Direktwegs schalten die Runden mit `AtelierEndToEndHost.DirectPath()` aus, damit der Rückweg
  abgedeckt bleibt.
- **Betriebsskripte:** `cli-proxy/tests` prüft Rauchprobe, Wächter und Selfupdate gegen Attrappen;
  `OperationScriptQueryTests` lässt ihre Datenbankabfragen gegen das migrierte Schema laufen.
- **Film der Startseite:** `tools/film` (Node, Remotion; [README](../tools/film/README.md), Englisch). Die Web-App liefert nur die
  gerenderten Dateien aus. `Web/Film/FilmConsistencyTests` wird rot, wenn sich ein Satz oder ein Prüfname ändert, den der Film
  zeigt, bis er neu gerendert ist. Eigene Tests: `npm test` in `tools/film`. Filme, Sprachaufnahmen und Musik liegen nicht im
  Repository (D-095): Ohne sie hat die Startseite keinen Film-Abschnitt, und die Tests, die sie brauchen, werden als
  übersprungen gemeldet.
- **Messwerkzeuge:** `tools/Eval` (blinder Paarvergleich), `tools/IntakeEval` (Klärer), `tools/FactCheckEval` (Faktenprüfung),
  `tools/ResearchEval` (Recherche). Eine Änderung an Prompt oder Schema von Klärer, Faktenprüfer oder Stellenauswahl macht die
  gespeicherte Messung ungültig; für Klärer und Faktenprüfer werden Tests mit Eingabe-Hashes rot, bis neu gemessen ist.
- **Drift-Schutz für die Doku:** Die Werkzeugtabelle in [13-ai-assistant-guide_de.md](13-ai-assistant-guide_de.md) und ihrer
  englischen Fassung wird mit den Werkzeugen verglichen, die der Server anbietet, ohne die Stummel; jeder Leitfaden muss in beiden Sprachen existieren und für `/docs`
  eingetragen sein. Jedes unter `/docs` ausgelieferte Dokument wird in einem Test gerendert: Mermaid-Blöcke und HTML-Kommentare
  fallen weg (GitHub zeichnet die Diagramme), Links auf freigegebene Dokumente führen nach `/docs/…`, Links auf andere Dateien des
  Repositorys zu GitHub, und Links in die nicht veröffentlichten Arbeitsordner werden zu reinem Text.

## Regeln, die es ehrlich halten

- Nie mehr behaupten, als geprüft wurde; nie einen Befund still verlieren. „What was checked“ besteht nur aus festen Sätzen und
  wörtlichen Zitaten, nie aus eigenen Worten eines Modells über seine Arbeit (D-073). Was die Berater und Prüfungen der
  Prüfrunden geschrieben haben (Plan, Hinweise zur Überarbeitung, Prüfpunkte), steht getrennt davon in der Schritt-für-Schritt-
  Ansicht der Prüfungen (`OrderCheckLines.Review`, D-093).
- Laut statt still: Eine fehlende Registrierung scheitert beim Start, eine übersprungene Quelle oder ein ausgefallener Prüfer wird
  zur Warnung am Lauf (D-067).
- Eine handgeschriebene Migration braucht `[DbContext]` und `[Migration]`, sonst überspringt EF sie still; der Modell-Snapshot muss
  Schritt halten (`BaselineMigrationTests` schlägt fehl, wenn Modell und Migrationen abweichen).
- Das Repository ist öffentlich: keine Geheimnisse, keine Betriebsdetails, keine Kontonamen, keine echten Aufträge in Tests oder
  Beispielen.
- UI-Texte nur Englisch (D-062); Doku zweisprachig (Englisch führend, Deutsch als `_de.md`).
- About me ist streng je Konto: Die Ergebnisfelder `TellOnce` und `FromAboutMe` werden nur für die Person gefüllt, der der Auftrag
  gehört, die Web-Komponente erscheint nur ihr, und `IProfileService.SavePartAsync` sowie `profile` schreiben nur in das Profil der
  angemeldeten Person, und nur in leere Felder, in einer gesperrten Anweisung (`IUserProfileRepository.FillEmptyAsync`); Name, Tätigkeit
  und Organisation sind eine Zeile ohne Steuerzeichen, und keine Zeile der Unterschrift darf mit einem Feldnamen aus
  `ProfilePrompt.Labels` beginnen. Die Themen kommen aus dem gespeicherten Lesen des Auftrags (`IntakeRecord`) und dem Profilblock des
  gespeicherten Briefings, nie aus Wörtern im Text; Klärer-Prompt und Briefing von Aufträgen ohne ein solches Thema bleiben
  unverändert (D-083).

## Betrieb

- Docker Compose mit Webdienst, Postgres, Backup-Container und dem CLI-Gateway `cli-proxy`; Ersteinrichtung, Sicherung und
  Wiederherstellung im README. Die Compose-Dateien nutzen ein `pgvector`-Postgres-Image; das Schema braucht keine Erweiterung (D-092).
- Ändern sich beide, gilt die Reihenfolge: erst `cli-proxy`, dann `web` (D-064, D-066).
- Nur ausliefern, wenn kein Lauf `Pending` oder `Running` ist (D-077).
- Nach jedem Deploy `scripts/atelier-smoke.sh` ausführen ([ops/atelier-smoke.md](ops/atelier-smoke.md)); `scripts/atelier-watch.sh`
  meldet hängende Läufe, ungesunde Dienste und wiederholte Probleme von Läufen mit Prüfrunden
  ([ops/atelier-watch.md](ops/atelier-watch.md)).
- Schalter: siehe [Leitfaden für die Administration](14-admin-guide_de.md#funktionen-schalten); jede Variable aus `.env` und die
  Einstellungen, die ein Betreiber am häufigsten braucht:
  [Einstellungen einer Installation](14-admin-guide_de.md#einstellungen-einer-installation).
- Umstieg von 2.0.0 auf 2.1 (an Ort und Stelle, eine additive Migration, der OpenRouter-Schlüssel):
  [Version 2.1](17-version-2-1_de.md#umstieg-von-200).
