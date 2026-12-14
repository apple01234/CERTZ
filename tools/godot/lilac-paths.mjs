// Each polyline is a walk through the room in 16px atlas cells. Wide bends
// lead to a meeting point, a second lane around the houses, or a short spur.
const paths = {
  lilacworld1x1: [
    [[6,14],[9,14],[12,13],[16,13],[19,15],[19,19],[22,22],[41,22],[47,20],[50,17],[50,14]],
    [[12,13],[12,9],[15,7]],
  ],
  lilacworld1x2: [
    [[6,18],[17,18],[20,16],[20,12],[23,10],[36,10],[40,12],[42,18],[54,18]],
    [[28,26],[28,24]], [[33,26],[33,24]],
    [[17,18],[19,23],[22,26],[37,26],[41,23],[42,18]],
  ],
  lilacworld2x1: [
    [[6,14],[13,14],[17,10],[22,10],[25,13],[25,18],[28,22],[34,22],[37,18],[37,13],[41,10],[48,10],[50,14]],
  ],
  lilacworld2x2: [
    [[6,18],[12,18],[15,15],[18,17],[18,23],[19,26],[24,30],[33,30],[37,27],[38,21],[42,18],[54,18]],
  ],
  lilacworld2x4: [
    [[6,18],[16,18],[19,17],[35,17],[39,18],[62,18]],
    [[11,18],[10,12],[12,9],[16,9]], [[42,18],[40,13],[42,8]], [[50,18],[50,25],[55,26]],
  ],
  lilacworld3x1: [
    [[6,14],[16,14],[20,10],[30,10],[36,12],[40,14],[50,14]],
    [[16,14],[18,21],[24,22],[38,22],[42,18],[42,14]],
  ],
  lilacworld3x2: [
    [[6,18],[16,18],[18,24],[24,26],[45,26],[50,23],[50,18],[54,18]],
    [[16,18],[20,12],[28,12]],
  ],
  lilacworld3v: [
    [[6,14],[16,14],[22,14],[34,14]],
    [[20,14],[20,21],[25,21]],
  ],
  lilacworld3x5: [
    [[6,18],[18,18],[20,12],[28,10],[38,10],[46,12],[52,18],[66,18]],
    [[18,18],[20,25],[30,26],[44,26],[48,21],[52,18]],
  ],
};

// Original Overworld 3×3 dirt path, with the four inside-corner variants.
function pathTile(road, x, y) {
  const has = (dx, dy) => road.has((y+dy)*100+x+dx);
  const col = !has(-1,0) ? 0 : !has(1,0) ? 2 : 1;
  const row = !has(0,-1) ? 0 : !has(0,1) ? 2 : 1;
  if (col === 1 && row === 1) {
    for (const dx of [-1,1]) for (const dy of [-1,1])
      if (!has(dx,dy)) return [dx === 1 ? 0 : 1, dy === 1 ? 32 : 33];
  }
  return [col, 29+row];
}

