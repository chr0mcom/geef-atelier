# Geef.Atelier

*[English](README.md) · **Deutsch***

**Atelier macht aus einem kurzen Auftrag einen fertigen Text** – einen Brief, eine E-Mail, einen Artikel, eine Zusammenfassung,
einen Bericht. Du sagst, was du brauchst, hängst Dateien an, wenn du welche hast, und bekommst den Text zusammen mit dem, was
geprüft wurde, was noch offen ist und was angenommen wurde. Mehrere getrennte Prüfungen lesen jeden Text, er wird dort
verbessert, wo sie etwas Änderungswürdiges finden, und erneut geprüft, und ein Abschluss-Lektorat streicht die typischen
Wendungen von KI-Texten. Es läuft im Browser und aus KI-Assistenten wie Claude Code (über MCP).
Grundlage ist das offene [Geef SDK](https://github.com/chr0mcom/geef).

## Version 2: ein großes Update

> [!IMPORTANT]
> **Version 2 (November 2026) ist ein großer Umbau, der nicht abwärtskompatibel ist (Major Update).** Wer Atelier von früher
> kennt: Fast alles an der Bedienung ist anders. Diese Seite beschreibt die aktuelle Version, **2.1**.
>
> **Du suchst Version 1, die Version mit den einstellbaren Crews, zum Beispiel aus einem Artikel?**
> **→ [Version 1 ansehen](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0)** (Tag `v1.0.0`) · [Release v1.0.0](https://github.com/chr0mcom/geef-atelier/releases/tag/v1.0.0) ·
> [lokal ausprobieren](https://github.com/chr0mcom/geef-atelier/blob/v1.0.0/README_de.md)
>
> **Neu in Version 2.1: Die Prüfrunden sind zurück.** Version 2.0 schrieb einen Text einmal, prüfte ihn einmal und korrigierte
> ihn höchstens einmal. In Version 2.1 plant ein Berater jeden Text, vier getrennte Prüfungen lesen ihn, er wird unter einem
> zweiten Berater überarbeitet und erneut geprüft, und am Ende streicht ein Abschluss-Lektorat die typischen KI-Wendungen.
> **→ [Was sich mit Version 2.1 geändert hat](docs/17-version-2-1_de.md)**: die Rollen, eine Runde, das Abschluss-Lektorat, was
> es kostet, was belegt ist und was nicht, und der Umstieg von 2.0.0.
>
> **→ [Was sich mit Version 2 geändert hat](docs/16-version-2_de.md)**: der Schritt von Version 1 zu 2.0, was neu ist, was
> weggefallen ist und wie man umsteigt.

| Version | Was sie ist | Wo |
|---|---|---|
| **2.1** (aktuell) | ein Schreibweg mit Prüfrunden, zwei Beratern und Abschluss-Lektorat | diese Seite · [was sich geändert hat](docs/17-version-2-1_de.md) |
| 2.0 | der Umbau: ein Schreibweg mit einer Prüfung und höchstens einer Korrektur | [was sich geändert hat](docs/16-version-2_de.md) · [Tag `v2.0.0`](https://github.com/chr0mcom/geef-atelier/tree/v2.0.0) |
| 1 | einstellbare Crews; wird nicht mehr gepflegt | [Tag `v1.0.0`](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0) · [Release](https://github.com/chr0mcom/geef-atelier/releases/tag/v1.0.0) |

Die wichtigsten Änderungen seit Version 1:

- **Keine Crews mehr.** Es gibt einen Weg zu schreiben, für alle gleich: dein Auftrag, höchstens drei überspringbare Fragen, ein
  Plan, ein Schreiber, mehrere Prüfungen, Überarbeitungen, die erneut geprüft werden, und ein Abschluss-Lektorat (Plan, Prüfrunden
  und Lektorat seit Version 2.1, D-093; Version 2.0 hatte eine Prüfung mit höchstens einer Korrektur). Vorlagen, Profile, Packs,
  Tools, Wissensbasis, Auto-Crew und Template Studio sind weg, und eine Wahl zwischen juristischem, akademischem oder
  Marketing-Team gibt es nicht.
- **Prüfrunden und Berater (2.1):** Ein Planungsberater hält fest, was der Text erfüllen muss, ein Redaktionsberater entscheidet,
  was geändert wird, und ein neuer Entwurf ersetzt den besten nur, wenn die Prüfungen das belegen. Die Rollen stehen fest; es
  gibt nichts zusammenzustellen.
- **Abschluss-Lektorat (2.1):** Jeder Text endet mit einem Lektorat seiner Formulierungen durch Kimi K3.1 Pro über OpenRouter,
  verglichen mit dem geprüften Text. Es braucht einen OpenRouter-Schlüssel mit Guthaben; ohne ihn werden Texte ohne diesen
  Schritt geliefert, und das steht dabei.
- **Neu rund um deinen Auftrag:** Dateien im Volltext (bis zu einer Größengrenze), Recherche mit Belegen, ein ehrlicher Bericht,
  was geprüft wurde, **Change something** mit Versionen und **About me**.
- **Neu für KI-Assistenten:** MCP-Werkzeuge rund um Aufträge. Die alten Werkzeugnamen gibt es nicht mehr, oder sie nennen nur
  noch ihren Nachfolger.
- **Kein Upgrade am Ort von Version 1:** Version 2 startet nicht auf einer Datenbank von Version 1
  ([so steigst du um](docs/16-version-2_de.md#umstieg-von-version-1-auf-version-2)). **Von 2.0.0 auf 2.1** läuft das Update an
  Ort und Stelle und behält die Datenbank ([Umstieg von 2.0.0](docs/17-version-2-1_de.md#umstieg-von-200)).

---

## So funktioniert es, in einem Bild

```mermaid
flowchart LR
    A["Auftrag<br/>(+ Dateien)"] --> B["Höchstens 3 kurze<br/>Fragen, überspringbar"]
    B --> P["Plan: was der Text<br/>erfüllen muss"]
    P --> C["Schreiber: Dateien im Volltext,<br/>Lücken bleiben in [Klammern]"]
    C --> D["Prüfungen: Regeln ohne KI,<br/>Fakten, Vorgaben und Zweck,<br/>ein Erstleser"]
    D -- "verbesserbar: überarbeiten,<br/>dann erneut prüfen" --> C
    D --> S["Abschluss-Lektorat,<br/>mit dem geprüften Text verglichen"]
    S --> E["Text + was geprüft wurde<br/>+ offene Punkte + Annahmen"]
```

Die laufende Anwendung erklärt sich selbst auf zwei öffentlichen Seiten. Die **Startseite** (`/`) sagt kurz, was Atelier tut,
zeigt ein erfundenes Beispiel vom Auftrag bis zum Text mit Lücken und offenen Punkten, nennt, was Atelier nicht tut, und führt jede
Zielgruppe (Privat, Verein und Schule, kleines Büro, Nutzer von KI-Assistenten, Administratoren und Entwickler) zum passenden Teil
von **How it works** (`/how-it-works`). Beide Seiten lesen die aktuellen Schalter (und die Ausnahmen einer angemeldeten Person) und
zeigen deshalb nie etwas als verfügbar, was ausgeschaltet ist (D-080, D-084).

## Für wen

| Du … | Hier anfangen |
|---|---|
| willst einen Text und nutzt den Browser | [Leitfaden: Schreiben mit Atelier](docs/12-user-guide_de.md) |
| nutzt einen KI-Assistenten (geprüft mit Claude Code) | [Leitfaden: aus einem KI-Assistenten](docs/13-ai-assistant-guide_de.md) |
| betreibst Atelier für ein Team: Konten, Schalter, Anbieter | [Leitfaden für die Administration](docs/14-admin-guide_de.md) |
| entwickelst oder betreibst es selbst | [Leitfaden für Entwicklung und Betrieb](docs/15-developer-guide_de.md) |

## Was es um das Schreiben herum tut – und was nicht

Jeder Punkt nennt die Entscheidung, die ihn beschreibt.

- **Gibt dem Schreiber ganze Dateien.** Bis 150.000 Zeichen bekommt der Schreiber die Dateien vollständig, vorher wird nichts
  gekürzt; bis 600.000 bekommt er ein Inhaltsverzeichnis und durchsucht die Teile, auf die es ankommt. Scheint er nur Teile
  gelesen zu haben, sagt das Ergebnis es (D-069, D-070).
- **Fragt vorher statt hinterher.** Höchstens drei kurze Fragen mit Antworten zum Anklicken, nur vor dem Start, immer
  überspringbar; was es nicht fragt, wird als Annahme aufgelistet (D-068, D-071, D-072). In einer kleinen Messung (elf Aufträge einer
  Person, blind von KI-Juroren bewertet) schlug Fragen das bloße Annehmen 9 : 1 (D-068).
- **Lässt Lücken sichtbar.** Vermutungen über Fakten, die die Person nicht genannt hat, erreichen den Schreiber als „nicht
  gegeben“ markiert, und der Schreiber wird gebeten, Platzhalter zu lassen; das Ergebnis listet sie unter „Fill these in before you send the text“ (D-069,
  D-073).
- **Prüft, verbessert und prüft erneut.** Ein Planungsschritt hält fest, was der Text erfüllen muss; getrennte Prüfungen lesen
  ihn; ein zweiter Berater entscheidet, was geändert wird; dieselben Prüfungen prüfen die neue Fassung, und sie ersetzt die
  frühere nur, wenn sie sie für besser halten. Höchstens vier Entwürfe, mit Grenzen für Zeit und Modellaufrufe (D-093).
- **Überarbeitet am Ende die Formulierungen.** Jeder Text endet mit einem Lektorat durch Kimi K3.1 Pro über OpenRouter, das
  Füllsätze und typische KI-Wendungen streicht und mit dem geprüften Text verglichen wird; wo es den Inhalt verändert hat, wird
  es dort nicht verwendet. Das Ergebnis sagt, was daraus wurde (D-093).
- **Sagt, was geprüft wurde – und was nicht.** „What was checked“ nennt nur Prüfungen, die gelaufen sind, nennt die, die nicht
  durchgeführt werden konnten, und endet mit dem Satz, dass sie nicht beweisen, dass der Text stimmt. Der Faktenprüfer meldet
  Stellen, die vielleicht nicht gestützt sind; die, bei denen er sicher ist, gehen je einmal an den Schreiber, der eine Stelle
  nur stehen lässt, wenn Auftrag oder Dateien sie stützen (D-073, D-093).
- **Ein Ort für jede Version.** Aufträge, Versionen und Exporte (Word, PDF, Markdown) in der Web-App und über MCP (D-070, D-075).

Atelier schreibt jeden Text auf diesem **einen Weg**, auch lange. Eine Wahl zwischen schnell und gründlich gibt es nicht. Die
Administration kann auf den einfacheren Weg mit einer Prüfung und höchstens einer Korrektur zurückschalten
(`Review:Mode = Off`). Ein kurzer Text dauert meist 2 bis 10 Minuten, ein langer mit Dateien kann bis etwa eine Stunde brauchen.
Ein kleiner Blindvergleich an erfundenen Aufgaben fiel gemischt aus: Die Prüfrunden halfen dort, wo der erste Entwurf eine
Längenvorgabe brach oder Aussagen hinzufügte, die nichts deckte; bei einem werbenden Text, einer Bewerbung, wurde die geprüfte
Fassung schlechter beurteilt als der erste Entwurf; einfache Aufgaben zeigten keinen klaren Unterschied. Das zeigt keine allgemeine
Verbesserung, und die geplante Abnahmemessung steht aus (D-093).

Grenzen: Der Text kann trotzdem falsch sein; der Faktenprüfer kann etwas übersehen und meldet auch harmlose Sätze (D-075); Atelier
ist kein Chat; es lernt nicht aus früheren Texten (die Lernschleife wurde entfernt, D-091; von einem Gedächtnis ist nur About me
mit „Tell Atelier once“ gebaut, D-083); Scans ohne Text kann es nicht lesen (D-076). Atelier kann im Web nachschlagen, bei
Aufträgen ohne Dateien und nur mit kurzen Themen aus dem Auftrag; gefundene Stellen können trotzdem falsch sein und stehen mit
ihrer Seite da (D-074, nach bestandener Messung für alle eingeschaltet). Einen fertigen Text kann man
ändern („Change something“, D-078).

## Weiterlesen

| Dokument | Inhalt |
|---|---|
| [docs/17-version-2-1_de.md](docs/17-version-2-1_de.md) | **Was sich mit Version 2.1 geändert hat**: Prüfrunden, Berater, Abschluss-Lektorat, Umstieg von 2.0.0 |
| [docs/16-version-2_de.md](docs/16-version-2_de.md) | **Was sich mit Version 2 geändert hat** (der Schritt von Version 1 zu 2.0), und wo Version 1 zu finden ist |
| [docs/README_de.md](docs/README_de.md) | Übersicht aller Dokumente |
| [docs/05-decisions-log_de.md](docs/05-decisions-log_de.md) | Jede Entwurfsentscheidung und Messung, zuletzt D-093 (Prüfrunden und Abschluss-Lektorat) |
| [docs/02-architecture_de.md](docs/02-architecture_de.md) | Schichten, Datenmodell, Schutzmechanismen, Schalter |
| [docs/04-mcp-integration_de.md](docs/04-mcp-integration_de.md), [docs/09-endpoint-reference_de.md](docs/09-endpoint-reference_de.md) | MCP-Werkzeuge und HTTP-Endpunkte im Detail |

---

## Lokaler Start

```bash
# App + Postgres starten (Wegwerf-Aufbau für die Entwicklung)
docker compose -f docker-compose.dev.yml up --build -d

# Health-Check
curl http://localhost:8080/health   # → Healthy

# Stack stoppen
docker compose -f docker-compose.dev.yml down
```

Danach `http://localhost:8080` öffnen und mit dem Entwicklungskonto unten anmelden. Dieser Stack hat **kein KI-Gateway**: Seiten,
Konten und die MCP-Verbindung lassen sich ausprobieren, geschrieben wird kein Text. Zum Schreiben braucht es den vollen Stack aus
dem [Production-Deployment](#production-deployment).

## Auth-Setup

### Benutzer

Die App unterstützt mehrere Benutzerkonten. Der erste Admin-Account wird automatisch aus Env-Vars gesetzt und beim Start angelegt bzw. synchronisiert:

```bash
# BCrypt-Hash für ein Passwort generieren (work factor 11)
dotnet run --project tools/HashPassword -- "DeinPasswort"
# Ausgabe: $2a$11$...
```

```env
ATELIER_USER=<admin-username>
ATELIER_PASSWORD_HASH='$2a$11$...'   # in .env sind die einfachen Anführungszeichen nötig
```

Weitere Benutzer können im Admin-Panel unter `/admin/users` angelegt werden (nur für den Admin-Account sichtbar).

**Dev-Defaults** (nur für lokale Entwicklung, in `docker-compose.dev.yml`):
- Username: `admin`
- Passwort: `DevPassword!`

### MCP-Token (Claude Code CLI)

```bash
# Zufälligen Token generieren
openssl rand -hex 32
```

```env
ATELIER_MCP_TOKEN=<hex-token>
```

---

## Tests

```bash
# Benötigt laufenden Docker-Daemon (Testcontainers); die Browser-Tests zusätzlich das Chromium von Playwright
dotnet test
```

## Migration manuell ausführen

Die App wendet Migrationen beim Start selbst an. Von Hand (braucht das Werkzeug `dotnet-ef`):

```bash
export ConnectionStrings__DefaultConnection='Host=localhost;Port=5439;Database=geef_atelier;Username=geef_atelier;Password=<passwort>'
dotnet ef database update \
  --project src/Geef.Atelier.Infrastructure \
  --startup-project src/Geef.Atelier.Web
```

---

## MCP-Server

Der MCP-Server läuft unter `/mcp`. Zwei Auth-Pfade stehen parallel zur Verfügung:

### Pfad A: Statisches Bearer-Token (Claude Code CLI)

```bash
claude mcp add --transport http geef-atelier https://<your-domain>/mcp \
  --header "Authorization: Bearer <ATELIER_MCP_TOKEN>"
```

oder in `.mcp.json`:

```json
{
  "mcpServers": {
    "geef-atelier": {
      "type": "http",
      "url": "https://<your-domain>/mcp",
      "headers": { "Authorization": "Bearer <ATELIER_MCP_TOKEN>" }
    }
  }
}
```

### Pfad B: OAuth 2.1 (Claude Desktop / Claude.ai Custom Connector)

URL `https://<your-domain>/mcp` im Client eintragen — der Client erkennt den `WWW-Authenticate`-Header mit der Resource-Metadata-URL und startet den OAuth-Flow automatisch (Dynamic Client Registration → Browser-Login → Consent-Seite → Token-Exchange).

Voraussetzung: Der OAuth-Client muss im Menü unter **OAuth clients** (`/admin/oauth-clients`) eingetragen sein, oder der Client registriert sich selbst per Dynamic Client Registration (`POST /oauth/register`). Die Nutzung direkt aus dem Chatfenster von claude.ai und aus Claude Desktop ist nicht getestet; siehe den [Leitfaden für KI-Assistenten](docs/13-ai-assistant-guide_de.md).

### MCP-Werkzeuge

Der Server bietet `submit_order`, `answer_order`, `get_order_status`, `get_order_result`, `revise_order`, `export_order`,
`cancel_order`, `list_orders`, `profile` und, solange `Uploads:Tickets` `On` ist, `prepare_attachment`. Die älteren Werkzeuge
wurden in Stufe 8d entfernt (D-091). Für eine Version bleiben `submit_request`, `submit_auto_crew_request`, `get_run_status`,
`get_run_result` und `get_run_details` als Stummel: Jeder Aufruf scheitert mit einer Fehlermeldung, die den Nachfolger nennt.
Hinter `Mcp:Skills` und `Mcp:Elicitation` (beide ausgeliefert `On`, D-088, mit Claude Code geprüft) kann der Server zusätzlich
einen Skill zur Benutzung von Atelier anbieten und seine Rückfragen als Formular des Clients stellen. Überblick:
[docs/13-ai-assistant-guide_de.md](docs/13-ai-assistant-guide_de.md) (die Werkzeugtabelle dort prüft ein Test gegen den Server);
Verträge: [docs/04-mcp-integration_de.md](docs/04-mcp-integration_de.md), [docs/09-endpoint-reference_de.md](docs/09-endpoint-reference_de.md).

---

## Konfiguration

Die Einstellungen stehen in `src/Geef.Atelier.Web/appsettings.json` und lassen sich durch Umgebungsvariablen des Webdienstes
überschreiben (`__` statt `:`). Die Schalter, die ändern, was eine Person tun kann (Prüfrunden, Abschluss-Lektorat, Fragen, Text ändern, Nachschlagen,
Faktenprüfung, Upload-Ticket, „Tell Atelier once“, die MCP-Erweiterungen, das Menü Workshop), stehen mit ihren
Standardwerten im [Leitfaden für die Administration](docs/14-admin-guide_de.md#funktionen-schalten); jede Variable aus `.env` und
die Einstellungen, die ein Betreiber am häufigsten braucht, stehen unter
[Einstellungen einer Installation](docs/14-admin-guide_de.md#einstellungen-einer-installation). Das Nachschlagen nutzt
`Tavily:Endpoint` und `Tavily:ApiKey`; seine Grenzen stehen im Abschnitt `Research`. Die Einstellungen der entfernten Funktionen
(`Mcp:LegacyTools`, `Orders:LegacySubmitDefaultMode`, `Convergence:BestDraft`, `Convergence:WriterBlockingOnly`,
`Convergence:StopWithoutProgress`, `Learning:*`, `Knowledge:*`, `Embeddings:*`, `Finalizer:*`) gibt es nicht mehr (D-091), ebenso
wenig `Orders:CarefulOutline` und `Orders:CarefulOutlineOverrides` (zweiter Zusatz zu D-087).

### Wie ein Text entsteht: Aufstellungen und Modelle

Es gibt zwei Aufstellungen, nur im Code definiert: `reviewed` (ausgeliefert: Berater, Schreiber, mehrere Prüfungen,
Überarbeitungen, Abschluss-Lektorat; D-093) und `direct` (Schreiber, Prüfungen ohne Modell, Faktenprüfung, höchstens eine
Korrektur; solange `Review:Mode` `Off` ist). Das Abschluss-Lektorat läuft immer auf Kimi K3.1 Pro über OpenRouter. Das Modell
jeder anderen Rolle kommt beim Start eines Laufs aus der Modellmatrix und dem
Live-Modellkatalog (D-066): Claude läuft über `claude-cli`, OpenAI über `codex-cli`. Jeder Lauf speichert einen **Snapshot** seiner
Aufstellung und seiner Modelle. Administratoren verwalten die Anbieter unter `/crew/providers`; im Menü „Workshop“, das nur die
Administration sieht, solange `Ui:WorkshopForAdminsOnly` an ist (ausgeliefert), stehen „Runs“ und „Providers“. Teams,
Profil-Editoren und die ältere Prüfschleife wurden in Stufe 8d entfernt (D-091); die Daten aus dieser Zeit sind mit dem
Aufräumen der Datenbank weg (D-092).

---

## Production-Deployment

**Was du brauchst:**

- einen Server mit Docker und Docker Compose,
- ein laufendes Traefik (v3) im gemeinsamen Docker-Netz `proxy` (einmal mit `docker network create proxy` anlegen), mit dem
  HTTPS-Einstiegspunkt `websecure`, dem Zertifikats-Resolver `le` und einer Middleware `chain@file` (zum Beispiel
  Sicherheits-Header); bei anderen Namen die Labels des Dienstes `web` in `docker-compose.yml` anpassen,
- eine Domain, deren DNS auf den Server zeigt,
- Konten für **Claude Code** und **OpenAI Codex**. Atelier schreibt und prüft über das mitgelieferte Gateway `cli-proxy`, das
  diese beiden Kommandozeilen-Werkzeuge mit deinen Konten ausführt; die Standard-Aufstellung schreibt mit Claude und prüft die
  Fakten mit einem OpenAI-Modell, deshalb beide anmelden. Ein OpenRouter-Schlüssel allein reicht nicht, um einen Text zu
  schreiben,
- ein **OpenRouter**-Konto mit Guthaben und einen API-Schlüssel für das Abschluss-Lektorat jedes Textes
  (`LLM_OPENROUTER_API_KEY`); ohne ihn werden Texte ohne diesen letzten Schritt geliefert, und das Ergebnis sagt es. Stell im
  OpenRouter-Konto oder in einer Guardrail für diese Modellgruppe „ZDR only“ ein
  ([Admin-Leitfaden](docs/14-admin-guide_de.md#das-abschluss-lektorat-openrouter)),
- das .NET-10-SDK für den Passwort-Hash (einmalig; auch auf einem anderen Rechner).

### Erste Einrichtung

**1. Code holen und Secrets generieren:**

```bash
git clone https://github.com/chr0mcom/geef-atelier
cd geef-atelier

# BCrypt-Hash für das UI-Passwort (work factor 11)
dotnet run --project tools/HashPassword -- "DeinPasswort"

# MCP-Token (64 Hex-Zeichen)
openssl rand -hex 32

# Gemeinsames Geheimnis von Web-App und KI-Gateway (ein zweiter, eigener Wert)
openssl rand -hex 32

# Postgres-Passwort
openssl rand -base64 24
```

**2. `.env`-Datei anlegen** (`cp .env.example .env`; niemals in Git committen — ist gitignored):

```env
POSTGRES_DB=geef_atelier
POSTGRES_USER=geef_atelier
POSTGRES_PASSWORD=<generiertes-passwort>

ATELIER_USER=<admin-username>
# die einfachen Anführungszeichen behalten: sonst liest Docker Compose jedes "$" als Variable, und die Anmeldung scheitert
ATELIER_PASSWORD_HASH='<bcrypt-hash>'
ATELIER_MCP_TOKEN=<hex-token>
# ein Wert für Web-App und KI-Gateway: damit holt das Gateway die Einstellungen der CLI-Anbieter (openssl rand -hex 32).
# Bleibt er leer, lehnt die Web-App diesen Abruf ab; die eingebauten CLI-Anbieter laufen weiter, eigene brauchen den Wert
ATELIER_INTERNAL_API_TOKEN=<zweiter-hex-token>
# zugleich die öffentliche Adresse der Installation (OAuth- und Upload-Links: https://<your-domain>)
ATELIER_DOMAIN=<your-domain>

# Schlüssel für OpenRouter, nötig für das Abschluss-Lektorat jedes Textes; siehe .env.example und Admin-Leitfaden
LLM_OPENROUTER_API_KEY=

# Tavily Web Search (https://tavily.com) — für das Nachschlagen im Web (Research:Mode, ausgeliefert On).
# Ohne Schlüssel die Recherche mit Research__Mode=Off unter services.web.environment in
# docker-compose.override.yml ausschalten (diese .env-Datei allein erreicht den Webdienst nicht)
TAVILY_API_KEY=
```

Das Gateway ist auch für andere Container im Netz `proxy` erreichbar (und auf `127.0.0.1:8090` des Servers). Sollen diese deine
Konten nicht nutzen dürfen, in `.env` `CLI_PROXY_API_KEY=<zufall>` setzen: Dann verlangt das Gateway diesen Schlüssel, und die
Web-App sendet ihn.

**3. Stack starten:**

```bash
docker network create proxy   # einmal; „already exists“ ist in Ordnung
docker compose up -d --build
```

Die Datenbank wird beim ersten Start aufgebaut. Health-Check: `https://<your-domain>/health`.

**4. KI-Werkzeuge anmelden** (einmal; die Anmeldungen bleiben in einem Volume):

```bash
docker compose exec -e HOME=/auth/claude cli-proxy claude auth login
docker compose exec cli-proxy codex login --device-auth
```

Einzelheiten, ein zweites Claude-Konto und Prüfungen: [cli-proxy/README_de.md](cli-proxy/README_de.md#setup-production). Danach
in der Web-App anmelden und einen kurzen ersten Auftrag stellen.

### Neustart / Update

```bash
git pull
docker compose build --no-cache cli-proxy web
docker compose up -d cli-proxy   # zuerst das Gateway ...
docker compose up -d web         # ... dann die Web-App
docker compose logs -f web
```

Vor einem Update eine Datenbank-Sicherung ziehen. Für eine Installation von vor der Baseline-Migration (D-092) gibt es **kein
automatisches Upgrade**: Die App startet auf einer solchen Datenbank nicht und ändert nichts (siehe
[Leitfaden für die Administration](docs/14-admin-guide_de.md#datenbank)).

### Wichtige URLs

| URL | Beschreibung |
|-----|--------------|
| `https://<your-domain>/` | Web-UI (Cookie-Auth) |
| `https://<your-domain>/how-it-works` | Öffentliche Erklärseite; folgt den aktuellen Schaltern |
| `https://<your-domain>/health` | Health-Check |
| `https://<your-domain>/mcp` | MCP-Endpunkt (Bearer / OAuth 2.1) |
| `https://<your-domain>/start`, `/work` | Neuer Auftrag und „My work“ |
| `https://<your-domain>/crew/providers` | Anbieter (nur Admin) |
| `https://<your-domain>/admin/users` | Benutzerverwaltung (nur Admin) |
| `https://<your-domain>/admin/oauth-clients` | OAuth-Clients (eintragen kann jede angemeldete Person, löschen nur die Administration) |
| `https://<your-domain>/.well-known/oauth-authorization-server` | OAuth Server Metadata |

---

## Backup & Restore

Der `postgres-backup`-Container erstellt automatisch tägliche Backups.

- **Zeitplan:** täglich 03:00 UTC
- **Retention:** 7 Tages-, 4 Wochen-, 6 Monats-Snapshots
- **Speicherort:** Docker-Volume `geef-atelier_geef-atelier-backups` (Compose setzt den Projektnamen `geef-atelier` vor jeden
  Volume-Namen aus `docker-compose.yml`; `docker volume ls` zeigt die vollen Namen)
- **Format:** `.sql.gz` (gzip-komprimiertes pg_dump)

```bash
# Backup manuell auslösen
docker compose exec postgres-backup /backup.sh

# Backups inspizieren
docker compose exec postgres-backup ls -lh /backups/last/

# Backup aus Volume kopieren
docker cp geef-atelier-postgres-backup:/backups/last/<datei>.sql.gz ./
```

### Restore

```bash
# im Wurzelverzeichnis des Repositorys; das Skript hält die Web-App selbst an und startet sie wieder
./scripts/restore-backup.sh <pfad-zur-backup-datei.sql.gz>
curl https://<your-domain>/health
```

> **Hinweis:** `scripts/restore-backup.sh` **ersetzt** alle Daten der Datenbank. Es arbeitet in einer Transaktion: Lässt sich
> der Dump nicht vollständig einspielen, ändert sich nichts, und die Web-App bleibt angehalten (`docker compose start web` holt
> sie zurück). Vorher eine aktuelle Sicherung ziehen. Der Dump enthält weder die hochgeladenen Originaldateien (Volume
> `geef-atelier_geef-atelier-sources`) noch die Anmeldungen der KI-Werkzeuge (`geef-atelier_geef-atelier-cli-auth`) oder die Schlüssel der
> Anmelde-Cookies (`geef-atelier_geef-atelier-dpkeys`); diese getrennt sichern.

---

## Projektstruktur

```
src/
  Geef.Atelier.Core/           Domain-Entities, Interfaces — keine externen Abhängigkeiten
  Geef.Atelier.Application/    Aufträge, Klärung, Läufe, Konten, Anbieter (Dienste und Regeln)
  Geef.Atelier.Infrastructure/ EF Core, Npgsql, LLM-Clients, Dateien, Recherche, die Pipelines (Geef.Sdk)
  Geef.Atelier.Web/            Blazor Server, Hintergrunddienste, Endpoints, Host des MCP-Servers
  Geef.Atelier.Mcp/            MCP-Tool-Definitionen (Class Library)
tests/
  Geef.Atelier.Tests/          xUnit + Testcontainers + bUnit + Playwright
tools/
  HashPassword/                BCrypt-Hash-Generator CLI
  Eval/, IntakeEval/, FactCheckEval/, ResearchEval/   Messwerkzeuge
docs/                          Leitfäden, Nachschlagedokumente, Entscheidungslog
```

Wie die Teile zusammenarbeiten: [Leitfaden für Entwicklung und Betrieb](docs/15-developer-guide_de.md).

## Stack

- .NET 10 / Blazor Server / Minimal API
- PostgreSQL 16 über `Npgsql.EntityFrameworkCore.PostgreSQL`; eine Baseline-Migration baut das Schema auf (D-092). Die
  Compose-Dateien nutzen ein `pgvector`-Postgres-Image, das Schema braucht aber keine Erweiterung
- [Geef.Sdk 1.5.0](https://www.nuget.org/packages/Geef.Sdk/)
- Docker / Traefik

---

## Geschichte des Aufbaus (historisch)

Die Liste hält fest, wie das Projekt gewachsen ist. Sie bleibt zur Nachvollziehbarkeit stehen; den aktuellen Stand beschreiben die Abschnitte oben und die Leitfäden.

**Schritt 1 ✅** Solution-Struktur, Postgres-Persistence, Health-Check, Docker-Compose.

**Schritt 2 ✅** In-memory Geef-Pipeline mit Stub-Providern — kein LLM, kein DB-Zugriff. Convergence-Loop, EventSink, alle vier Provider-Verträge implementiert und mit xUnit-Tests abgedeckt.

**Schritt 3 ✅** Echte Anthropic-API-Aufrufe — `IAnthropicClient`, `LlmExecutionStep`, zwei `LlmReviewer` (Tool Use). Polly-Resilience.

**Schritt 4 ✅** Postgres-Persistierung — `PostgresEventSink` schreibt jeden Pipeline-Run mit Iterationen, Findings, Token-Verbrauch und Event-Log in die DB.

**Schritt 5 ✅** BackgroundService-Orchestrierung — `RunOrchestratorService` pollt für Pending-Runs, setzt atomaren Claim, führt die Geef-Pipeline concurrent aus, recovert crashed Runs beim Start.

**Schritt 6 ✅** Application-Service-Layer — `IRunService` (Submit/Get/List/Cancel), `IRunRepository`, Cancellation-Watcher.

**Schritt 7 ✅** Blazor-UI — drei Pages (`/new`, `/runs`, `/runs/{id}`), SignalR-Hub mit Live-Status, 9 UI-Komponenten, bUnit- und Playwright-Tests (`/new` und der SignalR-Hub in Stufe 8d entfernt, D-091).

**Schritt 8 ✅** Cookie-Auth — Single-User-Login, `[Authorize]` auf Pages, Login/Logout, `TestAuthenticationHandler` für E2E-Tests.

**Schritt 9+ ✅** Crew-System, Advisor-Pässe, Template Studio (mit vollständigem Edit-Flow, D-043; in Stufe 8c entfernt, D-089), Domain-Templates, Grounding-Provider-CRUD, Vector-Store-RAG, PDF-Support, Cost-Tracking (Crew-System, Advisor, Domain-Templates, Grounding-Profile und Vektorspeicher in Stufe 8d entfernt, D-091; zwei Berater als feste Rollen kamen mit Version 2.1 zurück, D-093).

**MCP-OAuth ✅** Self-hosted OAuth 2.1 Authorization Server (RFC 8414/7591/7636/7009/8252) — Authorization-Code-Flow mit Pflicht-PKCE/S256, Opaque Tokens, Refresh-Rotation, Reuse-Detection.

**Multi-User ✅** DB-basierte Benutzerverwaltung mit BCrypt, Admin-UI unter `/admin/users`, Startup-Seeding des Admin-Accounts aus Env-Vars.

**Run-User-Isolation ✅** Jeder Nutzer sieht nur seine eigenen Runs; Admin-Override per expliziten Umschaltern. MCP-Runs werden dem autorisierenden OAuth-Nutzer zugeordnet, Claude-Code-CLI-Runs (statisches Token) dem Admin (D-042).

**Finalizer-Pipeline ✅** 5. Profil-Typ — FinalizerProfile mit vier Typen (FileExport, MetadataEnrich, ExternalSink, Transform; ExternalSink in Stufe 8c entfernt, D-089). 17 System-Profile. RunArtifact-Entity (File mit Download, Url, Status). Download-Endpunkt mit Owner-Check. FinalizerPicker + RunFinalizersOnMaxAttempts im CrewTemplateEditor. RunDetail-Artefakt-Tabelle. Studio-Integration. 2 neue MCP-Tools (D-044, 19. Mai 2026). Die ganze Abschluss-Pipeline, die Run-Artefakte und ihr Download-Endpunkt wurden in Stufe 8d entfernt, D-091.

**Run-Resume ✅** Einen fehlgeschlagenen oder abgebrochenen Run dort fortsetzen, wo er aufgehört hat — Seed-Modus (weiter mit letztem Draft) oder Clean-Modus (neuer Start mit gleichem Briefing). „Fortsetzen"-Button in RunDetail, ResumeRunDialog mit MaxIterations-Override. ParentRunId-Link in RunDetail (PR #18, 19. Mai 2026). Seit Stufe 8d (D-091) lassen sich nur Läufe des Standardwegs fortsetzen.

**Grounding-Refinement ✅** Optionaler KI-Filter-Pass nach jedem Grounding-Provider-Fetch — Filter-Modus (pro Quelle keep/drop mit Begründung) und Synthesize-Modus (alle Quellen zu einem kohärenten Text mit `[n]`-Zitaten zusammenfassen). Pro Provider via `LlmBinding` konfigurierbar (D-049/D-050, PR #22, 20. Mai 2026; in Stufe 8d entfernt, D-091).

**Grounding-Typen ✅** Drei neue Grounding-Provider-Typen neben den bestehenden `tavily` und `vector-store`: `static-context` (kuratierter Fixtext — Style-Guides, Glossare, Markenstimme), `url-fetch` (gezieltes URL-Fetching mit SSRF-Guard, der alle privaten/Cloud-Metadata-IPs blockiert) und `news-search` (Tavily-Newssuche mit Datumsfilter). Neues System-Profil `tavily-news` (`news-search` und `tavily-news` in Stufe 8c entfernt, D-089). Dashboard-Cost-Aggregation umfasst jetzt auch Grounding-Refiner-Kosten (D-051, PR #23, 20. Mai 2026). Alle Grounding-Provider-Typen und das Dashboard wurden in Stufe 8d entfernt, D-091.

**Tool-System ✅** Zentraler `ToolDefinition`-Katalog + agentic Tool-Use (Pull, `IToolUseRunner`) für Executor/Reviewer/Advisor, Grounding auf dieselben Tools neu aufgebaut (Push), Provider-Capability-Detection, `/tools`-CRUD + `ToolPicker`, `ToolInvocationsBlock`-Audit, Auto-Crew-Tool-Binding und ein MCP-Client (`/mcp-servers` Discovery/Import; in Stufe 8c entfernt, D-089). Das ganze Tool-System wurde in Stufe 8d entfernt, D-091; siehe [docs/10-tool-system_de.md](docs/10-tool-system_de.md) (D-060).

**Spezialisierungs-Packs ✅** Generische Akteure (Rollen-Prompt + `{specialization}`-Slot) + wiederverwendbare gescopte `SpecializationPack`s, pro Crew gebunden. Effektiver Prompt zur Snapshot-Bauzeit komponiert (CrewSnapshot v3 + Provenienz), in der Audit-UI sichtbar. Die sechs domänen-spezialisierten System-Reviewer wurden zu zwei generischen Rollen + sechs DomainScoped-Packs. `/packs`-CRUD, Scope-Durchsetzung, Composer-Integration (`pack_names`/`packs` + Pack-Katalog-Grounding), Lebenszyklus (Cascade-Delete, Promote/Demote/Clone mit LLM-Generalitäts-Review, Auto-GC). All das wurde in Stufe 8d entfernt, D-091; siehe [docs/11-specialization-packs_de.md](docs/11-specialization-packs_de.md) (D-061).

**Modellmatrix ✅** Modellwahl nach Rolle (`ModelSlot`) und Crew-Gebiet aus einer recherchierten `ModelMatrix`; Claude/OpenAI nur über den Abo-cli-proxy; Zuweisung beim Snapshot-Bau mit Live-Verfügbarkeit, Executor-Ausschluss, Reviewern aus anderer Familie, Reviewer-Ring und Bezahlt-Deckel; der Composer wählt `model_slot`; Migration Step46 hat alle bestehenden eigenen Profile neu klassifiziert; Codex-Katalog des cli-proxy aus `models_cache.json` (D-066, 2026-11-22). Modellmatrix und Modellkatalog bleiben; Composer und eigene Profile wurden in Stufe 8d entfernt (D-091).

> **⬆ Hier endet Version 1.** Alles darüber beschreibt, wie Version 1 entstanden ist, die Version mit den einstellbaren Crews. Ihr
> letzter Stand ist als **[Tag `v1.0.0`](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0)** erhalten (ursprünglicher Commit
> [`ad732037`](https://github.com/chr0mcom/geef-atelier/tree/ad732037f49b044ecfc44ad92774d3ada55117c6), 23. November 2026).
>
> **⬇ Hier beginnt Version 2.** Die folgenden Einträge sind der Umbau; [was sich geändert hat](docs/16-version-2_de.md).

**Etappe 1: Aufträge und Direktweg ✅** Der Auftrag ist die Einheit, die die Person sieht (`/start`, `/work`, `/orders/{id}`); Dateien werden einzeln mit Quittung hochgeladen und als Quellen gehalten; der Direktweg schreibt mit den Dateien im Volltext (ab 150.000 Zeichen mit Karte, ab 600.000 mit Seitenauswahl), prüft das Ergebnis ohne Modell und korrigiert einmal; MCP-Werkzeuge `submit_order`, `get_order_status`, `get_order_result`; Migration Step48 verknüpft bestehende Läufe mit Aufträgen (D-069, D-070, 2026-11-24).

**Etappen 2–6 ✅, Umbau abgeschlossen (D-077)** Rückfragen vor dem Lauf (D-071/D-072), ehrliches Schreiben mit Prüfungen (D-073), Recherche (D-074, nach Messung R3′ eingeschaltet), Ändern eines Ergebnisses (D-075, mit D-078 eingeschaltet) und der vollständige MCP-Auftragsvertrag, Dateien über ein Upload-Ticket (D-076). Etappe 8a: Die Werkstatt-Einstiege sehen nur Admins (`Ui:WorkshopForAdminsOnly`). Nicht gebaut, jeweils mit Auslöser: Etappe 1b (entschärfte Schleife und erster Rückbau), Etappe 7 (Gedächtnis), der Rückbau aus Etappe 8 und Etappe 9 (D-077; der Rückbau folgte als Stufen 8c und 8d, unten).

**Fertigstellen und Einschalten (D-078 bis D-088, D-090) ✅** Ändern eines Ergebnisses für alle eingeschaltet, ohne „Longer“
(D-078); ungewollte Websuchen gestoppt (D-079); die Seite „How it works“ und Leitfäden je Zielgruppe (D-080); Überspringen einer
Frage legt nie fest (D-081); eine automatische Zahlenkorrektur gebaut und nicht ausgeliefert (D-082); „Tell Atelier once“ (D-083);
neue Startseite (D-084); Schutzschalter für die alte Schleife, später mit ihr entfernt (D-085); MCP-Hinweise unter der
Kürzungsgrenze und MCP-SDK 2.4.0 (D-086); ein gründlicherer Weg, gemessen und wieder entfernt (D-087); MCP-Skill und Rückfragen als
Formular (D-088); das Gateway kann auf dasselbe Modell beschränkt ausweichen (D-090). Die Recherche wurde nach ihrer Messung für
alle eingeschaltet (Zusatz zu D-074).

**Rückbau, Schnitt 1 (Stufe 8c, D-089) ✅** Entfernt, was niemand nutzte: Template Studio (seine zwei MCP-Werkzeuge bleiben als Stummel, die `submit_order` nennen), der MCP-Client mit `/mcp-servers` und dem Werkzeugtyp `mcp-tool`, die Grounding-Typen `rest-api`, `academic-search` und `news-search`, der Abschluss `ExternalSink`, der Editor für HTTP-Provider sowie die toten Felder `MaxQueriesPerRun` und `AdvisorRetryAttempted`. Keine Tabelle, Spalte oder Zeile wurde gelöscht; ältere Snapshots bleiben lesbar, Läufe überspringen entfernte Teile mit einer Warnung.

**Rückbau, Schlussschnitt (Stufe 8d, D-091) ✅** Entfernt wurden die ältere Arbeitsweise und alles, was nur sie nutzte: Composer
und Auto-Crew, das Tool-System, die Lernschleife, die Vektor-Wissensbasis mit Embeddings, die alten Grounding-Quellen,
Abschlussschritte und Run-Artefakte, Advisor, Spezialisierungs-Packs, die ältere Prüfschleife mit ihren Vorlagen und
Schutzschaltern, die Werkstatt mit ihren Editoren und dem Dashboard, der Live-Hub des Dashboards, das Formular `/new` und die
älteren MCP-Werkzeuge (fünf bleiben für eine Version als Stummel). Der Standardweg bleibt; „Extra careful“ wurde nach seiner
Messung ebenfalls entfernt (zweiter Zusatz zu D-087). Keine Tabelle oder Spalte wurde gelöscht: Alte Aufträge und Läufe bleiben lesbar, und ein Lauf mit einer
entfernten Aufstellung scheitert mit einem klaren Satz, statt zu laufen. Die früheren Einträge oben beschreiben, was zu ihrer Zeit
gebaut wurde. *Hinweis vom 2026-11-28: Berater und Prüfrunden blieben nicht entfernt. Version 2.1 (D-093, unten) hat beide in
einem neuen Entwurf zurückgebracht; alles andere in dieser Liste bleibt entfernt.*

**Datenbank aufgeräumt (D-092) ✅** Eine Baseline-Migration ersetzt alle früheren; die Tabellen, Spalten und die Erweiterung
`vector` der entfernten Teile, die alten Testaufträge und der Code, der nur Altdaten las, sind weg. Auf einer nicht umgestellten
Datenbank startet die Anwendung nicht. Die früheren Einträge oben beschreiben den Stand zu ihrer Zeit.

> **⬆ Hier endet Version 2.0** ([Tag `v2.0.0`](https://github.com/chr0mcom/geef-atelier/tree/v2.0.0)): ein Schreibweg mit einer
> Prüfung und höchstens einer Korrektur.
>
> **⬇ Hier beginnt Version 2.1.** [Was sich geändert hat](docs/17-version-2-1_de.md).

**Prüfrunden und Abschluss-Lektorat (Version 2.1, D-093) ✅** Echte Prüfrunden mit Beratern sind wieder der Standardweg, in einem
neuen Entwurf: Ein Planungsberater hält fest, was der Text erfüllen muss, vier getrennte Prüfungen lesen jeden Entwurf, ein
Redaktionsberater plant die Änderungen, dieselben Prüfungen prüfen erneut, und ein neuer Entwurf ersetzt den besten nur nach
Beleg (höchstens vier Entwürfe, mit Grenzen für Modellaufrufe und Zeit). Jeder Text endet mit einem Abschluss-Lektorat durch
Kimi K3.1 Pro über OpenRouter, das Regeln im Code und ein Modell mit dem geprüften Text vergleichen. Der Direktweg aus Version
2.0 bleibt als Rückweg (`Review:Mode = Off`). Eine additive Datenbank-Migration; nichts wird zurückgesetzt. Ein kleiner
Blindvergleich fiel gemischt aus und zeigt keine allgemeine Verbesserung; die geplante Abnahmemessung steht aus.

Vollständiger Scope: [docs/01-vision-and-scope_de.md](docs/01-vision-and-scope_de.md)
