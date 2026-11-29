// Scene 5: close on the email, the two stock phrases are struck, disappear and the lines close up while the count runs down.
import React from 'react';
import { emailUnits, emailWordCount } from '../../lib/email.mjs';
import { Sheet } from '../components/Sheet.jsx';
import { COUNTER, SHEET, SIZE } from '../layout.js';
import { handover, mix, place, ramp } from '../motion.js';
import { Review } from './Review.jsx';

export function Edit(props) {
  const { t, cue, content, previous } = props;
  // A fade into the close layout, not a camera move.
  const { leaving, arriving } = handover(ramp(t, cue('closeUp'), 0.7));
  const units = emailUnits(content, 'draft2');
  const looks = Object.fromEntries(units.filter((u) => u.removedBy === 'styleEdit').map((u) => [u.id, {
    strike: ramp(t, cue('strike'), 0.8), fade: ramp(t, cue('fade'), 0.5), collapse: ramp(t, cue('collapse'), 0.9),
  }]));
  const before = emailWordCount(content, 'draft2');
  const after = emailWordCount(content, 'final');
  const count = Math.round(mix(before, after, ramp(t, cue('counterStart'), cue('counterEnd') - cue('counterStart'))));
  // The first number and the arrow appear when the count starts, so it never reads "61 to 61".
  const counting = ramp(t, cue('counterStart'), 0.3);
  return (
    <>
      {leaving > 0 && <div style={{ opacity: leaving }}><Review {...previous} /></div>}
      <div style={{ opacity: arriving }}>
        <Sheet name="style edit" box={SHEET.close} units={units} looks={looks} />
        <div style={{ ...place(COUNTER), display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', fontFamily: 'var(--font-mono)', fontVariantNumeric: 'tabular-nums' }}>
          <div style={{ fontSize: SIZE.counterFrom, color: 'var(--ink-3)', opacity: counting }}>{before}</div>
          <svg width="28" height="52" viewBox="0 0 14 26" style={{ margin: '10px 0', opacity: counting }}>
            <path d="M7 1 V23 M2 18 L7 24 L12 18" style={{ fill: 'none', stroke: 'var(--ink-3)', strokeWidth: 1.8 }} />
          </svg>
          <div style={{ fontSize: SIZE.counter, fontWeight: 600, color: 'var(--ink)', lineHeight: 1 }}>{count}</div>
        </div>
      </div>
    </>
  );
}
