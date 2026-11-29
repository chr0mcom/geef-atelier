// Cutting a voice take into the six scene pieces (specification A.5). Pure: no file access, no ffmpeg.

export class CutError extends Error {}

/** Parses the values ffmpeg's silencedetect filter measured. A silence still open at the end lasts to the end of the file. */
export function parseSilences(report, duration) {
  const silences = [];
  let start = null;
  for (const match of report.matchAll(/^lavfi\.silence_(start|end|duration)=(-?[0-9]+(?:\.[0-9]+)?(?:e[+-]?[0-9]+)?)$/gm)) {
    const at = Number(match[2]);
    if (match[1] === 'duration') {
      // The times are rounded; the length ffmpeg measured is exact, which counts at the limit of 0.9 s.
      if (silences.length) silences.at(-1).length = at;
    } else if (match[1] === 'start') start = at;
    else if (start !== null) {
      silences.push({ start, end: at, length: at - start });
      start = null;
    }
  }
  if (start !== null) silences.push({ start, end: duration, length: duration - start });
  return silences;
}

/** Separates the silence at the start and the end of the take from the pauses inside it; only those can be cuts. */
export function classifySilences(silences, duration, edge = 0.1) {
  let speechStart = 0;
  let speechEnd = duration;
  const inner = [];
  for (const silence of silences) {
    if (silence.start <= edge) speechStart = silence.end;
    else if (silence.end >= duration - edge) speechEnd = silence.start;
    else inner.push(silence);
  }
  return { speechStart, speechEnd, inner };
}

const seconds = (value) => value.toFixed(2);
const describe = (pause) => `${seconds(pause.start)} s (${seconds(pause.length)} s)`;

/** The rule of A.5: the five longest pauses, each at least 0.9 s, and the sixth at least 0.3 s shorter than any of them. */
export function selectStrictCuts(inner, { count = 5, minLength = 0.9, minGap = 0.3 } = {}) {
  // Lengths are differences of times: a pause of exactly 0.9 s must not fail by a rounding error.
  const slack = 1e-6;
  const ranked = [...inner].sort((a, b) => b.length - a.length);
  if (ranked.length < count) throw new CutError(`Only ${ranked.length} pauses found, ${count} are needed.`);
  const chosen = ranked.slice(0, count).sort((a, b) => a.start - b.start);
  const shortest = ranked[count - 1];
  const found = `The five longest pauses start at ${chosen.map(describe).join(', ')}.`;
  if (shortest.length < minLength - slack) {
    throw new CutError(`The cut is unsure: the pause at ${describe(shortest)} is shorter than ${minLength} s. ${found}`);
  }
  const next = ranked[count];
  if (next && shortest.length - next.length < minGap - slack) {
    throw new CutError(`The cut is unsure: the pause at ${describe(next)} is less than ${minGap} s shorter than the one at ${describe(shortest)}. ${found}`);
  }
  return chosen;
}

/**
 * Cut points a person confirmed by listening. They hold only for the very file they were confirmed for;
 * for any other file the result is null and the strict rule applies.
 */
export function selectConfirmedCuts(entry, sha256) {
  if (!entry || entry.sha256 !== sha256) return null;
  const pauses = entry.pauses ?? [];
  const ordered = pauses.every(([start, end], i) => end > start && (i === 0 || start > pauses[i - 1][1]));
  if (pauses.length !== 5 || !ordered) throw new CutError('Confirmed cuts must be five pauses in rising order, each as [start, end].');
  return pauses.map(([start, end]) => ({ start, end, length: end - start }));
}

/** The six pieces: speech with at most `keep` seconds of silence before and after it. */
export function pieceRanges({ speechStart, speechEnd }, cuts, duration, keep = 0.15) {
  const starts = [speechStart, ...cuts.map((c) => c.end)];
  const ends = [...cuts.map((c) => c.start), speechEnd];
  return starts.map((start, i) => ({ from: Math.max(0, start - keep), to: Math.min(duration, ends[i] + keep) }));
}
