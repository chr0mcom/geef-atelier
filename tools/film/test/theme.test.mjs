import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { extractTheme, usedTokens, assertTokens } from '../lib/theme.mjs';

const css = readFileSync(new URL('../../../src/Geef.Atelier.Web/wwwroot/atelier.css', import.meta.url), 'utf8');
const src = fileURLToPath(new URL('../src', import.meta.url));
const sources = (dir) => readdirSync(dir).flatMap((name) => {
  const path = join(dir, name);
  return statSync(path).isDirectory() ? (name === 'generated' ? [] : sources(path)) : [readFileSync(path, 'utf8')];
});

test('takes colours from the Vellum palette and only the font families from the root block', () => {
  const theme = extractTheme(css);
  assert.match(theme.vars['--font-display'], /Newsreader/);
  assert.match(theme.vars['--font-ui'], /Geist/);
  assert.match(theme.vars['--font-mono'], /JetBrains Mono/);
  assert.equal(theme.vars['--bg'], 'oklch(0.945 0.014 85)');
  assert.equal(theme.vars['--ink'], 'oklch(0.21 0.012 60)');
  assert.equal(theme.brandMark, '/img/brand/mark-dark.png');
});

test('reads the self-hosted font faces', () => {
  const files = extractTheme(css).faces.map((f) => f.file).sort();
  assert.ok(files.includes('Newsreader-VariableFont_wght.woff2'));
  assert.ok(files.includes('Geist-VariableFont_wght.woff2'));
  assert.ok(files.includes('JetBrainsMono-VariableFont_wght.woff2'));
});

test('a token missing in Vellum stops the build, even if the dark palette has it', () => {
  const noInk = css.replace(/(html\.palette-vellum \{[^}]*?)\s--ink:[^;]+;/, '$1');
  assert.throws(() => assertTokens(extractTheme(noInk), ['--ink']), /--ink/);
});

test('a token the film names only as a string, as for a tint, is checked as well', () => {
  assert.ok(usedTokens(sources(src)).includes('--sv-minor'));
  const without = css.replace(/(html\.palette-vellum \{[^}]*?)\s--sv-minor:[^;]+;/, '$1');
  assert.throws(() => assertTokens(extractTheme(without), usedTokens(sources(src))), /--sv-minor/);
});

test('every token the film uses exists', () => {
  assert.doesNotThrow(() => assertTokens(extractTheme(css), usedTokens(sources(src))));
});

test('the film source carries no colour values of its own', () => {
  for (const text of sources(src)) assert.doesNotMatch(text, /#[0-9a-fA-F]{3,8}\b|\b(?:rgba?|hsla?|oklch|oklab)\(/);
});
