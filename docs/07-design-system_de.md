# 07 — Design-System

*[English](07-design-system.md) · **Deutsch***

*Letzte Aktualisierung: 2026-12-16 (D-099: Szenen der Startseite, Paletten als Bereich, Menü auf schmalen Bildschirmen; davor 2026-11-29: D-095: Tonaufnahmen und Filme gehören nicht ins Repository; davor am selben Tag: D-094: der neue Film unter dem Seitenkopf, sein Projekt und seine Dateien; davor 2026-11-28: D-093: Bausteine der Prüfrunden; davor 2026-11-27: D-091: mit dem Rückbau entfallene Teile gestrichen, Namen entfernter Aufstellungen; davor 2026-05-17, Mock-Stub-Status auf damaligen Stand gebracht; Tokens/Themes/Typografie unverändert seit PS-3-Design-Translation)*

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
| Secure | Der Endpunkt setzt es außerhalb von Development; das Skript setzt es bei HTTPS |
| Logout | Löscht Cookie NICHT |

### Theme-Wechsel-Mechanik

Primär: `window.atelier.setTheme(name)` (JS-Interop) — wechselt sofort ohne Page-Reload, setzt Cookie.

Fallback: `POST /settings/theme` (Form-POST, nur angemeldet) — für No-JS-Szenarios, Redirect zum Referer.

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
| `requirements-review` | `Your rules and the purpose` |
| `reader-review` | `A critical first reader` |
| `style-guard` | `Checks of the final edit` |
| `fidelity-review` | `Comparison with the checked text` |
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
| `UI/Orders/OrderReviewDetails.razor` | In „What was checked“ auf der Auftragsseite und unter derselben Überschrift auf der Lauf-Seite: der Plan (Rat aufklappbar), jede Runde mit jeder Prüfung und ihrem Zustand, der Auftrag an den Schreiber, der Vergleich mit der Vorfassung, offene, ungelöste und nicht befolgte Punkte und das Abschluss-Lektorat |
| `UI/Orders/FinalEditCatchUp.razor` | Knopf, um nur das fehlende Abschluss-Lektorat nachzuholen, auf der Auftragsseite und der Lauf-Seite (auf beiden nur für die Person, die den Text bestellt hat) |
| `Display/ReviewRunDisplay.cs` | Beschriftungen der Runden auf der technischen Lauf-Seite (`IterationPanel`, `FindingItem`): was jede Fassung war, ob sie verwendet wurde und was aus jedem Befund wurde |

## Mock-Stubs (.coming-soon)

Bei der PS-3-Design-Translation waren mehrere UI-Elemente noch nicht angebunden. Übrig ist: Die Anzeige laufender Läufe
(`GlobalPulse.razor`) ist weiterhin leer. Der Textblock der technischen Lauf-Seite (`Manuscript.razor`) kopiert nur den Text;
den Text eines Auftrags lädt man auf der Auftragsseite als Word, PDF oder Markdown herunter (D-070). Die übrigen Stubs von
damals wurden umgesetzt (Kostenanzeige, Konten, verbundene Clients) oder sind mit ihren Seiten entfallen (D-091). Die
öffentlichen Seiten `/pricing`, `/status` und `/changelog` zeigen die Komponente `ComingSoon`.

## CSS-Architektur

- **Globales Stylesheet:** `wwwroot/atelier.css` — umfangreiches globales Stylesheet (CSS Custom Properties, drei Paletten, alle Komponenten-Basics); wächst mit neuen Features mit
- **Scoped CSS:** `.razor.css` pro Komponente für Layout-Overrides
- **Bootstrap:** vollständig entfernt in PS-3
- **Kein Inline-Styling** in Komponenten (außer minimal in Pages)

## Landing-Page (D-053, überarbeitet mit D-084 und D-099)

