// Colours, type and font files come from the application's stylesheet; the film keeps no copy of its own. Pure.

const block = (css, selector) => {
  const start = css.indexOf(`\n${selector} {`);
  if (start < 0) throw new Error(`Theme: the block ${selector} was not found.`);
  return css.slice(css.indexOf('{', start) + 1, css.indexOf('\n}', start));
};

const declarations = (body) => Object.fromEntries(
  [...body.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/(--[\w-]+)\s*:\s*([^;]+);/g)].map((m) => [m[1], m[2].trim()]));

/** The Vellum palette, the three font families of the root block, the font faces and the brand mark of Vellum. */
export function extractTheme(css) {
  const root = declarations(block(css, ':root, html.palette-noir'));
  const vellum = declarations(block(css, 'html.palette-vellum'));
  const families = Object.fromEntries(['--font-display', '--font-ui', '--font-mono'].map((name) => {
    if (!root[name]) throw new Error(`Theme: ${name} was not found.`);
    return [name, root[name]];
  }));
  const faces = [...css.matchAll(/@font-face\s*\{([^}]*)\}/g)].map(([, body]) => ({
    family: body.match(/font-family:\s*'([^']+)'/)[1],
    file: body.match(/url\('\/fonts\/([^']+)'\)/)[1],
    weight: body.match(/font-weight:\s*([\d ]+)/)[1].trim(),
    style: body.match(/font-style:\s*(\w+)/)[1],
  }));
  const brandMark = vellum['--brand-mark']?.match(/url\('([^']+)'\)/)?.[1];
  if (!brandMark) throw new Error('Theme: the brand mark of the Vellum palette was not found.');
  return { vars: { ...vellum, ...families }, faces, brandMark };
}

/** Tokens the film uses: written as `var(--x)`, or named as a string and wrapped later, as `tint('--x', …)` does. */
export const usedTokens = (sources) => [...new Set(sources.flatMap((text) =>
  [...text.matchAll(/var\((--[\w-]+)\)|['"`](--[\w-]+)['"`]/g)].map((m) => m[1] ?? m[2])))];

/** Stops the build when the film uses a token the Vellum palette does not define; there is no fallback to another palette. */
export function assertTokens(theme, tokens) {
  const missing = tokens.filter((token) => !theme.vars[token]);
  if (missing.length) throw new Error(`Theme: missing in the Vellum palette: ${missing.join(', ')}.`);
}
