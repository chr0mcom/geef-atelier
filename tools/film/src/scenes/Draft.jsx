// Scene 3: the first draft builds up line by line; what only the person knows stays as a gap.
import React from 'react';
import { emailUnits } from '../../lib/email.mjs';
import { Sheet } from '../components/Sheet.jsx';
import { SHEET } from '../layout.js';
import { ramp } from '../motion.js';
import { looksFor, marginNotes } from './looks.js';

export function Draft({ t, cue, content, ui }) {
  const units = emailUnits(content, 'draft1');
  const step = (cue('rowsEnd') - cue('rowsStart')) / units.length;
  // Each row arrives with its gap marked and its margin note beside it.
  const looks = looksFor(units, (unit, i) => ({
    shown: ramp(t, cue('rowsStart') + i * step, 0.3),
    notes: marginNotes(unit, ui),
  }));
  const arrive = ramp(t, cue('sheet'), 0.5);
  return <Sheet name="draft sheet" box={SHEET.draft} units={units} looks={looks} label={content.draftLabels[0]}
    style={{ opacity: arrive, transform: `translateY(${(1 - arrive) * 60}px)` }} />;
}
