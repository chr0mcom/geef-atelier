import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { decodedSeconds, ffmpeg, silenceReport } from '../scripts/shell/ffmpeg.mjs';
import { parseSilences, classifySilences, selectStrictCuts, selectConfirmedCuts, pieceRanges, CutError } from '../lib/cut.mjs';
import { checkTempo, countWords } from '../lib/tempo.mjs';
import { measured, asSilences, cuts, de, en } from './fixtures.mjs';

const classified = (lang) => classifySilences(asSilences(measured[lang].pairs), measured[lang].duration);

test('parses the measured silences, an open last silence ends at the end of the file', () => {
  const report = 'frame:0 pts:0 pts_time:0\nlavfi.silence_start=-0.002\nlavfi.silence_end=0.4\nlavfi.silence_duration=0.4\nlavfi.silence_start=9.5\n';
  assert.deepEqual(parseSilences(report, 10).map((s) => [s.start, s.end]), [[-0.002, 0.4], [9.5, 10]]);
});

test('silence at the edges is never a cut candidate (the German take ends with its longest silence)', () => {
  const { inner, speechStart, speechEnd } = classified('de');
  assert.equal(inner.length, 15);
  assert.equal(speechStart, 0);
  assert.equal(speechEnd, 40.9705);
  assert.ok(Math.max(...inner.map((s) => s.length)) < 0.66);
});

test('the strict rule accepts five long pauses and returns them in order', () => {
  const pauses = [[2, 3.1], [5, 5.3], [8, 9], [12, 13.2], [15, 15.4], [18, 19], [21, 22]].map(([a, b]) => ({ start: a, end: b, length: b - a }));
  assert.deepEqual(selectStrictCuts(pauses).map((p) => p.start), [2, 8, 12, 18, 21]);
});

test('the strict rule refuses the supplied takes and says where it is unsure', () => {
  for (const lang of ['de', 'en']) {
    assert.throws(() => selectStrictCuts(classified(lang).inner), (error) => error instanceof CutError && /0\.9/.test(error.message) && / s\b/.test(error.message));
  }
});

test('the strict rule refuses a sixth pause that is almost as long', () => {
  const pauses = [[1, 2.0], [3, 4.0], [5, 6.0], [7, 8.0], [9, 10.0], [11, 11.8]].map(([a, b]) => ({ start: a, end: b, length: b - a }));
  assert.throws(() => selectStrictCuts(pauses), /0\.3/);
});

test('confirmed cuts apply only to the very file they were confirmed for', () => {
  for (const lang of ['de', 'en']) {
    const entry = cuts.confirmed[lang];
    assert.equal(selectConfirmedCuts(entry, 'another-file'), null);
    const chosen = selectConfirmedCuts(entry, entry.sha256);
    assert.equal(chosen.length, 5);
    assert.deepEqual(chosen.map((p) => [p.start, p.end]), entry.pauses);
  }
});

test('confirmed cuts must be five ordered pauses', () => {
  assert.throws(() => selectConfirmedCuts({ sha256: 'x', pauses: [[1, 2]] }, 'x'), CutError);
});

test('pieces keep 0.15 s of silence and stay inside the file', () => {
  const ranges = pieceRanges(classified('de'), selectConfirmedCuts(cuts.confirmed.de, cuts.confirmed.de.sha256), measured.de.duration);
  assert.equal(ranges.length, 6);
  assert.equal(ranges[0].from, 0);
  assert.ok(Math.abs(ranges[0].to - (4.92317 + 0.15)) < 1e-9);
  assert.ok(Math.abs(ranges[1].from - (5.42517 - 0.15)) < 1e-9);
  assert.ok(Math.abs(ranges[5].to - (40.9705 + 0.15)) < 1e-9);
});

test('counts words at white space', () => {
  assert.equal(countWords("  What it doesn't know, it fills in itself. "), 8);
  assert.equal(countWords(''), 0);
});

test('the narration has 94 German and 99 English words as the specification says', () => {
  const total = (content) => content.narration.flat().reduce((sum, s) => sum + countWords(s), 0);
  assert.equal(total(de), 94);
  assert.equal(total(en), 99);
});

