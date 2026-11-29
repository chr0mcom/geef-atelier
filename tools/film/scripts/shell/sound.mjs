// Mixes the sound track of one language and brings it to -16 LUFS without clipping.
import { join } from 'node:path';
import { FILM_TARGET, VOICE_TARGET_LUFS, buildMix, limiterCeilingDb, loudnessRange, musicGainDb, voiceGainDb } from '../../lib/mix.mjs';
import { ffmpeg, loudness } from './ffmpeg.mjs';

const PCM = ['-ar', '48000', '-ac', '2', '-c:a', 'pcm_f32le'];

function spokenLevel(pieces, work) {
  const joined = join(work, 'voice-only.wav');
  ffmpeg([...pieces.flatMap((p) => ['-i', p]), '-filter_complex', `${pieces.map((_, i) => `[${i}:a]`).join('')}concat=n=${pieces.length}:v=0:a=1[v]`,
    '-map', '[v]', ...PCM, joined]);
  return loudness(joined).integrated;
}

const loudnormJson = (report) => JSON.parse(report.slice(report.lastIndexOf('{'), report.lastIndexOf('}') + 1));

const measure = (path, lra) => loudnormJson(ffmpeg(['-i', path, '-af',
  `loudnorm=I=${FILM_TARGET.integrated}:TP=${FILM_TARGET.truePeak}:LRA=${lra}:print_format=json`, '-f', 'null', '-']));

/**
 * Two-pass loudness normalisation that stays linear, so the quiet music never pumps. If the plain gain would push a peak over
 * the limit, the peaks are limited first (once) and the result is measured again.
 */
function normalise(premix, output, work) {
  let source = premix;
  let first = measure(source, 20);
  const ceiling = limiterCeilingDb(Number(first.input_i));
  let limited = false;
  if (Number(first.input_tp) > ceiling) {
    source = join(work, 'limited.wav');
    ffmpeg(['-i', premix, '-af', `aresample=192000,alimiter=limit=${Math.pow(10, ceiling / 20).toFixed(5)}:attack=4:release=60:level=disabled,aresample=48000`, ...PCM, source]);
    first = measure(source, 20);
    limited = true;
  }
  const lra = loudnessRange(Number(first.input_lra));
  const second = loudnormJson(ffmpeg(['-i', source, '-af',
    `loudnorm=I=${FILM_TARGET.integrated}:TP=${FILM_TARGET.truePeak}:LRA=${lra}:linear=true:measured_I=${first.input_i}`
    + `:measured_TP=${first.input_tp}:measured_LRA=${first.input_lra}:measured_thresh=${first.input_thresh}:offset=${first.target_offset}`
    + ':print_format=json,aresample=48000', ...PCM, output]));
  if (second.normalization_type !== 'linear') throw new Error(`Loudness normalisation fell back to ${second.normalization_type} mode; the music would pump.`);
  return { limited, mode: second.normalization_type };
}

export function soundTrack({ pieces, voiceTimes, sounds, music, totalSeconds, work }) {
  const level = spokenLevel(pieces, work);
  const voiceGain = voiceGainDb(level);
  const musicGain = music ? musicGainDb({ measuredLufs: loudness(music).integrated }) : null;
  const { inputs, filter } = buildMix({
    voices: pieces.map((path, i) => ({ path, atSeconds: voiceTimes[i] })), sounds,
    music: music ? { path: music, gain: musicGain } : null, totalSeconds, voiceGain,
  });
  const premix = join(work, 'premix.wav');
  ffmpeg([...inputs.flatMap((p) => ['-i', p]), '-filter_complex', filter, '-map', '[mix]', ...PCM, premix]);
  const output = join(work, 'sound.wav');
  const result = normalise(premix, output, work);
  return { path: output, voiceLevel: level, voiceGain, voiceTarget: VOICE_TARGET_LUFS, musicGain, ...result };
}
