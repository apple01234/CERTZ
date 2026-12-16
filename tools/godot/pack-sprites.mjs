#!/usr/bin/env node
// Align already drawn transparent strips in Godot's untrimmed, row-major grid.
// A single uniform nearest-neighbor scale per source preserves crouches and proportions.
import { createRequire } from 'node:module';
import { existsSync, readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { homedir } from 'node:os';
import { createHash } from 'node:crypto';
import { parseArgs } from 'node:util';

const require = createRequire(import.meta.url);
const { PNG } = require(require.resolve('pngjs', { paths: [
  process.cwd(), join(homedir(), '.cache/codex-runtimes/codex-primary-runtime/dependencies/node')
] }));
const { values: opt, positionals: sourcePaths } = parseArgs({
  allowPositionals: true,
  options: {
    ...Object.fromEntries(['out','rows','cols','cell','height','bottom','fps','mode','alpha','layout','json','parts'].map(k => [k, {type:'string'}])),
    ...Object.fromEntries(['inspect','repeat','help','force'].map(k => [k, {type:'boolean'}])),
  }
});
if (!sourcePaths.length || opt.help) {
  console.log(`node tools/godot/pack-sprites.mjs A.png [B.png ...] --out character.png
  --rows 5 --cols 12 --cell 128 --height 72 --bottom 12 --fps 12
  --inspect   detect body counts and crop valleys without packing
  --parts DIR   extract --rows x --cols parts at original resolution, with a 2px transparent gutter
  --alpha 0..255   alpha cutoff for near-transparent matte, default automatic
  --mode concat|interleave   merge strips from multiple source images
  --layout plan.json   explicit y/x cuts, pivot corrections or custom frame order
  --repeat   explicitly permit repeats to make a short row fit
  --json file.json   location of packed metadata, defaults to <out>.json
  --force   allow an existing output to be replaced. Sources are never replaced.
Requires Node >= 22 and pngjs. Source and plan indices are zero-based.`);
  process.exit(opt.help ? 0 : 2);
}
const readNumber = (name, def, min = 1, max = 16384) => {
  let v = Number(opt[name] ?? def);
  if (!Number.isInteger(v) || v < min || v > max) throw Error('Invalid --' + name);
  return v;
};
const cell = readNumber('cell',128,8,1024);
const bottom = readNumber('bottom',12,1,cell-2);
const cols = readNumber('cols',12,1,256), rows = readNumber('rows',5,1,32);
const height = readNumber('height',72,4,cell-bottom-1), fps = readNumber('fps',12,1,120);
const ax = Math.floor(cell/2), ay = cell-bottom;
const mode = opt.mode ?? 'concat';
if (!['concat','interleave'].includes(mode)) throw Error('Invalid --mode');
const plan = opt.layout ? JSON.parse(readFileSync(opt.layout,'utf8').replace(/^\uFEFF/,'')) : {};
const median = v => [...v].sort((a,b) => a-b)[Math.floor(v.length/2)];
const hash = b => createHash('sha256').update(b).digest('hex');
const rounded = n => Math.round(n*100)/100;
const reports = [], warnings = [];
const pngPath = opt.out, metaPath = opt.json ?? (pngPath + '.json');
function safePath(file) {
  if (!file || sourcePaths.some(f => resolve(f).toLowerCase() === resolve(file).toLowerCase())) throw Error('Unsafe output or missing --out');
  if (existsSync(file) && !opt.force) throw Error('Output exists, use --force after inspection: ' + file);
  mkdirSync(dirname(file), {recursive:true});
}

// Prefer transparent valleys around the expected grid boundaries. A light spacing
// penalty keeps cuts stable even where anti-aliasing or particles fill the gutters.
function cuts(profile, count, manual, name) {
  if (Array.isArray(manual)) {
    if (manual.length !== count + 1 || manual.some((v,i) =>
       !Number.isInteger(v) || v < 0 || v > profile.length || (i && manual[i-1] >= v)))
      throw Error('Invalid cuts ' + name);
    return manual;
  }
  const slot = profile.length/count, result = [0];
  for (let i=1; i<count; i++) {
    const target=i*slot;
    let best = Math.round(target), score = Infinity;
    for (let x = Math.max(1, Math.ceil(target-slot*.44)); x<=target+slot*.44; x++) {
      const s = profile[x-1] + profile[x] +
        .2*((profile[x-2]??0) + (profile[x+1]??0)) + 3*((target-x)/slot)**2;
      if (s < score) { best=x; score=s; }
    }
    if (profile[best-1] && profile[best]) warnings.push(name+' boundary '+best+' has alpha pixels on both sides');
    result.push(best);
  }
  return [...result, profile.length];
}

// Connected opaque silhouettes distinguish a body from a detached spell or shadow.
function components(body,w,top,bot) {
  const marked = new Uint8Array(w*(bot-top)), q = new Int32Array(marked.length);
  const parts = [];
  for (let p=0;p<marked.length;p++) {
    if (!body[top*w+p] || marked[p]) continue;
    let x0=w, y0=bot, x1=0, y1=0, end=1;
    q[0]=p;
    marked[p]=1;
    for(let head=0;head<end;head++) {
      const at=q[head], x=at%w, y=Math.floor(at/w);
      x0=Math.min(x0,x); y0=Math.min(y0,top+y);
      x1=Math.max(x1,x+1); y1=Math.max(y1,top+y+1);
      for(let j=Math.max(0,y-1); j<=Math.min(bot-top-1,y+1); j++)
        for(let i=Math.max(0,x-1); i<=Math.min(w-1,x+1);i++){
          const n=j*w+i;
          if(!marked[n] && body[top*w+n]) {marked[n]=1; q[end++]=n;}
        }
    }
    if (end>6) parts.push({x0,x1,y0,y1,h:y1-y0,w:x1-x0,area:end});
  }
  return parts.sort((a,b)=>b.area-a.area);
}

function detect(path,index) {
  const config=plan.sources?.[index] ?? {};
  const raw=readFileSync(path);
  const png=PNG.sync.read(raw, {checkCRC:true});
  const {width:w,height:h,data}=png;
  const hist=new Uint32Array(256);
  for(let i=3;i<data.length;i+=4) hist[data[i]]++;
  let sparse=0;
  for(let a=0;a<=8;a++)sparse+=hist[a];
  let alpha=config.alpha ?? readNumber('alpha',sparse < w*h*.25 ? 196 : 8,0,255);
  if(hist[255]===w*h) throw Error('Source is fully opaque. Expected actual transparent PNG: '+path);
  const body=new Uint8Array(w*h), solid=new Uint8Array(w*h), yp=new Uint32Array(h);
  for(let p=0;p<w*h;p++){
    const i=4*p, r=data[i],g=data[i+1],b=data[i+2],a=data[i+3];
    const max=Math.max(r,g,b), min=Math.min(r,g,b);
    // Retain distinct, translucent spell colors but ignore low-alpha neutral haze.
    if(a && (a>=alpha || (max-min>=55 && a>=alpha*.45))) {
      solid[p]=1;
      yp[Math.floor(p/w)]++;
      if(a>=Math.max(185,alpha) && min<165 && (max<190 || max-min<112)) body[p]=1;
    }
  }
  const bands = config.y ? config.y.length-1 : config.rows ?? rows;
  const ycuts=cuts(yp,bands,config.y,basename(path)+' rows');
  const slices=[], info={name:basename(path),sha256:hash(raw),width:w,height:h,alpha,y:ycuts,rows:[]};
  for(let r=0;r<bands;r++){
    const top=ycuts[r], bot=ycuts[r+1], xp=new Uint32Array(w);
    for(let y=top;y<bot;y++)for(let x=0;x<w;x++)xp[x]+=solid[y*w+x];
    const parts=components(body,w,top,bot);
    const area=median(parts.slice(0,Math.min(Math.round(w/(bot-top)),cols)).map(t=>t.area));
    const main=parts.filter(t=>t.area>area*.26 && t.h>(bot-top)*.28 && t.w>(bot-top)*.08);
    const detected=main.length;
    const manual=config.x?.[r];
    let count=Array.isArray(manual)?manual.length-1:manual ?? (opt.parts ? cols : detected);
    if(!count) throw Error('No bodies detected, specify x cuts for '+path+' row '+r);
    const xs=cuts(xp,count,manual,basename(path)+' row '+r);
    const line=[];
    for(let c=0;c<count;c++){
      const l=xs[c],right=xs[c+1];
      const part=parts.find(t=>t.x0>=l && t.x1<=right);
      let x0=w,x1=0,y0=h,y1=0,pixels=0;
      for(let y=top;y<bot;y++)for(let x=l;x<right;x++)if(solid[y*w+x]){
        x0=Math.min(x0,x); x1=Math.max(x1,x+1);
        y0=Math.min(y0,y); y1=Math.max(y1,y+1); pixels++;
      }
      if (!pixels) throw Error('Empty frame in '+path+' row '+r+', column '+c);
      const actor=part && part.area>area*.2 ? part : {x0,x1,y0,y1,h:y1-y0};
      const legs=[];
      for(let y=Math.floor(actor.y0+actor.h*.60);y<actor.y1;y++)
        for(let x=actor.x0;x<actor.x1;x++)if(body[y*w+x])legs.push(x+.5);
      const [px,py]=config.pivots?.[r+','+c] ??
        [Math.round(median(legs) ?? (actor.x0+actor.x1)*.5),actor.y1];
      if(px<l||px>=right||py<top||py>bot) throw Error('Pivot outside slot '+[index,r,c]);
      if (x0===0 || y0===0 || x1===w || y1===h) warnings.push('Source edge contact '+[index,r,c]);
      line.push({source:index,row:r,col:c,crop:[x0,y0,x1,y1],pivot:[px,py],bodyHeight:actor.h,pixels});
    }
    slices.push(line);
    info.rows.push({detected,count,x:xs,medianHeight:median(line.map(t=>t.bodyHeight))});
  }
  const refH=config.height ?? info.rows[0].medianHeight;
  info.idleBodyHeight=refH;
  reports.push(info);
  console.log(info.name+' '+w+'x'+h+' alpha '+alpha+' detected '+info.rows.map(t=>t.detected).join('/')+
     ' selected '+slices.map(s=>s.length).join('/')+' body heights '+info.rows.map(t=>t.medianHeight).join('/'));
  return {png,solid,slices,scale:height/refH};
}

const sources=sourcePaths.map(detect);
if(opt.inspect) {
  if(opt.json) {safePath(opt.json);writeFileSync(opt.json,JSON.stringify({sources:reports,warnings},null,2)+'\n');}
  for(const warn of warnings)console.warn('WARN: '+warn);
  process.exit(0);
}
if(opt.parts) {
  if(sources.length!==1) throw Error('--parts expects a single source');
  const {png,solid,slices}=sources[0], parts=[];
  for(const row of slices) for(const f of row) {
    const [x0,y0,x1,y1]=f.crop;
    const name=(plan.names?.[f.row]??('row'+(f.row+1)))+'-'+(plan.directions?.[f.col]??
      (cols===3?['front','back','left'][f.col]:'col'+(f.col+1)))+'.png';
    if(name!==basename(name))throw Error('Part name must not contain a path');
    const partPath=join(opt.parts,name);
    safePath(partPath);
    const part=new PNG({width:x1-x0+4,height:y1-y0+4});
    for(let y=y0;y<y1;y++) for(let x=x0;x<x1;x++) {
      let p=y*png.width+x;
      if(solid[p])part.data.writeUInt32LE(png.data.readUInt32LE(p*4),((y-y0+2)*part.width+x-x0+2)*4);
    }
    const bytes=PNG.sync.write(part);
    writeFileSync(partPath,bytes);
    parts.push({...f,name,width:part.width,height:part.height,sha256:hash(bytes)});
  }
  const report=opt.json??join(opt.parts,'parts.json');
  safePath(report);
  writeFileSync(report,JSON.stringify({sources:reports,parts,warnings},null,2)+'\n');
  for(const warn of warnings)console.warn('WARN: '+warn);
  console.log('Extracted '+parts.length+' PNG parts into '+opt.parts);
  process.exit(0);
}
safePath(pngPath);
safePath(metaPath);
if (resolve(pngPath)===resolve(metaPath)) throw Error('Separate metadata file required');
if (cols*rows*cell*cell>100_000_000) throw Error('Grid too large');
const grid=new PNG({width:cell*cols,height:cell*rows});
const timeline=[];
for(let r=0;r<rows;r++) {
  let line;
  if(plan.order?.[r]){
    line=plan.order[r].map(([s,row,c])=>sources[s]?.slices[row]?.[c]);
    if(line.some(f=>!f))throw Error('Missing source for output row '+r);
  } else {
    line=sources.flatMap(s=>s.slices[r]??[]);
    if(mode==='interleave')line.sort((a,b)=>a.col-b.col || a.source-b.source);
  }
  if(line.length!==cols) {
    if(!line.length||!opt.repeat||line.length>cols)
      throw Error('Output row '+r+' contains '+line.length+' drawings. Expected '+cols+'. Check --inspect, then set explicit order in --layout.');
    const original=line;
    line=Array.from({length:cols},(_,i)=>original[Math.floor(i*original.length/cols)]);
  }
  timeline.push(line);
}
// A sheet-wide safety scale is allowed, never a per-frame squash to fit a spell.
let fit=1;
for(const f of timeline.flat()){
  const [x0,y0,x1,y1]=f.crop, [x,y]=f.pivot, k=sources[f.source].scale;
  for(const [available,needed] of [[ax-1,x-x0],[cell-ax-1,x1-x],[ay-1,y-y0],[bottom-1,y1-y]])
    if(needed>0)fit=Math.min(fit,available/(needed*k));
}
if(fit<.999)warnings.push('Uniform safety scale '+rounded(fit)+' due to effect or stray pixels. Review pivot and background alpha.');
const names=rows===4?['idle','run','attack','hit_death']:['idle','run','attack','skill1','skill2'];
const states=[], frames=[];
for(let r=0;r<rows;r++){
  let rowHash=new Set(), rowSource=new Set();
  for (const [c,f] of timeline[r].entries()) {
    const {png,solid,scale}=sources[f.source], [x0,y0,x1,y1]=f.crop, [px,py]=f.pivot, k=scale*fit;
    const bytes=Buffer.alloc(cell*cell*4);
    let lx=cell,rx=0,ty=cell,by=0;
    // A single-pixel toe can fall between samples during nearest downsampling.
    // Snap only frames whose last opaque row is the sole, never hanging effects.
    let shiftY=0;
    if (py===y1 && k<1) {
      for(;shiftY<2;shiftY++) {
        let hit=false;
        const sy=Math.floor((-.5-shiftY)/k+py);
        for(let x=0;x<cell;x++){
          const sx=Math.floor((x-ax+.5)/k+px);
          if(sx>=x0 && sx<x1 && solid[sy*png.width+sx]){hit=true;break;}
        }
        if(hit)break;
      }
    }
    for(let y=0;y<cell;y++) {
      const sy=Math.floor((y-ay-shiftY+.5)/k+py);
      if(sy<y0||sy>=y1)continue;
      for(let x=0;x<cell;x++) {
        const sx=Math.floor((x-ax+.5)/k+px);
        if(sx<x0||sx>=x1)continue;
        const src=sy*png.width+sx;
        if(!solid[src])continue;
        const p=png.data.readUInt32LE(src*4);
        bytes.writeUInt32LE(p,(y*cell+x)*4);
        grid.data.writeUInt32LE(p,((r*cell+y)*grid.width+c*cell+x)*4);
        lx=Math.min(lx,x);rx=Math.max(rx,x+1);ty=Math.min(ty,y);by=Math.max(by,y+1);
      }
    }
    if(lx>=rx || lx===0 || ty===0 || rx===cell || by===cell)throw Error('Empty or clipped output '+[r,c]);
    const sha=hash(bytes);
    rowHash.add(sha);rowSource.add([f.source,f.row,f.col].join(','));
    frames.push({...f,output:[r,c],bounds:[lx,ty,rx,by],shiftY,scale:rounded(k),sha256:sha});
  }
  states.push({name:plan.names?.[r]??names[r]??'row'+r,first:r*cols,last:r*cols+cols-1,loop:r<2,fps,
    distinctSourceFrames:rowSource.size,distinctPixelFrames:rowHash.size,
    repeatedSourceFrames:cols-rowSource.size,duplicatePixelFrames:cols-rowHash.size});
}
const packed=PNG.sync.write(grid);
writeFileSync(pngPath,packed);
const summary={file:basename(pngPath),sha256:hash(packed),frameWidth:cell,frameHeight:cell,cols,rows,pivot:[ax,ay],
  idleHeight:rounded(fit*height),sources:reports,states,warnings,frames};
writeFileSync(metaPath,JSON.stringify(summary,null,2)+'\n');
for(const warn of warnings)console.warn('WARN: '+warn);
console.log(pngPath+' '+grid.width+'x'+grid.height+' pivot '+summary.pivot+' height '+summary.idleHeight+
  ' distinct sources '+states.map(t=>t.distinctSourceFrames).join('/')+' unique pixels '+states.map(t=>t.distinctPixelFrames).join('/'));
