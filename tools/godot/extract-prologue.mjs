// Node 24. Resolve the web game's extensionless TS imports with its test loader.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import '../../tests/ts-resolve-hook.mjs';

const { TUTORIAL_STEPS, TUTORIAL_VERSION, tutorialAllows, tutorialStage } = await import('../../src/game/tutorialFlow.ts');
const { LILAC_SCENARIOS, lilacScenarioIdAt } = await import('../../src/game/lilacScenarios.ts');
const { STAGES, NEXT_STAGE, DIALOGUES, BOSS_DEFS, QUEST_EXP_MUL } = await import('../../src/game/data.ts');
const { stageIntro } = await import('../../src/game/stages.ts');
const { expToNext } = await import('../../src/game/expTable.ts');
const { DEFAULT_KEYMAP, WASD_KEYMAP } = await import('../../src/game/keymap.ts');

const source = file => readFileSync(new URL('../../src/game/' + file, import.meta.url), 'utf8');
const tutorial = source('Tutorial.ts');
const world = source('scenes/WorldScene.ts');
const enemy = source('entities/Enemy.ts');

// Some text and payouts live in Phaser methods. Extract their literals without
// loading Phaser or running the scene. Fail rather than export stale dialogue.
function capture(text, pattern) {
  const match = text.match(pattern);
  assert(match, 'Missing tutorial source: ' + pattern);
  return match.slice(1);
}
const number = (text, pattern) => Number(capture(text, pattern)[0]);
const linesOf = ({ speaker, lines }) => lines.map(text => ({ speaker, text }));
const dialogue = id => id ? linesOf(DIALOGUES[id]) : [];
const sceneLines = scene => scene.steps.filter(s => s.t === 'say').flatMap(linesOf);

