#!/usr/bin/env node
// Universal StoryWorld generator (Node 18+ / Node 24 compatible).
// Generates and verifies native TileMapLayer JSON rooms for all 116 canonical stages
// in godot/Data/WorldData.json while preserving the 14 hand-crafted Chapter 1-3 rooms.
import { readFileSync, writeFileSync, existsSync, mkdirSync, copyFileSync } from "node:fs";
import { basename, join } from "node:path";
import { fileURLToPath } from "node:url";
import { verifySheets } from "./story-sheets.mjs";
import assert from "node:assert/strict";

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

verifySheets(target);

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

// 160px bands, one per local craft in Trailwork.png. Keep the original sanctuary
// type independent of the artwork so repainting an arena doesn't move save stars.
function trailBand(stage) {
  if (stage.isVillage) return undefined;
  const chapter = {snorika:0, dlcprisma:2, dlcreverse:3, dlcstargate:4, dlcneocity:6};
  const boss = {scarlet_blood:7, scarlet_dark:5, scarlet_seal:12, desknis:5};
  const terrain = {snow:0, sand:1, machine:2, astral:4, castle:8, ruin:9, wood:10, earth:11};
  return boss[stage.bossKey] ?? chapter[stage.chapterKey] ?? terrain[stage.terrain];
}

