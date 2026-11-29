// npm run audio -- <folder>: cuts the supplied voice takes into twelve scene pieces, trims the music and makes the accents.
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { classifySilences, parseSilences, pieceRanges, selectConfirmedCuts, selectStrictCuts } from '../lib/cut.mjs';
import { chooseSources } from '../lib/sources.mjs';
import { checkTempo, countWords } from '../lib/tempo.mjs';
import { computeTimeline } from '../lib/timeline.mjs';
import { CLEAN, decodedSeconds, ffmpeg, peakDb, silenceReport } from './shell/ffmpeg.mjs';
import { AUDIO, LANGS, SCENES, content, piecePath, resolveFolder, sha256 } from './shell/paths.mjs';

const MUSIC_EXTRA_SECONDS = 5;
const VOICE_OUT = ['-ac', '1', '-ar', '44100', '-c:a', 'libmp3lame', '-b:a', '128k'];
const scenes = content('scenes.json');
const cuts = content('cuts.json');
const { noiseDb, minSilence } = cuts.detect;
const fixed = (value, digits = 2) => value.toFixed(digits);

function silencesOf(path) {
  const duration = decodedSeconds(path);
  return { duration, ...classifySilences(parseSilences(silenceReport(path, noiseDb, minSilence), duration), duration) };
}

/** Which source files a language has, as full paths. */
function sourcesFor(folder, lang) {
  const chosen = chooseSources(lang, (name) => existsSync(join(folder, name)));
  return chosen.singles ? { singles: chosen.singles.map((name) => join(folder, name)) } : { take: join(folder, chosen.take) };
}

/** Writes one scene piece: the stretch from `from` to `to` of a source, with a 10 ms fade at both ends against clicks. */
function writePiece(source, { from, to }, target) {
  const length = to - from;
  ffmpeg(['-i', source, '-map', '0:a:0',
    '-af', `atrim=${from}:${to},asetpts=PTS-STARTPTS,afade=t=in:st=0:d=0.01,afade=t=out:st=${length - 0.01}:d=0.01`,
    ...VOICE_OUT, ...CLEAN, target]);
}

function cutTake(take, lang, out) {
  const info = silencesOf(take);
  const confirmed = selectConfirmedCuts(cuts.confirmed[lang], sha256(take));
  let chosen = confirmed;
  if (!chosen) {
    try {
      chosen = selectStrictCuts(info.inner);
    } catch (error) {
      throw new Error(`${lang}: ${error.message} (No confirmed cuts apply: content/cuts.json holds them for another file.) `
        + `Supply six single takes voice-${lang}-1.mp3 … voice-${lang}-6.mp3 instead.`);
    }
  }
  console.log(`\n[${lang}] one take, ${fixed(info.duration)} s, cut by ${confirmed ? 'the confirmed cut points (content/cuts.json)' : 'the rule: five longest pauses'}`);
  console.log(`  pauses inside the take (below ${noiseDb} dB for at least ${minSilence} s):`);
  for (const pause of info.inner) {
    const isCut = chosen.some((c) => Math.abs(c.start - pause.start) < 0.05);
    console.log(`    at ${fixed(pause.start).padStart(6)} s  ${fixed(pause.end - pause.start)} s${isCut ? '  <- cut' : ''}`);
  }
  pieceRanges(info, chosen, info.duration).forEach((range, i) => writePiece(take, range, piecePath(lang, i + 1, out)));
}

/** Single takes are not cut apart; like every piece they keep at most 0.15 s of silence at each end. */
function takeSingles(singles, lang, out) {
  console.log(`\n[${lang}] six single takes, not cut apart`);
  singles.forEach((path, i) => {
    const info = silencesOf(path);
    const [range] = pieceRanges(info, [], info.duration);
    console.log(`    take ${i + 1}: ${fixed(info.duration)} s, silence trimmed to ${fixed(range.to - range.from)} s`);
    writePiece(path, range, piecePath(lang, i + 1, out));
  });
}

