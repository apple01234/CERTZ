// Node 24. Extract canonical SERTZ world, classes, bosses, equipment, and dialogue
// from the web game's TypeScript source into godot/Data/WorldData.json.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import '../../tests/ts-resolve-hook.mjs';

const {
  STAGES,
  NEXT_STAGE,
  PREV_STAGE,
  DIALOGUES,
  BOSS_DEFS,
  ITEMS,
  CHAPTER_VILLAGE_NPC,
  STAGE_THEME,
  QUEST_EXP_MUL,
  isCashStock,
} = await import('../../src/game/data.ts');
const {
  LILACWORLD_STORY_VILLAGES,
  parseStage,
  stageIntro,
  stageEntranceLevel,
} = await import('../../src/game/stages.ts');
const {
  CLASSES,
  JOB_LEVELS,
  FIFTH_LEVEL,
  SKILL_LABELS,
  SKILL5_INFO,
  familyOf,
  bonusOf,
} = await import('../../src/game/classes.ts');
const { LILAC_SCENARIOS, lilacScenarioIdAt } = await import('../../src/game/lilacScenarios.ts');
const { expToNext } = await import('../../src/game/expTable.ts');

const FORBIDDEN_TERMS = [
  '종려', '카즈하', '이나즈마', '세르니움', '무릉도장', '사부사부판다',
  '호영', '태을선인', '엔젤릭영프',
  '영준프린세스', '영준', '윤지', '유진', '준석', '이현', '정현',
];

function sanitizeText(text) {
  if (!text) return '';
  let out = String(text);
  for (const term of FORBIDDEN_TERMS) {
    if (out.includes(term)) {
      out = out.replaceAll(term, '라일락');
    }
  }
  return out;
}

function linesOf(entry) {
  if (!entry || !Array.isArray(entry.lines)) return [];
  const speaker = sanitizeText(entry.speaker || '안내');
  return entry.lines.map(text => ({ speaker, text: sanitizeText(text) }));
}

function dialogueLines(id) {
  if (!id || !DIALOGUES[id]) return [];
  return linesOf(DIALOGUES[id]);
}

function scenarioLines(scene) {
  if (!scene || !Array.isArray(scene.steps)) return [];
  return scene.steps.filter(s => s.t === 'say').flatMap(linesOf);
}

function resolveTerrain(stageId) {
  const theme = STAGE_THEME[stageId];
  const ground = theme?.ground ?? '';
  const map = {
    terrain_forest: 'forest',
    terrain_ruin: 'ruin',
    terrain_castle: 'castle',
    terrain_grass: 'grass',
    terrain_earth: 'earth',
    terrain_rock: 'rock',
    terrain_sand: 'sand',
    terrain_snow: 'snow',
    terrain_volcano: 'volcano',
    terrain_water: 'water',
    terrain_wood: 'wood',
    terrain_machine: 'machine',
    terrain_astral: 'astral',
    tile_grass: 'grass',
    tile_nebula: 'astral',
    tile_stone: 'castle',
    tile_snow: 'snow',
    tile_sand: 'sand',
    tile_lava: 'volcano',
  };
  if (map[ground]) return map[ground];
  if (stageId.startsWith('snorika')) return 'snow';
  if (stageId.startsWith('dlcreverse') || stageId.startsWith('dlcneocity')) return 'machine';
  if (stageId.startsWith('dlcstargate') || stageId.startsWith('dlcprisma')) return 'astral';
  if (stageId.startsWith('lilacworld10') || stageId.startsWith('lilacworld11')
    || stageId.startsWith('lilacworld12') || stageId.startsWith('lilacworld13')
    || stageId.startsWith('lilacworld14')) return 'castle';
  if (stageId.startsWith('lilacworld2') || stageId.startsWith('lilacworld7')) return 'ruin';
  return 'forest';
}

function resolveRegion(stageId) {
  if (stageId === 'village') return 'village';
  if (stageId.startsWith('lilacworld')) return 'lilacworld';
  if (stageId.startsWith('snorika')) return 'snorika';
  if (stageId.startsWith('dlcstargate') || stageId.startsWith('dlcprisma')
    || stageId.startsWith('dlcreverse') || stageId.startsWith('dlcneocity')) {
    return 'grand_planet';
  }
  return 'training';
}

