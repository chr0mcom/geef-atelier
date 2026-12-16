# The film on the start page

A [Remotion](https://www.remotion.dev) project that renders the film below the hero, in English and German. The web application
serves only the finished files in `src/Geef.Atelier.Web/wwwroot/media/`; nothing of this folder goes into the web image.
Decisions: D-094 and D-095 in `docs/05-decisions-log.md`.

## What is not in the repository

The narration pieces, the music and the two rendered films are **not** part of the repository; git ignores them. Checked in are
the project, the two accent tones it makes itself, the still pictures and the captions.

- **A plain checkout** builds and runs. Its start page leaves the film section out, and the tests that need the missing files are
  reported as skipped. To have a film, supply your own recordings and run the three commands below.
- **A folder that has the files** keeps them as ignored files. `git clean -fdx` deletes them, and a web image contains the film
  only when it is built from such a folder. Keep a copy elsewhere. The tests of the application expect all of them, the music
  included; with only some of them there, a test is red.

## Requirements

Node 22 or later, `ffmpeg` and `ffprobe` on the path, and the shared libraries a headless Chrome needs. Remotion downloads its own
Chrome Headless Shell into `node_modules` on the first rendering. Install with `npm ci`.

## The three commands

Run them in this folder.

```bash
npm run audio -- docs/prompts/film-assets   # cut the supplied recordings into public/audio/
npm run timeline                            # measure the pieces and write timeline.json
npm run render                              # both films, still pictures and captions into wwwroot/media/
```

A folder argument counts from where you call npm or else from the repository root. `npm test` checks the cut rule, the timeline, the
captions, the email data, the sound mix and the colours.

`render` takes about ten minutes. `--concurrency <n>` sets how many browser tabs render at once (default 2). `--out <dir>` renders
somewhere else and changes nothing in the repository; with it, `--no-music` makes a trial without music.

## The recordings

The folder (not checked in) holds:

| File | Content |
|---|---|
| `voice-de.mp3`, `voice-en.mp3` | the narration of a language in one take, with a pause of about 1.5 s between the six scenes |
| or `voice-de-1.mp3` … `voice-de-6.mp3` (and `en`) | six single takes per language; they win over one take and are not cut apart (silence at their ends is trimmed to 0.15 s) |
| `music.mp3` | an instrumental piece, longer than the film plus 5 s; without it the film has voice and accents only |

`audio` creates no speech, calls no service and needs no key. It writes the twelve scene pieces, the music cut to the film length
plus 5 s and two accent tones, all without any tags of the sources. It writes nothing unless both languages pass.

**How one take is cut:** at the five longest pauses. Each must be at least 0.9 s long and the sixth longest at least 0.3 s shorter,
otherwise the command stops and says where it is unsure. `content/cuts.json` holds cut points that a person confirmed by listening,
together with the checksum of the take; they apply to exactly that file and to no other. After every cut the speaking rate of each
piece is compared with the mean of its language, and more than 40 % off stops the command. **That check is a rough guard:** it
catches a badly wrong cut, not every wrong one. If in doubt, supply six single takes.

## Changing a text

1. Edit `content/de.json`, `content/en.json` (narration, captions, request, email) or `content/ui.json` (interface lines, which are
   the same in both versions). Texts live only there.
2. If the narration changed, supply new recordings and run `npm run audio` and `npm run timeline`.
3. Run `npm run render`.
4. If the length of the film changed, set `LengthSeconds` in
   `src/Geef.Atelier.Web/Components/UI/Landing/LandingFilm.razor` to the rounded `totalSeconds` of `timeline.json`. The scripts do
   not change it; a test of the application is red until it matches.

The interface lines must stay what the application says: a test of the application compares the box and the check names of
`ui.json` with the code. `render` records in `rendered.json` the checksums of everything the shipped files were made from; the same
tests turn red until the film is rendered again after any change of texts, code, audio, packages, font files or the brand mark.
`render` writes nothing when one of these files is touched while it runs (changed back counts as touched). A change of colours in
`wwwroot/atelier.css` is not covered: render again by hand after it.

The theme finds a palette by the lines `:root, html.palette-noir {` and `html.palette-vellum {` in that stylesheet. Further selectors
of the same rule have to stand on lines of their own before them (as `.lp-night` and `.lp-day` do); `npm test` is red otherwise.

## How it is put together

| Folder | Content |
|---|---|
| `content/` | texts per language, interface lines, scenes with their minimum lengths and cues (`scenes.json`), confirmed cuts |
| `lib/` | pure rules without file access: cut, speaking rate, timeline, email, captions, sound mix, theme |
| `scripts/` | the three commands and everything that touches files, `ffmpeg` or Remotion |
| `src/` | the picture; it holds no texts, colour values or scene lengths |
| `public/audio/` | the scene pieces and the music (ignored by git, made by `npm run audio`) and the two accent tones (checked in) |

Colours come from the Vellum palette in `wwwroot/atelier.css`, fonts from `wwwroot/fonts/`; both are copied into `generated/`
folders before each rendering and never checked in. A missing colour, a font that does not load, a text that leaves its box or two
margin notes covering each other stop the rendering.

## Licenses

- **Remotion** has its own license. It is free for individuals and for companies of up to three people, also commercially; larger
  organisations need a company license. Check <https://www.remotion.dev/license> before you use this project.
- **Recordings and films:** the narration, the music and the rendered films are not part of this repository, and its license gives
  no right to them. Use only recordings you have the rights for.
- The fonts are under the SIL Open Font License (see `wwwroot/fonts/`).
