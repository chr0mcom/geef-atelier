// Which recordings of a language are used (specification A.5). Pure.

/** Six single takes win over one take; some of six, or nothing at all, stop. `exists(name)` says whether a file is there. */
export function chooseSources(lang, exists) {
  const singles = [1, 2, 3, 4, 5, 6].map((n) => `voice-${lang}-${n}.mp3`);
  const present = singles.filter((name) => exists(name));
  if (present.length === 6) return { singles };
  if (present.length > 0) {
    throw new Error(`Only ${present.length} of the six takes voice-${lang}-1.mp3 … voice-${lang}-6.mp3 are there. Supply all six or none.`);
  }
  const take = `voice-${lang}.mp3`;
  if (!exists(take)) {
    throw new Error(`The voice recording for "${lang}" is missing: supply ${take} or voice-${lang}-1.mp3 … voice-${lang}-6.mp3.`);
  }
  return { take };
}
