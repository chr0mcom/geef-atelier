# 07 — Design system

*[Deutsch](07-design-system_de.md) · **English***

*Last updated: 2026-12-16 (D-099: scenes of the start page, palettes as a scope, menu on narrow screens; before that 2026-11-29: D-095: recordings and films are not part of the repository; before that on the same day: D-094: the new film below the hero, its project and its files; before that 2026-11-28: D-093: components of the review rounds; before that 2026-11-27: D-091: parts removed with the cleanup taken out, names of removed setups; before that 2026-05-17, mock-stub status brought up to the feature state of that time; tokens/themes/typography unchanged since the PS-3 design translation)*

The Atelier design system was ported from an HTML mockup into the Blazor Server app (PS-3); the mockup is no longer part of the repository. This guide describes tokens, themes, typography, the component inventory and the mock stubs for future development.

## Theme system

### Palettes

Three CSS palettes via the `html.palette-{name}` class:

| Name | Class | Character |
|------|--------|-----------|
| Vellum | `palette-vellum` | Light, parchment tones — **production default** |
| Noir | `palette-noir` | Dark, ink on paper |
| Petrol | `palette-petrol` | Cool teal dark blue |

**Default:** `palette-vellum` (set via `App.razor` from the `Atelier.Theme` cookie; without a cookie it defaults to Vellum).

### Theme cookie

| Property | Value |
|------------|------|
| Name | `Atelier.Theme` |
| Values | `vellum`, `noir`, `petrol` |
| MaxAge | 365 days |
| HttpOnly | `false` (JS interop reads/sets it) |
| SameSite | Strict |
| Secure | The endpoint sets it outside Development; the script sets it on HTTPS |
| Logout | Does NOT delete the cookie |

### Theme-switch mechanics

Primary: `window.atelier.setTheme(name)` (JS interop) — switches instantly without a page reload, sets the cookie.

Fallback: `POST /settings/theme` (form POST, signed-in users only) — for no-JS scenarios, redirect to the referer.

### Server-side rendering

`App.razor` reads the `Atelier.Theme` cookie via `IHttpContextAccessor` and renders `<html class="palette-@Theme">` server-side — no flash of wrong theme.

## Typography

Three self-hosted variable fonts in `wwwroot/fonts/` (OFL-licensed):

| Family | CSS variable | Usage | Weight range |
|---------|-------------|-----------|---------------|
| Newsreader | `var(--font-display)` | Headings, manuscript | 200–800 |
| Geist | `var(--font-ui)` | UI text, labels | 100–900 |
| JetBrains Mono | `var(--font-mono)` | Code, IDs, mono tags | 100–800 |

No external font requests — GDPR-compliant.

## Severity mapping

Taken from D-025 (PS-2); UI rendering implemented in PS-3:

| Atelier enum | CSS class | Shape mark |
|-------------|-----------|-----------|
| Critical | `severity critical` | Triangle |
| Major | `severity major` | Diamond |
| Minor | `severity minor` | Circle |
| Info | `severity info` | Bar |

## Status badge

| RunStatus | CSS class | Glyph shape | data-status |
|-----------|-----------|------------|------------|
| Pending | `status pending` | Ring (border) | `Pending` |
| Running | `status running` | Pulse animation | `Running` |
| Completed | `status completed` | Checkmark | `Completed` |
| Failed | `status failed` | X | `Failed` |
| Aborted | `status aborted` | Diagonal | `Aborted` |

## Reviewer display mapping

Code class names stay unchanged (no breaking changes in persistence/schema):

| Code name | UI display |
|-----------|-----------|
| `deterministic-checks` | `Automatic checks` |
| `source-fact-check` | `Fact check` |
| `requirements-review` | `Your rules and the purpose` |
| `reader-review` | `A critical first reader` |
| `style-guard` | `Checks of the final edit` |
| `fidelity-review` | `Comparison with the checked text` |
| All others | Unchanged (fallback) |

