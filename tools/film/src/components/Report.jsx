// "What was checked" and the open points, as the result page names them.
import React from 'react';
import { OPEN_POINTS, REPORT, SIZE } from '../layout.js';
import { place, tint } from '../motion.js';
import { Fit } from './Fit.jsx';

const panel = (box, opacity) => ({
  ...place(box), height: 'auto', opacity, transform: `translateY(${(1 - opacity) * 14}px)`,
  background: 'var(--surface-2)', border: '2px solid var(--hairline-soft)', borderRadius: 8,
});
const inner = (maxHeight) => ({ maxHeight, padding: '26px 30px', boxSizing: 'border-box', overflow: 'hidden', fontFamily: 'var(--font-ui)' });
const heading = { fontSize: SIZE.cardTitle, fontWeight: 600, color: 'var(--ink)', lineHeight: 1.2 };

export function CheckedBox({ ui, opacity, facts }) {
  return (
    <div style={panel(REPORT, opacity)}>
      <Fit name="what was checked" style={inner(REPORT.h)}>
        <div style={heading}>{ui.report.heading}</div>
        <p style={{ margin: '18px 0 0', fontSize: SIZE.report, lineHeight: 1.34, color: 'var(--ink-2)' }}>{ui.report.review}</p>
        <p style={{ margin: '18px 0 0', fontSize: SIZE.report, lineHeight: 1.34, color: 'var(--ink-2)', opacity: facts }}>{ui.report.facts}</p>
      </Fit>
    </div>
  );
}

export function OpenPointsBox({ ui, gaps, opacity, exports }) {
  return (
    <div style={panel(OPEN_POINTS, opacity)}>
      <Fit name="open points" style={inner(OPEN_POINTS.h)}>
        <div style={heading}>{ui.result.openPoints}</div>
        <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-start', gap: 9, marginTop: 14 }}>
          {gaps.map((gap) => (
            <span key={gap} style={{ fontFamily: 'var(--font-display)', fontSize: SIZE.note, lineHeight: 1.25, padding: '3px 10px', borderRadius: 4, color: 'var(--ink)', background: tint('--sv-minor', 0.4), whiteSpace: 'nowrap' }}>{gap}</span>
          ))}
        </div>
        <div style={{ display: 'flex', gap: 14, marginTop: 20, opacity: exports }}>
          {ui.result.exports.map((label) => (
            <span key={label} style={{ fontSize: SIZE.note, fontWeight: 600, padding: '9px 24px', borderRadius: 4, color: 'var(--on-hero)', background: 'var(--hero)' }}>{label}</span>
          ))}
        </div>
      </Fit>
    </div>
  );
}
