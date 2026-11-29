// The email of the film in its stages. Pure and usable in the browser bundle.
import { countWords } from './tempo.mjs';

const HIDDEN = {
  chatbot: [], draft1: [], draft2: ['review'], final: ['review', 'styleEdit'],
};

/** The sentences shown at a stage: chatbot, draft1, draft2 (after the checks) or final (after the style edit). */
export function emailUnits(content, stage) {
  const hidden = HIDDEN[stage];
  if (!hidden) throw new Error(`Unknown stage ${stage}.`);
  return content.email.units.filter((unit) => !hidden.includes(unit.removedBy)).map((unit) => ({
    id: unit.id, role: unit.role, note: unit.note ?? null, removedBy: unit.removedBy ?? null,
    segments: unit.parts.map((part) => {
      if (typeof part === 'string') return { text: part, kind: 'text' };
      const gap = content.gaps[part.gap];
      const filled = stage === 'chatbot' && gap.chatbot;
      return { text: filled ? gap.chatbot : gap.label, kind: filled ? 'invented' : 'gap', gap: part.gap };
    }),
  }));
}

export const unitText = (unit) => unit.segments.map((s) => s.text).join('');

/** The gaps left in the delivered text. */
export const openPoints = (content) => emailUnits(content, 'final').flatMap((u) => u.segments).filter((s) => s.kind === 'gap').map((s) => s.text);

/** Words of the shown email without its subject line, as the draft in the specification is written. */
export const emailWordCount = (content, stage) =>
  countWords(emailUnits(content, stage).filter((u) => u.role !== 'subject').map(unitText).join(' '));
