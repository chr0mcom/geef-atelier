import { test } from 'node:test';
import assert from 'node:assert/strict';
import { emailUnits, openPoints, emailWordCount, unitText } from '../lib/email.mjs';
import { validateContent } from '../lib/validate.mjs';
import { de, en, ui, scenes, cuts } from './fixtures.mjs';

const text = (content, stage) => emailUnits(content, stage).map(unitText);

test('the first draft is the email of the specification', () => {
  assert.equal(
    emailUnits(de, 'draft1').filter((u) => u.role === 'body').map(unitText).join(' '),
    'ich hoffe, es geht Ihnen gut. Die Heizung in meiner Wohnung in [Adresse] geht seit Montag nicht. Es ist nicht der erste Ausfall. '
    + 'Am Dienstag habe ich es schon telefonisch gemeldet. Bitte veranlassen Sie die Reparatur noch diese Woche. '
    + 'Ich bin [Zeiten, zu denen du zu Hause bist] zu Hause. Für Rückfragen stehe ich Ihnen jederzeit gerne zur Verfügung.');
  assert.equal(
    emailUnits(en, 'draft1').filter((u) => u.role === 'body').map(unitText).join(' '),
    'I hope this email finds you well. The heating in my flat at [address] has not worked since Monday. This is not the first time it has failed. '
    + 'I already reported it by phone on Tuesday. Please arrange a repair this week. I am at home [times you are at home]. '
    + 'Please do not hesitate to contact me if you have any questions.');
});

test('the chatbot fills in the times, everything else is the first draft', () => {
  const chatbot = text(de, 'chatbot');
  assert.ok(chatbot.includes('Ich bin werktags ab 17 Uhr zu Hause.'));
  assert.equal(chatbot.filter((line, i) => line !== text(de, 'draft1')[i]).length, 1);
});

test('the delivered text is the first draft without the three struck sentences', () => {
  for (const content of [de, en]) {
    const removed = content.email.units.filter((u) => u.removedBy).map((u) => u.id);
    assert.deepEqual(removed, ['hope', 'tuesday', 'contact']);
    assert.deepEqual(emailUnits(content, 'final').map((u) => u.id), emailUnits(content, 'draft1').map((u) => u.id).filter((id) => !removed.includes(id)));
    assert.equal(emailUnits(content, 'draft2').length, emailUnits(content, 'draft1').length - 1);
  }
});

test('the open points are the four gaps of the delivered text', () => {
  assert.deepEqual(openPoints(de), ['[Name des Vermieters]', '[Adresse]', '[Zeiten, zu denen du zu Hause bist]', '[Dein Name]']);
  assert.deepEqual(openPoints(en), ["[landlord's name]", '[address]', '[times you are at home]', '[Your name]']);
});

test('the counter counts the shown email without its subject line, before and after the style edit', () => {
  assert.deepEqual([emailWordCount(de, 'draft2'), emailWordCount(de, 'final')], [61, 46]);
  assert.deepEqual([emailWordCount(en, 'draft2'), emailWordCount(en, 'final')], [62, 43]);
});

test('the counter follows the data, not written numbers', () => {
  const changed = structuredClone(en);
  changed.email.units.find((u) => u.id === 'repair').parts = ['Please arrange a repair this week, at the latest on Friday.'];
  assert.equal(emailWordCount(changed, 'final'), emailWordCount(en, 'final') + 5);
});

test('the content files are complete and agree with each other', () => {
  assert.doesNotThrow(() => validateContent({ de, en, ui, scenes, cuts }));
  const broken = structuredClone(en);
  broken.narration.pop();
  assert.throws(() => validateContent({ de, en: broken, ui, scenes, cuts }), /narration/);
  const crowded = structuredClone(en);
  crowded.email.units.find((u) => u.id === 'repair').note = 'fromAnswer';
  assert.throws(() => validateContent({ de, en: crowded, ui, scenes, cuts }), /hangs into it/);
});

test('a paragraph that loses a sentence, or two languages that differ in it, are refused', () => {
  const lost = structuredClone(de);
  lost.email.paragraphs[1] = lost.email.paragraphs[1].filter((id) => id !== 'again');
  assert.throws(() => validateContent({ de: lost, en, ui, scenes, cuts }), /exactly once/);
  const moved = structuredClone(en);
  delete moved.email.units.find((u) => u.id === 'again').note;
  assert.throws(() => validateContent({ de, en: moved, ui, scenes, cuts }), /same email/);
});
