// The closing line with the wordmark as the start page sets it, and the address of the page.
import React from 'react';
import { AbsoluteFill, Img, staticFile } from 'remotion';
import { SIZE } from '../layout.js';

export function EndCard({ ui, line, opacity }) {
  const { wordmark, address } = ui.endCard;
  return (
    <AbsoluteFill style={{ opacity, background: 'var(--bg)', alignItems: 'center', justifyContent: 'center' }}>
      <div style={{ fontFamily: 'var(--font-display)', fontSize: SIZE.closing, fontWeight: 500, color: 'var(--ink)' }}>{line}</div>
      <div style={{ display: 'flex', alignItems: 'center', gap: 18, marginTop: 92 }}>
        <Img src={staticFile('generated/brand/mark.png')} style={{ width: 150, height: 150, margin: '-27px -20px' }} />
        <div style={{ fontFamily: 'var(--font-display)', fontSize: SIZE.wordmark, color: 'var(--ink)' }}>
          <span>{wordmark.name}</span>
          <span style={{ color: 'var(--hero)', fontFamily: 'var(--font-mono)', fontWeight: 500 }}>{wordmark.dot}</span>
          <span style={{ fontStyle: 'italic', color: 'var(--ink-2)' }}>{wordmark.product}</span>
        </div>
      </div>
      <div style={{ marginTop: 36, fontFamily: 'var(--font-mono)', fontSize: SIZE.address, color: 'var(--ink-3)' }}>{address}</div>
    </AbsoluteFill>
  );
}
