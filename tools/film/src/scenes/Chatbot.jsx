// Scene 1: the request types itself, a grey bubble answers at once, and what was never said turns red.
import React from 'react';
import { emailUnits } from '../../lib/email.mjs';
import { ChatBubble } from '../components/ChatBubble.jsx';
import { RequestSlip } from '../components/RequestSlip.jsx';
import { MARGIN, SIZE } from '../layout.js';
import { ramp } from '../motion.js';

export function Chatbot({ t, cue, content, ui }) {
  const typed = Math.min(1, Math.max(0, (t - cue('typeStart')) / (cue('typeEnd') - cue('typeStart'))));
  const bubble = ramp(t, cue('bubble'), 0.25);
  return (
    <>
      <div style={{ position: 'absolute', right: MARGIN, top: 40, fontFamily: 'var(--font-ui)', fontSize: SIZE.texture, color: 'var(--ink-3)' }}>{ui.madeUp}</div>
      <RequestSlip text={content.request} typed={typed} caret={typed < 1} />
      <ChatBubble content={content} units={emailUnits(content, 'chatbot')} red={ramp(t, cue('markRed'), 0.5)}
        style={{ opacity: bubble, transform: `scaleY(${0.94 + 0.06 * bubble})`, transformOrigin: 'top' }} />
    </>
  );
}