export function countryside({key,w,h,open,tile,prop}) {
  const cliff = key === "lilacworld1x1";
  const road = new Set();
  for (const line of paths[key] ?? []) {
    for (let i=1; i<line.length; i++) {
      const [x,y] = line[i-1], dx = line[i][0]-x, dy = line[i][1]-y;
      const steps = Math.max(Math.abs(dx),Math.abs(dy));
      for (let n=0; n<=steps; n++) {
        const cx = x + Math.round(n*dx/steps), cy = y + Math.round(n*dy/steps);
        for (let a=cx-2; a<cx+2; a++) for (let b=cy-2; b<cy+2; b++)
          if (open(a,b)) road.add(b*100+a);
      }
    }
  }
  // Sparse grasses, flowers and worn patches. Preserve the sightline along the path.
  const grass = [[0,0],[5,10],[0,0],[5,9],[5,10],[5,9],[0,0]];
  const scatter = (x,y) => {
    let v = Math.imul(x+101,0x1f123bb5) ^ Math.imul(y+71,0x5f356495);
    v = Math.imul(v^(v>>>16),0x45d9f3b);
    return (v^(v>>>16))>>>0;
  };
  for (let y=0;y<h;y++) for (let x=0;x<w;x++) {
    const seed = scatter(x,y);
    if (open(x,y)) {
      const path = road.has(y*100+x);
      const lip = cliff && !open(x,y+1);
      const ground = lip ? [!open(x-1,y) ? 4 : !open(x+1,y) ? 6 : 5,11]
        : path ? pathTile(road,x,y) : grass[seed%grass.length];
      tile("Ground",x,y,...ground);
      if (!path && !lip && seed%12===0) tile("Detail",x,y,seed%5===0?0:1,8);
      if (path && ground[0]===1 && ground[1]===30 && seed%47===0) tile("Ground",x,y,1,34);
      continue;
    }

    if (cliff) {
      const wall = open(x,y-1) ? 1 : open(x,y-2) ? 2 : open(x,y-3) ? 3 : 0;
      // Keep the foamy edge just outside the walk mask. The cliff face
      // occupies the first three rows of water below each south-facing lip.
      const coast = open(x,y+1) ? [open(x+1,y) ? 4 : open(x-1,y) ? 2 : 3,8]
        : open(x+1,y) && open(x+1,y+1) ? [4,7]
        : open(x-1,y) && open(x-1,y+1) ? [2,7] : null;
      const sea = seed%17 === 0 ? [0,1+(seed%2)] : [3,7];
      tile("Border",x,y,...(wall ? [3,7] : coast ?? sea));
      if (wall) {
        const end = !open(x-1,y-wall) ? 4 : !open(x+1,y-wall) ? 6 : 5;
        tile("Detail",x,y,end,11+wall);
      }
    } else {
      tile("Border",x,y,...grass[seed%grass.length]);
      if (open(x,y-1) || open(x,y+1)) tile("Detail",x,y,2,13);
      else if (open(x-1,y)) tile("Detail",x,y,1,14);
      else if (open(x+1,y)) tile("Detail",x,y,3,14);
    }
  }

  // Scenery is pinned to the collision boundary. Never plant a tree in a traversable tile.
  const grove = (x,y,n) => {
    for(let i=0;i<n;i++) {
      const px=x+i*2.1, py=y+(i%2)*.55;
      if(!open(Math.floor(px),Math.floor(py))) prop(i%3 ? "tree" : "oak",px,py,2.8+(i%3)*.28);
    }
  };
  if (cliff) {
    // Offshore ledges and the remains of the railing above the water.
    for(const [x,y,size] of [[2,12,2.8],[3,13.5,1.7],[22,6,3],[24,7,2],[30,15,2.8],
        [32,16,1.5],[10,26,2.7],[8,25,1.6],[50,26,3.6],[52,27,2]]) prop("reef",x,y,size);
    for (const x of [5,7,9,11]) prop("fence",x,20.02,2);
    for (const x of [25,27,32,34]) prop("fence",x,24.02,2);
    for (const [x,y] of [[3.9,10],[5.5,7.9],[7.5,7.9],[9,3.9],[15,3.9],[18,3.9],
        [20.1,10],[21.5,11.9],[24.1,16],[43.9,14],[49,7.9],[51,7.9]]) prop("tree",x,y,3.45);
    prop("flag",23,11.9,2.4);
    prop("flag",43.95,19.96,2.4);
    return;
  }
  // The houses on the central island are approached from either side.
  const places = {
    lilacworld1x2: [[7,7.9],[23,7.9],[32,7.9],[44,3.9],[53,7.9],[27.5,23.85],[33,23.85],[52,28.2]],
    lilacworld2x1: [[7,7.9],[21,3.9],[31,19.8],[41,7.9],[51,7.9],[49,22]],
    lilacworld2x2: [[8,3.9],[18,11.9],[26,27.9],[32,23.9],[41,3.9],[50,11.9],[54,29]],
    lilacworld2x4: [[7,7.9],[17,3.9],[26,15.9],[32,7.9],[42,3.9],[54,3.9],[60,7.9],[31,27]],
    lilacworld3x1: [[6,7.9],[46,11.9]],
    lilacworld3x2: [],
    lilacworld3v: [[6,7.9],[15,3.9],[24,3.9],[33,7.9],[8,24.5],[32,24.5]],
    lilacworld3x5: [[8,11.9],[60,11.9],[56,28.2]],
  };
  const houses = places[key] ?? [];
  for (let y=1;y<h;y+=2) for(let x=1;x<w;x+=2) {
    if (open(x,y) || (key === "lilacworld1x2" && x>=25 && x<36 && y>=5 && y<8) || houses.some(([a,b])=>Math.abs(a-x)<3.8 && y<=b+1 && y>b-5)) continue;
    const seed = scatter(x,y);
    if (open(x-1,y) || open(x,y-1) || open(x+1,y) || open(x,y+1) || seed%7<4)
      prop(seed%3?"tree":"oak",x+seed%4*.09,y+.4,2.6+seed%5*.21);
  }
  for (const [x,y] of houses) {
    if (key === "lilacworld1x2" && x === 32) {
      prop("stall",x,y,5.4);
      prop("produce",x+1.5,y,1.5);
      prop("crate",x+2.9,y,1.2);
    } else if (key === "lilacworld1x2" && x === 33) {
      prop("fountain",x,y,3.8);
    } else if (key === "lilacworld3v" && x === 24) {
      prop("stall",x,y,5.2);
      prop("produce",x+1.5,y,1.4);
      prop("crate",x-1.6,y,1.2);
    } else {
      prop("house",x,y,5.6);
      if (open(Math.floor(x),Math.ceil(y)) && !open(Math.floor(x-1.45),Math.floor(y)))
        prop("planter",x-1.45,y+.04,1.2);
    }
  }
  if (key === "lilacworld1x2") {
    grove(10,7,2);
    prop("barrel",26.3,7.9,1.3);
    prop("crate",27.5,7.9,1.1);
    prop("planter",30,7.9,1.3);
    prop("flag",3.9,17,3);
    prop("flag",24.1,17,3);
    prop("crate",24.6,19,1.3);
    prop("barrel",25.7,19.5,1.2);
    for (let x=5;x<8;x+=2) prop("fence",x,28.05,2);
  }
  if (key === "lilacworld2x1") prop("stall",14,3.9,5);
  if (key === "lilacworld2x2" || key === "lilacworld2x4") {
    for (const [x,y] of houses.slice(1,4)) prop("torch",x+1.5,y,1);
  }
  if (key === "lilacworld3x2") {
    for (const [x,y,s] of [[12,11.9,2.2],[28,17.5,2.4],[32,19.2,2.1],[36,21.5,2.2],[46,14.5,2.0]])
      if (!open(Math.floor(x),Math.floor(y))) prop("rocks",x,y,s);
    prop("flag",38.5,19.5,2.2);
  }
  if (key === "lilacworld3v") {
    prop("torch",11.5,3.9,1);
    prop("torch",28.5,3.9,1);
    prop("barrel",18.5,3.9,1.3);
    prop("planter",20,3.9,1.2);
    prop("flag",10.5,24.5,2.4);
  }
  if (key === "lilacworld3x5") {
    prop("flag",24.5,14.5,2.5);
    prop("flag",57.5,11.9,2.5);
    prop("crate",11.5,11.9,1.3);
    prop("barrel",10.2,11.9,1.2);
  }
}
