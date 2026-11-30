# Leitfaden: Atelier für andere betreiben

***Deutsch** · [English](14-admin-guide.md)*

*Letzte Aktualisierung: 2026-11-30 (D-096: toter Code entfernt, MCP-Stümpfe entfallen, Schattenmodus und Messschalter entfernt; davor 2026-11-29: der Film auf der Startseite und die Schalter, die er voraussetzt, D-094; davor 2026-11-28: Prüfrunden und Abschluss-Lektorat samt Schaltern, OpenRouter als Voraussetzung, D-093; davor 2026-11-27: „Extra careful“ samt Schalter entfernt, zweiter Zusatz zu D-087; D-091: Stufe 8d, Werkstatt-Editoren, ältere Prüfschleife und ältere MCP-Werkzeuge samt Schaltern entfernt; davor `Orders:TellOnce = On`, Zusatz zu D-083; `Research:Mode = On`, Zusatz zu D-074)*

Dieser Leitfaden ist für die Administration: Menschen, die Konten anlegen, entscheiden, welche Funktionen an sind, und sich um die
Anbieter kümmern. Installation und Betrieb beschreiben der [Leitfaden für Entwicklung und Betrieb](15-developer-guide_de.md)
und das [README](../README_de.md); jede Variable, die ein Betreiber setzt, steht [unten](#einstellungen-einer-installation). Was
Version 2.1 geändert hat und wie der Umstieg von 2.0.0 geht, steht in
[Version 2.1: Was sich geändert hat](17-version-2-1_de.md).

## Was die Administration tun kann

| Aufgabe | Wo |
|---|---|
| Konten anlegen, ändern, deaktivieren oder löschen | Menü → **User management** (`/admin/users`) |
| Eingetragene KI-Assistenten löschen (OAuth-Clients); eintragen kann jede angemeldete Person | Menü → **OAuth clients** (`/admin/oauth-clients`) |
| Betreiberangaben für Impressum und Datenschutz | Menü → **Site settings** (`/admin/site-settings`) |
| Alle Aufträge sehen und anhalten | **My work** mit „Show all users“; die Auftragsseite eines anderen Kontos öffnet sich für die Administration |
| Läufe, die technischen Protokolle hinter den Aufträgen | Menü → **Workshop** → **Runs** (`/runs`, Menü standardmäßig nur für die Administration) |
| Anbieter von KI-Modellen | Menü → **Workshop** → **Providers** (`/crew/providers`, nur für die Administration) |
| Funktionen ein- oder ausschalten | Servereinstellungen (unten) |

Den Text einer anderen Person kann die Administration nicht ändern („Change something“ und `revise_order` gelten nur für die
Person, der der Auftrag gehört, D-075). Exportieren und anhalten kann sie ihn.

## Funktionen schalten

Funktionen, die nicht für alle gedacht sind, haben einen Schalter. Ein Schalter gilt für alle und kann bei vieren zuerst für
einzelne Personen gesetzt werden (Ausnahme je Benutzername). Für Prüfrunden, Abschluss-Lektorat, Fragen, Text ändern,
Nachschlagen, Faktenprüfung, Dateien aus einem Assistenten und „Tell Atelier once“ liest die Seite **How it works** (`/how-it-works`) dieselben Einstellungen und dieselben
Ausnahmen; sie zeigt davon also nichts als verfügbar, was die betrachtende Person nicht bekommt, und muss beim Einschalten nicht
geändert werden.

| Funktion | Einstellung | Standard im Code | Ausgeliefert in `appsettings.json` | Ausnahme je Person |
|---|---|---|---|---|
| Mehrere Prüfungen, Überarbeiten und erneutes Prüfen, mit Beratern (D-093) | `Review:Mode` (`Off`, `On`) | `On` | `On` (D-093) | `Review:ModeOverrides:<user>` |
| Abschluss-Lektorat jedes Textes mit Prüfrunden (D-093) | `StylePass:Mode` (`Off`, `On`) | `On` | `On` (D-093) | – |
| Fragen vor dem Start | `Orders:IntakeMode` (`Off`, `On`) | `On` | `On` (D-072, D-096) | – |
| Fertigen Text ändern | `Orders:Revise` (`Off`, `On`) | `Off` | `On` (D-078) | `Orders:ReviseOverrides:<user>` |
| Im Web nachschlagen | `Research:Mode` (`Off`, `On`) | `Off` | `On` (Zusatz zu D-074) | `Research:ModeOverrides:<user>` |
| Faktenprüfung | `Direct:FactCheckMode` (`Off`, `Shadow`, `Report`, `On`) | `Report` | `Report` (D-073) | `Direct:FactCheckModeOverrides:<user>` |
| Dateien aus einem KI-Assistenten (Upload-Ticket) | `Uploads:Tickets` (`Off`, `On`) | `Off` | `On` (D-076) | – |
| Werkstatt-Menü nur für die Administration | `Ui:WorkshopForAdminsOnly` | `true` | `true` (D-077) | – |
| Skill „wie man Atelier benutzt“ für KI-Assistenten | `Mcp:Skills` (`Off`, `On`) | `Off` | `On` (D-088, am echten Client mit Claude Code geprüft) | – |
| Rückfragen als Formular im KI-Assistenten | `Mcp:Elicitation` (`Off`, `On`) | `Off` | `On` (D-088, am echten Client mit Claude Code geprüft) | – |
| Angebot, fehlende Angaben unter About me zu speichern („Tell Atelier once“) | `Orders:TellOnce` (`Off`, `On`, `WithoutPromise`) | `WithoutPromise` | `On` (Zusatz zu D-083, Abnahme bestanden) | – |

**Der Film auf der Startseite folgt diesen Schaltern nicht** (D-094). Er zeigt Rückfragen vor dem Start, die vier Prüfungen mit
einer Überarbeitung, die Faktenprüfung und das Abschluss-Lektorat. Wer eines davon für alle ausschaltet, dessen Film verspricht
mehr, als die Installation leistet.

Was die Werte bedeuten:

- **Prüfrunden:** Mit `On` (ausgeliefert und Vorgabe) geht jeder neue Auftrag den Weg mit einem Plan, mehreren getrennten
  Prüfungen, Überarbeitungen, die erneut geprüft werden, und dem Abschluss-Lektorat. Mit `Off` gehen neue Aufträge den einfacheren
  Weg mit einem Schreibaufruf und höchstens einer Korrektur; ein Text, dessen Schreiben schon eingereiht ist, behält seinen Weg.
  Die Grenzen (`Review:MaxVersions` 4, `Review:MaxModelCalls` 28, `Review:RunTimeLimit` 55 Minuten und weitere unter `Review:*`)
  werden beim Start geprüft; ein unbrauchbarer Wert verhindert den Start. Ein Auftrag dauert meist einige Minuten. Ein Text, der
  keine Überarbeitung braucht, kommt mit 7 Modellaufrufen aus, jede Überarbeitung kostet 5 weitere; die Grenze liegt bei 28, von
  denen 4 dem Abschluss-Lektorat vorbehalten sind
  ([was es kostet](17-version-2-1_de.md#was-es-kostet-zeit-und-modellaufrufe)).

- **Faktenprüfung:** `Off` ruft nichts auf; `Shadow` prüft und speichert, zeigt nichts; `Report` prüft und zeigt; bei `On`
  blockiert ein Teil der Funde (D-073). Mit Prüfrunden geht bei `Report` jede gemeldete Stelle, die der Faktenfilter als sicher
  einstuft, einmal an den Schreiber, der sie stehen lässt, wenn Auftrag oder Dateien sie decken, und sie sonst streicht oder eine
  Lücke lässt; die übrigen gemeldeten Stellen sind Hinweise, die der Überarbeitungsplan mit Begründung weglassen kann (D-093).
  Ohne Prüfrunden ändert `Report` den Text nie, und `On` darf einmal korrigieren. Einen Modus, den sie nicht kennt, beschreibt die Seite How it works als
  „meldet“ („points things out“).
- **Recherche** braucht die Fragen (`Orders:IntakeMode = On`), weil ihre Suchthemen aus dem Lesen des Auftrags stammen. Sie läuft
  nie, wenn der Auftrag Dateien hat, und nur für die erste Version (D-074). Tagesgrenzen: `Research:DailyOrderCap`,
  `Research:DailyOrderCapPerUser`; ist eine erreicht, wird der Text ohne Nachschlagen geschrieben, und das Ergebnis sagt es. Sie
  braucht einen Suchschlüssel (`TAVILY_API_KEY`); ohne ihn geht nichts an einen Suchdienst, aber jedes Ergebnis mit Suchthemen
  meldet, dass das Nachschlagen nicht geklappt hat – ohne Schlüssel also ausschalten (`Research__Mode=Off`, siehe „Einen Schalter setzen“ unten). Rückweg für alle:
  `Research__Mode=Off`, für eine Person `Research__ModeOverrides__<user>=Off`. Der Schalter zählt doppelt: Suchen kann nur ein
  Auftrag, der gelesen wurde, während die Recherche für die Person an war, und nur, solange sie noch an ist; vor dem Einschalten
  gelesene Aufträge suchen nie. Atelier versucht, Suchwörter mit Mailadresse, Telefon- oder Kontonummer, Geburtsdatum oder
  Straßenanschrift zurückzuhalten, die es erkennt; es erkennt nicht jede Schreibweise, Namen und andere Angaben in Worten gar nicht,
  und die Person sieht am Ergebnis, welche Wörter hinausgingen.
  Den Suchdienst stellen `Tavily:Endpoint` und `Tavily:ApiKey` ein (`docker-compose.yml` füllt den
  Schlüssel aus `TAVILY_API_KEY`).
- **Menü Workshop:** Mit `true` sehen nur Administratoren das Menü „Workshop“ („Runs“ und für die Administration „Providers“) und
  „Technical details“ auf der Auftragsseite. Die Lauf-Seiten öffnen sich weiter für alle Angemeldeten, die ihre Adresse eingeben,
  und zeigen nur die eigenen Läufe (D-077); die Anbieter-Seiten sind unabhängig vom Schalter nur für die Administration.
- **Tell Atelier once:** zeigt der Person, der ein Ergebnis gehört, je Thema (Absender, Unterschrift, Anrede, Sprache), das beim
  Lesen des Auftrags angenommen oder offen gelassen werden musste und zu dem About me nichts hat, ein Feld, dazu die Zeile „With this
  request the writer got from About me: …“; KI-Assistenten bekommen dasselbe als `aboutMeMissing`/`fromAboutMe` und können diese vier
  Felder mit `profile` speichern. Gespeichert wird nur in Felder, die noch leer sind, in einem gesperrten Schritt, nie überschreibend.
  `On` (ausgeliefert, seit die Abnahme bestanden ist) nutzt die Überschrift „Tell Atelier once – your next requests get it from About me“: Jeder neue
  Auftrag bekommt die Angabe, und ein Auftrag, der zuerst gelesen wird, nimmt sie nicht mehr an und fragt nicht mehr danach; eine Änderung eines vorhandenen Textes behält die Angaben, mit
  denen er entstand. `WithoutPromise` (Code-Standard) nutzt „Save it under About me for your next texts“. `Off` zeigt nichts davon, und `profile` wird nur lesend mit seiner früheren Beschreibung angeboten. Die
  Administration sieht es nie an fremden Aufträgen, und gespeichert wird nur in die eigenen About-me-Angaben (D-083). Rückweg:
  `Orders__TellOnce=WithoutPromise` (Angebot ohne Zusage) oder `Orders__TellOnce=Off`.

**Einen Schalter setzen.** Die Einstellungen werden beim Start gelesen. Setz sie als Umgebungsvariablen des Webdienstes, mit `__`
statt `:` (zum Beispiel `Orders__Revise=On`, `Orders__ReviseOverrides__alice=On`). `docker-compose.yml` reicht Variablen einzeln
durch; trag sie deshalb unter `environment` des Webdienstes in einer `docker-compose.override.yml` ein – eine `.env`-Datei allein
genügt nicht. Danach den Container neu erstellen. Jeder Schalter lässt sich auf demselben Weg zurücksetzen.

**Einstellungen, die es nicht mehr gibt** (in Stufe 8d entfernt, D-091): `Mcp:LegacyTools`, `Orders:LegacySubmitDefaultMode`,
`Convergence:BestDraft`, `Convergence:WriterBlockingOnly`, `Convergence:StopWithoutProgress` samt ihren `…Overrides`,
`Orders:CarefulOutline` samt `Orders:CarefulOutlineOverrides` (zweiter Zusatz zu D-087) sowie alles unter `Learning:`, `Knowledge:`, `Embeddings:` und `Finalizer:`. Sie bewirken nichts; du kannst sie aus deiner Umgebung löschen.

```mermaid
flowchart LR
    S["Servereinstellungen<br/>(appsettings.json + Umgebung)"] --> O["Auftragsdienst und Pipeline<br/>(was wirklich passiert)"]
    S --> H["Seite How it works<br/>(was beschrieben wird)"]
    X["Ausnahmen je Benutzername"] --> O
    X --> H
```

## Das Abschluss-Lektorat (OpenRouter)

Jeder Text mit Prüfrunden endet mit einem Lektorat durch das Modell Kimi K3.1 Pro über OpenRouter (D-093). Kein anderes Modell
springt dafür ein.

- **Für diesen letzten Schritt ist ein OpenRouter-Schlüssel nötig.** Setz `LLM_OPENROUTER_API_KEY` (siehe `.env.example`). Ohne
  Schlüssel werden Texte ohne das Lektorat geliefert, und das Ergebnis sagt es; beim Start steht eine Warnung im Log.
- **Stell im OpenRouter-Konto „ZDR only“ ein.** Atelier sendet mit jeder Anfrage `zdr: true` und `data_collection: deny` und lässt
  nur die Anbieter aus `StylePass:Providers` zu (ausgeliefert: `deepinfra`, `fireworks`, `together`, `digitalocean`, `morph`,
  `reka`; wer die Liste über die Umgebung ändert, setzt jede Position, `StylePass__Providers__0`, `StylePass__Providers__1` und so
  weiter, weil eine ausgelassene Position ihren ausgelieferten Eintrag behält). Die Angabe in der Anfrage allein schließt Endpunkte mit Sicherheitsaufbewahrung
  nicht aus. Wir empfehlen, für diese Modellgruppe im OpenRouter-Konto oder in einer Guardrail für den Schlüssel „ZDR only“
  einzuschalten und an einer echten Anfrage zu prüfen, dass der Anbieter, der geantwortet hat, in OpenRouters Liste der Anbieter
  ohne Datenspeicherung steht.
- **Guthaben:** OpenRouter rechnet jede Anfrage ab. Ist das Guthaben aufgebraucht, werden Texte ohne das Lektorat geliefert, jedes
  Ergebnis sagt, dass der Dienst kein Guthaben mehr hat, der Lauf bekommt die Warnung `style.no_credit`, und
  `scripts/atelier-watch.sh` meldet es schon beim ersten solchen Lauf ([Betriebsanleitung](ops/atelier-watch.md)). Füll das
  Guthaben auf; der Alarm endet mit dem nächsten Lauf, der das Lektorat ausführt. Ein Text, dem nur das Lektorat fehlt, kann es auf
  seiner Auftragsseite nachträglich bekommen. Nachholen kann den Schritt nur die Person, die den Text bestellt hat. Ein
  Administrator kann ihn nicht für einen fremden Text starten: Dabei ginge der Text erneut an OpenRouter, und im Auftrag der
  anderen Person entstünde eine neue Version. Der Knopf erscheint nicht, solange das Lektorat ausgeschaltet oder kein Schlüssel
  eingetragen ist.
- **Was gesendet wird:** der fertige Text, die Textsorte, feste Zusatzauflagen (etwa eine Länge, Pflichtwörter und Passagen, die
  wörtlich bleiben müssen) und beim zweiten Versuch kurze Zeilen dazu, was schiefging; darunter kann ein vom Planungsschritt
  formulierter Satz sein. Auftrag, Antworten, About-me-Angaben und Dateien werden in diesem Schritt nicht gesendet. Die
  Datenschutzseite sagt das; prüf, dass dein eigener Datenschutztext unter Site settings dem nicht widerspricht.
- **Rückweg:** `StylePass__Mode=Off` lässt das Lektorat weg und sagt das; `Review__Mode=Off` geht zurück zum Weg ohne Prüfrunden.
  Prüf vor jeder Änderung, dass kein Auftrag wartet oder geschrieben wird und das Gateway gesund ist.

## Einstellungen einer Installation

Alles, was ein Betreiber setzt, an einer Stelle. Die Werte in `.env` erreichen die Dienste über `docker-compose.yml`; alle
anderen Einstellungen sind Umgebungsvariablen des Webdienstes in einer `docker-compose.override.yml` (siehe „Einen Schalter
setzen“ oben). Die Vorgaben aller Einstellungen stehen in `src/Geef.Atelier.Web/appsettings.json`; die Abschnitte listet die
[Architektur](02-architecture_de.md#konfiguration) auf.

| Variable in `.env` | Nötig | Wofür |
|---|---|---|
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | ja | Die Datenbank des Stacks und die Verbindung der Web-App und des Backup-Containers. |
| `ATELIER_USER`, `ATELIER_PASSWORD_HASH` | ja | Der erste Administrator, beim Start angelegt oder abgeglichen. Die einfachen Anführungszeichen um den Hash behalten. |
| `ATELIER_DOMAIN` | ja | Die Domain in den Traefik-Labels und die öffentliche Adresse `https://<domain>` für OAuth und Upload-Links. |
| `ATELIER_MCP_TOKEN` | für den festen Schlüssel | Das Bearer-Token, das KI-Assistenten wie Claude Code an `/mcp` senden. Die Anmeldung mit OAuth geht ohne es. |
| `ATELIER_INTERNAL_API_TOKEN` | empfohlen | Ein Geheimnis, das Web-App und Gateway teilen. Solange es leer ist, laufen die eingebauten CLI-Anbieter, eigene CLI-Anbieter erreichen das Gateway nicht. |
| `LLM_OPENROUTER_API_KEY` | für das Abschluss-Lektorat | Der OpenRouter-Schlüssel (siehe [oben](#das-abschluss-lektorat-openrouter)). Ohne ihn wird jeder Text ohne diesen Schritt geliefert. |
| `TAVILY_API_KEY` | für das Nachschlagen im Web | Der Schlüssel der Websuche. Ohne ihn `Research__Mode=Off` setzen, sonst sagt jedes Ergebnis mit Suchthemen, dass das Nachschlagen nicht geklappt hat. |
| `CLI_PROXY_API_KEY` | freiwillig | Ein Bearer-Token, das das Gateway dann verlangt und die Web-App sendet. Setz es, wenn andere Container im Netz `proxy` deine Konten nicht nutzen sollen. |
| `OPENAI_API_KEY`, `GEMINI_API_KEY`, `DEEPSEEK_API_KEY`, `XAI_API_KEY`, `GROQ_API_KEY`, `AZURE_OPENAI_API_KEY` | nein | Schlüssel der übrigen eingebauten HTTP-Anbieter. Die beiden ausgelieferten Aufstellungen schreiben und prüfen keinen Text mit diesen Anbietern; lass sie weg. |

Einstellungen des Webdienstes, die ein Betreiber am häufigsten braucht (alle freiwillig):

| Einstellung (Name in der Umgebung) | Ausgeliefert | Was sie tut |
|---|---|---|
| `Review__Mode`, `Review__ModeOverrides__<user>`, `StylePass__Mode` | `On`, keine, `On` | Die Prüfrunden und das Abschluss-Lektorat (siehe „Funktionen schalten“). |
| `Review__MaxVersions`, `Review__MaxModelCalls`, `Review__RunTimeLimit` | `4`, `28`, `00:55:00` | Grenzen eines Textes mit Prüfrunden. |
| `Review__MaxConcurrentCalls__<provider>` | `codex-cli` 1, `claude-cli` 3, `openrouter` 2 | Wie viele Aufrufe der Berater, der Prüfungen und des Lektorats gleichzeitig an einen Anbieter gehen, über alle Texte, die gerade geschrieben werden. |
| `Orchestrator__MaxConcurrentRuns` | `5` | Wie viele Texte gleichzeitig geschrieben werden. |
| `Research__DailyOrderCap`, `Research__DailyOrderCapPerUser` | `50`, `20` | Tagesgrenzen des Nachschlagens. |
| `Sources__MaxFilesPerOrder`, `Sources__MaxFileBytes` | `10`, 25 MB | Grenzen der Dateien je Auftrag. |
| `AtelierMcp__StaticTokenUser` | leer | Das Konto, dem Aufträge mit dem festen Schlüssel gehören; leer heißt der erste Administrator. |
| `OAuth__RegistrationToken` | leer | Ist es gesetzt, kann sich ein KI-Assistent nur dann selbst als OAuth-Client registrieren, wenn er diesen Wert als Bearer-Token sendet; solange es leer ist, ist die Registrierung offen, wie es MCP-Clients erwarten, die sich selbst registrieren. |

Das Gateway hat eigene Einstellungen (wie viele Aufrufe je Kommandozeilen-Werkzeug gleichzeitig laufen, Zeitlimits, das zweite
Claude-Konto): [cli-proxy/README_de.md](../cli-proxy/README_de.md).

## Konten und KI-Assistenten

- Der erste Administrator kommt aus `ATELIER_USER` und `ATELIER_PASSWORD_HASH` und wird beim Start angelegt oder abgeglichen.
- Jedes Konto sieht nur seine eigenen Aufträge; die Administration sieht alle.
- Ein per OAuth verbundener KI-Assistent handelt als die Person, die ihn zugelassen hat. Aufträge mit dem festen Schlüssel
  (Bearer-Token) gehören `AtelierMcp:StaticTokenUser`, sonst dem ersten Administrator; ohne beides lehnt `submit_order` ab (D-070).
- Deaktivieren oder Löschen eines Kontos widerruft seine Tokens. Löschen eines Kontos löscht seine About-me-Angaben (D-071).

## Anbieter und Modelle

Atelier schreibt mit Aufstellungen, die nur im Code stehen: dem Weg mit Prüfrunden und, solange diese aus sind, dem einfacheren
Direktweg. Teams baust du nicht, und Rollenbeschreibungen bearbeitest du nicht; diese Editoren wurden in Stufe 8d entfernt
(D-091).

- **Modelle** werden beim Start jedes Laufs nach Rolle aus der Modellmatrix und dem Live-Modellkatalog gewählt, nicht von Hand
  (D-066). Claude läuft über das CLI-Gateway als `claude-cli`, OpenAI als `codex-cli`.
- **Anbieter** (`/crew/providers`, nur Administration): Die HTTP-Anbieter kommen mit dem System und sind nur lesbar; einen
  CLI-Anbieter kannst du hinzufügen.
- **Läufe** (`/runs`): Jede Version eines Auftrags ist ein Lauf. Die Lauf-Seite zeigt Aufstellung, Runden mit ihren
  Entscheidungen und Gründen, Befunde, Tokens und Kosten, auch die der Berater. Einen gescheiterten oder abgebrochenen Lauf kann
  man dort fortsetzen („Resume“); fehlt einem Lauf nur das Abschluss-Lektorat, bietet die Seite der Person, die den Text bestellt hat, an, nur diesen
  Schritt nachzuholen.

## Datenbank

Eine Baseline-Migration baut das Schema auf (D-092). Auf einer Datenbank, die nicht von ihr ausgeht, startet die Anwendung nicht
und ändert dort nichts; das Log nennt den Grund. Für eine Installation von vor D-092 gibt es keine automatische Umstellung: sichern und mit
einer leeren Datenbank neu aufsetzen (Konten, Anbieter und Einstellungen neu eintragen) oder das Schema von Hand an die
Baseline angleichen. Für den Rückweg auf ein Image von vor D-092 diese Sicherung zurückspielen.

## Worauf achten

- `scripts/atelier-watch.sh` meldet, wenn Lektorat, Planung oder eine Prüfung bei drei Läufen in Folge ausfallen, wenn das Lektorat
  dreimal den Text unverändert zurückgibt, und sofort, wenn es kein Guthaben hatte.
- Nach einem Deploy stellt `scripts/atelier-smoke.sh` einen echten Auftrag und besteht nur, wenn Prüfungen und Lektorat gelaufen
  sind.
- Der Faktenprüfer meldet auch harmlose Sätze (Schlussformeln, Unterschriften) und kann etwas übersehen (D-075). Sag den Leuten,
  dass sie die offenen Punkte lesen sollen, statt einer kurzen Liste zu vertrauen.
- Eine Änderung am Prompt des Klärers oder des Faktenprüfers macht die gespeicherten Messungen ungültig (D-072, D-073); solche
  Änderungen brauchen vor der Auslieferung eine neue Messung.
