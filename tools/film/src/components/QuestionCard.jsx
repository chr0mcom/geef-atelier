// "Atelier asks first": one question with two answers, a second one that is skipped. The specification gives no wording for the
// second question, so it is shown as bars rather than with invented words.
import React from 'react';
import { CARD, SIZE } from '../layout.js';
import { place, tint } from '../motion.js';
import { Fit } from './Fit.jsx';

// Fixed places inside the card, so that the pointer knows where to go.
export const PILLS = {
  answers: [{ x: 48, y: 190, w: 430, h: 80 }, { x: 496, y: 190, w: 486, h: 80 }],
  skip: { x: 1000, y: 190, w: 150, h: 80 },
  secondSkip: { x: 1000, y: 374, w: 150, h: 80 },
};

function Pill({ box, text, chosen = false, dashed = false, pressed = 0 }) {
  return (
    <div style={{
      ...place(box), display: 'flex', alignItems: 'center', justifyContent: 'center', borderRadius: 999,
      fontFamily: 'var(--font-ui)', fontSize: SIZE.answer, fontWeight: chosen ? 600 : 500, whiteSpace: 'nowrap',
      color: chosen ? 'var(--ink)' : 'var(--ink-2)', background: chosen ? 'var(--surface-3)' : 'var(--surface)',
      border: chosen ? '3px solid var(--ink)' : `2px ${dashed ? 'dashed' : 'solid'} var(--hairline)`,
      transform: `scale(${1 - 0.04 * pressed})`,
    }}>{text}</div>
  );
}

export function QuestionCard({ ui, question, chosen, skipped, second, pressedAnswer = 0, pressedSkip = 0, style = null }) {
  return (
    <div style={{ ...place(CARD), background: 'var(--surface-2)', border: '2px solid var(--hairline-soft)', borderRadius: 10, boxShadow: `0 24px 60px -34px ${tint('--ink', 0.4)}`, ...style }}>
      <Fit name="question card" style={{ position: 'absolute', inset: 0, overflow: 'hidden' }}>
        <div style={{ position: 'absolute', left: 48, top: 34, fontFamily: 'var(--font-ui)', fontSize: SIZE.cardTitle, fontWeight: 600, color: 'var(--hero)' }}>{ui.card.title}</div>
        <div style={{ position: 'absolute', left: 48, top: 98, width: 1100, fontFamily: 'var(--font-ui)', fontSize: SIZE.question, fontWeight: 600, color: 'var(--ink)', whiteSpace: 'nowrap' }}>{question.text}</div>
        {question.answers.map((answer, i) => <Pill key={answer} box={PILLS.answers[i]} text={answer} chosen={chosen && i === question.chosen} pressed={i === question.chosen ? pressedAnswer : 0} />)}
        <Pill box={PILLS.skip} text={ui.card.skip} dashed />
        <div style={{ position: 'absolute', left: 48, top: 322, width: 1102, height: 2, background: 'var(--hairline-soft)' }} />
        <div style={{ opacity: second }}>
          {[{ top: 376, width: 880 }, { top: 424, width: 600 }].map((bar) => (
            <div key={bar.top} style={{ position: 'absolute', left: 48, ...bar, height: 26, borderRadius: 6, background: tint('--ink-4', skipped ? 0.2 : 0.4) }} />
          ))}
          <Pill box={PILLS.secondSkip} text={ui.card.skip} dashed={!skipped} chosen={skipped} pressed={pressedSkip} />
        </div>
        <div style={{ position: 'absolute', left: 48, top: 520, fontFamily: 'var(--font-ui)', fontSize: SIZE.note, color: 'var(--ink-3)' }}>{ui.card.skipHint}</div>
      </Fit>
    </div>
  );
}

export function Pointer({ x, y, opacity }) {
  return (
    <svg width="46" height="58" viewBox="0 0 23 29" style={{ position: 'absolute', left: x, top: y, opacity }}>
      <path d="M2 2 L2 23 L7.5 18 L11.5 27 L15.5 25.2 L11.6 16.4 L19 16 Z" style={{ fill: 'var(--ink)', stroke: 'var(--surface-2)', strokeWidth: 1.6, strokeLinejoin: 'round' }} />
    </svg>
  );
}
