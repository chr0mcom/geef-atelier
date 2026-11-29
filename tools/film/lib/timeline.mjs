// Scene lengths are data (specification A.6). Pure and usable in the browser bundle.

export class TimelineError extends Error {}

const round = (value) => Math.round(value * 1000) / 1000;
const frameCount = (seconds, fps) => Math.ceil(seconds * fps - 1e-6);

/** Length of a scene: the larger of its minimum and the longer take plus the padding, rounded up to whole frames. */
export function computeTimeline(config, voiceSeconds) {
  const { fps, maxSeconds, voiceOffsetSeconds, voicePaddingSeconds, minVoiceTailSeconds } = config;
  let startFrame = 0;
  const scenes = config.scenes.map((scene, i) => {
    const takes = Object.entries(voiceSeconds).map(([lang, list]) => [lang, list[i]]);
    const [longestLang, longest] = takes.reduce((a, b) => (b[1] > a[1] ? b : a));
    const needed = longest + voicePaddingSeconds;
    const drivenBy = needed > scene.minSeconds + 1e-9 ? longestLang : 'minimum';
    const frames = frameCount(Math.max(scene.minSeconds, needed), fps);
    const length = frames / fps;
    if (length - voiceOffsetSeconds - longest < minVoiceTailSeconds - 1e-6) {
      throw new TimelineError(`Scene ${scene.id}: the voice must end at least ${minVoiceTailSeconds} s before the scene does.`);
    }
    const result = {
      id: scene.id, startFrame, frames, seconds: round(length), minSeconds: scene.minSeconds,
      voiceSeconds: Object.fromEntries(takes.map(([lang, value]) => [lang, round(value)])), drivenBy,
    };
    startFrame += frames;
    return result;
  });
  const totalFrames = startFrame;
  if (totalFrames > maxSeconds * fps) {
    const tooLong = scenes.filter((s) => s.drivenBy !== 'minimum').sort((a, b) => (b.seconds - b.minSeconds) - (a.seconds - a.minSeconds));
    const named = tooLong.length ? tooLong : [...scenes].sort((a, b) => b.seconds - a.seconds).slice(0, 1);
    const list = named.map((s) => `${s.id} ${s.seconds} s (${round(s.seconds - s.minSeconds)} s over its minimum, ${s.drivenBy})`).join('; ');
    throw new TimelineError(`The film is ${round(totalFrames / fps)} s long, more than ${maxSeconds} s. Too long: ${list}. Do not speed up the voice.`);
  }
  return { fps, totalFrames, totalSeconds: round(totalFrames / fps), voiceOffsetSeconds, scenes };
}

/** A cue is a share of its scene (`at`) or a time before its end (`fromEnd`). */
export function cueSeconds(cue, sceneSeconds) {
  const at = cue.fromEnd === undefined ? cue.at * sceneSeconds : sceneSeconds - cue.fromEnd;
  if (!(at >= 0 && at <= sceneSeconds)) throw new TimelineError(`A cue lies outside its scene: ${JSON.stringify(cue)}.`);
  return at;
}

/** The accents of the sound track, from the same cues the picture uses. */
export function soundEvents(config, timeline) {
  return config.scenes.flatMap((scene, i) => scene.sounds.map(({ cue, sound }) => ({
    sound,
    atSeconds: round(timeline.scenes[i].startFrame / timeline.fps + cueSeconds(scene.cues[cue], timeline.scenes[i].seconds)),
  })));
}
