#!/usr/bin/env node
// Universal StoryWorld generator (Node 18+ / Node 24 compatible).
// Generates and verifies native TileMapLayer JSON rooms for all 116 canonical stages
// in godot/Data/WorldData.json while preserving the 14 hand-crafted Chapter 1-3 rooms.
import { readFileSync, writeFileSync, existsSync, mkdirSync, copyFileSync } from "node:fs";
import { basename, join } from "node:path";
import { fileURLToPath } from "node:url";
import { createHash } from "node:crypto";
import assert from "node:assert/strict";
import { countryside } from "./lilac-paths.mjs";
import { stoneRoom } from "./stone-rooms.mjs";

const root = fileURLToPath(new URL("../../", import.meta.url));
const source = join(root, "public/assets/");
const target = join(root, "godot/assets/story/");
const worldData = JSON.parse(readFileSync(join(root, "godot/Data/WorldData.json"), "utf8"));
const check = process.argv.includes("--check");
if (!check) mkdirSync(target, { recursive: true });

// Hand-crafted Chapter 1-3 rooms are already generated and preserved verbatim.
const handcraftedIds = new Set([
  "lilacworld1x1", "lilacworld1x2", "lilacworld1x3", "lilacworld1x4",
  "lilacworld2x1", "lilacworld2x2", "lilacworld2x3", "lilacworld2x4",
  "lilacworld3x1", "lilacworld3x2", "lilacworld3v", "lilacworld3x3",
  "lilacworld3x4", "lilacworld3x5",
]);

// Speaker/NPC name -> cutscene-cast sprite filename
const CAST_SPRITES = [
  ["라일락", "lilac.png"],
  ["레지스터", "register.png"],
  ["리엘", "riel.png"],
  ["아리", "ari.png"],
  ["카르텔", "cartel.png"],
  ["벨리카", "vellica.png"],
  ["루시", "lucy.png"],
  ["베로니카", "veronica.png"],
  ["스칼렛", "scarlet.png"],
  ["제이드", "jade.png"],
  ["리틀스타", "littlestar.png"],
  ["파비안", "fabian.png"],
  ["피오나", "fiona.png"],
  ["딘", "dean.png"],
  ["제르", "dean.png"],
  ["페르온", "feron.png"],
  ["라시온", "rasion.png"],
  ["해롤드", "harold.png"],
  ["리안", "harold.png"],
  ["아이리스", "navigator.png"],
  ["엘버트", "investigator.png"],
  ["패트릭", "archivist.png"],
  ["체스", "lucy.png"],
  ["간호사", "lucy.png"],
  ["수련생", "fiona.png"],
  ["연구원", "scribe.png"],
  ["기록관", "archivist.png"],
  ["파수꾼", "star_keeper.png"],
  ["주막 손님", "storyteller.png"],
  ["연합", "union_guide.png"],
  ["보급관", "union_guide.png"],
  ["병사", "union_guide.png"],
  ["주민", "union_guide.png"],
];

function resolveCastSprite(name) {
  for (const [token, file] of CAST_SPRITES) {
    if (name && name.includes(token)) return file;
  }
  return "storyteller.png";
}

function hashStr(s) {
  let h = 2166136261 >>> 0;
  for (let i = 0; i < s.length; i++) {
    h = Math.imul(h ^ s.charCodeAt(i), 16777619) >>> 0;
  }
  return h;
}

function copyAsset(relPath) {
  const from = join(source, relPath);
  const to = join(target, basename(relPath));
  if (!existsSync(from)) return;
  if (existsSync(to)) {
    assert(readFileSync(from).equals(readFileSync(to)), "Preserving different local file " + to);
  } else {
    assert(!check, "Missing " + to);
    copyFileSync(from, to);
  }
}

