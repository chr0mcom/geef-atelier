import { test } from 'node:test';
import assert from 'node:assert/strict';
import { buildCaptions, toVtt } from '../lib/captions.mjs';
import { computeTimeline } from '../lib/timeline.mjs';
import { classifySilences, pieceRanges, selectConfirmedCuts } from '../lib/cut.mjs';
import { de, en, scenes, cuts, measured, asSilences } from './fixtures.mjs';

/** The six pieces of a supplied take with their lengths and the pauses inside them, in piece time. */
function pieces(lang) {
  const classified = classifySilences(asSilences(measured[lang].pairs), measured[lang].duration);
  return pieceRanges(classified, selectConfirmedCuts(cuts.confirmed[lang], cuts.confirmed[lang].sha256), measured[lang].duration)
    .map((r) => ({
      seconds: r.to - r.from,
      pauses: classified.inner.filter((p) => p.start > r.from + 0.2 && p.end < r.to - 0.2)
        .map((p) => ({ start: p.start - r.from, end: p.end - r.from, length: p.length })),
    }));
}

const timeline = computeTimeline(scenes, { de: pieces('de').map((p) => p.seconds), en: pieces('en').map((p) => p.seconds) });
const build = (content) => buildCaptions({ narration: content.narration, timeline, pieces: pieces(content.lang), voiceOffset: scenes.voiceOffsetSeconds });

test('every sentence of the narration becomes one caption, in order and without overlap', () => {
  for (const content of [de, en]) {
    const cues = build(content);
    assert.deepEqual(cues.map((c) => c.text), content.narration.flat());
    for (let i = 0; i < cues.length; i++) {
      assert.ok(cues[i].end > cues[i].start + 0.5, `caption ${i} is too short`);
      if (i > 0) assert.ok(cues[i].start >= cues[i - 1].end - 1e-9);
    }
  }
});

test('every caption stays inside the scene its sentence belongs to', () => {
  for (const content of [de, en]) {
    const cues = build(content);
    let index = 0;
    content.narration.forEach((sentences, i) => {
      const scene = timeline.scenes[i];
      const from = scene.startFrame / timeline.fps;
      for (const _ of sentences) {
        assert.ok(cues[index].start >= from && cues[index].end <= from + scene.seconds + 1e-3);
        index++;
      }
    });
  }
});

test('sentence borders sit in the real pauses of the supplied takes', () => {
  // Sentence starts inside scene 4, read off the pauses of the two takes (take time).
  const expected = { de: [20.5825, 23.7676, 26.7402], en: [16.8483, 19.4535, 21.968] };
  for (const content of [de, en]) {
    const lang = content.lang;
    const range = pieceRanges(classifySilences(asSilences(measured[lang].pairs), measured[lang].duration),
      selectConfirmedCuts(cuts.confirmed[lang], cuts.confirmed[lang].sha256), measured[lang].duration)[3];
    const sceneStart = timeline.scenes[3].startFrame / timeline.fps;
    const first = content.narration.slice(0, 3).flat().length;
    const starts = build(content).slice(first + 1, first + 4).map((c) => c.start);
    expected[lang].forEach((take, k) => {
      const at = sceneStart + scenes.voiceOffsetSeconds + (take - range.from);
      assert.ok(Math.abs(starts[k] - at) < 0.05, `${lang} sentence ${k + 2}: ${starts[k].toFixed(2)} instead of ${at.toFixed(2)}`);
    });
  }
});

test('a sentence border also snaps to a pause that lies up to 0.9 s from the estimate', () => {
  // Scene 2 in English: "Atelier asks first." is spoken more slowly than its share of the characters suggests.
  const range = pieceRanges(classifySilences(asSilences(measured.en.pairs), measured.en.duration),
    selectConfirmedCuts(cuts.confirmed.en, cuts.confirmed.en.sha256), measured.en.duration)[1];
  const expected = timeline.scenes[1].startFrame / timeline.fps + scenes.voiceOffsetSeconds + (6.72873 - range.from);
  const first = en.narration[0].length;
  assert.ok(Math.abs(build(en)[first].end - expected) < 0.05, `${build(en)[first].end} instead of ${expected}`);
});

test('writes WebVTT', () => {
  assert.equal(toVtt([{ start: 0.3, end: 2.5, text: 'One.' }, { start: 61.002, end: 62, text: 'Two & <three>.' }]),
    'WEBVTT\n\n00:00:00.300 --> 00:00:02.500\nOne.\n\n00:01:01.002 --> 00:01:02.000\nTwo &amp; &lt;three&gt;.\n');
});

test('a short piece with a long first sentence never gives a caption that runs backwards', () => {
  const short = { fps: 30, scenes: [{ startFrame: 0, frames: 240 }] };
  const cues = buildCaptions({ narration: [['x'.repeat(60), 'ab', 'cd']], timeline: short, pieces: [{ seconds: 2, pauses: [] }], voiceOffset: 0.3 });
  for (const cue of cues) assert.ok(cue.end - cue.start >= 0.5 - 1e-9, `${cue.start} to ${cue.end}`);
  assert.ok(cues.at(-1).end <= 2.3 + 1e-9);
});

test('a piece too short for its sentences is reported instead of cramming them in', () => {
  const short = { fps: 30, scenes: [{ startFrame: 0, frames: 240 }] };
  assert.throws(() => buildCaptions({ narration: [['a', 'b', 'c']], timeline: short, pieces: [{ seconds: 1.2, pauses: [] }], voiceOffset: 0.3 }), /too short/);
});