**Route:** `/` — `Landing.razor`, `[AllowAnonymous]`, Static SSR (kein `@rendermode`), `LandingLayout.razor`. Sie liest dieselben
Einstellungen wie „How it works“ über `HowItWorksFeatures` (`FeaturesFor(viewer)`) und reicht das Ergebnis an die Abschnitte weiter:
Rückfragen, Ändern, Webrecherche, Faktenprüfung, Prüfrunden und Abschluss-Lektorat werden nur beschrieben, wenn sie für die
betrachtende Person an sind, und jede Zahl stammt aus den Einstellungen.

**Abschnitte (Reihenfolge):** `LandingNav` (angemeldet: My work / Write something), `LandingHero`, `LandingFilm` (der Film, siehe
unten), `LandingExample` (erfundenes Beispiel als Korrekturbogen mit Randnotizen, gebaut aus den festen Sätzen von
`OrderCheckLines` und den Einleitungen von `HowItWorks`), `LandingSteps` (vier bis sechs Schritte des Standardwegs; der Bogen über
den Prüfungen sagt mit Prüfrunden „improved, then checked again“, ohne sie „one more try, at most“), `LandingCapabilities` (sechs
Punkte und „What Atelier does not do“), `LandingAudiences` (#for-whom), `LandingPrivacy`, `LandingClosing`, `LandingFooter`.
Inline-SVGs in `LandingIllustrations.razor` über `Name`.

**Szenen (D-099).** Die Seite beginnt und endet im Nachtatelier, dazwischen liegt sie in der Palette der betrachtenden Person.

- **Paletten als Bereich:** `.lp-night` setzt auf einem Element die Tokens von noir, `.lp-day` die von vellum (`atelier.css`,
  dieselben Regeln wie `html.palette-*`; die Klasse steht dort in einer eigenen Zeile vor der Palette, weil das Filmwerkzeug die
  Zeile `html.palette-… {` sucht). Seitenkopf, Film, Werkbank, Schluss, Fußzeile und das dunkle Bildband tragen `.lp-night`;
  Karten, die Papiere der Werkbank und der Umschlag, die als Papier auf der Nacht liegen, tragen `.lp-day`. Die Kopfleiste trägt
  `.lp-night`, solange sie über Seitenkopf, Film, dunklem Band oder Schluss liegt (`landing.js`); sie bleibt deckend.
- **Textmarker:** `--lp-marker` (`atelier-landing.css`) ist das Gelb markierter Stellen auf Papier, in jeder Palette gleich.
- **Seitenkopf:** `.lp-scene` (verborgen für Vorlesehilfen) zeigt das Bild des Ateliers. Auf dessen Bogen liegt die E-Mail des
  Beispiels (`LandingSheet`, per `matrix3d` auf die vier Ecken des fotografierten Blatts gelegt) und schreibt sich Zeile für Zeile.
  Zwei Karten schweben darüber (die Bitte aus `LandingExample.Request`, mit Rückfragen auch die Frage) und folgen dem Zeiger. Bis
  1080 px liegt die Szene unter dem Text, damit „Enter the Atelier“ auf dem ersten Bildschirm bleibt.
- **Bildbänder:** Die Köpfe von `LandingSteps` (dunkel, Setzkasten) und `LandingCapabilities` (hell, Korrekturbogen) stehen auf
  einem Bild mit gerissener Kante (`DeckleUp`/`DeckleDown`).
- **Schritte als Scroll-Szene:** Ab 1081 × 620 px bleibt der Block unter der Kopfleiste stehen (`.lp-flow.is-pinned`), das Scrollen
  blättert die Schritte durch und führt rechts die Werkbank (`.lp-flow-bench`, verborgen für Vorlesehilfen): Bitte, Frage, Bogen,
  Prüfung, Siegel, Download. Zurückscrollen nimmt alles zurück. Schmaler oder niedriger steht die Werkbank über der Liste und
  spielt das Beispiel von selbst ab, solange sie zu sehen ist (`.lp-flow.is-played`), nach einer Pause von vorn. Ohne Skript oder
  mit `prefers-reduced-motion` steht die Liste allein. Die Werkbank ist ein Lederpult im Lampenlicht (`bench.webp`), auf dem die
  Papiere liegen.
- **Schluss:** Ein Bogen faltet sich, gleitet in den Umschlag, das Siegel schließt ihn; danach kommt die Überschrift Buchstabe
  für Buchstabe (`aria-label` trägt den ganzen Satz). Einmal, wenn der Abschnitt in den Blick kommt.
- **Regel:** Das Markup steht im Endzustand. Das Skript nimmt ihn weg und spielt ihn vor; ohne Skript und mit
  `prefers-reduced-motion` ist jede Szene sofort vollständig. Die Szenen folgen den Funktionsschaltern wie die Texte: ohne
  Rückfragen keine Frage, ohne Faktenprüfung keine Wellenlinie, ohne Abschluss-Lektorat kein
  „wording edited“.
- **Bewegung anhalten:** Seitenkopf und selbst laufende Werkbank wiederholen sich und tragen einen Knopf, der beide anhält
  (`.lp-motion`, `body.lp-paused`). Der Schluss spielt einmal, wird vom Umschlag ausgelöst und zeigt sofort sein Ende, wenn die
  Tastatur dort ankommt.
- **Volles Laden:** Der Body der öffentlichen Seiten und der Link der Marke tragen `data-enhance-nav="false"`. Tauschte Blazor nur
  den Inhalt aus, liefen die Szenen der Startseite nicht an.
- **Film:** Auch dieser Abschnitt steht in der Nacht; der Seitenkopf geht in ihn über, die gerissene Kante folgt danach.
- **Bilder:** `wwwroot/img/landing/`, KI-erzeugt, ohne Text, `alt=""`. Seitenkopf und Bänder `<name>.webp` (2200 px) und
  `<name>-1100.webp`; Werkbank und Schublade mit einer Fassung `-700`, die fünf Zielgruppen (`aud-*`) 960 px mit einer Fassung
  `-480`. Nur das Bild des Seitenkopfs lädt sofort, alle anderen `loading="lazy"`.
- **Bildmarke:** Kleine Stellen (Kopfleisten, Fußzeile) verwenden `--brand-mark-small`, eine kräftigere Vektorzeichnung.
- **E-Mail auf dem Bogen:** Der Maßstab entsteht aus `tan(atan2())` zweier Längen. Die Länge läuft über die registrierte
  Eigenschaft `--lp-sheet-h`, weil ältere Chrome-Versionen Container-Einheiten in `atan2()` falsch verstehen.
- **Schmale Bildschirme:** Die drei Links der Kopfleiste sind ein Popover (`popover`/`popovertarget`), bis 900 px hinter einem
  Menüknopf; es braucht kein Skript. `--lp-nav-h` nennt die Höhe der Kopfleiste je Breite (76/68/64 px) und muss zu ihr passen.

**Der Film (D-094).** Direkt unter dem Seitenkopf: `LandingFilm` zeigt in rund 50 Sekunden an dem erfundenen Beispiel der Seite, was
mit einem Satz geschieht. Er startet nur per Klick, mit Ton, nie von selbst; EN/DE wechselt Film, Standbild und Untertitel
(`<track kind="captions">`, aus, bis man sie einschaltet, weil jede Szene unten links eine eigene Zeile trägt). Die Längenangaben
des Abschnitts kommen aus `LandingFilm.LengthSeconds`. Anders als die übrigen Abschnitte folgt der Film den Funktionsschaltern
nicht: Er zeigt Rückfragen, Prüfrunden, Faktenprüfung und Abschluss-Lektorat.

- **Quelle:** `tools/film/` (Remotion), ein eigenes Node-Projekt; nichts davon kommt ins Web-Image. Wie man ihn rendert:
  [`tools/film/README.md`](../tools/film/README.md).
- **Ausgelieferte Dateien:** `wwwroot/media/atelier-film-{en,de}.mp4`, `-poster.jpg` und `.vtt`. Standbilder und Untertitel sind
  eingecheckt; die beiden Filme, die Sprachaufnahmen und die Musik gehören nicht zum Repository (D-095). Ohne die Filme fehlt der
  Abschnitt.
- **Gestaltung:** Vellum-Palette und die drei Schriftfamilien, vor jedem Rendern aus `atelier.css` gelesen (keine eingecheckte
  Kopie). Newsreader für die E-Mail, Geist für die Oberfläche, JetBrains Mono für den Zähler. Bild 1920 × 1080; weil der Film etwa
  720 px breit läuft, ist nichts kleiner als 26 px und die E-Mail nie kleiner als 36 px. Ruhige Bewegung: bewegt wird nur, was sich
  inhaltlich ändert.
- **Texte:** Jeder Text des Films ist Datenbestand (`tools/film/content/`). Die Zeilen der Oberfläche bleiben in beiden Fassungen
  Englisch (D-062).

**CSS:** `wwwroot/atelier-landing.css`, nur Tokens der drei Paletten. Präfixe: `lp-*`, `ex-*`/`proof-*` (Beispiel), `lp-flow*`
(Schritte), `lp-scene*`/`lp-float*`/`lp-letter` (Seitenkopf), `lp-band*`, `lp-bench`/`lp-live`/`live-*` (Werkbank),
`lp-env*`/`env-*` (Umschlag), `cap`, `aud`. Bewegung gibt es nur in den Szenen oben und im Film; Text bewegt sich nie so, dass
er während des Lesens wandert, und kein Abschnitt verschiebt beim Laden das Layout.

**JS:** `wwwroot/js/landing.js` — reines IIFE. Schritte: angeheftet folgt der Stand dem Scrollen (`is-shown`/`is-above`,
`is-active`/`has-passed`, Werkbank über `pre-*` und `data-phase`), sonst ein Durchlauf über `.lp-flow-step`, während die Werkbank nach der Uhr spielt (`tick`); der Bogen
`.lp-flow-retry` erscheint, solange der Prüfschritt aktiv ist. `prefers-reduced-motion` markiert alle Schritte sofort. Dazu:
Seitenkopf (Schreiben, Karten, Staub), Farbe der Kopfleiste, Einblenden der Abschnitte (`.rv`), Schluss.
`wwwroot/js/landing-nav.js` schließt das Menü nach einem Klick auf einen Link und sobald der Bildschirm breiter als 900 px wird. Film: Der Klick startet ihn mit Ton; die Sprachknöpfe tauschen Quelle, Standbild und die Untertitelspur.

**Tests:** `Web/HowItWorks/LandingWordsTests` (Wörter, Namen, Versprechen), `LandingSwitchesTests` (Schalterzustände, Zahlen,
Überschriftenfolge), `LandingLinksTests` (jeder Link löst auf), `Web/E2E/LandingFlowTests` (hell/dunkel × Desktop/Telefon: kein
seitliches Scrollen, kein Layoutsprung, Kontrast jedes Textes, Tastatur, Schritte, Scroll-Szene, Schluss, Farbe der Kopfleiste,
Lage der E-Mail auf dem Bogen, Seite ohne Skript, Menü, selbst laufende Werkbank, Anhalten, niedrige Bildschirme, Ankunft über
einen Link), `Web/Components/LandingScenesTests` (Szenen verborgen für Vorlesehilfen,
Bilder vorhanden, Szenen folgen den Schaltern), `Web/E2E/LandingFilmFlowTests` (Film unter dem Seitenkopf, Sprachwechsel, Dateien und ihre Content-Types),
`Web/Film/FilmConsistencyTests` (feste Sätze, Prüfnamen und Länge des Films gegen die Anwendung; die ausgelieferten Dateien gegen
das, woraus sie gerendert wurden).

**Weitere öffentliche Seiten:** `Components/Pages/Public/` — `[AllowAnonymous]`-Static-SSR-Seiten mit `LandingLayout`: `/pricing`, `/docs`,
`/self-host`, `/status`, `/changelog`, `/contact`, `/imprint`, `/privacy`, `/terms`.

**Asset-Einbindung:** `App.razor` bindet `atelier-landing.css` für die öffentlichen Seiten und `js/landing.js` nur für `Path == "/"` ein.