function isVillageStage(stageId) {
  return stageId === 'village' || stageId.endsWith('v');
}

function nearestVillageFor(stageId) {
  if (stageId === 'village') return 'village';
  if (stageId.startsWith('dlcstargate') || stageId.startsWith('dlcprisma')
    || stageId.startsWith('dlcreverse') || stageId.startsWith('dlcneocity')
    || stageId.startsWith('snorika')) {
    return 'dlcstargatev';
  }
  let cur = stageId;
  const seen = new Set();
  while (cur && !seen.has(cur)) {
    seen.add(cur);
    if (isVillageStage(cur)) return cur;
    cur = PREV_STAGE[cur];
  }
  return 'village';
}

function enemyRolesForStage(stageId, stage) {
  if (isVillageStage(stageId) || stage.boss) return [];
  const rawEnemies = Array.isArray(stage.enemies) ? stage.enemies : [];
  if (rawEnemies.length === 0) return [];

  const parsed = parseStage(stageId);
  const chNum = Number(String(parsed.ch).replace(/\D/g, '')) || 1;
  if (stageId.startsWith('lilacworld1') || stageId.startsWith('lilacworld2')) {
    return ['Thought', 'Thought', 'Dokkaebi'];
  }
  if (stageId.startsWith('lilacworld3') || stageId.startsWith('lilacworld4')) {
    return ['Dokkaebi', 'Dokkaebi', 'Thought'];
  }
  if (stageId.startsWith('lilacworld7') || stageId.startsWith('lilacworld8')) {
    return ['CursedWarden', 'Thought', 'Dokkaebi', 'CursedWarden'];
  }
  if (chNum >= 10 || stageId.startsWith('dlc')) {
    return ['CursedWarden', 'Dokkaebi', 'CursedWarden', 'Thought'];
  }
  return ['Thought', 'Dokkaebi', 'CursedWarden'];
}

// 1. Canonical stage chain (village + 68 Lilac World + 41 Grand Planet + 6 Snorika)
const canonicalIds = [];
const pushIfExists = id => {
  if (STAGES[id] && !canonicalIds.includes(id)) canonicalIds.push(id);
};

pushIfExists('village');
// Walk Lilac World chain in exact story order
let cur = 'lilacworld1x1';
const visited = new Set();
while (cur && !visited.has(cur) && STAGES[cur]) {
  visited.add(cur);
  pushIfExists(cur);
  const next = NEXT_STAGE[cur];
  if (!next || next === 'dlcstargatev') break;
  cur = next;
}
// Ensure all lilacworld* stages are included even if off-chain
for (const k of Object.keys(STAGES)) {
  if (k.startsWith('lilacworld')) pushIfExists(k);
}
// Grand Planet canon (40 fields + Stargate village)
pushIfExists('dlcstargatev');
for (const prefix of ['dlcstargate', 'dlcprisma', 'dlcreverse', 'dlcneocity']) {
  for (let i = 1; i <= 10; i++) pushIfExists(`${prefix}${i}`);
}
// Snorika side story (6 fields)
for (let i = 1; i <= 6; i++) pushIfExists(`snorika${i}`);