A setup without a display name shows its stored name (`GetTemplateDisplay`).

Implementation: `Geef.Atelier.Web.Display.ReviewerDisplay.ToDisplay(name)`.

## Component inventory

### New components (PS-3)

| File | Description |
|-------|-------------|
| `Brand.razor` | Crest + wordmark (geef.atelier) |
| `ThemeSwitcher.razor` | Three theme buttons with data-testid |
| `GlobalPulse.razor` | Running-runs indicator (stub) |
| `ReconnectBanner.razor` | Blazor error UI with reconnect text |
| `RunRow.razor` | Grid row in the runs list |
| `FilterPill.razor` | Status filter button with count |
| `ProgressPip.razor` | Iteration-progress pip |
| `Manuscript.razor` | Final manuscript with copy button |
| `Icons/Icon*.razor` | Hairline SVG icons |

### Updated components

| File | Change |
|-------|---------|
| `StatusBadge.razor` | Shape glyph, data-status attribute |
| `SeverityBadge.razor` | Shape mark via clip-path |
| `IterationPanel.razor` | Collapse, severity pills, evolution footer |
| `FindingItem.razor` | ReviewerDisplay mapping, resolved badge |
| `MainLayout.razor` | Sticky nav, no sidebar |
| `NavMenu.razor` | Flat links, no Bootstrap |
| `UserMenu.razor` | Dropdown with ThemeSwitcher |

### Components of the review rounds (D-093)

| File | Description |
|-------|-------------|
| `UI/Orders/OrderReviewDetails.razor` | Inside "What was checked" on the order page, and under the same heading on the run page: the plan (advice folded), every round with every check and its state, what the writer was asked for, the comparison with the version before, open, unresolved and not followed points, and the final style edit |
| `UI/Orders/FinalEditCatchUp.razor` | Button to make only the missing final style edit, on the order page and the run page (on both only for the person who ordered the text) |
| `Display/ReviewRunDisplay.cs` | Labels of the rounds on the technical run page (`IterationPanel`, `FindingItem`): what each draft was, whether it was used and what became of each finding |

## Mock stubs (.coming-soon)

At the PS-3 design translation several UI elements were not connected yet. What is left: the running-runs indicator
(`GlobalPulse.razor`) is still empty. The manuscript block of the technical run page (`Manuscript.razor`) only copies the text;
the text of an order is downloaded as Word, PDF or Markdown on the order page (D-070). The other stubs of that time were
implemented (cost display, accounts, connected clients) or removed with their pages (D-091). The public pages `/pricing`,
`/status` and `/changelog` show the component `ComingSoon`.

## CSS architecture

- **Global stylesheet:** `wwwroot/atelier.css` — a large global stylesheet (CSS custom properties, three palettes, all component basics); grows with new features
- **Scoped CSS:** `.razor.css` per component for layout overrides
- **Bootstrap:** fully removed in PS-3
- **No inline styling** in components (except minimally in pages)

## Landing page (D-053, reworked in D-084 and D-099)

**Route:** `/` — `Landing.razor`, `[AllowAnonymous]`, Static SSR (no `@rendermode`), `LandingLayout.razor`. It reads the same
settings as "How it works" through `HowItWorksFeatures` (`FeaturesFor(viewer)`) and passes the result to the sections, so asking,
changing, web research, the fact check, the review rounds and the final style edit are only described when they are on for the
viewer, and every number comes from the settings.

