#!/usr/bin/env node
// Node 24. Reuse the original room metadata, pathfinder, and assets.
// Only the room contours below are new. S / F / E pin the original story beats.
import { readFileSync, writeFileSync, existsSync, mkdirSync, copyFileSync } from "node:fs";
import { basename, join } from "node:path";
import { fileURLToPath } from "node:url";
import assert from "node:assert/strict";
import "../../tests/ts-resolve-hook.mjs";

const { STAGES, STAGE_THEME } = await import("../../src/game/stages.ts");
const { authoredRoomLayout } = await import("../../src/game/authoredLayouts.ts");
const { nextStepToward } = await import("../../src/game/navigation.ts");
import { createHash } from "node:crypto";
import { countryside } from "./lilac-paths.mjs";
import { stoneRoom } from "./stone-rooms.mjs";
const source = fileURLToPath(new URL("../../public/assets/", import.meta.url));
const target = fileURLToPath(new URL("../../godot/assets/story/", import.meta.url));
const check = process.argv.includes("--check");
if (!check) mkdirSync(target, { recursive: true });

// Room metadata drives StoryWorld.cs (no per-ID hardcoding in C#).
const roomMeta = {
  lilacworld1x1: {
    Theme: "meadow", AmbientLight: "fff9ee", WaterAnim: true,
    Npcs: [{ Id: "lilac", Name: "라일락", Sprite: "lilac.png", Kind: "lesson", QuestId: "", VillageNpcIndex: -1, Anchor: "start", OffsetX: 188, OffsetY: -12 }],
  },
  lilacworld1x2: {
    Theme: "meadow", AmbientLight: "fff9ee", WaterAnim: false,
    Npcs: [{ Id: "register", Name: "레지스터", Sprite: "register.png", Kind: "lesson", QuestId: "", VillageNpcIndex: -1, Anchor: "start", OffsetX: 188, OffsetY: -12 }],
  },
  lilacworld1x3: { Theme: "stone", AmbientLight: "bcbfdf", WaterAnim: false, Npcs: [] },
  lilacworld1x4: { Theme: "stone", AmbientLight: "948dab", WaterAnim: false, Npcs: [] },
  lilacworld2x1: { Theme: "meadow", AmbientLight: "f7d5b5", WaterAnim: false, Npcs: [] },
  lilacworld2x2: { Theme: "meadow", AmbientLight: "d4a7ad", WaterAnim: false, Npcs: [] },
  lilacworld2x3: { Theme: "stone", AmbientLight: "c69998", WaterAnim: false, Npcs: [] },
  lilacworld2x4: { Theme: "meadow", AmbientLight: "b5b5d1", WaterAnim: false, Npcs: [] },
  lilacworld3x1: { Theme: "meadow", AmbientLight: "f4f7ec", WaterAnim: false, Npcs: [] },
  lilacworld3x2: { Theme: "meadow", AmbientLight: "d6e1ea", WaterAnim: false, Npcs: [] },
  lilacworld3v: {
    Theme: "meadow", AmbientLight: "f2e3d0", WaterAnim: false,
    Npcs: [
      { Id: "tavern_guest", Name: "주막 손님", Sprite: "storyteller.png", Kind: "village", QuestId: "", VillageNpcIndex: 0, Anchor: "start", OffsetX: 170, OffsetY: -36 },
      { Id: "kaliya_resident", Name: "칼리야 주민", Sprite: "union_guide.png", Kind: "village", QuestId: "", VillageNpcIndex: 1, Anchor: "focus", OffsetX: 85, OffsetY: 42 },
    ],
  },
  lilacworld3x3: {
    Theme: "stone", AmbientLight: "f0cfb0", WaterAnim: false,
    Npcs: [{ Id: "riel", Name: "리엘", Sprite: "riel.png", Kind: "talk", QuestId: "33-hw5", VillageNpcIndex: -1, Anchor: "focus", OffsetX: 0, OffsetY: 0 }],
  },
  lilacworld3x4: { Theme: "stone", AmbientLight: "c9d4e8", WaterAnim: false, Npcs: [] },
  lilacworld3x5: { Theme: "meadow", AmbientLight: "f7edd8", WaterAnim: false, Npcs: [] },
};

