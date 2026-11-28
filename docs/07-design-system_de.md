# 07 — Design-System

*[English](07-design-system.md) · **Deutsch***

*Letzte Aktualisierung: 2026-11-28 (D-093: Bausteine der Prüfrunden; davor 2026-11-27: D-091: mit dem Rückbau entfallene Teile gestrichen, Namen entfernter Aufstellungen; davor 2026-05-17, Mock-Stub-Status auf damaligen Stand gebracht; Tokens/Themes/Typografie unverändert seit PS-3-Design-Translation)*

Das Atelier-Design-System ist aus einem HTML-Mockup in die Blazor-Server-App übertragen worden (PS-3); das Mockup gehört nicht mehr zum Repository. Dieser Leitfaden beschreibt Tokens, Themes, Typografie, Komponenten-Inventar und Mock-Stubs für zukünftige Entwicklung.

## Theme-System

### Paletten

Drei CSS-Paletten via `html.palette-{name}`-Klasse:

| Name | Klasse | Charakter |
|------|--------|-----------|
| Vellum | `palette-vellum` | Hell, Pergament-Töne — **Production-Default** |
| Noir | `palette-noir` | Dunkel, Tinte auf Papier |
| Petrol | `palette-petrol` | Kühles Teal-Dunkelblau |

**Default:** `palette-vellum` (gesetzt via `App.razor` aus Cookie `Atelier.Theme`; ohne Cookie default Vellum).

### Theme-Cookie

| Eigenschaft | Wert |
|------------|------|
| Name | `Atelier.Theme` |
| Werte | `vellum`, `noir`, `petrol` |
| MaxAge | 365 Tage |
| HttpOnly | `false` (JS-Interop liest/setzt) |
| SameSite | Strict |
| Secure | Nur in Production |
| Logout | Löscht Cookie NICHT |

### Theme-Wechsel-Mechanik

Primär: `window.atelier.setTheme(name)` (JS-Interop) — wechselt sofort ohne Page-Reload, setzt Cookie.

Fallback: `POST /settings/theme` (Form-POST) — für No-JS-Szenarios, Redirect zum Referer.

### Server-seitiges Rendering

`App.razor` liest `Atelier.Theme`-Cookie via `IHttpContextAccessor` und rendert `<html class="palette-@Theme">` server-seitig — kein Flash-of-Wrong-Theme.

## Typografie

Drei selbst-gehostete Variable-Fonts in `wwwroot/fonts/` (OFL-lizenziert):

| Familie | CSS-Variable | Verwendung | Gewichts-Range |
|---------|-------------|-----------|---------------|
| Newsreader | `var(--font-display)` | Überschriften, Manuscript | 200–800 |
| Geist | `var(--font-ui)` | UI-Text, Labels | 100–900 |
| JetBrains Mono | `var(--font-mono)` | Code, IDs, Mono-Tags | 100–800 |

Keine externen Font-Requests — DSGVO-konform.

## Severity-Mapping

Aus D-025 (PS-2) übernommen; UI-Darstellung in PS-3 implementiert:

| Atelier-Enum | CSS-Klasse | Shape-Mark |
|-------------|-----------|-----------|
| Critical | `severity critical` | Dreieck |
| Major | `severity major` | Raute |
| Minor | `severity minor` | Kreis |
| Info | `severity info` | Querbalken |

## Status-Badge

| RunStatus | CSS-Klasse | Glyph-Shape | data-status |
|-----------|-----------|------------|------------|
| Pending | `status pending` | Ring (border) | `Pending` |
| Running | `status running` | Puls-Animation | `Running` |
| Completed | `status completed` | Häkchen | `Completed` |
| Failed | `status failed` | X | `Failed` |
| Aborted | `status aborted` | Diagonal | `Aborted` |

## Reviewer-Display-Mapping

Code-Klassen bleiben unverändert (keine Breaking Changes in Persistenz/Schema):

| Code-Name | UI-Anzeige |
|-----------|-----------|
| `deterministic-checks` | `Automatic checks` |
| `source-fact-check` | `Fact check` |
| Alle anderen | Unverändert (Fallback) |

Eine Aufstellung ohne Anzeigenamen zeigt ihren gespeicherten Namen (`GetTemplateDisplay`).

Implementierung: `Geef.Atelier.Web.Display.ReviewerDisplay.ToDisplay(name)`.

## Komponenten-Inventar

### Neue Komponenten (PS-3)

| Datei | Beschreibung |
|-------|-------------|
| `Brand.razor` | Crest + Wordmark (geef.atelier) |
| `ThemeSwitcher.razor` | Drei Theme-Buttons mit data-testid |
| `GlobalPulse.razor` | Laufende-Runs-Anzeige (Stub) |
| `ReconnectBanner.razor` | Blazor-Error-UI mit Reconnect-Text |
| `RunRow.razor` | Grid-Zeile in der Runs-Liste |
| `FilterPill.razor` | Status-Filter-Button mit Count |
| `ProgressPip.razor` | Iterations-Fortschritts-Pip |
| `Manuscript.razor` | Finales Manuskript mit Copy-Button |
| `Icons/Icon*.razor` | Hairline SVG-Icons |

### Aktualisierte Komponenten

