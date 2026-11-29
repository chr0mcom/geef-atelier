// The line at the bottom left makes the film understandable without sound.
import React from 'react';
import { CAPTION_BOX, SIZE } from '../layout.js';
import { place } from '../motion.js';
import { Fit } from './Fit.jsx';

export function Caption({ text, opacity }) {
  return (
    <Fit name="caption" style={{ ...place(CAPTION_BOX), opacity, display: 'flex', alignItems: 'center', gap: 22, overflow: 'hidden' }}>
      <span style={{ flex: '0 0 8px', height: 52, background: 'var(--hero)', borderRadius: 2 }} />
      <span style={{ fontFamily: 'var(--font-ui)', fontSize: SIZE.caption, fontWeight: 500, color: 'var(--ink)', whiteSpace: 'nowrap' }}>{text}</span>
    </Fit>
  );
}
