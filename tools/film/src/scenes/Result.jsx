// Scene 6: the delivered email beside what was checked and what is open, then the closing line.
import React from 'react';
import { emailUnits, openPoints } from '../../lib/email.mjs';
import { EndCard } from '../components/EndCard.jsx';
import { CheckedBox, OpenPointsBox } from '../components/Report.jsx';
import { Sheet } from '../components/Sheet.jsx';
import { SHEET } from '../layout.js';
import { handover, ramp } from '../motion.js';

export function Result({ t, cue, content, ui }) {
  const units = emailUnits(content, 'final');
  const { leaving, arriving } = handover(ramp(t, cue('layout'), 0.7));
  const end = handover(ramp(t, cue('endCard'), 0.7));
  return (
    <>
      <div style={{ opacity: end.leaving }}>
        {leaving > 0 && <Sheet name="edited sheet leaving" box={SHEET.close} units={units} style={{ opacity: leaving }} />}
        <Sheet name="result sheet" box={SHEET.result} units={units} style={{ opacity: arriving }} />
        <CheckedBox ui={ui} opacity={ramp(t, cue('report'), 0.4)} facts={ramp(t, cue('facts'), 0.4)} />
        <OpenPointsBox ui={ui} gaps={openPoints(content)} opacity={ramp(t, cue('openPoints'), 0.4)} exports={ramp(t, cue('exports'), 0.4)} />
      </div>
      {end.arriving > 0 && <EndCard ui={ui} line={content.captions.closing} opacity={end.arriving} />}
    </>
  );
}
