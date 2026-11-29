// A neutral grey bubble: no logo, colour or type of a real product.
import React from 'react';
import { unitText } from '../../lib/email.mjs';
import { BUBBLE, SIZE } from '../layout.js';
import { place, tint } from '../motion.js';
import { Fit } from './Fit.jsx';

const mark = (amount) => (amount > 0 ? {
  background: tint('--sv-critical', 0.2 * amount), color: `color-mix(in oklch, var(--sv-critical) ${amount * 100}%, var(--ink))`,
  boxDecorationBreak: 'clone', WebkitBoxDecorationBreak: 'clone', borderRadius: 4,
} : null);

export function ChatBubble({ content, units, red = 0, style = null }) {
  const byId = Object.fromEntries(units.map((u) => [u.id, u]));
  return (
    <div style={{ ...place(BUBBLE), height: 'auto', maxHeight: BUBBLE.h, background: 'color-mix(in oklch, var(--ink-4) 24%, var(--surface-2))', borderRadius: '8px 34px 34px 34px', color: 'var(--ink-2)', ...style }}>
      <Fit name="chat bubble" style={{ maxHeight: BUBBLE.h, padding: '34px 48px', boxSizing: 'border-box', overflow: 'hidden', fontFamily: 'var(--font-display)', fontSize: SIZE.email, lineHeight: 1.32 }}>
        {content.email.paragraphs.map((ids, p) => (
          <p key={p} style={{ margin: p === 0 ? 0 : '20px 0 0' }}>
            {ids.map((id, i) => (
              <React.Fragment key={id}>
                {i > 0 && (byId[id].role === 'closing' ? <br /> : ' ')}
                {byId[id].removedBy === 'review'
                  ? <span style={mark(red)}>{unitText(byId[id])}</span>
                  : byId[id].segments.map((s, k) => <span key={k} style={s.kind === 'invented' ? mark(red) : null}>{s.text}</span>)}
              </React.Fragment>
            ))}
          </p>
        ))}
      </Fit>
    </div>
  );
}
