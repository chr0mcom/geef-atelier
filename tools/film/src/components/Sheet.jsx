// The sheet with the email: one row per sentence, margin notes on the height of their row.
import React from 'react';
import { SIZE } from '../layout.js';
import { mix, place, tint } from '../motion.js';
import { Fit } from './Fit.jsx';

const sheetStyle = (box) => ({
  ...place(box), background: 'var(--paper)', color: 'var(--paper-ink)', border: '1px solid var(--paper-rule)', borderRadius: 4,
  boxShadow: `0 24px 60px -34px ${tint('--ink', 0.45)}`,
});

const struck = (amount) => ({
  backgroundImage: 'linear-gradient(var(--sv-critical), var(--sv-critical))', backgroundRepeat: 'no-repeat',
  backgroundPosition: '0 56%', backgroundSize: `${amount * 100}% 3px`,
});

function Sentence({ unit, look }) {
  return (
    <span style={{ ...(look.strike ? struck(look.strike) : null) }}>
      <span style={{
        textDecorationLine: look.flag ? 'underline' : 'none', textDecorationStyle: 'wavy', textDecorationThickness: 3,
        textUnderlineOffset: 9, textDecorationColor: tint('--sv-critical', look.flag ?? 0),
      }}>
        {unit.segments.map((segment, i) => (segment.kind === 'gap'
          ? <span key={i} style={{ background: tint('--sv-minor', 0.45), borderRadius: 4, boxDecorationBreak: 'clone', WebkitBoxDecorationBreak: 'clone', padding: '0 2px' }}>{segment.text}</span>
          : <span key={i}>{segment.text}</span>))}
      </span>
    </span>
  );
}

function Note({ note, width }) {
  const strong = note.kind === 'flag';
  return (
    <div data-note style={{
      width, opacity: note.opacity, display: 'flex', gap: 10, alignItems: 'flex-start', fontFamily: 'var(--font-ui)',
      fontSize: strong ? SIZE.flagNote : SIZE.note, fontWeight: strong ? 600 : 500, lineHeight: 1.22,
      color: strong ? 'var(--paper-ink)' : 'var(--paper-ink-2)',
    }}>
      <span style={{ flex: '0 0 18px', height: 3, marginTop: 15, background: strong ? 'var(--sv-critical)' : 'var(--hairline-strong)' }} />
      <span>{note.text}</span>
    </div>
  );
}

/**
 * The space above a row. While the row above closes up, this row takes over the space it will have to the row that stays, so
 * the blank line after the greeting survives when the sentence behind it goes.
 */
const marginAbove = (units, looks, i) => {
  const own = spaceAbove(units[i], units[i - 1]);
  const leaving = looks[units[i - 1]?.id]?.collapse ?? 0;
  if (!leaving) return own;
  const stays = units.slice(0, i).reverse().find((unit) => !looks[unit.id]?.collapse);
  return mix(own, spaceAbove(units[i], stays), leaving);
};

/** Space above a row: a blank line between the paragraphs of a letter. */
const spaceAbove = (unit, previous) => {
  if (!previous) return 0;
  if (previous.role === 'subject') return 22;
  return previous.role !== unit.role ? 16 : 5;
};

/**
 * `looks` gives each row its state: shown (0..1), gap highlight, strike, flag underline, collapse (0..1) and notes.
 * A collapsing row gives up its height, so the rows below close up.
 */
export function Sheet({ name, box, units, looks = {}, label = null, style = null }) {
  return (
    <div style={{ ...sheetStyle(box), ...style }}>
      <Fit name={name} style={{ position: 'absolute', inset: 0, padding: `${box.padY}px ${box.padX}px`, boxSizing: 'border-box', overflow: 'hidden' }}>
        {label && box.notes > 0 && (
          <div style={{ position: 'absolute', top: 12, right: box.padX, width: box.notes, textAlign: 'right', fontFamily: 'var(--font-mono)', fontSize: SIZE.texture, color: 'var(--paper-ink-2)' }}>{label}</div>
        )}
        <div style={{ paddingTop: box.notes > 0 ? 8 : 0 }}>
          {units.map((unit, i) => {
            const look = { shown: 1, collapse: 0, fade: 0, ...looks[unit.id] };
            return (
              <div key={unit.id} style={{ display: 'grid', gridTemplateRows: `${1 - look.collapse}fr`, marginTop: marginAbove(units, looks, i) * (1 - look.collapse) }}>
                <div style={{ minHeight: 0, overflow: look.collapse > 0 ? 'hidden' : 'visible' }}>
                  <div style={{ display: 'flex', gap: box.gap, alignItems: 'flex-start', opacity: look.shown * (1 - look.fade), transform: `translateY(${(1 - look.shown) * 10}px)` }}>
                    <div style={{ width: box.text, flex: 'none', fontFamily: 'var(--font-display)', fontSize: box.font, lineHeight: 1.28, fontWeight: unit.role === 'subject' ? 600 : 400 }}>
                      <Sentence unit={unit} look={look} />
                    </div>
                    {/* A note longer than its row hangs into the free note cell below, so no line moves when it appears. */}
                    {box.notes > 0 && (
                      <div style={{ width: box.notes, flex: 'none', display: 'grid', alignContent: 'start', paddingTop: 4, ...(look.hanging ? { height: 0, overflow: 'visible' } : null) }}>
                        {(look.notes ?? []).map((note) => <div key={note.text} style={{ gridArea: '1 / 1' }}><Note note={note} width={box.notes} /></div>)}
                      </div>
                    )}
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      </Fit>
    </div>
  );
}
