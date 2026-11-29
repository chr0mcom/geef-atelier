// npm run render: both films with poster and captions into wwwroot/media/.
//   --no-music --out <dir>   a trial without music that changes nothing in the repository
//   --out <dir>              render somewhere else, nothing in the repository changes
//   --concurrency <n>        browser tabs rendering at once (default 2)
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { renderMedia, renderStill } from '@remotion/renderer';
import { buildCaptions, toVtt } from '../lib/captions.mjs';
import { changedInputs, filmProblems } from '../lib/checks.mjs';
import { classifySilences, parseSilences } from '../lib/cut.mjs';
import { cueSeconds, soundEvents } from '../lib/timeline.mjs';
import { validateContent } from '../lib/validate.mjs';
import { prepare } from './prepare.mjs';
import { measureTimeline, timelineText } from './timeline.mjs';
import { bundleFilm, composition, inputProps } from './shell/browser.mjs';
import { decodedSeconds, ffmpeg, loudness, silenceReport } from './shell/ffmpeg.mjs';
import { assetState, inputState, manifest } from './shell/manifest.mjs';
import { AUDIO, FILM, LANGS, SCENES, WEBROOT, content, liesIn, piecePath, replaceFiles } from './shell/paths.mjs';
import { soundTrack } from './shell/sound.mjs';

const CRF = 20;
const fileNames = (lang) => ({ video: `atelier-film-${lang}.mp4`, poster: `atelier-film-${lang}-poster.jpg`, captions: `atelier-film-${lang}.vtt` });

function captionsFor(lang, timeline, cuts) {
  const pieces = SCENES.map((n) => {
    const path = piecePath(lang, n);
    const seconds = decodedSeconds(path);
    const silences = parseSilences(silenceReport(path, cuts.detect.noiseDb, cuts.detect.minSilence), seconds);
    return { seconds, pauses: classifySilences(silences, seconds).inner };
  });
  return toVtt(buildCaptions({ narration: content(`${lang}.json`).narration, timeline, pieces, voiceOffset: timeline.voiceOffsetSeconds }));
}

function probe(path) {
  const found = JSON.parse(execFileSync('ffprobe', ['-v', 'error', '-show_entries', 'stream=codec_type,codec_name,pix_fmt,width,height:format=duration', '-of', 'json', path], { encoding: 'utf8' }));
  return { streams: found.streams, video: found.streams.find((s) => s.codec_type === 'video'), duration: Number(found.format.duration) };
}