**Sections (in order):** `LandingNav` (signed in: My work / Write something), `LandingHero`, `LandingFilm` (the film, see below),
`LandingExample` (made-up example as an annotated proof sheet, built from the fixed sentences of `OrderCheckLines` and the leads of
`HowItWorks`), `LandingSteps` (four to six steps of the standard way; the arc over the checks says "improved, then checked again"
with review rounds and "one more try, at most" without them), `LandingCapabilities` (six points and "What Atelier does not do"),
`LandingAudiences` (#for-whom), `LandingPrivacy`, `LandingClosing`, `LandingFooter`. Inline SVGs in `LandingIllustrations.razor`
via `Name`.

**Scenes (D-099).** The page begins and ends in the night atelier; in between it wears the palette of the viewer.

- **Palettes as a scope:** `.lp-night` sets the tokens of noir on an element, `.lp-day` those of vellum (`atelier.css`, the same
  rules as `html.palette-*`; there the class stands on a line of its own before the palette, because the film tool looks for the
  line `html.palette-… {`). Hero, film, bench, closing, footer and the dark picture band carry `.lp-night`; cards, the papers of
  the bench and the envelope, which lie as paper on the night, carry `.lp-day`. The top bar carries `.lp-night` while it lies over
  the hero, the film, the dark band or the closing (`landing.js`); it stays opaque.
- **Marker:** `--lp-marker` (`atelier-landing.css`) is the yellow of highlighted passages on paper, the same in every palette.
- **Hero:** `.lp-scene` (hidden from screen readers) shows the picture of the atelier. The email of the example lies on its sheet
  (`LandingSheet`, laid onto the four corners of the photographed sheet with `matrix3d`) and writes itself line by line. Two cards
  float above it (the request from `LandingExample.Request`, with questions also the question) and follow the pointer. Up to
  1080 px the scene lies below the text, so that "Enter the Atelier" stays on the first screen.
- **Picture bands:** the heads of `LandingSteps` (dark, type case) and `LandingCapabilities` (light, proof sheet) stand on a
  picture with a torn edge (`DeckleUp`/`DeckleDown`).
- **Steps as a scroll scene:** from 1081 × 620 px the block stays below the top bar (`.lp-flow.is-pinned`), scrolling turns the
  steps and drives the bench on the right (`.lp-flow-bench`, hidden from screen readers): request, question, sheet, check, seal,
  download. Scrolling back takes everything back. Narrower or lower the bench stands above the list and plays the example by
  itself while it is in view (`.lp-flow.is-played`), then starts over after a pause. Without a script or with
  `prefers-reduced-motion` the list stands alone. The bench is a leather desk by lamplight (`bench.webp`), the papers lie on it.
- **Closing:** a sheet folds, slides into the envelope, the seal closes it; then the headline arrives letter by letter
  (`aria-label` carries the whole sentence). Once, when the section comes into view.
- **Rule:** the markup stands in its end state. The script takes it away and plays it; without a script and with
  `prefers-reduced-motion` every scene is complete at once. The scenes follow the feature switches like the texts: no question
  without questions, no wavy line without the fact check, no "wording edited" without the style edit.
- **Pause motion:** hero and self-playing bench repeat themselves and carry a button that stops both (`.lp-motion`,
  `body.lp-paused`). The closing plays once, is triggered by the envelope and shows its end at once when the keyboard gets there.
- **Full page loads:** the body of the public pages and the brand link carry `data-enhance-nav="false"`. If Blazor exchanged only
  the content, the scenes of the start page would not start.
- **Film:** the section stands in the night as well; the hero fades into it, the torn edge follows after it.
- **Pictures:** `wwwroot/img/landing/`, AI-generated, without text, `alt=""`. Hero and bands `<name>.webp` (2200 px) and
  `<name>-1100.webp`; bench and drawer with a `-700` version, the five audiences (`aud-*`) 960 px with a `-480` version. Only the
  picture of the hero loads at once, all others `loading="lazy"`.
- **Brand mark:** small places (top bars, footer) use `--brand-mark-small`, a bolder vector drawing.
- **Email on the sheet:** the scale comes from `tan(atan2())` of two lengths. The length goes through the registered property
  `--lp-sheet-h`, because older versions of Chrome take container units inside `atan2()` for something else.
- **Narrow screens:** the three links of the top bar are a popover (`popover`/`popovertarget`), up to 900 px behind a menu
  button; it needs no script. `--lp-nav-h` states the height of the top bar at each width (76/68/64 px) and has to match it.

**The film (D-094).** Directly below the hero: `LandingFilm` shows in about 50 seconds what happens to one sentence, with the made-up
example of the page. It starts on a click, with sound, never on its own; EN/DE switches film, still picture and captions
(`<track kind="captions">`, off until the viewer turns them on, because every scene carries its own line at the bottom left). The
lengths the section names come from `LandingFilm.LengthSeconds`. Unlike the other sections the film does not follow the feature
switches: it shows questions, review rounds, the fact check and the final style edit.

- **Source:** `tools/film/` (Remotion), its own Node project; nothing of it goes into the web image. How to render it:
  [`tools/film/README.md`](../tools/film/README.md).
- **Shipped files:** `wwwroot/media/atelier-film-{en,de}.mp4`, `-poster.jpg` and `.vtt`. Still pictures and captions are checked
  in; the two films, the narration and the music are not part of the repository (D-095). Without the films the section is left out.
- **Design:** the Vellum palette and the three font families, taken from `atelier.css` before each rendering (no checked-in copy).
  Newsreader for the email, Geist for the interface, JetBrains Mono for the counter. Frame 1920 × 1080; because it plays about
  720 px wide, nothing is set below 26 px and the email not below 36 px. Calm motion: only what changes in content moves.
- **Words:** every text of the film is data (`tools/film/content/`). The interface lines stay English in both versions (D-062).

**CSS:** `wwwroot/atelier-landing.css`, tokens of the three palettes only. Prefixes: `lp-*`, `ex-*`/`proof-*` (example),
`lp-flow*` (steps), `lp-scene*`/`lp-float*`/`lp-letter` (hero), `lp-band*`, `lp-bench`/`lp-live`/`live-*` (bench),
`lp-env*`/`env-*` (envelope), `cap`, `aud`. Motion exists only in the scenes above and in the film; text never moves in a way
that makes it wander while it is read, and no section shifts the layout while loading.

**JS:** `wwwroot/js/landing.js` — plain IIFE. Steps: pinned, the state follows the scroll (`is-shown`/`is-above`,
`is-active`/`has-passed`, the bench through `pre-*` and `data-phase`), otherwise one pass over `.lp-flow-step` while the bench plays by the clock (`tick`); the arc
`.lp-flow-retry` shows while the check step is active. `prefers-reduced-motion` marks every step at once. Besides: hero (writing,
cards, dust), colour of the top bar, reveal of the sections (`.rv`), closing. `wwwroot/js/landing-nav.js` closes the menu after
a click on a link and when the screen becomes wider than 900 px. Film: the click starts it with sound; the language buttons replace source, still picture and the caption track.

**Tests:** `Web/HowItWorks/LandingWordsTests` (words, names, promises), `LandingSwitchesTests` (switch states, numbers, heading
order), `LandingLinksTests` (every link resolves), `Web/E2E/LandingFlowTests` (light/dark × desktop/phone: no sideways scrolling,
no layout shift, contrast of every text, keyboard, steps, scroll scene, closing, colour of the top bar, place of the email on
the sheet, page without a script, menu, self-playing bench, pause, low screens, arrival by a link), `Web/Components/LandingScenesTests` (scenes hidden from screen readers, pictures
present, scenes follow the switches), `Web/E2E/LandingFilmFlowTests` (the film below the hero, language
switch, files and their content types), `Web/Film/FilmConsistencyTests` (the film's fixed sentences, check names and length
against the application; the shipped files against what they were rendered from).

**Further public pages:** `Components/Pages/Public/` — `[AllowAnonymous]` Static SSR pages using `LandingLayout`: `/pricing`, `/docs`,
`/self-host`, `/status`, `/changelog`, `/contact`, `/imprint`, `/privacy`, `/terms`.

**Asset injection:** `App.razor` injects `atelier-landing.css` for the public pages and `js/landing.js` only for `Path == "/"`.