const actions = ['move', 'dash', 'interact', 'attack', 'skill1', 'inv', 'quest'];
const steps = TUTORIAL_STEPS.map((step, index) => ({
  ...step, stage: tutorialStage(index), actions: actions.filter(a => tutorialAllows(step.id, a)),
  lines: [], choices: [], prompt: '', choiceKey: '', choiceAfter: 0,
}));
const byId = Object.fromEntries(steps.map(s => [s.id, s]));
const opening = LILAC_SCENARIOS.lilac00;
const choice = opening.steps.find(s => s.t === 'choice');
Object.assign(byId.opening, {
  lines: sceneLines(opening), choices: choice.options, prompt: choice.prompt, choiceKey: choice.key,
  choiceAfter: sceneLines({ steps: opening.steps.slice(0, opening.steps.indexOf(choice)) }).length,
});
for (const id of ['talk', 'training', 'ending']) {
  const start = tutorial.indexOf(id === 'talk' ? 'this.currentId === "talk"' : 'id === "' + id + '"');
  const [actor, speaker, text] = capture(tutorial.slice(start), /this\.brief\("(\w+)", "([^"]+)", "([^"]+)"/);
  Object.assign(byId[id], { actor, lines: [{ speaker, text }] });
}

const request = world.slice(world.indexOf('private openFieldNpcRequest('), world.indexOf('const cleanupChoice =', world.indexOf('private openFieldNpcRequest(')));
const [speaker, story] = capture(world, /this\.openFieldNpcRequest\("", "([^"]+)", "([^"]+)"\)/);
const [goldBase, goldPerLevel, expBase, expPerLevel] = capture(request,
  /gold:\s*(\d+)\s*\+\s*lv\s*\*\s*(\d+),\s*exp:\s*(\d+)\s*\+\s*lv\s*\*\s*(\d+)/).map(Number);
const report = { goldBase, goldPerLevel, expBase, expPerLevel };
const mobName = capture(request, /const mobName = training \? "([^"]+)"/)[0];
const need = number(request, /const need = training \? (\d+)/);
const offer = capture(request, /`(\[의뢰\][^`]+)`/)[0]
  .replace('${mobName}', mobName).replace('${need}', String(need))
  .replace(/\$\{\d+ \+ lv \* \d+\}G/, (goldBase + goldPerLevel) + 'G')
  .replace(/\$\{\d+ \+ lv \* \d+\}/, String(expBase + expPerLevel));
assert(!offer.includes('${'));
Object.assign(byId.accept, {
  lines: [{ speaker, text: story }, { speaker, text: offer }], choiceAfter: 2,
  choices: Array.from(request.matchAll(/\{ label: "([^"]+)", id: "(fieldreq_\w+)" \}/g), ([, label, id]) => ({ id, label })),
});
const [dummy, rat] = capture(tutorial, /dummy \? "(\w+)" : "(\w+)"/);
const hp = number(tutorial, /hp: evade \? \d+ : (\d+)/);
const dummyName = capture(tutorial, /displayName: dummy \? "([^"]+)"/)[0];
for (const id of ['attack', 'skill']) Object.assign(byId[id], { enemy: dummy, targetLabel: dummyName, hp });
Object.assign(byId.mission, { enemy: rat, targetLabel: mobName, hp, need });
Object.assign(byId.evade, {
  enemy: rat, targetLabel: mobName,
  warningMs: number(enemy, /if \(c\.enemy\.getData\("tutorialEvade"\)\) \{\s*c\.enemy\.modeTimer = (\d+)/),
  warning: capture(tutorial, /this\.tDesc\.setText\("(지금![^"]+)"/)[0],
  retry: capture(tutorial, /this\.tDesc\.setText\("(쥐에게[^"]+)"/)[0],
});

const completion = tutorial.slice(tutorial.indexOf('private finish()'));
const potions = number(completion, /i < (\d+); i\+\+\) \{ p\.addPotion\("hp"\); p\.addPotion\("mp"\)/);
const finish = {
  gold: number(completion, /p\.addGold\((\d+)\)/), hpPotions: potions, mpPotions: potions,
  tickets: number(world, /grantTutorialRewards\(\) \{\s*this\.gachaTickets \+= (\d+)/),
  banner: capture(completion, /this\.scene\.showBanner\("([^"]+)"\)/)[0],
};

// Read finalized stage metadata after chapter overrides, without replaying
// both the short stage introduction and the full cutscene.
const stages = [];
for (let id = tutorialStage(0); id !== 'lilacworld3x1'; id = NEXT_STAGE[id]) {
  assert(STAGES[id] && stages.length < 8, 'Unexpected prologue route at ' + id);
  const stage = STAGES[id];
  const [chapter, sub] = id.split('x');
  const scene = lilacScenarioIdAt(chapter, Number(sub));
  const bossKey = stage.bossKey ?? '';
  stages.push({
    id, name: stage.name, next: NEXT_STAGE[id], bossKey,
    bossLines: bossKey ? dialogue(BOSS_DEFS[bossKey].introDialogue) : [],
    lines: scene ? sceneLines(LILAC_SCENARIOS[scene]) : dialogue(stageIntro(id)),
    quests: stage.quests.map(q => ({
      id: q.id, type: q.type, title: q.title, desc: q.desc,
      targetLabel: q.targetLabel ?? '', need: q.need ?? 1,
      reward: q.reward ?? 0, expReward: q.expReward ?? 0,
      dialogue: q.dialogue ?? '', lines: dialogue(q.dialogue),
    })),
  });
}
const data = {
  version: TUTORIAL_VERSION, steps, report, finish, stages,
  questExpMultiplier: QUEST_EXP_MUL, expToNext: Array.from({ length: 12 }, (_, i) => expToNext(i + 1)),
  defaultChoice: capture(world, /this\.storyChoices = \{ haruWho: "(\w+)"/)[0],
  keys: { arrows: DEFAULT_KEYMAP, wasd: WASD_KEYMAP },
};
assert.equal(steps.length, 13);
assert.deepEqual(byId.opening.choices.map(c => c.id), ['kill', 'flee', 'save']);
assert.deepEqual(byId.accept.choices.map(c => c.id), ['fieldreq_accept', 'fieldreq_later']);
assert.equal(stages.length, 8);
assert.equal(stages[6].bossKey, 'dio');
const file = new URL('../../godot/Data/Prologue.json', import.meta.url);
const json = JSON.stringify(data, null, 2) + '\n';
if (process.argv.includes('--check')) assert.equal(readFileSync(file, 'utf8'), json, 'Regenerate Prologue.json');
else writeFileSync(file, json);
console.log('Prologue: %d steps, %d stages, %d quests', steps.length, stages.length, stages.flatMap(s => s.quests).length);
