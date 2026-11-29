// Scene 2: the bubble leaves, Atelier asks; one answer is clicked, the second question is skipped.
import React from 'react';
import { emailUnits } from '../../lib/email.mjs';
import { ChatBubble } from '../components/ChatBubble.jsx';
import { PILLS, Pointer, QuestionCard } from '../components/QuestionCard.jsx';
import { RequestSlip } from '../components/RequestSlip.jsx';
import { CARD } from '../layout.js';
import { mix, ramp } from '../motion.js';

const middle = (box) => ({ x: CARD.x + box.x + box.w / 2, y: CARD.y + box.y + box.h / 2 + 8 });
const press = (t, at) => Math.max(0, 1 - Math.abs(t - at) / 0.14);

export function Ask({ t, cue, content, ui }) {
  const out = ramp(t, cue('bubbleOut'), 0.6);
  const card = ramp(t, cue('card'), 0.45);
  const start = { x: 1700, y: 960 };
  const first = middle(PILLS.answers[content.question.chosen]);
  const second = middle(PILLS.secondSkip);
  const toFirst = ramp(t, cue('pointer'), cue('answer') - cue('pointer') - 0.05);
  const toSecond = ramp(t, cue('secondQuestion') + 0.25, cue('skip') - cue('secondQuestion') - 0.35);
  const x = mix(mix(start.x, first.x, toFirst), second.x, toSecond);
  const y = mix(mix(start.y, first.y, toFirst), second.y, toSecond);
  return (
    <>
      <RequestSlip text={content.request} />
      {out < 1 && <ChatBubble content={content} units={emailUnits(content, 'chatbot')} red={1} style={{ transform: `translateX(${-1900 * out}px)`, opacity: 1 - out }} />}
      <QuestionCard ui={ui} question={content.question} chosen={t >= cue('answer')} skipped={t >= cue('skip')}
        second={ramp(t, cue('secondQuestion'), 0.35)} pressedAnswer={press(t, cue('answer'))} pressedSkip={press(t, cue('skip'))}
        style={{ opacity: card, transform: `translateY(${(1 - card) * 30}px)` }} />
      <Pointer x={x} y={y} opacity={ramp(t, cue('pointer'), 0.2)} />
    </>
  );
}
