// ArMM1998, Overworld.png. Coordinates are in the original 16px tile grid.
// North-facing walls rise into the non-walkable space, keeping the lanes clear.
export function stoneRoom({ key, w, h, open, tile, prop }) {
  const castle = key === "lilacworld1x3";
  const prison = key === "lilacworld1x4";
  const tavern = key === "lilacworld3x3";
  const dojo = key === "lilacworld3x4";
  const inside = (x, y) => x >= 0 && y >= 0 && x < w && y < h && open(x, y);
  const side = (x, y) => !inside(x - 1, y) ? -1 : !inside(x + 1, y) ? 1 : 0;

  function wall(x, y) {
    // Parapet, cornice, ashlar, footing. Each boundary has a four-tile buffer.
    for (let depth = 1; depth <= 4; depth++) {
      if (!inside(x, y + depth)) continue;
      const col = 23 + side(x, y + depth);
      if (depth === 4) return [col, 2];
      return [col, 6 - depth];
    }
    if (inside(x, y - 1)) return [23, 3];
    if (inside(x - 1, y)) return [24, 1];
    if (inside(x + 1, y)) return [22, 1];
    return null;
  }

  function floor(x, y) {
    const edge = side(x, y);
    const north = !inside(x, y - 1);
    const south = !inside(x, y + 1);
    const limestone = [23 + edge, south ? 2 : 1];
    const pavers = [13 + x % 2, 15 + y % 2];
    if (castle) {
      // Twin stone galleries linked by an inset ochre lane. Break the long
      // stretches before the turns so the tiny landing reads as a threshold.
      const crossing = (x >= 31 && x < 33 && y >= 8 && y < 28)
        || (y >= 5 && y < 7 && x >= 16 && x < 28)
        || (y >= 29 && y < 31 && x >= 36 && x < 48);
      if (crossing) return pavers;
      return limestone;
    }
    if (prison) {
      // Cells off the main passage have rough earth floors. A square stone
      // surround marks the sword at (50,22), including the approach from below.
      if (y < 12 && x < 40 && !edge && !north) return [12, 13 + y % 2];
      if (x >= 47 && x <= 52 && y >= 19 && y <= 24)
        return [x === 47 ? 22 : x === 52 ? 24 : 23, y === 24 ? 2 : 1];
      if (edge || north || south) return [14, 11 + (x + y) % 2];
      return pavers;
    }
    if (tavern) {
      // Warm tavern hearth carpet around Riel's corner (focus cell 5,3 -> x=20..24, y=12..16).
      if (x >= 16 && x <= 28 && y >= 9 && y <= 17) return limestone;
      if (edge || north || south) return [12, 13 + (x + y) % 2];
      return pavers;
    }
    if (dojo) {
      // Elemental circulation octagon centered at (34, 18) with cardinal lanes.
      const dx = Math.abs(x - 33.5), dy = Math.abs(y - 17.5);
      const ring = Math.max(dx, dy, dx + dy - 5.5);
      if (ring === 10.5 || ring === 5.5 || (dy < 1 && dx > 10.5)) return limestone;
      if (edge || north || south) return [12, 13 + x % 2];
      return pavers;
    }

    // The remains of the village square. The lighter octagon frames the
    // fight without adding obstacles or marks that resemble attack warnings.
    const dx = Math.abs(x - 19.5), dy = Math.abs(y - 15.5);
    const ring = Math.max(dx, dy, dx + dy - 3.5);
    if (ring === 7.5 || (dy < 1 && dx > 7.5)) return limestone;
    if (edge || north || south) return [12, 13 + x % 2];
    return pavers;
  }

  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      if (open(x, y)) tile("Ground", x, y, ...floor(x, y));
      else {
        const face = wall(x, y);
        if (face) tile("Border", x, y, ...face);
      }
    }
  }

  // Set pieces sit just behind the collision boundary, never in the road.
  const pieces = castle ? [
    ["tower", 5.5, 11.95, 3.3], ["banner", 8.5, 11.7, 1.6], ["torch", 11, 11.75, 1],
    ["flag", 14, 3.8, 1.6], ["torch", 17, 3.7, 1], ["statue", 23.5, 3.9, 2],
    ["torch", 26, 3.7, 1], ["flag", 33, 3.8, 1.6],
    ["torch", 27.5, 17.6, 1], ["torch", 27.5, 21.8, 1],
    ["banner", 38, 11.8, 1.7], ["statue", 37.5, 27.9, 2],
    ["torch", 40, 27.7, 1], ["torch", 45, 27.7, 1],
    ["banner", 49.5, 11.9, 1.6], ["torch", 51.5, 11.75, 1],
    ["gate", 54.5, 11.95, 4.5], ["torch", 57.5, 11.75, 1], ["tower", 59.5, 11.9, 2.8],
  ] : prison ? [
    ["barrel", 5, 11.95, 1.2], ["crate", 6.4, 11.9, 1.6],
    ["torch", 9, 11.7, 1], ["bars", 12, 11.9, 1.5], ["bars", 14, 11.9, 1.5],
    ["torch", 17.2, 3.8, 1], ["arch", 20, 3.95, 3], ["bones", 22.8, 3.95, 1.3],
    ["bars", 25.5, 11.9, 1.5], ["torch", 28, 11.7, 1], ["bars", 30.5, 11.9, 1.5],
    ["arch", 36, 3.95, 3], ["torch", 38.7, 3.8, 1],
    ["bones", 23.3, 16.9, 1.25],
    ["torch", 33.5, 23.75, 1], ["bars", 36, 23.9, 1.5], ["bars", 38, 23.9, 1.5],
    ["torch", 42.5, 23.75, 1], ["statue", 45.5, 15.95, 2],
    ["torch", 48.5, 15.75, 1], ["torch", 51.5, 15.75, 1],
    ["arch", 56, 7.95, 3.6], ["torch", 61.5, 15.75, 1], ["crate", 63, 15.95, 1.6],
  ] : tavern ? [
    ["barrel", 6, 11.95, 1.3], ["crate", 7.4, 11.9, 1.5],
    ["torch", 15, 3.7, 1], ["banner", 19, 3.8, 1.6], ["arch", 24, 3.95, 3.2],
    ["banner", 29, 3.8, 1.6], ["torch", 33, 3.7, 1], ["barrel", 37, 3.95, 1.3],
    ["crate", 43, 11.95, 1.5], ["barrel", 45, 11.95, 1.3], ["torch", 48, 11.75, 1],
    ["torch", 55, 11.75, 1], ["crate", 23, 21.9, 1.5], ["barrel", 26, 21.9, 1.3],
    ["torch", 30, 21.75, 1],
  ] : dojo ? [
    ["torch", 10, 11.75, 1], ["banner", 14, 7.8, 1.6], ["torch", 20, 3.75, 1],
    ["statue", 26, 3.9, 2], ["banner", 30, 3.8, 1.6], ["gate", 34, 3.95, 4.2],
    ["banner", 38, 3.8, 1.6], ["statue", 42, 3.9, 2], ["torch", 48, 3.75, 1],
    ["banner", 54, 7.8, 1.6], ["torch", 58, 11.75, 1],
    ["rocks", 10, 25.5, 2.2], ["rocks", 58, 25.5, 2.2],
  ] : [
    ["rocks", 5, 11.95, 2], ["barrel", 7, 11.95, 1.25],
    ["torch", 10, 7.7, 1], ["statue", 13.5, 3.95, 1.8],
    ["banner", 16, 3.75, 1.5], ["gate", 20, 3.98, 4.2],
    ["banner", 24, 3.75, 1.5], ["statue", 26.5, 3.95, 1.8],
    ["rocks", 29, 7.95, 2.3], ["torch", 31, 7.8, 1],
    ["crate", 33, 11.95, 1.6], ["rocks", 35, 11.95, 1.9],
    ["rocks", 10.5, 24.8, 2.5], ["crate", 29, 24.9, 1.7],
  ];
  for (const piece of pieces) prop(...piece);

  // Flat chips of stone are walkable, including the crumbled path in the plaza.
  const chips = castle ? [[9,22],[30,12],[38,20],[52,24]]
    : prison ? [[11,16],[19,10],[32,14],[27,25],[45,21],[58,14],[61,22]]
    : tavern ? [[12,18],[22,15],[34,18],[46,18],[52,22]]
    : dojo ? [[16,16],[22,12],[22,24],[46,12],[46,24],[52,16]]
    : [[6,13],[9,11],[11,9],[11,21],[13,22],[14,23],[17,25],[19,24],[27,22],[29,21],[28,11],[26,9],[24,10],[32,18]];
  for (const [x,y] of chips) tile("Detail", x, y, 11 + (x % 2), 22 + (y % 2));
}
