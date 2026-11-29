// Bundles the film and opens its compositions.
import { join } from 'node:path';
import { bundle } from '@remotion/bundler';
import { selectComposition } from '@remotion/renderer';
import { FILM, content, readJson } from './paths.mjs';

export const inputProps = (lang) => ({
  content: content(`${lang}.json`), ui: content('ui.json'), scenes: content('scenes.json'), timeline: readJson(join(FILM, 'timeline.json')),
});

/** `outDir` receives the bundle; without it Remotion leaves a new folder of a few tens of megabytes in the temporary folder. */
export const bundleFilm = (outDir) => bundle({ entryPoint: join(FILM, 'src/index.jsx'), publicDir: join(FILM, 'public'), outDir });

export const composition = (serveUrl, lang) => selectComposition({ serveUrl, id: `film-${lang}`, inputProps: inputProps(lang) });
