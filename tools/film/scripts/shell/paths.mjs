import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, readFileSync, realpathSync, renameSync, rmSync, statSync } from 'node:fs';
import { basename, dirname, join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

export const FILM = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
export const REPO = resolve(FILM, '../..');
export const AUDIO = join(FILM, 'public/audio');
export const WEBROOT = join(REPO, 'src/Geef.Atelier.Web/wwwroot');
export const LANGS = ['de', 'en'];
export const SCENES = [1, 2, 3, 4, 5, 6];

export const readJson = (path) => JSON.parse(readFileSync(path, 'utf8'));
export const content = (name) => readJson(join(FILM, 'content', name));
export const sha256 = (path) => createHash('sha256').update(readFileSync(path)).digest('hex');
export const piecePath = (lang, scene, dir = AUDIO) => join(dir, lang, `scene-${scene}.mp3`);

/** A folder argument counts from where npm was called, or else from the repository root. */
export function resolveFolder(argument) {
  const candidates = [process.env.INIT_CWD, process.cwd(), REPO].filter(Boolean).map((base) => resolve(base, argument));
  const found = candidates.find((path) => existsSync(path) && statSync(path).isDirectory());
  if (!found) throw new Error(`Folder not found: ${argument}`);
  return found;
}

/** The real location of a path, through links, also when its last parts do not exist yet. */
const realLocation = (path) => (existsSync(path) ? realpathSync(path) : join(realLocation(dirname(path)), basename(path)));

/** Whether `path` is `folder` or lies inside it. */
export function liesIn(path, folder) {
  const [inner, outer] = [realLocation(resolve(path)), realLocation(resolve(folder))];
  return inner === outer || inner.startsWith(outer + sep);
}

/**
 * Puts copies at their targets, `[source, target]` each, all or nothing: every copy is first written beside its target, and only
 * when all of them are there are they renamed over the targets. A copy that fails (a full disk) leaves everything as it was, and
 * a link at a target is replaced, never written through.
 */
export function replaceFiles(pairs) {
  const staged = pairs.map(([source, target]) => ({ source, target, beside: `${target}.${process.pid}.new` }));
  try {
    for (const { source, beside } of staged) copyFileSync(source, beside);
    for (const { beside, target } of staged) renameSync(beside, target);
  } finally {
    for (const { beside } of staged) rmSync(beside, { force: true });
  }
}

export const replaceFile = (source, target) => replaceFiles([[source, target]]);
