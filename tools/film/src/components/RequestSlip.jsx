// The request as the person typed it. The untyped rest keeps its place, so nothing jumps while it types.
import React from 'react';
import { REQUEST, SIZE } from '../layout.js';
import { place } from '../motion.js';
import { Fit } from './Fit.jsx';

export function RequestSlip({ text, typed = 1, caret = false }) {
  const count = Math.round(text.length * typed);
  return (
    <div style={{ ...place(REQUEST), background: 'var(--surface-2)', border: '1px solid var(--hairline-soft)', borderLeft: '6px solid var(--hero)', borderRadius: 6 }}>
      <Fit name="request" style={{ position: 'absolute', inset: 0, padding: '28px 40px', boxSizing: 'border-box', overflow: 'hidden', fontFamily: 'var(--font-display)', fontSize: SIZE.request, lineHeight: 1.4, color: 'var(--ink)' }}>
        <span>{text.slice(0, count)}</span>
        {caret && <span style={{ display: 'inline-block', width: 3, height: 40, margin: '0 -3px -7px 0', background: 'var(--hero)' }} />}
        <span style={{ color: 'transparent' }}>{text.slice(count)}</span>
      </Fit>
    </div>
  );
}
