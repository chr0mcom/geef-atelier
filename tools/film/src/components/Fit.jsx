// Overflow guard: whatever does not fit its box, and margin notes that cover each other, stop the render and name the place.
import React, { useLayoutEffect, useRef } from 'react';
import { cancelRender, useCurrentFrame } from 'remotion';

/** The first two visible margin notes that cover each other, if any. */
function collision(box) {
  const notes = [...box.querySelectorAll('[data-note]')].filter((note) => Number(note.style.opacity) > 0.05);
  const rects = notes.map((note) => note.getBoundingClientRect());
  for (let a = 0; a < rects.length; a++) {
    for (let b = a + 1; b < rects.length; b++) {
      if (rects[a].top < rects[b].bottom - 1 && rects[b].top < rects[a].bottom - 1) return [notes[a].textContent, notes[b].textContent];
    }
  }
  return null;
}

export function Fit({ name, style, children }) {
  const ref = useRef(null);
  const frame = useCurrentFrame();
  useLayoutEffect(() => {
    const box = ref.current;
    const tall = box.scrollHeight - box.clientHeight;
    const wide = box.scrollWidth - box.clientWidth;
    if (tall > 1 || wide > 1) cancelRender(new Error(`Overflow in ${name} at frame ${frame}: ${tall} px too tall, ${wide} px too wide.`));
    const covered = collision(box);
    if (covered) cancelRender(new Error(`Margin notes cover each other in ${name} at frame ${frame}: "${covered[0]}" and "${covered[1]}".`));
  });
  return <div ref={ref} style={style}>{children}</div>;
}
