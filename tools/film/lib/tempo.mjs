// A rough guard against a wrong cut (requirement 7). It catches cuts that are badly off, not every wrong cut.

export const countWords = (text) => text.split(/\s+/).filter(Boolean).length;

/** Compares the speaking rate of each piece with the mean rate of the language. */
export function checkTempo(durations, wordCounts, limit = 0.4) {
  const rates = durations.map((d, i) => wordCounts[i] / d);
  const mean = rates.reduce((a, b) => a + b, 0) / rates.length;
  const rows = rates.map((rate, i) => {
    const deviation = rate / mean - 1;
    return { scene: i + 1, seconds: durations[i], words: wordCounts[i], rate, deviation, off: Math.abs(deviation) > limit };
  });
  return { mean, rows, ok: rows.every((r) => !r.off) };
}
