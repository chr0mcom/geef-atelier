import { test } from 'node:test';
import assert from 'node:assert/strict';
import { computeTimeline, cueSeconds, soundEvents, TimelineError } from '../lib/timeline.mjs';
import { scenes } from './fixtures.mjs';

const voices = (de, en = de) => ({ de, en });
const short = [3, 3, 3, 3, 3, 3];

test('the minimum length applies when both takes are short', () => {
  const timeline = computeTimeline(scenes, voices(short));
  assert.deepEqual(timeline.scenes.map((s) => s.seconds), [8, 7, 8, 14, 7, 8]);
  assert.deepEqual(timeline.scenes.map((s) => s.frames), [240, 210, 240, 420, 210, 240]);
  assert.equal(timeline.totalFrames, 1560);
  assert.equal(timeline.totalSeconds, 52);
  assert.ok(timeline.scenes.every((s) => s.drivenBy === 'minimum'));
});

test('the longer take of the two lengthens its scene by 0.8 s, rounded up to whole frames', () => {
  const timeline = computeTimeline(scenes, voices([3, 6.72, 3, 3, 3, 3], [3, 5, 3, 3, 3, 3]));
  const ask = timeline.scenes[1];
  assert.equal(ask.drivenBy, 'de');
  assert.equal(ask.frames, 226);
  assert.equal(ask.seconds, 7.533);
  assert.equal(timeline.scenes[2].startFrame, 240 + 226);
});

test('going over 60 s is reported with the scenes that are too long, the largest first', () => {
  assert.throws(() => computeTimeline(scenes, voices([3, 12, 3, 3, 15, 3])), (error) => {
    assert.ok(error instanceof TimelineError);
    assert.match(error.message, /60 s/);
    assert.ok(error.message.indexOf('edit') < error.message.indexOf('ask'));
    return true;
  });
});

test('every voice ends at least 0.4 s before its scene does', () => {
  const timeline = computeTimeline(scenes, voices([7.6, 6.9, 7.9, 13.9, 6.9, 7.9]));
  for (const scene of timeline.scenes) assert.ok(scene.seconds - scenes.voiceOffsetSeconds - scene.voiceSeconds.de >= 0.4);
  assert.throws(() => computeTimeline({ ...scenes, voiceOffsetSeconds: 0.5 }, voices([7.6, 3, 3, 3, 3, 3])), /0\.4/);
});

test('a cue is a share of its scene or a time before its end', () => {
  assert.equal(cueSeconds({ at: 0.5 }, 14), 7);
  assert.equal(cueSeconds({ fromEnd: 3 }, 8), 5);
  assert.throws(() => cueSeconds({ at: 1.2 }, 8), TimelineError);
  assert.throws(() => cueSeconds({ fromEnd: 9 }, 8), TimelineError);
});

test('the accents sound where the picture marks and ticks', () => {
  const events = soundEvents(scenes, computeTimeline(scenes, voices(short)));
  assert.deepEqual(events.map((e) => e.sound), ['mark', 'mark', 'check', 'check', 'check', 'check']);
  assert.ok(events[0].atSeconds < 8);
  assert.ok(events[1].atSeconds > 8 + 7 + 8 && events[5].atSeconds < 8 + 7 + 8 + 14);
});