async function main() {
  const { values } = parseArgs({ options: { out: { type: 'string' }, 'no-music': { type: 'boolean' }, concurrency: { type: 'string' } } });
  if (values['no-music'] && !values.out) throw new Error('--no-music is a trial and needs --out <dir>, so the shipped film is never made without music by accident.');
  const shipping = !values.out;
  const target = shipping ? join(WEBROOT, 'media') : resolve(process.env.INIT_CWD ?? process.cwd(), values.out);
  if (!shipping && liesIn(target, join(WEBROOT, 'media'))) throw new Error('--out is for trials and may not point into wwwroot/media; render without it to ship.');
  const concurrency = Number(values.concurrency ?? 2);

  // Read before anything else reads them: what changes during the rendering would not be in the film.
  const readState = () => ({ files: inputState(), application: assetState() });
  const before = readState();
  prepare();
  const scenes = content('scenes.json');
  const cuts = content('cuts.json');
  validateContent({ de: content('de.json'), en: content('en.json'), ui: content('ui.json'), scenes, cuts });
  const timeline = measureTimeline();
  if (timelineText(timeline) !== readFileSync(join(FILM, 'timeline.json'), 'utf8')) throw new Error('timeline.json does not match the audio. Run: npm run timeline');

  const musicFile = join(AUDIO, 'music.mp3');
  const music = !values['no-music'] && existsSync(musicFile) ? musicFile : null;
  if (!music) console.log(values['no-music'] ? 'Music switched off for this trial: voice and accents only.' : 'No music.mp3 — rendering with voice and accents only.');
  if (music && decodedSeconds(music) < timeline.totalSeconds) throw new Error('The music is shorter than the film. Run npm run audio again.');

  const events = soundEvents(scenes, timeline).map((e) => ({ path: join(AUDIO, `accent-${e.sound}.mp3`), atSeconds: e.atSeconds }));
  const voiceTimes = timeline.scenes.map((s) => s.startFrame / timeline.fps + timeline.voiceOffsetSeconds);
  const posterScene = timeline.scenes.at(-1);
  const posterFrame = posterScene.startFrame + Math.round(cueSeconds(scenes.scenes.at(-1).cues.poster, posterScene.seconds) * timeline.fps);

  const work = mkdtempSync(join(tmpdir(), 'film-render-'));
  try {
    // Inside the work folder, so the bundle goes when it does.
    const serveUrl = await bundleFilm(join(work, 'bundle'));
    const made = [];
    for (const lang of LANGS) {
      const names = fileNames(lang);
      const comp = await composition(serveUrl, lang);
      const silent = join(work, `silent-${lang}.mp4`);
      let shown = -10;
      await renderMedia({
        serveUrl, composition: comp, inputProps: inputProps(lang), codec: 'h264', pixelFormat: 'yuv420p', colorSpace: 'bt709', crf: CRF,
        muted: true, imageFormat: 'jpeg', jpegQuality: 95, concurrency, outputLocation: silent,
        onProgress: ({ progress }) => { const percent = Math.floor(progress * 100); if (percent >= shown + 10) { shown = percent; console.log(`[${lang}] picture ${percent} %`); } },
      });
      await renderStill({ serveUrl, composition: comp, inputProps: inputProps(lang), frame: posterFrame, imageFormat: 'jpeg', jpegQuality: 86, output: join(work, names.poster) });
      writeFileSync(join(work, names.captions), captionsFor(lang, timeline, cuts));

      const trackDir = mkdtempSync(join(work, `sound-${lang}-`));
      const sound = soundTrack({ pieces: SCENES.map((n) => piecePath(lang, n)), voiceTimes, sounds: events, music, totalSeconds: timeline.totalSeconds, work: trackDir });
      const video = join(work, names.video);
      ffmpeg(['-i', silent, '-i', sound.path, '-map', '0:v:0', '-map', '1:a:0', '-c:v', 'copy', '-c:a', 'aac', '-b:a', '128k', '-ar', '48000', '-ac', '2',
        '-map_metadata', '-1', '-map_chapters', '-1', '-fflags', '+bitexact', '-flags:a', '+bitexact', '-movflags', '+faststart', video]);

      const { streams, video: picture, duration } = probe(video);
      const final = loudness(video);
      const bytes = statSync(video).size;
      console.log(`[${lang}] ${picture?.width}x${picture?.height} ${picture?.codec_name} ${picture?.pix_fmt}, ${duration.toFixed(2)} s, ${(bytes / 1e6).toFixed(2)} MB`);
      console.log(`[${lang}] voice ${sound.voiceLevel} LUFS, gain ${sound.voiceGain} dB; music ${sound.musicGain === null ? 'none' : `gain ${sound.musicGain} dB`}; `
        + `peaks ${sound.limited ? 'limited first' : 'not limited'}; normalisation ${sound.mode}`);
      console.log(`[${lang}] film loudness ${final.integrated} LUFS, true peak ${final.truePeak} dBFS, range ${final.range} LU`);
      const problems = filmProblems({ bytes, integrated: final.integrated, truePeak: final.truePeak, streams });
      if (problems.length) throw new Error(`${names.video}: ${problems.join('; ')}.`);
      made.push(names.video, names.poster, names.captions);
    }

    const after = readState();
    const changed = [...changedInputs(before.files.stamps, after.files.stamps), ...changedInputs(before.application.stamps, after.application.stamps)];
    if (changed.length) throw new Error(`Nothing was written: changed while the film rendered: ${changed.join(', ')}. Render again.`);

    mkdirSync(target, { recursive: true });
    const files = made.map((name) => [join(work, name), join(target, name)]);
    if (shipping) {
      // The record goes in with the files it describes, so the two never come apart.
      const record = manifest({ inputs: before.files.checksums, assets: before.application.checksums }, made, work, Boolean(music));
      writeFileSync(join(work, 'rendered.json'), `${JSON.stringify(record, null, 2)}\n`);
      files.push([join(work, 'rendered.json'), join(FILM, 'rendered.json')]);
    }
    replaceFiles(files);
    console.log(`Done: ${made.length} files in ${shipping ? 'wwwroot/media/' : target}`);
  } finally {
    rmSync(work, { recursive: true, force: true });
  }
}

// The command ends itself: a rendering browser that does not close would otherwise keep a finished rendering running for ever.
// Everything is written and the work folder removed by now; Remotion closes its browsers when the process exits.
main().then(() => process.exit(0), (error) => {
  console.error(error.message ?? error);
  process.exit(1);
});