const rooms = [
  ["lilacworld1x1", "아래쪽 절벽길을 따라 동쪽 전망대로", [
    "##############",
    "##...#########",
    "#....######..#",
    "#S....#####.E#",
    "#.....#####..#",
    "###.......F..#",
    "#########...##",
    "##############",
  ]],
  ["lilacworld1x2", "수련터 너머 민가를 돌아 동쪽 광장으로", [
    "###############",
    "###..#####...##",
    "#.............#",
    "#.....###.....#",
    "#S....###.F..E#",
    "#.....###.....#",
    "#...........###",
    "##...#####..###",
    "###############",
  ]],
  ["lilacworld1x3", "북쪽 회랑과 남쪽 계단을 지나 성의 뒷문으로", [
    "################",
    "###......#######",
    "###.###..#######",
    "#...###...##...#",
    "#S..###.F.##..E#",
    "#..####...##...#",
    "#######..###..##",
    "#######.......##",
    "################",
  ]],
  ["lilacworld1x4", "감방 사이의 남쪽 통로를 따라 검이 잠든 방으로", [
    "#################",
    "####..##..#######",
    "####..##..###..##",
    "#.........###..##",
    "#S..##..###....E#",
    "#..###..###.F...#",
    "######........###",
    "###########..####",
    "#################",
  ]],
  ["lilacworld2x1", "아지트의 안방에서 뒷길을 따라 마을 서쪽으로", [
    "##############",
    "###....#######",
    "#...F..##...##",
    "#S....###...E#",
    "#...#.###.#..#",
    "#####.....####",
    "#####...######",
    "##############",
  ]],
  ["lilacworld2x2", "무너진 골목 남쪽으로 돌아 마을 안쪽으로", [
    "###############",
    "##..######..###",
    "#...######..###",
    "#....####...###",
    "#S...####.F..E#",
    "#..#.####.....#",
    "##...##...##..#",
    "####.....######",
    "###############",
  ]],
  ["lilacworld2x3", "좁은 입구 너머 디오가 나타난 마을 광장", [
    "##########",
    "###....###",
    "##......##",
    "#S...F..E#",
    "#........#",
    "##......##",
    "###....###",
    "##########",
  ]],
  ["lilacworld2x4", "전투가 끝난 뒤 민가 사이를 지나 동쪽 마당으로", [
    "#################",
    "##...######...###",
    "#....####......##",
    "#....##........##",
    "#S..........F..E#",
    "#......##......##",
    "####...###....###",
    "#####..##########",
    "#################",
  ]],
  ["lilacworld3x1", "숲길 갈림목을 돌아 칼리야 언덕 쪽으로", [
    "##############",
    "###....#######",
    "#......F..####",
    "#S....###...E#",
    "#....####....#",
    "###.........##",
    "#####...######",
    "##############",
  ]],
  ["lilacworld3x2", "도깨비들이 출몰하는 언덕 능선을 넘어 칼리야로", [
    "###############",
    "####...########",
    "##.......###..#",
    "#........##...#",
    "#S....####...E#",
    "#....#####....#",
    "###........F..#",
    "######.....####",
    "###############",
  ]],
  ["lilacworld3v", "칼리야 마을 광장을 지나 리엘의 주막으로", [
    "##########",
    "###....###",
    "#........#",
    "#S...F..E#",
    "#........#",
    "##......##",
    "###....###",
    "##########",
  ]],
  ["lilacworld3x3", "도사 리엘과 이야기를 마치고 수련장으로", [
    "################",
    "###.......######",
    "##........######",
    "#....F....###..#",
    "#S............E#",
    "#....####......#",
    "#####....#....##",
    "#####.........##",
    "################",
  ]],
  ["lilacworld3x4", "카피와 순환 수련을 마치고 동쪽 출구로", [
    "#################",
    "####.........####",
    "###...........###",
    "#...............#",
    "#S......F......E#",
    "#...............#",
    "###...........###",
    "####.........####",
    "#################",
  ]],
  ["lilacworld3x5", "칼리야 국경길을 넘어 에벤트 왕국 방면으로", [
    "##################",
    "#####.......######",
    "###......F....####",
    "#.....###......###",
    "#S....###.......E#",
    "#.....####.......#",
    "###..........#####",
    "######.....#######",
    "##################",
  ]],
];

function copy(path) {
  const from = join(source, path), to = join(target, basename(path));
  if (existsSync(to)) {
    assert(readFileSync(from).equals(readFileSync(to)), 'Preserving different local file ' + to);
  } else {
    assert(!check, "Missing " + to);
    copyFileSync(from, to);
  }
}

function capture(key, room, meta) {
  const w = room.cols * 4, h = room.rows * 4;
  const cells = () => Array(w*h).fill(-1);
  const result = { Border: cells(), Ground: cells(), Detail: cells(), Props: [] };
  const open = (x,y) => x>=0 && x<w && y>=0 && y<h &&
    room.open[Math.floor(y/4)*room.cols+Math.floor(x/4)];
  function tile(layer,x,y,col,row) {
    assert(x>=0 && x<w && y>=0 && y<h && col>=0 && row>=0 && col<40 && row<36);
    result[layer][y*w+x] = row*40+col;
  }
  function prop(Key,x,y,width) {
    result.Props.push({ Key, X:x*room.cellW/4, Y:y*room.cellH/4, Width:width*room.cellW/4 });
  }
  const build = meta.Theme === "stone" ? stoneRoom : countryside;
  build({key,w,h,open,tile,prop});
  return result;
}