// Verify original CC0 sheets
for (const [file, digest] of [
  ["Overworld.png", "2172a3629161c3c4a8c319efa5584f77d2ec28d6bf498b1d04e3e548e7717697"],
  ["objects.png", "fe55d5fda9f5d2a6d1052e51e9c64657e09b2f8b8486dbc708b53091c8422a44"],
]) {
  assert.equal(createHash("sha256").update(readFileSync(join(target, file))).digest("hex"), digest);
}

// Copy all cast sprites used across the 116 stages
const neededSprites = new Set([
  "lilac.png", "register.png", "riel.png", "ari.png", "cartel.png", "vellica.png",
  "lucy.png", "veronica.png", "scarlet.png", "jade.png", "littlestar.png", "fabian.png",
  "fiona.png", "dean.png", "feron.png", "rasion.png", "harold.png", "navigator.png",
  "investigator.png", "archivist.png", "scribe.png", "star_keeper.png", "storyteller.png",
  "union_guide.png",
]);
for (const sp of neededSprites) copyAsset("cutscene-cast/" + sp);

function ambientFor(stage) {
  if (stage.isBoss) {
    if (stage.bossKey?.startsWith("scarlet")) return "cfa0a8";
    if (stage.bossKey === "snorikaking") return "c2ddf5";
    if (stage.bossKey === "desknis" || stage.bossKey === "reversecore") return "a8a4cc";
    return "c69998";
  }
  if (stage.isVillage) {
    if (stage.region === "grand_planet") return "d4d6f4";
    return "f2e3d0";
  }
  switch (stage.terrain) {
    case "grass": return "f4edf8";
    case "forest": return "d6e4e0";
    case "snow": return "dceeff";
    case "sand": return "f7e5c8";
    case "wood": return "f2d2b4";
    case "earth": return "e4d2c6";
    case "castle": return "c2c4e8";
    case "ruin": return "c8b2d8";
    case "machine": return "aad4e8";
    case "astral": return "beb6f4";
    default: return "fff5e6";
  }
}

function themeFor(stage) {
  if (stage.isBoss) return "stone";
  if (stage.isVillage) return stage.region === "grand_planet" ? "stone" : "meadow";
  return ["castle", "ruin", "machine", "astral", "wood", "earth"].includes(stage.terrain) ? "stone" : "meadow";
}

