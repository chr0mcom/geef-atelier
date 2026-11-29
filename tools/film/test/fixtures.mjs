import { readFileSync } from 'node:fs';

const read = (name) => JSON.parse(readFileSync(new URL(`../content/${name}`, import.meta.url), 'utf8'));

export const de = read('de.json');
export const en = read('en.json');
export const ui = read('ui.json');
export const scenes = read('scenes.json');
export const cuts = read('cuts.json');

/** Silences measured in the two supplied takes at -35 dB, 0.15 s: [start, end]. */
export const measured = {
  de: {
    duration: 41.665306,
    pairs: [[2.08073, 2.50268], [4.92317, 5.42517], [7.16243, 7.60628], [9.02045, 9.2622], [10.4782, 10.6422], [11.8454, 12.377],
      [13.3309, 13.759], [17.0057, 17.6175], [20.2451, 20.5825], [23.4132, 23.7676], [26.367, 26.7402], [28.5666, 28.7874],
      [29.7123, 30.2419], [34.9606, 35.3504], [39.0428, 39.42], [40.9705, 41.627]],
  },
  en: {
    duration: 34.429388,
    pairs: [[1.94311, 2.36077], [3.29803, 3.48016], [4.47041, 4.92789], [6.31601, 6.72873], [9.63234, 10.0122], [11.1029, 11.5272],
      [14.0147, 14.6139], [16.4616, 16.8483], [18.2586, 18.441], [19.0108, 19.4535], [21.5032, 21.968], [23.2042, 23.4635],
      [24.3696, 24.718], [25.2302, 25.3822], [28.6328, 29.0302], [29.9412, 30.1023], [32.0275, 32.4896], [33.932, 34.4]],
  },
};

export const asSilences = (pairs) => pairs.map(([start, end]) => ({ start, end, length: end - start }));