function buildOpenMask(stage) {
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

  let entry = mid * cols + 1;
  let exit = mid * cols + (cols - 2);
  let flower;
  let focus = mid * cols + center;

  if (stage.isBoss) {
    // Leave the entire duelling square clear. Only the approach, flanks and exits vary.
    rect(4, 1, 9, 6);
    rect(1, 2, 10, 4);
    switch (stage.bossKey) {
      case 'jade': case 'scarlet_seal': // crossing galleries
        rect(2, 1, 3, 5); rect(9, 1, 10, 5); exit = cols + 7; break;
      case 'snorikaking': case 'littlestar': // broad terrace for the two ring attacks
        rect(2, 2, 10, 5); rect(3, 1, 9, 6); exit = 6 * cols + 8; break;
      case 'rasion': case 'scarlet_blood': case 'fabian': // long charge lane
        rect(1, 2, 10, 5); rect(1, 1, 2, 6); break;
      case 'harold': case 'reversecore': // staggered docks
        rect(1, 4, 5, 6); rect(8, 1, 10, 3); entry = 5 * cols + 1; exit = 2 * cols + 10; break;
      case 'desknis': case 'scarlet_dark': // split west wing
        rect(1, 1, 3, 6); open[3 * cols + 3] = false; entry = 2 * cols + 1; exit = 6 * cols + 6; break;
    }
    focus = mid * cols + Math.min(cols - 3, center + 1);
  } else if (stage.isVillage) {
    // Cozy warm village square with soft corners
    rect(1, mid - 1, cols - 2, mid + 1);
    rect(2, 2, cols - 3, rows - 3);
    rect(3, 1, cols - 4, rows - 2);
    focus = mid * cols + center;
  } else if (['lilacworld4x3','lilacworld9x2','lilacworld15x2','dlcneocity10'].includes(stage.id)) {
    // Short promenades for assembly, remembrance and the final farewell.
    rect(1, mid-1, cols-2, mid+1);
    rect(3, 1, cols-4, rows-2);
  } else {
    // Each trail has a signposted route via the quest and a separate flower spur or loop.
    const chapter = stage.chapterNumber || ['dlcstargate','dlcprisma','dlcreverse','dlcneocity','snorika'].indexOf(stage.chapterKey) + 16;
    const shape = stage.id === 'lilacworld10x3' ? 5 : (chapter * 5 + stage.subIndex) % 6;
    const flip = (chapter + Math.floor(stage.subIndex / 2)) % 2;
    const end = rows - 2, r = cols - 2, c = center, m = mid;
    const row = y => flip ? end + 1 - y : y;
    const cell = (x, y) => row(y) * cols + x;
    const lane = (x, y, x2, y2) => rect(x, row(flip ? y2 : y), x2, row(flip ? y : y2));
    switch (shape) {
      case 0: // horseshoe: the inside bridge skips the high garden
        lane(1, 2, 4, end); lane(3, 1, r-2, 2); lane(4, m+1, r, end);
        lane(r-4, 1, r-2, end);
        entry=cell(1,end-1); focus=cell(c,m+1); exit=cell(r-2,2); flower=cell(c,1); break;
      case 1: // twin banks, with a short crossing and an outer quay
        lane(1, 1, c-2, 3); lane(3, 2, 4, end); lane(3, end-1, r-2, end);
        lane(c-3, 2, r, 3); lane(r-4, 1, r, end-1);
        entry=cell(1,2); focus=cell(r-3,3); exit=cell(r,end-1); flower=cell(c,end); break;
      case 2: // switchback with a lookout behind the first turn
        lane(1, m, 5, end); lane(4, 1, 5, end-1); lane(5, 1, r-2, 2);
        lane(r-4, 2, r, end); lane(c, end-1, r-3, end);
        entry=cell(1,end-1); focus=cell(c,2); exit=cell(r-2,end); flower=cell(c,end); break;
      case 3: // stepped ascent, hollow summit
        lane(1, end-2, c, end); lane(c-2, 2, c+1, end-1); lane(2, 1, c, 2);
        lane(c, 1, r, 3); lane(r-2, 3, r, end-1);
        entry=cell(1,end-1); focus=cell(c,m); exit=cell(r-1,1); flower=cell(3,1); break;
      case 4: // diagonal through the central court; optional exit-side orchard
        lane(1, 1, 4, m+1); lane(3, m-1, r-2, m+1); lane(c-1, m, r, end);
        lane(r-3, 1, r-1, m); lane(c, 1, r-1, 2);
        entry=cell(1,2); focus=cell(c,m+1); exit=cell(r,end-1); flower=cell(c+1,1); break;
      case 5: // two islands and three crossings; the middle one rejoins before the gate
        lane(1, 2, 3, end-1); lane(2, 1, r-2, 2); lane(2, end-1, r, end);
        lane(c-1, 2, c, end); lane(r-3, 1, r, end);
        entry=cell(1,m); focus=cell(c,end-1); exit=cell(r-2,1); flower=cell(3,end); break;
    }
    assert(open[flower] && open[exit-1] && open[entry+1], stage.id + ' invalid landing');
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

  if (flower != null) {
    const steps = (a,b) => bfsPath(cols, rows, open, a,b).length - 1;
    assert(steps(entry,flower) + steps(flower,exit) > steps(entry,exit), stage.id + ' flower needs a detour');
  }
  return { width, height, cols, rows, entry, focus, exit, open, flower };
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

function buildProceduralTiles(stage, room, theme, band) {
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

  const p1 = bfsPath(room.cols, room.rows, room.open, room.entry, room.focus);
  const p2 = bfsPath(room.cols, room.rows, room.open, room.focus, room.exit);
  const spine = [...p1, ...p2.slice(1)];
  if (band != null) {
    const path = new Set(spine);
    const fx = room.focus % room.cols * 4 + 2, fy = Math.floor(room.focus / room.cols) * 4 + 2;
    const id = (x,y) => (band * 10 + y) * 24 + x;
    for (let y=0; y<h; y++) for (let x=0; x<w; x++) {
      const i = y*w+x;
      if (!open(x,y)) {
        result.Border[i] = id(8+x%4, y%4);
        // Props face down a ledge, never into a walkway behind them.
        const wild = [0,2,4,5,9].includes(band);
        if (x%6 === 2 && open(x,y+1) && !open(x,y-2)) {
          prop('beacon', x+.5, y+.85, 1.6 + scatter(x,y)%3 * .25);
        } else if (wild && x%4 === 0 && y%3 === 2 && scatter(x,y)%3 !== 0 &&
                   !open(x-1,y) && !open(x+1,y) && !open(x,y-1) && !open(x,y-2) && !open(x,y-3)) {
          prop('beacon',x+.5,y+.85,1.3 + scatter(x,y)%6 * .23);
        }
        continue;
      }
      const road = !stage.isBoss && path.has(Math.floor(y/4)*room.cols + Math.floor(x/4));
      result.Ground[i] = id((road ? 4 : 0)+x%4, y%4);
      const edge = (!open(x,y-1)?1:0) | (!open(x+1,y)?2:0) | (!open(x,y+1)?4:0) | (!open(x-1,y)?8:0);
      if (edge) result.Detail[i] = id(edge%4,4+Math.floor(edge/4));
      if (stage.isBoss && x>=fx-5 && x<fx+5 && y>=fy-5 && y<fy+5) {
        assert(!edge, stage.id+' obstructed arena');
        result.Detail[i] = id(12+x-fx+5,y-fy+5);
      }
    }
    return result;
  }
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
          const accent = Math.abs(x - fx) <= 3 && Math.abs(y - fy) <= 2;
          tile("Ground", x, y, ...(accent ? limestone : (edge || north || south) ? [14, 11 + ((x + y) % 2)] : pavers));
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
          else if (s === 2) prop("crate", x + 0.5, y + 0.9, 1.5);
          else if (s === 3) prop("barrel", x + 0.5, y + 0.9, 1.3);
          else prop("rocks", x + 0.5, y + 0.9, 2.0);
        }
      }
    }
    return result;
  }

  // Outdoor (meadow/forest/snow/sand/village)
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
  const band = trailBand(stage);
  const result = buildProceduralTiles(stage, room, theme, band);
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

  const gateY = Math.floor(room.exit / room.cols);
  const direction = gateY === 1 ? '북쪽' : gateY === room.rows-2 ? '남쪽' :
    gateY < Math.floor(room.entry/room.cols) ? '북동쪽' : gateY > Math.floor(room.entry/room.cols) ? '남동쪽' : '동쪽';
  const desc = stage.id === 'dlcneocity10' ? '동쪽 차원문에서 여정 마무리' : `${direction} 차원문으로 이동`;

  const data = {
    Width: room.width,
    Height: room.height,
    Cols: room.cols,
    Rows: room.rows,
    Entry: room.entry,
    Focus: room.focus,
    Exit: room.exit,
    ...(room.flower != null && { Flower: room.flower }),
    ...(band != null && { Trail: band }),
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
