// The sound track as an ffmpeg filter graph (specification A.5). Pure; the voice tempo is never changed.

export const VOICE_TARGET_LUFS = -18;
export const MUSIC_BELOW_VOICE_DB = 26;
export const FILM_TARGET = { integrated: -16, truePeak: -1.5 };
const MUSIC_FADE_IN = 0.5;
const MUSIC_FADE_OUT = 2;

const round = (value) => Math.round(value * 1000) / 1000;

/** The highest peak a sound may have so that the plain gain to the film loudness stays under the true-peak limit. */
export const limiterCeilingDb = (inputLoudness) => round(FILM_TARGET.truePeak - 0.3 - (FILM_TARGET.integrated - inputLoudness));

/** The loudness range handed to loudnorm: never so narrow that it leaves its linear mode. */
export const loudnessRange = (measured) => Math.min(50, Math.max(11, Math.ceil(measured) + 1));

/** One linear gain per language brings both voices to the same level. */
export const voiceGainDb = (measuredLufs, target = VOICE_TARGET_LUFS) => round(target - measuredLufs);

export const musicGainDb = ({ measuredLufs, voiceTargetLufs = VOICE_TARGET_LUFS }) =>
  round(voiceTargetLufs - MUSIC_BELOW_VOICE_DB - measuredLufs);

/** Inputs and filter graph: voices and accents at their times, music under them, exactly as long as the film. */
export function buildMix({ voices, sounds, music, totalSeconds, voiceGain }) {
  const inputs = [];
  const chains = [];
  const labels = [];
  const add = (path, filters) => {
    const index = inputs.push(path) - 1;
    chains.push(`[${index}:a]aresample=48000,aformat=channel_layouts=stereo,${filters}[a${index}]`);
    labels.push(`[a${index}]`);
  };
  const delayed = (atSeconds) => `adelay=${Math.round(atSeconds * 1000)}:all=1`;
  for (const voice of voices) add(voice.path, `volume=${voiceGain}dB,${delayed(voice.atSeconds)}`);
  for (const sound of sounds) add(sound.path, delayed(sound.atSeconds));
  if (music) {
    add(music.path, `atrim=0:${totalSeconds},volume=${music.gain}dB,afade=t=in:st=0:d=${MUSIC_FADE_IN},`
      + `afade=t=out:st=${round(totalSeconds - MUSIC_FADE_OUT)}:d=${MUSIC_FADE_OUT}`);
  }
  const filter = `${chains.join(';')};${labels.join('')}amix=inputs=${labels.length}:normalize=0:duration=longest,`
    + `apad,atrim=0:${totalSeconds}[mix]`;
  return { inputs, filter };
}
