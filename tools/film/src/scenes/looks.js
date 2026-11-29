// The states of the sheet's rows that the scenes share.

/** Margin notes of a row: "Fill in" for a gap, "From your answer" for the answer. */
export const marginNotes = (unit, ui) => [
  ...(unit.segments.some((s) => s.kind === 'gap') ? [{ text: ui.notes.fillIn, kind: 'fill', opacity: 1 }] : []),
  ...(unit.note === 'fromAnswer' ? [{ text: ui.notes.fromAnswer, kind: 'answer', opacity: 1 }] : []),
];

export const looksFor = (units, make) => Object.fromEntries(units.map((unit, i) => [unit.id, make(unit, i)]));
