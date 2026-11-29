// npm run timeline: measures the scene pieces and writes timeline.json (specification A.6).
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { computeTimeline } from '../lib/timeline.mjs';
import { decodedSeconds } from './shell/ffmpeg.mjs';
import { FILM, LANGS, SCENES, content, piecePath } from './shell/paths.mjs';

/** The timeline as the pieces in the repository give it. */
export function measureTimeline() {
  const lengths = Object.fromEntries(LANGS.map((lang) => [lang, SCENES.map((n) => decodedSeconds(piecePath(lang, n)))]));
  return computeTimeline(content('scenes.json'), lengths);
}

export const timelineText = (timeline) => `${JSON.stringify(timeline, null, 2)}\n`;

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  try {
    const timeline = measureTimeline();
    writeFileSync(join(FILM, 'timeline.json'), timelineText(timeline));
    for (const scene of timeline.scenes) {
      console.log(`${scene.id.padEnd(8)} ${String(scene.seconds).padStart(6)} s  voice de ${scene.voiceSeconds.de} s, en ${scene.voiceSeconds.en} s  (${scene.drivenBy})`);
    }
    console.log(`film     ${timeline.totalSeconds} s (${timeline.totalFrames} frames at ${timeline.fps} fps)`);
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