function buildOpenMask(stage) {
  const seed = hashStr(stage.id);
  let cols, rows, width, height;
  if (stage.isVillage) {
    cols = 10; rows = 8; width = 1500; height = 860;
  } else if (stage.isBoss) {
    cols = 12; rows = 8; width = 1800; height = 1040;
  } else {
    cols = 14 + (stage.subIndex % 4);
    rows = (cols >= 15) ? 9 : 8;
    width = cols * 150;
    height = rows * 138;
  }

  const open = Array(cols * rows).fill(false);
  const mid = Math.floor((rows - 1) / 2);
  const center = Math.floor(cols / 2);
  const rect = (x0, y0, x1, y1) => {
    for (let y = Math.max(1, y0); y <= Math.min(rows - 2, y1); y++) {
      for (let x = Math.max(1, x0); x <= Math.min(cols - 2, x1); x++) {
        open[y * cols + x] = true;
      }
    }
  };

  const entry = mid * cols + 1;
  const exit = mid * cols + (cols - 2);
  let focus = mid * cols + center;

  if (stage.isBoss) {
    // Undertale Judgment Hall / Last Corridor approach into a solemn sanctum
    rect(1, mid - 1, cols - 2, mid + 1);
    rect(Math.max(4, center - 2), 1, Math.min(cols - 3, center + 3), rows - 2);
    // Symmetrical alcove pillars along the western approach
    if (cols >= 12) {
      open[1 * cols + 3] = false;
      open[(rows - 2) * cols + 3] = false;
    }
    focus = mid * cols + Math.min(cols - 3, center + 1);
  } else if (stage.isVillage) {
    // Cozy warm village square with soft corners
    rect(1, mid - 1, cols - 2, mid + 1);
    rect(2, 2, cols - 3, rows - 3);
    rect(3, 1, cols - 4, rows - 2);
    focus = mid * cols + center;
  } else {
    const variant = seed % 5;
    if (variant === 0) {
      // Forked road around a central scenic island
      rect(1, mid - 1, 4, mid + 1);
      rect(cols - 5, mid - 1, cols - 2, mid + 1);
      rect(3, 1, cols - 4, 2);
      rect(3, rows - 3, cols - 4, rows - 2);
      rect(3, 1, 4, rows - 2);
      rect(cols - 5, 1, cols - 4, rows - 2);
      focus = 2 * cols + center;
    } else if (variant === 1) {
      // S-bend valley with a wide southern clearing
      rect(1, mid - 1, 5, mid + 1);
      rect(4, mid, cols - 4, rows - 2);
      rect(cols - 5, 2, cols - 2, rows - 2);
      rect(2, 1, 6, mid);
      focus = (rows - 3) * cols + center;
    } else if (variant === 2) {
      // Twin chambers connected by north & south passages
      rect(1, 2, Math.max(4, center - 1), rows - 3);
      rect(Math.min(cols - 5, center + 1), 2, cols - 2, rows - 3);
      rect(2, 1, cols - 3, 2);
      rect(2, rows - 3, cols - 3, rows - 2);
      focus = (mid - 1) * cols + Math.max(3, center - 2);
    } else if (variant === 3) {
      // Undertale Ruins-style pillared promenade with quiet north/south memory alcoves
      rect(1, mid - 1, cols - 2, mid + 1);
      rect(3, 1, cols - 4, rows - 2);
      for (let px = 4; px <= cols - 5; px += 3) {
        if (px !== center) {
          open[(mid - 2) * cols + px] = false;
          open[(mid + 2) * cols + px] = false;
        }
      }
      focus = mid * cols + center;
    } else {
      // Quiet Waterfall-style bridge corridor opening into an overlook clearing
      rect(1, mid - 1, cols - 2, mid + 1);
      rect(3, 1, cols - 4, rows - 2);
      open[1 * cols + 3] = false;
      open[1 * cols + (cols - 4)] = false;
      open[(rows - 2) * cols + 3] = false;
      open[(rows - 2) * cols + (cols - 4)] = false;
      focus = mid * cols + center;
    }
  }

  // Ensure entry, focus, exit are strictly open
  open[entry] = true;
  open[exit] = true;
  open[focus] = true;

  // Keep only cells connected to exit via BFS so no trapped pockets exist
  const reachable = new Set([exit]);
  const q = [exit];
  while (q.length) {
    const c = q.shift();
    const x = c % cols, y = Math.floor(c / cols);
    for (const [dx, dy] of [[1,0],[-1,0],[0,1],[0,-1]]) {
      const nx = x + dx, ny = y + dy;
      if (nx < 1 || nx >= cols - 1 || ny < 1 || ny >= rows - 1) continue;
      const nc = ny * cols + nx;
      if (open[nc] && !reachable.has(nc)) { reachable.add(nc); q.push(nc); }
    }
  }
  for (let i = 0; i < open.length; i++) if (open[i] && !reachable.has(i)) open[i] = false;
  assert(open[entry] && open[focus] && open[exit], stage.id + " disconnected S/F/E");

  return { width, height, cols, rows, entry, focus, exit, open };
}

function bfsPath(cols, rows, open, start, end) {
  const prev = new Map([[start, -1]]);
  const q = [start];
  while (q.length) {
    const c = q.shift();
    if (c === end) break;
    const x = c % cols, y = Math.floor(c / cols);
    for (const [dx, dy] of [[1,0],[-1,0],[0,1],[0,-1]]) {
      const nx = x + dx, ny = y + dy;
      if (nx < 0 || nx >= cols || ny < 0 || ny >= rows) continue;
      const nc = ny * cols + nx;
      if (open[nc] && !prev.has(nc)) { prev.set(nc, c); q.push(nc); }
    }
  }
  assert(prev.has(end), "Unreachable path");
  const out = [];
  for (let cur = end; cur !== -1; cur = prev.get(cur)) out.push(cur);
  return out.reverse();
}

