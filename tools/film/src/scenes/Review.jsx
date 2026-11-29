// Scene 4: four checks read the draft, one sentence is not backed, a second draft drops it, and the checks run again.
import React from 'react';
import { emailUnits } from '../../lib/email.mjs';
import { CheckRail } from '../components/CheckRail.jsx';
import { Sheet } from '../components/Sheet.jsx';
import { FRAME_WIDTH, SHEET } from '../layout.js';
import { mix, ramp } from '../motion.js';
import { looksFor, marginNotes } from './looks.js';

/** The second draft with the unbacked sentence struck, as the scene leaves it. */
export function secondDraft(content, ui, strike) {
  const units = emailUnits(content, 'draft1');
  const looks = looksFor(units, (unit) => ({ notes: marginNotes(unit, ui), strike: unit.removedBy === 'review' ? strike : 0 }));
  return { units, looks };
}

export function Review({ t, cue, content, ui }) {
  const names = [ui.checks.automatic, ui.checks.fact, ui.checks.requirements, ui.checks.reader];
  const shift = ramp(t, cue('shift'), 0.6);
  const box = { ...SHEET.review, x: mix(SHEET.draft.x, SHEET.review.x, shift) };
  const flag = ramp(t, cue('flag'), 0.5);
  const next = ramp(t, cue('nextDraft'), 0.8);

  const first = emailUnits(content, 'draft1');
  const firstLooks = looksFor(first, (unit) => ({
    flag: unit.removedBy === 'review' ? flag : 0,
    hanging: unit.removedBy === 'review',
    notes: [
      ...marginNotes(unit, ui),
      ...(unit.removedBy === 'review' ? [{ text: ui.notes.mayNotBeBacked, kind: 'flag', opacity: flag }] : []),
    ],
  }));
  const second = secondDraft(content, ui, ramp(t, cue('strike'), 0.7));

  const states = names.map((_, i) => {
    const before = ramp(t, cue(`mark${i + 1}`), 0.3) * (1 - next);
    const again = ramp(t, cue(`again${i + 1}`), 0.3);
    return { lit: Math.max(before, again), done: ramp(t, cue(`tick${i + 1}`), 0.3) };
  });

  return (
    <>
      <Sheet name="first draft under review" box={box} units={first} looks={firstLooks} label={content.draftLabels[0]}
        style={{ transform: `translate(${12 * next}px, ${12 * next}px)` }} />
      <CheckRail names={names} states={states} opacity={shift} />
      {next > 0 && <Sheet name="second draft" box={box} units={second.units} looks={second.looks} label={content.draftLabels[1]}
        style={{ transform: `translateX(${(1 - next) * (FRAME_WIDTH - SHEET.review.x)}px)` }} />}
    </>
  );
}
