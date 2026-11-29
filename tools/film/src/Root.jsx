// One composition per language; texts, cues and timeline come in as properties.
import React from 'react';
import { Composition } from 'remotion';
import de from '../content/de.json';
import en from '../content/en.json';
import scenes from '../content/scenes.json';
import ui from '../content/ui.json';
import timeline from '../timeline.json';
import { Film } from './Film.jsx';

export function Root() {
  return [de, en].map((content) => (
    <Composition key={content.lang} id={`film-${content.lang}`} component={Film} width={1920} height={1080} fps={timeline.fps}
      durationInFrames={timeline.totalFrames} defaultProps={{ content, ui, scenes, timeline }} />
  ));
}