const stages = canonicalIds.map(id => {
  const st = STAGES[id];
  const parsed = parseStage(id);
  const chNum = Number(String(parsed.ch).replace(/\D/g, '')) || 0;
  const village = isVillageStage(id);
  const sceneKey = id.startsWith('lilacworld') && !village
    ? lilacScenarioIdAt(parsed.ch, parsed.sub)
    : null;
  const introLines = sceneKey
    ? scenarioLines(LILAC_SCENARIOS[sceneKey])
    : dialogueLines(stageIntro(id));
  const bossKey = st.bossKey ?? '';
  const bossDef = bossKey ? BOSS_DEFS[bossKey] : null;
  const bossIntroLines = bossDef?.introDialogue ? dialogueLines(bossDef.introDialogue) : [];

  const npcSpec = village ? CHAPTER_VILLAGE_NPC[parsed.ch] : null;
  const villageNpcs = [];
  if (npcSpec?.npcA) {
    villageNpcs.push({
      name: sanitizeText(npcSpec.npcA.name),
      lines: dialogueLines(npcSpec.npcA.dlg),
    });
  }
  if (npcSpec?.npcB) {
    villageNpcs.push({
      name: sanitizeText(npcSpec.npcB.name),
      lines: dialogueLines(npcSpec.npcB.dlg),
    });
  }
  if (id === 'village' && villageNpcs.length === 0) {
    villageNpcs.push(
      {
        name: '레지스터',
        lines: [{ speaker: '레지스터', text: '라일락과의 약속을 잊지 마라. 준비가 끝나면 동쪽 차원문으로 절벽에 올라가라.' }],
      },
      {
        name: '기사단 보급관',
        lines: [{ speaker: '기사단 보급관', text: '물약과 장비는 정비 메뉴에서 확정 가격으로 준비할 수 있다. 무모하게 덤비기보다 전조를 읽고 회피하라.' }],
      },
    );
  }

  const quests = (st.quests ?? []).map(q => {
    const rawNeed = Number(q.need ?? 1);
    // SYSTEMS.md: replace bloated 33~401 grind hunt counts with crisp action-RPG wave counts
    const actionNeed = q.type === 'hunt'
      ? Math.max(3, Math.min(8, Math.round(rawNeed / 18) + 3))
      : q.type === 'collect'
        ? Math.max(2, Math.min(5, Math.round(rawNeed / 4) + 2))
        : rawNeed;
    return {
      id: q.id,
      type: q.type,
      title: sanitizeText(q.title),
      desc: sanitizeText(q.desc),
      targetLabel: sanitizeText(q.targetLabel ?? ''),
      rawNeed,
      actionNeed,
      rewardGold: Number(q.reward ?? 0),
      rewardExp: Number(q.expReward ?? 0),
      lines: dialogueLines(q.dialogue),
    };
  });

  const nextId = id === 'village'
    ? 'lilacworld1x1'
    : (NEXT_STAGE[id] && canonicalIds.includes(NEXT_STAGE[id]) ? NEXT_STAGE[id] : '');
  const prevId = PREV_STAGE[id] && canonicalIds.includes(PREV_STAGE[id]) ? PREV_STAGE[id] : '';

  return {
    id,
    name: sanitizeText(st.name),
    subtitle: sanitizeText(st.subtitle ?? ''),
    region: resolveRegion(id),
    chapterKey: parsed.ch,
    chapterNumber: chNum,
    subIndex: parsed.sub,
    isVillage: village,
    isBoss: Boolean(st.boss && bossKey),
    bossKey,
    next: nextId,
    prev: prevId,
    returnVillage: nearestVillageFor(id),
    terrain: resolveTerrain(id),
    bgColor: STAGE_THEME[id]?.bg ?? '#101420',
    entranceLevel: Math.max(1, Number(stageEntranceLevel(id) ?? 1)),
    enemyRoles: enemyRolesForStage(id, st),
    introLines,
    bossIntroLines,
    villageNpcs,
    quests,
  };
});

// 2. Classes (5 base families + 10 tier-2 branches + tier 3/4/5 = 35 classes)
const reqLevelByTier = {
  1: 1,
  2: JOB_LEVELS.t1,
  3: JOB_LEVELS.t2,
  4: JOB_LEVELS.t3,
  5: JOB_LEVELS.t4,
};

const classes = Object.values(CLASSES).map(c => {
  const family = familyOf(c.key);
  const total = bonusOf(c.key);
  const labels = SKILL_LABELS[c.key] ?? SKILL_LABELS[c.parent ?? ''] ?? [];
  const fifth = SKILL5_INFO[c.key];
  const skills = [
    labels[0] || (family === 'warrior' ? '열상 참격' : family === 'ranger' ? '속사 화살' : family === 'mage' ? '원소 탄환' : family === 'thief' ? '그림자 베기' : '강습 포격'),
    labels[1] || (family === 'warrior' ? '화염 낙인' : family === 'ranger' ? '관통 사격' : family === 'mage' ? '삼중 술식' : family === 'thief' ? '독아 낙인' : '폭렬 화약'),
    labels[2] || (family === 'warrior' ? '공명 기폭' : family === 'ranger' ? '질풍 도약' : family === 'mage' ? '원소 폭발' : family === 'thief' ? '연쇄 기폭' : '함포 일제사'),
    fifth?.name || labels[3] || (family === 'warrior' ? '무명 일섬' : family === 'ranger' ? '유성 화살비' : family === 'mage' ? '성운 붕괴' : family === 'thief' ? '월광 참수' : '심해 파쇄포'),
  ].map(sanitizeText);

  return {
    key: c.key,
    tier: c.tier,
    parent: c.parent ?? '',
    family,
    name: sanitizeText(c.name),
    title: sanitizeText(c.title),
    color: c.color,
    desc: sanitizeText(c.desc),
    reqLevel: reqLevelByTier[c.tier] ?? FIFTH_LEVEL,
    totalAtkPct: total.atkPct,
    totalCritAdd: total.critAdd,
    totalDefAdd: total.defAdd,
    totalHpAdd: total.hpAdd,
    totalMpAdd: total.mpAdd,
    totalSpeedPct: total.speedPct,
    totalBossDmgPct: total.bossDmgPct,
    cdMult: total.cdMult,
    skillMult: total.skillMult,
    skills,
  };
});

