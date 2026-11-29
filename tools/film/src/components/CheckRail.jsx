// The four independent checks beside the sheet.
import React from 'react';
import { RAIL, SIZE } from '../layout.js';
import { place } from '../motion.js';
import { Fit } from './Fit.jsx';

/** `states` holds for each check: lit (0..1) and done (0..1). */
export function CheckRail({ names, states, opacity }) {
  return (
    <div style={{ ...place(RAIL), opacity }}>
      {names.map((name, i) => {
        const { lit, done } = states[i];
        return (
          <div key={name} style={{
            position: 'absolute', left: 0, top: RAIL.markTop + i * (RAIL.markH + RAIL.markGap), width: RAIL.w, height: RAIL.markH,
            boxSizing: 'border-box', borderRadius: 8, border: '3px solid',
            borderColor: `color-mix(in oklch, var(--hero) ${lit * 100}%, var(--hairline-soft))`,
            background: `color-mix(in oklch, var(--hero) ${lit * 9}%, var(--surface-2))`,
          }}>
            <Fit name={`check mark ${i + 1}`} style={{
              position: 'absolute', inset: 0, padding: '0 20px', display: 'flex', alignItems: 'center', gap: 14, overflow: 'hidden',
              fontFamily: 'var(--font-ui)', fontSize: SIZE.mark, fontWeight: 600, lineHeight: 1.22,
              color: `color-mix(in oklch, var(--ink) ${40 + lit * 60}%, var(--ink-4))`,
            }}>
              <span style={{ flex: 1 }}>{name}</span>
              <svg width="48" height="48" viewBox="0 0 24 24" style={{ flex: 'none', opacity: done, transform: `scale(${0.7 + 0.3 * done})` }}>
                <path d="M4 12.5 L9.5 18 L20 6.5" style={{ fill: 'none', stroke: 'var(--st-completed)', strokeWidth: 3.4, strokeLinecap: 'round', strokeLinejoin: 'round' }} />
              </svg>
            </Fit>
          </div>
        );
      })}
    </div>
  );
}