function pathTile(road, x, y) {
  const has = (dx, dy) => road.has((y + dy) * 200 + x + dx);
  const col = !has(-1, 0) ? 0 : !has(1, 0) ? 2 : 1;
  const row = !has(0, -1) ? 0 : !has(0, 1) ? 2 : 1;
  if (col === 1 && row === 1) {
    for (const dx of [-1, 1]) for (const dy of [-1, 1])
      if (!has(dx, dy)) return [dx === 1 ? 0 : 1, dy === 1 ? 32 : 33];
  }
  return [col, 29 + row];
}

function buildProceduralTiles(stage, room, theme) {
  const w = room.cols * 4, h = room.rows * 4;
  const cells = () => Array(w * h).fill(-1);
  const result = { Border: cells(), Ground: cells(), Detail: cells(), Props: [] };
  const open = (x, y) => x >= 0 && x < w && y >= 0 && y < h &&
    room.open[Math.floor(y / 4) * room.cols + Math.floor(x / 4)];
  const tile = (layer, x, y, col, row) => {
    assert(x >= 0 && x < w && y >= 0 && y < h && col >= 0 && row >= 0 && col < 40 && row < 36);
    result[layer][y * w + x] = row * 40 + col;
  };
  const prop = (Key, x, y, width) => {
    const cx = Math.floor(x / 4), cy = Math.floor(y / 4);
    if (cx < 0 || cx >= room.cols || cy < 0 || cy >= room.rows) return;
    if (room.open[cy * room.cols + cx]) return; // never place in walkable area
    result.Props.push({ Key, X: x * room.width / w, Y: y * room.height / h, Width: width * room.width / w });
  };

  const scatter = (x, y) => {
    let v = Math.imul(x + 101 + hashStr(stage.id), 0x1f123bb5) ^ Math.imul(y + 71, 0x5f356495);
    v = Math.imul(v ^ (v >>> 16), 0x45d9f3b);
    return (v ^ (v >>> 16)) >>> 0;
  };

  if (theme === "stone") {
    const inside = (x, y) => open(x, y);
    const side = (x, y) => !inside(x - 1, y) ? -1 : !inside(x + 1, y) ? 1 : 0;
    const fx = (room.focus % room.cols) * 4 + 2;
    const fy = Math.floor(room.focus / room.cols) * 4 + 2;

    for (let y = 0; y < h; y++) {
      for (let x = 0; x < w; x++) {
        if (open(x, y)) {
          const edge = side(x, y);
          const north = !inside(x, y - 1);
          const south = !inside(x, y + 1);
          const limestone = [23 + edge, south ? 2 : 1];
          const pavers = [13 + (x % 2), 15 + (y % 2)];
          if (stage.isBoss) {
            const dx = Math.abs(x - fx), dy = Math.abs(y - fy);
            const ring = Math.max(dx, dy, dx + dy - 4.5);
            tile("Ground", x, y, ...(ring === 8.5 || (dy < 1 && dx > 8.5) ? limestone : (edge || north || south) ? [12, 13 + (x % 2)] : pavers));
          } else {
            const accent = Math.abs(x - fx) <= 3 && Math.abs(y - fy) <= 2;
            tile("Ground", x, y, ...(accent ? limestone : (edge || north || south) ? [14, 11 + ((x + y) % 2)] : pavers));
          }
          if (scatter(x, y) % 41 === 0) tile("Detail", x, y, 11 + (x % 2), 22 + (y % 2));
        } else {
          let face = null;
          for (let d = 1; d <= 4; d++) {
            if (!inside(x, y + d)) continue;
            const col = 23 + side(x, y + d);
            face = d === 4 ? [col, 2] : [col, 6 - d];
            break;
          }
          if (!face) {
            if (inside(x, y - 1)) face = [23, 3];
            else if (inside(x - 1, y)) face = [24, 1];
            else if (inside(x + 1, y)) face = [22, 1];
          }
          if (face) tile("Border", x, y, ...face);
        }
      }
    }

    // Perimeter props on north-facing wall bands
    for (let y = 3; y < h - 1; y++) {
      for (let x = 4; x < w - 4; x += 6) {
        if (!open(x, y) && open(x, y + 1)) {
          const s = scatter(x, y) % 5;
          if (s === 0) prop("torch", x + 0.5, y + 0.75, 1);
          else if (s === 1) prop("banner", x + 0.5, y + 0.8, 1.6);
          else if (s === 2) prop(stage.isBoss ? "statue" : "crate", x + 0.5, y + 0.9, stage.isBoss ? 1.9 : 1.5);
          else if (s === 3) prop("barrel", x + 0.5, y + 0.9, 1.3);
          else prop("rocks", x + 0.5, y + 0.9, 2.0);
        }
      }
    }
    return result;
  }

  // Outdoor (meadow/forest/snow/sand/village)
  const p1 = bfsPath(room.cols, room.rows, room.open, room.entry, room.focus);
  const p2 = bfsPath(room.cols, room.rows, room.open, room.focus, room.exit);
  const spine = [...p1, ...p2.slice(1)];
  const road = new Set();
  for (let i = 1; i < spine.length; i++) {
    const ax = (spine[i - 1] % room.cols) * 4 + 2, ay = Math.floor(spine[i - 1] / room.cols) * 4 + 2;
    const bx = (spine[i] % room.cols) * 4 + 2, by = Math.floor(spine[i] / room.cols) * 4 + 2;
    const steps = Math.max(Math.abs(bx - ax), Math.abs(by - ay));
    for (let n = 0; n <= steps; n++) {
      const cx = ax + Math.round((n * (bx - ax)) / steps);
      const cy = ay + Math.round((n * (by - ay)) / steps);
      for (let a = cx - 2; a < cx + 2; a++) for (let b = cy - 2; b < cy + 2; b++) {
        if (open(a, b)) road.add(b * 200 + a);
      }
    }
  }

  const grass = [[0, 0], [5, 10], [0, 0], [5, 9], [5, 10], [5, 9], [0, 0]];
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const seed = scatter(x, y);
      if (open(x, y)) {
        const isRoad = road.has(y * 200 + x);
        const ground = isRoad ? pathTile(road, x, y) : grass[seed % grass.length];
        tile("Ground", x, y, ...ground);
        if (!isRoad && seed % 13 === 0) tile("Detail", x, y, seed % 5 === 0 ? 0 : 1, 8);
        if (isRoad && ground[0] === 1 && ground[1] === 30 && seed % 47 === 0) tile("Ground", x, y, 1, 34);
      } else {
        tile("Border", x, y, ...grass[seed % grass.length]);
        if (open(x, y - 1) || open(x, y + 1)) tile("Detail", x, y, 2, 13);
        else if (open(x - 1, y)) tile("Detail", x, y, 1, 14);
        else if (open(x + 1, y)) tile("Detail", x, y, 3, 14);
      }
    }
  }

  // Place village houses or forest trees/rocks strictly on non-walkable cells
  for (let y = 2; y < h - 1; y += 2) {
    for (let x = 2; x < w - 1; x += 2) {
      if (open(x, y)) continue;
      const seed = scatter(x, y);
      if (stage.isVillage && y === 3 && (x === 14 || x === 24) && !open(x, y) && open(x, y + 1)) {
        prop(x === 24 ? "stall" : "house", x + 0.5, y + 0.9, 5.2);
        continue;
      }
      if (open(x - 1, y) || open(x, y - 1) || open(x + 1, y) || open(x, y + 1) || seed % 7 < 3) {
        const key = stage.terrain === "snow" || stage.terrain === "sand"
          ? (seed % 3 === 0 ? "rocks" : "tree")
          : (seed % 3 ? "tree" : "oak");
        prop(key, x + (seed % 4) * 0.08, y + 0.4, 2.6 + (seed % 5) * 0.2);
      }
    }
  }

  return result;
}