// 3. Canonical bosses
const bossSpriteMap = {
  dio: { sprite: 'dio', portrait: 'dio', repelOnly: true },
  harold: { sprite: 'kraken', portrait: 'harold', repelOnly: false },
  verodin: { sprite: 'dean', portrait: 'dean', repelOnly: true },
  rasion: { sprite: 'rasion', portrait: 'rasion', repelOnly: true },
  feron: { sprite: 'feron', portrait: 'feron', repelOnly: true },
  scarlet_blood: { sprite: 'scarlet', portrait: 'scarlet', repelOnly: true },
  scarlet_dark: { sprite: 'scarlet', portrait: 'scarlet', repelOnly: true },
  scarlet_seal: { sprite: 'scarlet', portrait: 'scarlet', repelOnly: true },
  desknis: { sprite: 'desknis', portrait: 'desknis', repelOnly: false },
  littlestar: { sprite: 'littlestar', portrait: 'littlestar', repelOnly: true },
  jade: { sprite: 'jade', portrait: 'jade', repelOnly: true },
  reversecore: { sprite: 'aicore', portrait: 'aicore', repelOnly: false },
  fabian: { sprite: 'fabian', portrait: 'fabian', repelOnly: true },
  snorikaking: { sprite: 'desknis', portrait: 'cartel', repelOnly: true },
};

const bosses = Object.entries(bossSpriteMap)
  .filter(([key]) => Boolean(BOSS_DEFS[key]))
  .map(([key, meta]) => {
    const b = BOSS_DEFS[key];
    return {
      key,
      name: sanitizeText(b.name),
      hp: Number(b.hp),
      atk: Number(b.atk),
      speed: Number(b.speed),
      exp: Number(b.exp),
      gold: Number(b.gold),
      spriteKey: meta.sprite,
      portraitKey: meta.portrait,
      repelOnly: meta.repelOnly,
      signature: b.sig ?? 'charge',
      p1Patterns: b.patterns?.p1 ?? ['charge', 'summon'],
      p2Patterns: b.patterns?.p2 ?? ['charge', 'wall', 'summon'],
      p3Patterns: b.patterns?.p3 ?? b.patterns?.p2 ?? ['charge', 'wall', 'nova'],
      introLines: dialogueLines(b.introDialogue),
    };
  });

// 4. Deterministic non-gacha equipment & potions (weapons, armors, accessories, consumables)
const pickRepresentative = (kind, maxCount) => {
  const pool = Object.values(ITEMS)
    .filter(i => i.kind === kind && !isCashStock(i.key) && Number(i.price ?? 0) > 0)
    .sort((a, b) => (a.reqLv ?? 1) - (b.reqLv ?? 1) || (a.price ?? 0) - (b.price ?? 0));
  if (pool.length <= maxCount) return pool;
  const picked = [];
  for (let i = 0; i < maxCount; i++) {
    const idx = Math.floor((i * (pool.length - 1)) / (maxCount - 1));
    const item = pool[idx];
    if (!picked.some(p => p.key === item.key)) picked.push(item);
  }
  return picked;
};

const equipment = [
  ...pickRepresentative('weapon', 14),
  ...pickRepresentative('armor', 12),
  ...pickRepresentative('accessory', 8),
].map(i => ({
  key: i.key,
  kind: i.kind,
  name: sanitizeText(i.name),
  tier: i.tier ?? 'common',
  reqLevel: Number(i.reqLv ?? 1),
  price: Number(i.price ?? 0),
  atk: Number(i.atk ?? 0),
  def: Number(i.def ?? 0),
  hp: Number(i.hp ?? 0),
  crit: Number(i.crit ?? 0),
}));

