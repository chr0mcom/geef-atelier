// Subtitles come from the narration and the timeline, never typed by hand. Pure.

const SNAP_WINDOW = 0.9;
const MIN_SECONDS = 0.5;

/**
 * Where each sentence but the first begins inside its piece: first estimated from the share of characters, then moved to the
 * end of the longest pause nearby. No pause serves two borders, and every sentence keeps at least half a second.
 */
function borders(sentences, piece) {
  if (piece.seconds < sentences.length * MIN_SECONDS) {
    throw new Error(`A piece of ${piece.seconds.toFixed(2)} s is too short for the captions of ${sentences.length} sentences.`);
  }
  const total = sentences.reduce((sum, s) => sum + s.length, 0);
  const free = new Set(piece.pauses);
  let before = 0;
  let previous = 0;
  return sentences.slice(0, -1).map((sentence, k) => {
    before += sentence.length;
    const estimate = (before / total) * piece.seconds;
    const earliest = previous + MIN_SECONDS;
    const latest = piece.seconds - (sentences.length - 1 - k) * MIN_SECONDS;
    const near = [...free].filter((p) => Math.abs(p.end - estimate) <= SNAP_WINDOW && p.end >= earliest && p.end <= latest)
      .sort((a, b) => b.length - a.length);
    if (near.length) free.delete(near[0]);
    previous = near.length ? near[0].end : Math.min(latest, Math.max(estimate, earliest));
    return previous;
  });
}

/** One caption per sentence, inside the window in which its piece is spoken. */
export function buildCaptions({ narration, timeline, pieces, voiceOffset }) {
  return narration.flatMap((sentences, i) => {
    const base = timeline.scenes[i].startFrame / timeline.fps + voiceOffset;
    const marks = borders(sentences, pieces[i]);
    return sentences.map((text, k) => ({
      start: base + (k === 0 ? 0 : marks[k - 1]),
      end: base + (k === sentences.length - 1 ? pieces[i].seconds : marks[k]),
      text,
    }));
  });
}

const stamp = (seconds) => {
  const ms = Math.round(seconds * 1000);
  const pad = (value, width = 2) => String(value).padStart(width, '0');
  return `${pad(Math.floor(ms / 3600000))}:${pad(Math.floor(ms / 60000) % 60)}:${pad(Math.floor(ms / 1000) % 60)}.${pad(ms % 1000, 3)}`;
};

const escape = (text) => text.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');

export const toVtt = (cues) => `WEBVTT\n\n${cues.map((c) => `${stamp(c.start)} --> ${stamp(c.end)}\n${escape(c.text)}\n`).join('\n')}`;