function buildNpcsFor(stage) {
  if (stage.isVillage && stage.villageNpcs?.length) {
    return stage.villageNpcs.map((npc, idx) => ({
      Id: `${stage.id}_npc_${idx}`,
      Name: npc.name,
      Sprite: resolveCastSprite(npc.name),
      Kind: "village",
      QuestId: "",
      VillageNpcIndex: idx,
      Anchor: idx === 0 ? "start" : "focus",
      OffsetX: idx === 0 ? 170 : 85,
      OffsetY: idx === 0 ? -36 : 42,
    }));
  }
  const talkQuest = stage.quests?.find(q => q.type === "talk");
  if (talkQuest) {
    const speaker = talkQuest.lines?.[0]?.speaker || talkQuest.targetLabel || "안내인";
    return [{
      Id: `${stage.id}_${talkQuest.id}`,
      Name: speaker,
      Sprite: resolveCastSprite(speaker),
      Kind: "talk",
      QuestId: talkQuest.id,
      VillageNpcIndex: -1,
      Anchor: "focus",
      OffsetX: 0,
      OffsetY: 0,
    }];
  }
  return [];
}

let generated = 0, preserved = 0;
for (const stage of worldData.stages) {
  const outPath = join(target, stage.id + ".json");
  if (handcraftedIds.has(stage.id)) {
    assert(existsSync(outPath), "Missing handcrafted room " + stage.id);
    preserved++;
    continue;
  }
  const room = buildOpenMask(stage);
  const theme = themeFor(stage);
  const result = buildProceduralTiles(stage, room, theme);
  const npcs = buildNpcsFor(stage);

  // Strict invariants
  assert(room.open.every((o, i) => !o || (
    i >= room.cols && i < room.open.length - room.cols && i % room.cols !== 0 && i % room.cols !== room.cols - 1
  )), stage.id + " unbounded room");
  for (const { Key, X, Y } of result.Props) {
    const cell = Math.floor(Y / (room.height / room.rows)) * room.cols + Math.floor(X / (room.width / room.cols));
    assert.equal(room.open[cell], false, `${stage.id} prop ${Key} in walkable cell`);
  }
  assert.equal(result.Ground.length, room.open.length * 16, stage.id + " ground length");
  for (const [cell, id] of result.Ground.entries()) {
    const cols = room.cols * 4;
    const coarse = Math.floor(cell / (cols * 4)) * room.cols + Math.floor((cell % cols) / 4);
    assert.equal(id >= 0, room.open[coarse], stage.id + " floor mismatch");
  }

  const desc = stage.isVillage
    ? `${stage.name}을 둘러보고 동쪽 출구로`
    : stage.isBoss
      ? `${stage.name} 결전을 마치고 다음 구역으로`
      : `${stage.name}을 지나 동쪽 출구로`;

  const data = {
    Width: room.width,
    Height: room.height,
    Cols: room.cols,
    Rows: room.rows,
    Entry: room.entry,
    Focus: room.focus,
    Exit: room.exit,
    Open: room.open,
    Description: desc,
    Background: stage.bgColor || "#292638",
    Theme: theme,
    AmbientLight: ambientFor(stage),
    WaterAnim: false,
    Npcs: npcs,
    ...result,
  };

  if (check) assert.deepEqual(JSON.parse(readFileSync(outPath, "utf8")), data, stage.id + " mismatch");
  else writeFileSync(outPath, JSON.stringify(data) + "\n");
  generated++;
}

console.log(`ALL STORY WORLDS READY: ${preserved} handcrafted + ${generated} generated = ${preserved + generated} total rooms verified.`);