const consumables = ['potion_hp', 'potion_hp2', 'potion_mp', 'potion_mp2']
  .filter(k => Boolean(ITEMS[k]))
  .map(k => ({
    key: ITEMS[k].key,
    name: sanitizeText(ITEMS[k].name),
    price: Number(ITEMS[k].price ?? 30),
    healHp: Number(ITEMS[k].healHp ?? ITEMS[k].hp ?? (k === 'potion_hp2' ? 280 : k === 'potion_hp' ? 120 : 0)),
    healMp: Number(ITEMS[k].healMp ?? ITEMS[k].mp ?? (k === 'potion_mp2' ? 80 : k === 'potion_mp' ? 40 : 0)),
  }));

// 5. Optional training regions (SYSTEMS.md: kept separate from canon entry)
const trainingRegions = [
  { id: 'training_abyss', name: '수련 원정 · 고대 검술 도장', recommendedLevel: 5, terrain: 'ruin', enemyRoles: ['Thought', 'Dokkaebi', 'CursedWarden'] },
  { id: 'training_dio', name: '수련 원정 · 디오 패턴 연습', recommendedLevel: 10, terrain: 'castle', bossKey: 'dio', enemyRoles: [] },
  { id: 'training_kraken', name: '수련 원정 · 에스테반 전선 연습', recommendedLevel: 40, terrain: 'water', bossKey: 'harold', enemyRoles: [] },
  { id: 'training_scarlet', name: '수련 원정 · 성채 결전 연습', recommendedLevel: 80, terrain: 'castle', bossKey: 'scarlet_seal', enemyRoles: [] },
];

const worldData = {
  schemaVersion: 1,
  sourceCommitRef: '46506f9',
  questExpMultiplier: QUEST_EXP_MUL,
  fifthJobLevel: FIFTH_LEVEL,
  storyVillages: LILACWORLD_STORY_VILLAGES.map(v => ({
    key: v.key,
    name: sanitizeText(v.name),
    subtitle: sanitizeText(v.subtitle),
    after: v.after,
    before: v.before,
  })),
  expToNext: Array.from({ length: 220 }, (_, i) => expToNext(i + 1)),
  stages,
  classes,
  bosses,
  equipment,
  consumables,
  trainingRegions,
};

// Verify canon invariants from docs/godot/CANON.md
assert.equal(stages.find(s => s.id === 'village')?.next, 'lilacworld1x1');
assert.equal(stages.filter(s => s.region === 'lilacworld').length, 68);
assert.equal(stages.filter(s => s.region === 'grand_planet').length, 41);
assert.equal(stages.filter(s => s.region === 'snorika').length, 6);
assert.equal(stages.find(s => s.id === 'lilacworld3x2')?.next, 'lilacworld3v');
assert.equal(stages.find(s => s.id === 'lilacworld3v')?.next, 'lilacworld3x3');
assert.equal(stages.find(s => s.id === 'lilacworld4x3')?.next, 'lilacworld4v');
assert.equal(stages.find(s => s.id === 'lilacworld8x5')?.next, 'lilacworld9v');
assert.equal(stages.find(s => s.id === 'lilacworld15x4')?.next, 'dlcstargatev');
assert.equal(classes.length, 35);
assert(bosses.length >= 13);

const json = JSON.stringify(worldData, null, 2) + '\n';
for (const term of FORBIDDEN_TERMS) {
  assert(!json.includes(term), `Forbidden term leaked into WorldData.json: ${term}`);
}

const outPath = new URL('../../godot/Data/WorldData.json', import.meta.url);
if (process.argv.includes('--check')) {
  assert.equal(readFileSync(outPath, 'utf8'), json, 'Regenerate godot/Data/WorldData.json');
} else {
  writeFileSync(outPath, json);
}
console.log(
  'WorldData: %d stages (%d lilac, %d grand_planet, %d snorika), %d classes, %d bosses, %d equipment',
  stages.length,
  stages.filter(s => s.region === 'lilacworld').length,
  stages.filter(s => s.region === 'grand_planet').length,
  stages.filter(s => s.region === 'snorika').length,
  classes.length,
  bosses.length,
  equipment.length,
);
