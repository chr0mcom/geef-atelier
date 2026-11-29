// What a finished film must satisfy, and whether its inputs stayed the same while it was made. Pure.
import { FILM_TARGET } from './mix.mjs';

export const MAX_FILM_BYTES = 5_000_000;
const LOUDNESS_TOLERANCE = 1;
const PEAK_LIMIT = -1;

/** The reasons a film must not be shipped; empty when there are none. */
export function filmProblems({ bytes, integrated, truePeak, streams }) {
  const problems = [];
  const video = streams.find((s) => s.codec_type === 'video');
  const audio = streams.find((s) => s.codec_type === 'audio');
  if (streams.length !== 2 || video?.codec_name !== 'h264' || video?.pix_fmt !== 'yuv420p' || audio?.codec_name !== 'aac') {
    problems.push(`unexpected streams: ${streams.map((s) => `${s.codec_type} ${s.codec_name} ${s.pix_fmt ?? ''}`.trim()).join(', ')}`);
  }
  if (bytes > MAX_FILM_BYTES) problems.push(`larger than 5 MB (${bytes} bytes)`);
  if (!(Math.abs(integrated - FILM_TARGET.integrated) <= LOUDNESS_TOLERANCE)) problems.push(`loudness ${integrated} LUFS misses ${FILM_TARGET.integrated} LUFS`);
  if (!(truePeak <= PEAK_LIMIT)) problems.push(`true peak ${truePeak} dBFS is above ${PEAK_LIMIT} dBFS`);
  return problems;
}

/** The names whose checksum differs between two readings, or that appear in only one of them. */
export const changedInputs = (before, after) =>
  [...new Set([...Object.keys(before), ...Object.keys(after)])].filter((name) => before[name] !== after[name]).sort();
