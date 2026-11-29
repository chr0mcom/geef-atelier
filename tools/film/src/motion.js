// Calm motion: everything is a function of the frame; nothing runs on its own.
import { Easing, interpolate } from 'remotion';

/** 0 before `start`, 1 after `start + length`, eased in between. Times in seconds of the scene. */
export const ramp = (t, start, length = 0.4) => interpolate(t, [start, start + length], [0, 1],
  { easing: Easing.inOut(Easing.cubic), extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });

export const mix = (from, to, p) => from + (to - from) * p;

/** A change of layout without two texts on top of each other: the old one is gone before the new one comes. */
export const handover = (p) => ({ leaving: Math.max(0, 1 - 2 * p), arriving: Math.max(0, 2 * p - 1) });

/** A token at a share of its strength. */
export const tint = (token, share) => `color-mix(in oklch, var(${token}) ${Math.round(share * 1000) / 10}%, transparent)`;

export const place = ({ x, y, w, h }) => ({ position: 'absolute', left: x, top: y, width: w, height: h, boxSizing: 'border-box' });