test('the tempo check passes the confirmed cuts and fails the cuts at the five longest pauses', () => {
  for (const [lang, content] of [['de', de], ['en', en]]) {
    const words = content.narration.map((scene) => scene.reduce((sum, s) => sum + countWords(s), 0));
    const seconds = (chosen) => pieceRanges(classified(lang), chosen, measured[lang].duration).map((r) => r.to - r.from);
    assert.equal(checkTempo(seconds(selectConfirmedCuts(cuts.confirmed[lang], cuts.confirmed[lang].sha256)), words).ok, true);
    const longest = [...classified(lang).inner].sort((a, b) => b.length - a.length).slice(0, 5).sort((a, b) => a.start - b.start);
    assert.equal(checkTempo(seconds(longest), words).ok, false);
  }
});

test('the tempo check names every piece that is more than 40 percent off', () => {
  const result = checkTempo([1, 4, 4, 4, 4, 4], [10, 10, 10, 10, 10, 10]);
  assert.equal(result.ok, false);
  assert.deepEqual(result.rows.filter((r) => r.off).map((r) => r.scene), [1]);
});

test('reads times in exponent notation, as ffmpeg prints very small ones', () => {
  const report = 'lavfi.silence_start=6.25e-05\nlavfi.silence_end=1.00005\n';
  assert.deepEqual(parseSilences(report, 10).map((s) => [s.start, s.end]), [[0.0000625, 1.00005]]);
});

test('the measurement carries no tags of the file: a tag cannot pose as a pause', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-test-'));
  try {
    const path = join(dir, 'tagged.mp3');
    // Both shapes a report can take: the lines of the filter's log and its measured values.
    const lie = '[silencedetect @ 0x1] silence_start: 0.4\n[silencedetect @ 0x1] silence_end: 1.4\nlavfi.silence_start=0.4\nlavfi.silence_end=1.4';
    ffmpeg(['-f', 'lavfi', '-i', 'sine=frequency=440:duration=2', '-metadata', `comment=x\u2028${lie}\n${lie}`,
      '-metadata', `a\n${lie}\n=b`, path]);
    assert.deepEqual(parseSilences(silenceReport(path, -35, 0.15), 2), []);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('a pause of exactly the required length and a gap of exactly the required size pass', () => {
  const pauses = [[3.0, 3.9], [5.0, 5.9], [7.0, 7.9], [9.0, 9.9], [11.0, 11.9], [13.0, 13.6]]
    .map(([start, end]) => ({ start, end, length: end - start }));
  assert.equal(selectStrictCuts(pauses).length, 5);
});

test('a single take keeps at most 0.15 s of silence at each end and is not cut', () => {
  const [range, ...more] = pieceRanges({ speechStart: 1, speechEnd: 5 }, [], 7);
  assert.equal(more.length, 0);
  assert.deepEqual([range.from.toFixed(2), range.to.toFixed(2)], ['0.85', '5.15']);
});

test('a pause takes the length ffmpeg measured, not the difference of its rounded times', () => {
  const [pause] = parseSilences('lavfi.silence_start=9.87654\nlavfi.silence_end=10.7765\nlavfi.silence_duration=0.9\n', 20);
  assert.equal(pause.length, 0.9);
});

test('a broken recording is reported by its name, never with the folder it lies in', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-broken-'));
  try {
    const path = join(dir, 'voice-de.mp3');
    writeFileSync(path, 'not audio');
    for (const read of [() => decodedSeconds(path), () => silenceReport(path, -35, 0.15), () => ffmpeg(['-i', path, '-f', 'null', '-'])]) {
      assert.throws(read, (error) => /voice-de\.mp3/.test(error.message) && !error.message.includes(dir));
    }
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('a missing ffmpeg is named as the cause', () => {
  const path = process.env.PATH;
  process.env.PATH = '';
  try {
    for (const call of [() => decodedSeconds('a.mp3'), () => ffmpeg(['-version'])]) assert.throws(call, /could not be started.*ENOENT/);
  } finally {
    process.env.PATH = path;
  }
});
