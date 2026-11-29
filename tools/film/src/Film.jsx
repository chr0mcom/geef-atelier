// The film: six scenes whose lengths come from the timeline, each with its line at the bottom left.
import React from 'react';
import { AbsoluteFill, useCurrentFrame, useVideoConfig } from 'remotion';
import { cueSeconds } from '../lib/timeline.mjs';
import { Caption } from './components/Caption.jsx';
import { useFonts } from './fonts.js';
import theme from './generated/theme.json';
import { ramp } from './motion.js';
import { Ask } from './scenes/Ask.jsx';
import { Chatbot } from './scenes/Chatbot.jsx';
import { Draft } from './scenes/Draft.jsx';
import { Edit } from './scenes/Edit.jsx';
import { Result } from './scenes/Result.jsx';
import { Review } from './scenes/Review.jsx';

const SCENES = { chatbot: Chatbot, ask: Ask, draft: Draft, review: Review, edit: Edit, result: Result };

export function Film({ content, ui, scenes, timeline }) {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  const ready = useFonts();
  if (!ready) return null;

  const found = timeline.scenes.findIndex((s) => frame < s.startFrame + s.frames);
  const index = found < 0 ? timeline.scenes.length - 1 : found;

  /** What scene `i` gets at `t` seconds into it. */
  const propsOf = (i, t) => {
    const config = scenes.scenes[i];
    const seconds = timeline.scenes[i].seconds;
    return { t, seconds, content, ui, cue: (name) => cueSeconds(config.cues[name], seconds) };
  };

  const t = (frame - timeline.scenes[index].startFrame) / fps;
  const props = propsOf(index, t);
  const id = timeline.scenes[index].id;
  const Scene = SCENES[id];
  const previous = index > 0 ? propsOf(index - 1, timeline.scenes[index - 1].seconds) : null;
  const endCard = id === 'result' ? ramp(t, props.cue('endCard'), 0.35) : 0;

  return (
    <AbsoluteFill style={{ ...theme.vars, background: 'var(--bg)', color: 'var(--ink)', textRendering: 'geometricPrecision' }}>
      <Scene {...props} previous={previous} />
      {endCard < 1 && <Caption text={content.captions[id]} opacity={ramp(t, props.cue('caption'), 0.35) * (1 - endCard)} />}
    </AbsoluteFill>
  );
}
