import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { applicationAssets, fileState } from '../scripts/shell/manifest.mjs';
import { liesIn, replaceFile, replaceFiles } from '../scripts/shell/paths.mjs';
import { changedInputs, filmProblems, MAX_FILM_BYTES } from '../lib/checks.mjs';
import { chooseSources } from '../lib/sources.mjs';
import { errorLines } from '../lib/ffmpeglog.mjs';
import { limiterCeilingDb, loudnessRange } from '../lib/mix.mjs';

test('six single takes win over one take; some of six or nothing at all stop with a clear message', () => {
  const folder = (...names) => (name) => names.includes(name);
  const six = [1, 2, 3, 4, 5, 6].map((n) => `voice-de-${n}.mp3`);
  assert.deepEqual(chooseSources('de', folder(...six, 'voice-de.mp3')), { singles: six });
  assert.deepEqual(chooseSources('de', folder('voice-de.mp3')), { take: 'voice-de.mp3' });
  assert.throws(() => chooseSources('de', folder(...six.slice(0, 3), 'voice-de.mp3')), /all six or none/);
  assert.throws(() => chooseSources('en', folder('voice-de.mp3')), /voice-en\.mp3 .*missing|missing.*voice-en\.mp3/);
});

const good = {
  bytes: 3_000_000, integrated: -16.2, truePeak: -1.6,
  streams: [{ codec_type: 'video', codec_name: 'h264', pix_fmt: 'yuv420p' }, { codec_type: 'audio', codec_name: 'aac' }],
};

test('a film is shipped only when size, streams, loudness and peak are right', () => {
  assert.deepEqual(filmProblems(good), []);
  assert.equal(filmProblems({ ...good, bytes: MAX_FILM_BYTES + 1 }).length, 1);
  assert.equal(filmProblems({ ...good, integrated: -17.1 }).length, 1);
  assert.equal(filmProblems({ ...good, truePeak: -0.9 }).length, 1);
  assert.equal(filmProblems({ ...good, streams: [good.streams[0]] }).length, 1);
  assert.equal(filmProblems({ ...good, streams: [{ ...good.streams[0], pix_fmt: 'yuv444p' }, good.streams[1]] }).length, 1);
});

test('inputs that change while the film renders are named', () => {
  assert.deepEqual(changedInputs({ a: '1', b: '2' }, { a: '1', b: '2' }), []);
  assert.deepEqual(changedInputs({ a: '1', b: '2' }, { a: '1', b: '3', c: '4' }), ['b', 'c']);
  assert.deepEqual(changedInputs({ a: '1' }, {}), ['a']);
});

test('the limiter leaves room for the gain to -16 LUFS and the range is never below the default of the film', () => {
  assert.equal(limiterCeilingDb(-18), -3.8);
  assert.equal(loudnessRange(6), 11);
  assert.equal(loudnessRange(18.2), 20);
  assert.equal(loudnessRange(70), 50);
});

test('an ffmpeg error is reported without the tags of the files it read', () => {
  const report = "Input #0, mp3, from 'a.mp3':\n  Metadata:\n    comment         : private words\n    artist : somebody\n"
    + "[afade @ 0x1] Value 5 for parameter 'st' out of range\nError initializing filter\n";
  const shown = errorLines(report);
  assert.match(shown, /out of range/);
  assert.match(shown, /Error initializing/);
  assert.doesNotMatch(shown, /private words|somebody/);
});

test('an input that is changed and changed back while the film renders is still named', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-state-'));
  try {
    const file = join(dir, 'ui.json');
    writeFileSync(file, 'shown');
    const before = fileState([file], dir);
    await new Promise((resolve) => setTimeout(resolve, 30));
    writeFileSync(file, 'something else');
    writeFileSync(file, 'shown');
    const after = fileState([file], dir);
    assert.equal(after.checksums['ui.json'], before.checksums['ui.json']);
    assert.deepEqual(changedInputs(before.stamps, after.stamps), ['ui.json']);
    assert.deepEqual(changedInputs(after.stamps, fileState([file], dir).stamps), []);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('a trial rendering may never be aimed at the folder of the shipped film', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-target-'));
  try {
    const media = join(dir, 'wwwroot', 'media');
    mkdirSync(media, { recursive: true });
    symlinkSync(media, join(dir, 'link'));
    for (const target of [media, join(media, 'sub', 'deeper'), join(dir, 'link'), join(dir, 'link', 'new'), `${media}/../media`]) {
      assert.equal(liesIn(target, media), true, target);
    }
    for (const target of [join(dir, 'trial'), join(dir, 'wwwroot'), `${media}-trial`]) assert.equal(liesIn(target, media), false, target);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('copying a file never writes through a link that lies at the target', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-copy-'));
  try {
    writeFileSync(join(dir, 'shipped.mp4'), 'shipped');
    writeFileSync(join(dir, 'trial.mp4'), 'trial');
    symlinkSync(join(dir, 'shipped.mp4'), join(dir, 'target.mp4'));
    replaceFile(join(dir, 'trial.mp4'), join(dir, 'target.mp4'));
    assert.equal(readFileSync(join(dir, 'shipped.mp4'), 'utf8'), 'shipped');
    assert.equal(readFileSync(join(dir, 'target.mp4'), 'utf8'), 'trial');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('an input that is a link is refused, since what it points to can be swapped unseen', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-link-'));
  try {
    writeFileSync(join(dir, 'real.json'), '{}');
    symlinkSync(join(dir, 'real.json'), join(dir, 'ui.json'));
    assert.throws(() => fileState([join(dir, 'ui.json')], dir), /link/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('the fonts and the brand mark the film takes from the application are listed for the manifest', () => {
  const assets = applicationAssets();
  assert.ok(assets.includes('fonts/Geist-VariableFont_wght.woff2'));
  assert.ok(assets.includes('img/brand/mark-dark.png'));
  assert.equal(assets.filter((name) => name.startsWith('fonts/')).length, 5);
});

test('a copy that fails leaves the file that was there', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-keep-'));
  try {
    writeFileSync(join(dir, 'shipped.mp4'), 'shipped');
    assert.throws(() => replaceFile(join(dir, 'does-not-exist.mp4'), join(dir, 'shipped.mp4')));
    assert.equal(readFileSync(join(dir, 'shipped.mp4'), 'utf8'), 'shipped');
    assert.deepEqual(readdirSync(dir), ['shipped.mp4']);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('several files are replaced all together or not at all', () => {
  const dir = mkdtempSync(join(tmpdir(), 'film-all-'));
  try {
    for (const name of ['de.mp4', 'en.mp4']) writeFileSync(join(dir, name), 'old');
    writeFileSync(join(dir, 'new-de'), 'new');
    assert.throws(() => replaceFiles([[join(dir, 'new-de'), join(dir, 'de.mp4')], [join(dir, 'does-not-exist'), join(dir, 'en.mp4')]]));
    assert.deepEqual(['de.mp4', 'en.mp4'].map((name) => readFileSync(join(dir, name), 'utf8')), ['old', 'old']);
    assert.deepEqual(readdirSync(dir).sort(), ['de.mp4', 'en.mp4', 'new-de']);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
