// What a rendered film was made of. A test of the application compares this with the files in the repository.
import { readFileSync, readdirSync, realpathSync, statSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { extractTheme } from '../../lib/theme.mjs';
import { FILM, WEBROOT, sha256 } from './paths.mjs';

const INPUT_FOLDERS = ['content', 'lib', 'scripts', 'src', 'public/audio'];
const INPUT_FILES = ['timeline.json', 'package-lock.json'];

const walk = (dir) => readdirSync(dir).flatMap((name) => {
  const path = join(dir, name);
  if (statSync(path).isDirectory()) return name === 'generated' ? [] : walk(path);
  return [path];
});

/**
 * Checksum and change stamp of each file. The stamp holds the time of the last change of the file's data or status, so a file that
 * is changed and changed back is seen as well; it is read before the contents, never after.
 */
export function fileState(paths, base) {
  const checksums = {};
  const stamps = {};
  for (const path of [...paths].sort()) {
    const name = relative(base, path).split(sep).join('/');
    if (realpathSync(path) !== join(realpathSync(base), relative(base, path))) {
      throw new Error(`${name} is or lies behind a link; what a link points to can be swapped unseen. Put the file itself there.`);
    }
    const stat = statSync(path, { bigint: true });
    checksums[name] = sha256(path);
    stamps[name] = `${checksums[name]} ${stat.ctimeNs} ${stat.ino}`;
  }
  return { checksums, stamps };
}

/** The state of everything a rendering is made from, as it is on disk right now. */
export function inputState() {
  return fileState([...INPUT_FOLDERS.flatMap((folder) => walk(join(FILM, folder))), ...INPUT_FILES.map((file) => join(FILM, file))], FILM);
}

/** The files of the application the film is drawn with: the font files and the brand mark, relative to wwwroot. */
export function applicationAssets() {
  const theme = extractTheme(readFileSync(join(WEBROOT, 'atelier.css'), 'utf8'));
  return [...new Set([...theme.faces.map((face) => `fonts/${face.file}`), theme.brandMark.replace(/^\//, '')])].sort();
}

/** The state of those files as they are on disk right now. */
export const assetState = () => fileState(applicationAssets().map((name) => join(WEBROOT, name)), WEBROOT);

/** `inputs` and `assets` are the checksums read before the rendering started. */
export function manifest({ inputs, assets }, outputs, outputDir, music) {
  return {
    music,
    inputs,
    assets,
    outputs: Object.fromEntries([...outputs].sort().map((name) => [name, sha256(join(outputDir, name))])),
  };
}
