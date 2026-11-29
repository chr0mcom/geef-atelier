// Guards the content files against falling apart. Pure.
import { emailUnits, openPoints } from './email.mjs';

const fail = (message) => { throw new Error(`Content: ${message}`); };
const SCENE_IDS = ['chatbot', 'ask', 'draft', 'review', 'edit', 'result'];

export function validateContent({ de, en, ui, scenes, cuts }) {
  if (scenes.scenes.map((s) => s.id).join() !== SCENE_IDS.join()) fail('scenes must be the six scenes in order');
  for (const scene of scenes.scenes) {
    for (const { cue } of scene.sounds) if (!scene.cues[cue]) fail(`scene ${scene.id} has a sound on the unknown cue ${cue}`);
  }
  for (const content of [de, en]) {
    if (content.narration.length !== 6 || content.narration.some((s) => !s.length)) fail(`${content.lang}: narration needs six scenes`);
    for (const id of [...SCENE_IDS, 'closing']) if (!content.captions[id]) fail(`${content.lang}: caption ${id} is missing`);
    const ids = new Set(content.email.units.map((u) => u.id));
    for (const id of content.email.paragraphs.flat()) if (!ids.has(id)) fail(`${content.lang}: paragraph names the unknown unit ${id}`);
    const expected = content.email.units.filter((u) => u.role !== 'subject').map((u) => u.id);
    if (content.email.paragraphs.flat().join() !== expected.join()) {
      fail(`${content.lang}: the paragraphs must hold every sentence but the subject exactly once, in order`);
    }
    if (openPoints(content).length !== 4) fail(`${content.lang}: the delivered text must have four gaps`);
    if (emailUnits(content, 'draft1').length - emailUnits(content, 'final').length !== 3) fail(`${content.lang}: three sentences must be struck`);
    if (content.question.answers.length !== 2 || !content.question.answers[content.question.chosen]) fail(`${content.lang}: two answers, one chosen`);
    const below = content.email.units[content.email.units.findIndex((u) => u.removedBy === 'review') + 1];
    if (!below || below.note || below.parts.some((part) => typeof part !== 'string')) {
      fail(`${content.lang}: the row below the flagged one must carry no margin note, the flag note hangs into it`);
    }
  }
  const shape = (c) => JSON.stringify([c.email.units.map((u) => [u.id, u.role, u.removedBy ?? null, u.note ?? null]), c.email.paragraphs]);
  if (shape(de) !== shape(en)) fail('both languages must have the same email: units, notes and paragraphs');
  if (Object.keys(ui.checks).length !== 4) fail('ui: four checks');
  for (const lang of ['de', 'en']) if (!cuts.confirmed[lang]) fail(`cuts: ${lang} is missing`);
}
