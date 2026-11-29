// Takes colours, fonts and the brand mark from the application. Nothing here is checked in.
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { assertTokens, extractTheme, usedTokens } from '../lib/theme.mjs';
import { FILM, WEBROOT } from './shell/paths.mjs';

const sources = (dir) => readdirSync(dir).flatMap((name) => {
  const path = join(dir, name);
  if (statSync(path).isDirectory()) return name === 'generated' ? [] : sources(path);
  return [readFileSync(path, 'utf8')];
});

const copy = (from, to) => {
  if (!existsSync(from)) throw new Error(`Missing in the application: ${from.slice(WEBROOT.length)}`);
  copyFileSync(from, to);
};

export function prepare() {
  const theme = extractTheme(readFileSync(join(WEBROOT, 'atelier.css'), 'utf8'));
  assertTokens(theme, usedTokens(sources(join(FILM, 'src'))));
  for (const dir of ['public/generated/fonts', 'public/generated/brand', 'src/generated']) mkdirSync(join(FILM, dir), { recursive: true });
  for (const face of theme.faces) copy(join(WEBROOT, 'fonts', face.file), join(FILM, 'public/generated/fonts', face.file));
  copy(join(WEBROOT, theme.brandMark), join(FILM, 'public/generated/brand/mark.png'));
  writeFileSync(join(FILM, 'src/generated/theme.json'), `${JSON.stringify(theme, null, 2)}\n`);
}