function route(room, start, end) {
  let cell = start, count = 0;
  while (cell !== end) {
    const next = nextStepToward(room, cell, end);
    assert(next !== null && ++count <= room.open.length, 'Unreachable marker in ' + room.authored.stageKey);
    cell = next;
  }
  return count;
}

function fallbackVillageRoom(key, stage) {
  const cols = Math.max(10, Math.floor(stage.width / 144));
  const rows = Math.max(8, Math.floor(stage.height / 128));
  const mid = Math.floor((rows - 1) / 2);
  return {
    cols, rows, cellW: stage.width / cols, cellH: stage.height / rows,
    open: Array(cols * rows).fill(false),
    entry: mid * cols + 1,
    exit: mid * cols + cols - 2,
    authored: { stageKey: key, focus: mid * cols + Math.floor(cols / 2) },
  };
}

// Original CC0 sheets from ArMM1998's gfx_3.zip. No download at build time.
for (const [file,digest] of [
  ["Overworld.png","2172a3629161c3c4a8c319efa5584f77d2ec28d6bf498b1d04e3e548e7717697"],
  ["objects.png","fe55d5fda9f5d2a6d1052e51e9c64657e09b2f8b8486dbc708b53091c8422a44"],
]) assert.equal(createHash("sha256").update(readFileSync(join(target,file))).digest("hex"),digest);
for (const file of ["fx_ground_shadow.png","glow.png","cv_torch.png"]) copy(file);
for (const effect of ["sword-slash", "double-slash", "hit-spark", "crit-hit"]) copy("fx/" + effect + ".png");
copy("campaign/pixelfx-LICENSE.txt");
for (const frame of ["idle0","idle1","run0","run1","run2","run3","atk0"]) copy("lil_rat_" + frame + ".png");
for (const actor of ["lilac", "register", "riel", "storyteller", "union_guide"]) copy("cutscene-cast/" + actor + ".png");
for (const icon of ["item_wpn_greatsword", "quest_mark"]) copy(icon + ".webp");
for (let i = 0; i < 8; i++) copy("portal" + i + ".webp");
for (const [key, description, rows] of rooms) {
  const stage = STAGES[key];
  const meta = roomMeta[key];
  const room = authoredRoomLayout(key, stage.width, stage.height) ?? fallbackVillageRoom(key, stage);
  const focus = room.authored.focus;
  assert.equal(rows.length, room.rows, key);
  for (const row of rows) assert.equal(row.length, room.cols, key + ' ' + row);
  const letters = rows.join("");
  assert.match(letters, /^[#.SFE]+$/);
  assert.deepEqual(["S","F","E"].map(ch => letters.indexOf(ch)), [room.entry, focus, room.exit], key);
  room.open = Array.from(letters, ch => ch !== "#");
  assert(room.open.every((open, i) => !open || (
    i >= room.cols && i < letters.length - room.cols && i % room.cols !== 0 && i % room.cols !== room.cols - 1
  )), key + ' unbounded room');
  const a = route(room, room.entry, focus), b = route(room, focus, room.exit);
  for (const [i, open] of room.open.entries()) if (open) route(room, i, room.exit);
  const result = capture(key, room, meta);
  for (const { X, Y } of result.Props) {
    const cell = Math.floor(Y / room.cellH) * room.cols + Math.floor(X / room.cellW);
    assert.equal(room.open[cell], false, key + ' prop in walkable area '+ JSON.stringify([X/room.cellW*4,Y/room.cellH*4]));
  }
  assert.equal(result.Ground.length, room.open.length * 16);
  for (const [cell, id] of result.Ground.entries()) {
    const cols = room.cols * 4;
    const coarse = Math.floor(cell / (cols * 4)) * room.cols + Math.floor((cell % cols) / 4);
    assert.equal(id >= 0, room.open[coarse], key + ' floor mismatch');
  }
  const data = {
    Width: stage.width, Height: stage.height, Cols: room.cols, Rows: room.rows,
    Entry: room.entry, Focus: focus, Exit: room.exit, Open: room.open,
    Description: description, Background: STAGE_THEME[key].bg,
    ...meta, ...result,
  };
  const path = join(target, key + ".json");
  if (check) assert.deepEqual(JSON.parse(readFileSync(path)), data, key + " mismatch");
  else writeFileSync(path, JSON.stringify(data) + "\n");
  console.log(key, stage.width + 'x' + stage.height, a + '+' + b + ' steps via landmark,', result.Props.length, 'props');
}
