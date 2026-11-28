# Geef.Atelier — Projektdokumentation

*[English](README.md) · **Deutsch***

Dies ist die laufend gepflegte Doku zum Projekt **Geef.Atelier**: Es macht aus einem kurzen Auftrag einen fertigen Text und sagt, was geprüft wurde, was noch offen ist und was angenommen wurde. Grundlage ist das [Geef SDK](https://github.com/chr0mcom/geef).

> **Version 2 ist ein großes Update, und Version 2.1 hat die Prüfrunden zurückgebracht.**
> [Was sich mit Version 2.1 geändert hat](17-version-2-1_de.md) (Prüfrunden, Berater, Abschluss-Lektorat) ·
> [was sich mit Version 2 geändert hat](16-version-2_de.md) (der Schritt von Version 1) ·
> [Version 1 mit Crews](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0)

**Neu hier?** Fang mit dem Leitfaden für deine Rolle an:

| Leitfaden | Für |
|---|---|
| [12-user-guide_de.md](12-user-guide_de.md) | Alle, die im Browser mit Atelier schreiben |
| [13-ai-assistant-guide_de.md](13-ai-assistant-guide_de.md) | Menschen, die Atelier aus einem KI-Assistenten nutzen (MCP) |
| [14-admin-guide_de.md](14-admin-guide_de.md) | Administration: Konten, Schalter, Anbieter |
| [15-developer-guide_de.md](15-developer-guide_de.md) | Entwicklung und Betrieb: Karte des Systems, Tests, Regeln |

Die laufende Anwendung erklärt sich außerdem auf der öffentlichen Seite `/how-it-works`, die den aktuellen Schaltern folgt.

Die Doku entsteht parallel zum Brainstorming und wird nach jeder Entscheidungsrunde aktualisiert. Wenn ein Thema noch nicht ausgearbeitet ist, steht das explizit im jeweiligen Dokument.

## Dokumentenstruktur

| Datei | Inhalt | Typ |
|---|---|---|
| [12-user-guide.md](12-user-guide_de.md) … [15-developer-guide.md](15-developer-guide_de.md) | Leitfäden je Zielgruppe (siehe oben) | Living |
| [17-version-2-1.md](17-version-2-1_de.md) | Was sich mit Version 2.1 geändert hat: die Rollen samt Beratern, eine Prüfrunde, die Annahme, das Abschluss-Lektorat mit seinen Schutzvorkehrungen, Kosten, was belegt ist, Umstieg von 2.0.0 | Living |
| [16-version-2.md](16-version-2_de.md) | Was sich mit Version 2.0 geändert hat (Major Update), Umstieg von Version 1, wo Version 1 liegt; beschreibt 2.0.0 und verweist auf 2.1, wo das abweicht | Historisch |
| [01-vision-and-scope.md](01-vision-and-scope_de.md) | Was ist das Projekt, was nicht, für wen, in welchem Umfeld | Living |
| [02-architecture.md](02-architecture_de.md) | Schichten, Komponenten, Datenfluss, DB-Schema; Schutzmechanismen am Lauf, Konfigurationsschalter, Ende-zu-Ende-Gerüst (D-067) | Living |
| [03-walking-skeleton-plan.md](03-walking-skeleton-plan_de.md) | Der ursprüngliche 10-Schritte-Bauplan (historisch; Skeleton abgeschlossen) | Historisch |
| [04-mcp-integration.md](04-mcp-integration_de.md) | MCP-Server: Tools, Auth (Bearer + OAuth 2.1), Transport | Living |
| [05-decisions-log.md](05-decisions-log_de.md) | Chronologisches, append-only Protokoll aller Architektur-Entscheidungen (D-001 ff.) | Historisch |
| [06-reviewer-calibration.md](06-reviewer-calibration_de.md) | Severity-Taxonomie und Convergence-Policy; die Teile zur alten Prüfschleife sind als historisch gekennzeichnet (in D-091 entfernt); Kalibrierung der heutigen Prüfrunden (D-093) | Living |
| [07-design-system.md](07-design-system_de.md) | Theme-System, Typografie, Komponenten-Inventar (Stand Design-Translation PS-3) | Living |
| [08-crew-system.md](08-crew-system_de.md) | Was vom Crew-System bleibt: die zwei Aufstellungen im Code (`reviewed` mit seinen Rollen, D-093, und `direct`), Crew-Snapshot, Modellmatrix; die entfernten Teile sind aufgeführt (D-091) | Living |
| [09-endpoint-reference.md](09-endpoint-reference_de.md) | Referenz aller extern erreichbaren HTTP-Endpunkte (MCP, OAuth, Web/Account) | Living |
| [10-tool-system.md](10-tool-system_de.md) | Kurzer Hinweis: Das Tool-System wurde in Stufe 8d entfernt (D-091); die Allowlist für Umgebungsvariablen gilt weiter | Hinweis |
| [11-specialization-packs.md](11-specialization-packs_de.md) | Kurzer Hinweis: Die Spezialisierungs-Packs wurden in Stufe 8d entfernt (D-091) | Hinweis |
| [ops/atelier-smoke.md](ops/atelier-smoke.md), [ops/atelier-watch.md](ops/atelier-watch.md) | Betrieb: Mini-Lauf nach dem Deploy, der auch Prüfrunden und Lektorat belegt; Wächter für hängende Läufe, wiederholte Ausfälle von Prüfungen und Lektorat und fehlendes OpenRouter-Guthaben (nur Deutsch) | Living |

Außerhalb dieses Ordners: [cli-proxy/README_de.md](../cli-proxy/README_de.md) (das KI-Gateway),
[design/brand-assets/README_de.md](design/brand-assets/README_de.md) (Logo-Dateien), die Messwerkzeuge
[tools/Eval](../tools/Eval/README.md), [tools/IntakeEval](../tools/IntakeEval/README.md),
[tools/FactCheckEval](../tools/FactCheckEval/README.md) und [tools/ResearchEval](../tools/ResearchEval/README.md) sowie der
Prompt des Abschluss-Lektorats,
[lektorat.de.md](../src/Geef.Atelier.Infrastructure/Pipeline/Review/Style/lektorat.de.md).

> **Interne Arbeitsverzeichnisse (nicht im öffentlichen Repository):**
> `docs/prompts/` (schritt-spezifische Bau-Prompts) und `docs/reports/` (persistente
> Abschlussberichte je Bau-Schritt) sind bewusst über `.gitignore` ausgeschlossen und
> existieren nur in der lokalen Arbeitskopie. Die historischen Dokumente nennen einige
> dieser Dateien (`reports/…`, `prompts/…`), damit erkennbar ist, woher eine Aussage
> stammt. Sie stehen als reiner Text da, nicht als Link, weil sie nicht zu diesem
> Repository gehören.

## Entwicklungs-Workflow

Änderungen entstehen in Phasen (Grounding, Execution, Evaluation, Finalize) mit unabhängigen Prüfungen; die Bau-Prompts und
Berichte dieses Ablaufs liegen in den oben genannten, nicht veröffentlichten Arbeitsordnern.

## Status

- **Phase:** Version 2.1. Atelier schreibt jeden Text auf einem Weg: dem Auftrag mit Prüfrunden, Beratern und Abschluss-Lektorat (D-093, [Version 2.1](17-version-2-1_de.md)); der Direktweg aus Version 2.0 (D-068 bis D-077) bleibt als Rückweg hinter `Review:Mode = Off`. Die Variante „Extra careful“ wurde nach ihrer Messung entfernt (zweiter Zusatz zu D-087). Das ältere Crew-System und alles, was nur es nutzte (Werkstatt, Tools, Lernen, Wissensbasis, Abschlussschritte, einstellbare Advisor, Packs), wurden in Stufe 8d entfernt (D-091).
- **Letzte Aktualisierung:** 2026-11-28
- **Aktueller Stand & nächste Schritte:** siehe [Projekt-README](../README_de.md) (Implementierungsstand) und [Decisions-Log](05-decisions-log_de.md) (chronologische Entscheidungshistorie, zuletzt D-093: Prüfrunden mit Beratern und ein Abschluss-Lektorat sind der Standardweg). Die Dokumente kennzeichnen, was entfernt wurde.

## Konventionen

- Dokumentation zweisprachig: die englische Datei (`X.md`) ist die führende Version, das deutsche Original bleibt als `X_de.md` erhalten; beide werden synchron gehalten
- Code, Code-Kommentare und XML-Doc-Comments auf Englisch (passend zum Geef SDK)
- Entscheidungen werden im Decisions-Log dokumentiert, bevor sie in andere Dokumente einfließen
- Living Document: keine Versionsnummern, stattdessen "Letzte Aktualisierung" pro Datei