| Datei | Änderung |
|-------|---------|
| `StatusBadge.razor` | Shape-Glyph, data-status Attribut |
| `SeverityBadge.razor` | Shape-Mark via Clip-Path |
| `IterationPanel.razor` | Collapse, Severity-Pills, Evolution-Footer |
| `FindingItem.razor` | ReviewerDisplay-Mapping, Resolved-Badge |
| `MainLayout.razor` | Sticky Nav, kein Sidebar |
| `NavMenu.razor` | Flat Links, kein Bootstrap |
| `UserMenu.razor` | Dropdown mit ThemeSwitcher |

### Bausteine der Prüfrunden (D-093)

| Datei | Beschreibung |
|-------|-------------|
| `UI/Orders/OrderReviewDetails.razor` | In „What was checked“: der Plan (Rat aufklappbar), jede Runde mit jeder Prüfung und ihrem Zustand, der Auftrag an den Schreiber, der Vergleich mit der Vorfassung, offene, ungelöste und nicht befolgte Punkte und das Abschluss-Lektorat |
| `UI/Orders/FinalEditCatchUp.razor` | Knopf, um nur das fehlende Abschluss-Lektorat nachzuholen, auf der Auftragsseite (nur Eigentümer) und der Lauf-Seite |

## Mock-Stubs (.coming-soon)

Bei der PS-3-Design-Translation waren mehrere UI-Elemente noch nicht angebunden. Übrig ist: Der Export-Knopf des Textblocks auf
der technischen Lauf-Seite (`Manuscript.razor`) ist weiterhin abgeschaltet; den Text eines Auftrags lädt man auf der Auftragsseite
als Word, PDF oder Markdown herunter (D-070). Die übrigen Stubs von damals wurden umgesetzt (Kostenanzeige, Konten, verbundene
Clients) oder sind mit ihren Seiten entfallen (D-091). Die öffentlichen Seiten `/pricing`, `/status` und `/changelog` zeigen die
Komponente `ComingSoon`.

## CSS-Architektur

- **Globales Stylesheet:** `wwwroot/atelier.css` — umfangreiches globales Stylesheet (CSS Custom Properties, drei Paletten, alle Komponenten-Basics); wächst mit neuen Features mit
- **Scoped CSS:** `.razor.css` pro Komponente für Layout-Overrides
- **Bootstrap:** vollständig entfernt in PS-3
- **Kein Inline-Styling** in Komponenten (außer minimal in Pages)

## Landing-Page (D-053, überarbeitet mit D-084)

**Route:** `/` — `Landing.razor`, `[AllowAnonymous]`, Static SSR (kein `@rendermode`), `LandingLayout.razor`. Sie liest dieselben
Einstellungen wie „How it works“ über `HowItWorksFeatures` (`FeaturesFor(viewer)`) und reicht das Ergebnis an die Abschnitte weiter:
Rückfragen, Ändern, Webrecherche und Faktenprüfung werden nur beschrieben, wenn sie für die betrachtende Person an sind, und jede
Zahl stammt aus den Einstellungen.

**Abschnitte (Reihenfolge):** `LandingNav` (angemeldet: My work / Write something), `LandingHero`, `LandingExample` (erfundenes
Beispiel als Korrekturbogen mit Randnotizen, gebaut aus den festen Sätzen von `OrderCheckLines` und den Einleitungen von
`HowItWorks`), `LandingSteps` (vier oder fünf Schritte des Standardwegs, „one more try, at most“),
`LandingCapabilities` (sechs Punkte und „What Atelier does not do“), `LandingAudiences` (#for-whom), `LandingPrivacy`,
`LandingFilm` (Video unverändert, bis ein neues vorliegt; der Begleittext sagt, dass es eine frühere Version zeigt), `LandingClosing`,
`LandingFooter`. Inline-SVGs in `LandingIllustrations.razor` über `Name`.

**CSS:** `wwwroot/atelier-landing.css`, nur Tokens der drei Paletten. Präfixe: `lp-*`, `ex-*`/`proof-*` (Beispiel), `lp-flow*`
(Schritte), `cap`, `aud`. Neben Presse und Film nur eine orchestrierte Bewegung (die Schritte).

**JS:** `wwwroot/js/landing.js` — reines IIFE. Schritte: ein Durchlauf über `.lp-flow-step` (`is-active`/`has-passed`), der Bogen
`.lp-flow-retry` erscheint, solange der Prüfschritt aktiv ist. `prefers-reduced-motion` markiert alle Schritte sofort.
Scroll-Einblendung nur noch für den Film.

**Tests:** `Web/HowItWorks/LandingWordsTests` (Wörter, Namen, Versprechen), `LandingSwitchesTests` (Schalterzustände, Zahlen,
Überschriftenfolge), `LandingLinksTests` (jeder Link löst auf), `Web/E2E/LandingFlowTests` (hell/dunkel × Desktop/Telefon: kein
seitliches Scrollen, kein Layoutsprung, Kontrast jedes Textes, Tastatur, Schritte).

**Stub-Seiten:** `Components/Pages/Public/` — `[AllowAnonymous]`-Static-SSR-Seiten mit `LandingLayout`: `/pricing`, `/docs`,
`/self-host`, `/status`, `/changelog`, `/contact`, `/imprint`, `/privacy`, `/terms`.

**Asset-Einbindung:** `App.razor` bindet `atelier-landing.css` für die öffentlichen Seiten und `js/landing.js` nur für `Path == "/"` ein.