/** Requirement 7: the speaking rate of each piece against the mean of its language, plus the level at both edges. */
function inspect(lang, out) {
  const narration = content(`${lang}.json`).narration;
  const lengths = SCENES.map((n) => decodedSeconds(piecePath(lang, n, out)));
  const { rows, mean, ok } = checkTempo(lengths, narration.map((s) => countWords(s.join(' '))));
  console.log(`  speaking rate, mean ${fixed(mean)} words/s:`);
  for (const row of rows) {
    const path = piecePath(lang, row.scene, out);
    const edges = [peakDb(path, 0, 0.05), peakDb(path, Math.max(0, row.seconds - 0.05), 0.05)];
    console.log(`    scene ${row.scene}: ${fixed(row.seconds)} s, ${String(row.words).padStart(2)} words, ${fixed(row.rate)} words/s, `
      + `${row.deviation >= 0 ? '+' : ''}${fixed(row.deviation * 100, 0)} %${row.off ? '  <- more than 40 % off' : ''}; `
      + `peak in the first/last 50 ms ${fixed(edges[0], 1)} / ${fixed(edges[1], 1)} dB`);
  }
  if (!ok) throw new Error(`${lang}: the speaking rate of a piece is more than 40 % off the mean, so the cut is wrong.`);
  return lengths;
}

function accents(out) {
  const tone = (expression, seconds, name) => ffmpeg(['-f', 'lavfi', '-i', `aevalsrc=${expression}:s=48000:d=${seconds}`,
    '-af', `afade=t=in:st=0:d=0.004,afade=t=out:st=${seconds - 0.03}:d=0.03`, '-c:a', 'libmp3lame', '-b:a', '128k', ...CLEAN, join(out, name)]);
  tone("'0.11*sin(2*PI*392*t)*exp(-24*t)'", 0.18, 'accent-mark.mp3');
  tone("'0.07*sin(2*PI*880*t)*exp(-32*t)+0.04*sin(2*PI*1320*t)*exp(-40*t)'", 0.14, 'accent-check.mp3');
}

function main() {
  const [argument] = process.argv.slice(2);
  if (!argument) throw new Error('Usage: npm run audio -- <folder with the supplied recordings>');
  const folder = resolveFolder(argument);
  const sources = Object.fromEntries(LANGS.map((lang) => [lang, sourcesFor(folder, lang)]));

  // Everything is written aside first; the repository changes only when both languages pass.
  const out = mkdtempSync(join(tmpdir(), 'film-audio-'));
  try {
    const lengths = {};
    for (const lang of LANGS) {
      mkdirSync(join(out, lang), { recursive: true });
      if (sources[lang].singles) takeSingles(sources[lang].singles, lang, out);
      else cutTake(sources[lang].take, lang, out);
      lengths[lang] = inspect(lang, out);
    }
    accents(out);

    const timeline = computeTimeline(scenes, lengths);
    const music = join(folder, 'music.mp3');
    const hasMusic = existsSync(music);
    if (hasMusic) {
      const seconds = timeline.totalSeconds + MUSIC_EXTRA_SECONDS;
      if (decodedSeconds(music) < seconds) throw new Error(`music.mp3 is shorter than the film plus ${MUSIC_EXTRA_SECONDS} s (${fixed(seconds)} s).`);
      ffmpeg(['-i', music, '-map', '0:a:0', '-af', `atrim=0:${seconds},asetpts=PTS-STARTPTS`,
        '-ac', '2', '-ar', '48000', '-c:a', 'libmp3lame', '-b:a', '160k', ...CLEAN, join(out, 'music.mp3')]);
      console.log(`\nmusic: the first ${fixed(seconds)} s (film ${fixed(timeline.totalSeconds)} s plus ${MUSIC_EXTRA_SECONDS} s)`);
    } else {
      console.log('\nNo music.mp3 supplied: the film will be made with voice and accents only.');
    }

    for (const lang of LANGS) {
      mkdirSync(join(AUDIO, lang), { recursive: true });
      for (const n of SCENES) copyFileSync(piecePath(lang, n, out), piecePath(lang, n));
    }
    for (const name of ['accent-mark.mp3', 'accent-check.mp3', ...(hasMusic ? ['music.mp3'] : [])]) copyFileSync(join(out, name), join(AUDIO, name));
    if (!hasMusic) rmSync(join(AUDIO, 'music.mp3'), { force: true });
    console.log('Audio written to public/audio/. Next: npm run timeline && npm run render');
  } finally {
    rmSync(out, { recursive: true, force: true });
  }
}

try {
  main();
} catch (error) {
  console.error(`\n${error.message}`);
  process.exitCode = 1;
}
