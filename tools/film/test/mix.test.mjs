import { test } from 'node:test';
import assert from 'node:assert/strict';
import { buildMix, voiceGainDb, musicGainDb, MUSIC_BELOW_VOICE_DB } from '../lib/mix.mjs';

const base = {
  voices: Array.from({ length: 6 }, (_, i) => ({ path: `v${i + 1}.mp3`, atSeconds: i * 8 + 0.3 })),
  sounds: [{ path: 'accent-mark.mp3', atSeconds: 4.5 }, { path: 'accent-check.mp3', atSeconds: 30 }],
  totalSeconds: 52.533, voiceGain: 1.2, music: { path: 'music.mp3', gain: -27 },
};

test('with music: delayed voices and accents, music faded in 0.5 s and out over the last 2 s, exact length', () => {
  const { inputs, filter } = buildMix(base);
  assert.deepEqual(inputs, ['v1.mp3', 'v2.mp3', 'v3.mp3', 'v4.mp3', 'v5.mp3', 'v6.mp3', 'accent-mark.mp3', 'accent-check.mp3', 'music.mp3']);
  assert.match(filter, /adelay=300:all=1/);
  assert.match(filter, /adelay=4500:all=1/);
  assert.match(filter, /volume=-27dB/);
  assert.match(filter, /afade=t=in:st=0:d=0\.5/);
  assert.match(filter, /afade=t=out:st=50\.533:d=2/);
  assert.match(filter, /amix=inputs=9:normalize=0/);
  assert.match(filter, /atrim=0:52\.533/);
  assert.doesNotMatch(filter, /atempo/);
});

test('without music the film is mixed from voice and accents alone', () => {
  const { inputs, filter } = buildMix({ ...base, music: null });
  assert.equal(inputs.length, 8);
  assert.match(filter, /amix=inputs=8:normalize=0/);
  assert.doesNotMatch(filter, /afade=t=out/);
});

test('both languages are brought to one voice level and the music sits 26 dB below it', () => {
  assert.equal(voiceGainDb(-24.3, -18), 6.3);
  assert.equal(musicGainDb({ measuredLufs: -16, voiceTargetLufs: -18 }), -18 - MUSIC_BELOW_VOICE_DB + 16);
});
