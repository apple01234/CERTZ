import {readFileSync,writeFileSync,mkdtempSync,rmSync,statSync,readdirSync,mkdirSync,cpSync,existsSync} from 'node:fs';
import {dirname,join} from 'node:path';
import {tmpdir} from 'node:os';
import {execFileSync as run,spawnSync} from 'node:child_process';
import {strict as assert} from 'node:assert';
const sdkMode=!existsSync('engine')&&existsSync('engine_sdk');
const srcDir=sdkMode?'engine_sdk':'engine';
const oathDir=sdkMode?'app/oath':'public/oath';
const output=join(oathDir,'engine.wasm');
const inputs=[...readdirSync(srcDir).filter(n=>/\.(cpp|hpp|json|mjs)$/.test(n)).map(n=>join(srcDir,n)),join(oathDir,'world.json')];
if(process.argv.includes('--ensure')&&inputs.every(path=>statSync(path).mtimeMs<statSync(output,{throwIfNoEntry:false})?.mtimeMs))process.exit(0);
function compile(options){
 const suffix=['-15','','-19','-18','-17','-16','-20','-21'].find(v=>['clang++','wasm-ld'].every(tool=>spawnSync(tool+v,['--version']).status===0));
 if(process.env.CXX_WASM||suffix!==undefined){
  run(process.env.CXX_WASM||'clang++'+suffix,options,{stdio:'inherit'});
  return;
 }
 // Fresh Debian previews may contain GCC but no wasm backend. Use a cached, isolated compiler.
 if(process.platform==='linux'&&spawnSync('uv',['--version']).status===0){
  run('uv',['run','--no-project','--with','ziglang==0.14.1','python','-m','ziglang','c++',...options],{stdio:'inherit'});
  return;
 }
 throw new Error('Clang과 LLD(wasm-ld)를 설치하고 다시 실행하세요.');
}
const world=JSON.parse(readFileSync(join(oathDir,'world.json')));
const {stages,classes,bosses,equipment,pets}=world;
const rooms=JSON.parse(readFileSync(join(srcDir,'rooms.json')));
const work=mkdtempSync(tmpdir()+'/sertz-');
const regions={house:[96,0,80,80],stall:[288,352,80,96],fence:[40,272,32,16],tree:[80,256,32,31],oak:[224,192,32,32],reef:[179,116,29,22],gate:[409,360,62,95],tower:[0,336,48,116],statue:[128,497,32,46],arch:[168,504,48,40],bars:[400,0,16,32],bones:[433,34,15,13],produce:[416,320,16,24],planter:[512,16,16,32],fountain:[400,144,48,48],crate:[480,0,16,16],barrel:[529,5,16,24],flag:[54,464,26,32],banner:[80,432,16,32],rocks:[144,181,32,26],torch:[0,0,16,15]};
const array=xs=>`{${xs.join(',')}}`;
const index=k=>stages.findIndex(s=>s.id===k);
const patterns=['charge','summon','shadowcopies','zones','volley','tentacleslam','inkflood','ring','cursefield','counter','blinkslash','bloodseal','corruption','beam','portalteleport','rosecore','quake','shieldcast','jadeclones','crystalburst','slam','ringpush','frostnova'];
const runs=[],props=[];
const data=rooms.map((m,i)=>{
  const s=stages[i];
  const layer=runs.length,prop=props.length;
  assert(m.w*m.h<=180&&m.w*96<2048&&m.props.length<240);
  for(const arr of m.layers){assert.equal(arr.filter((_,j)=>j%2===0).reduce((a,b)=>a+b),m.w*m.h*16);runs.push(...arr)}
  for(const [key,x,y,w] of m.props)props.push(array([key==='oak'?1:key==='torch'?2:0,...regions[key],x,y,w]));
  assert(s.count<=8 && (!s.next||index(s.next)>=0));
  return array([m.w,m.h,m.entry,m.focus,m.exit,`"${m.open}"`,layer,prop,m.props.length,+m.water,index(s.prev),index(s.next),+s.isVillage,['reach','talk','collect','hunt','boss'].indexOf(s.action),s.count,bosses.findIndex(b=>b.key===s.bossKey),s.minLevel,s.reward,s.before.length,s.after.length,s.npc.length]);
});
const job=classes.map(c=>array([classes.findIndex(p=>p.key===c.parent),['warrior','ranger','mage','thief','pirate'].indexOf(c.family),c.tier,c.reqLevel,c.totalAtkPct,c.totalDefAdd,c.totalCritAdd,c.totalHpAdd,c.totalMpAdd,c.totalSpeedPct,c.totalBossDmgPct,Math.round(c.cdMult*100),Math.round(c.skillMult*100)]));
const gear=equipment.map(e=>array([['weapon','armor','accessory'].indexOf(e.kind),e.reqLevel,e.price,e.atk,e.def,e.crit,e.hp]));
const foes=bosses.map(b=>array([b.hp,b.atk,b.speed,...[1,2,3].map(i=>{const a=b[`p${i}Patterns`].map(k=>patterns.indexOf(k));assert(a.length<=10&&!a.includes(-1));return array([a.length,array(a)])})]));
const header=`constexpr short tiles[]=${array(runs)};
constexpr Prop decor[]=${array(props)};
constexpr Room rooms[]=${array(data)};
constexpr Class jobs[]=${array(job)};
constexpr Equipment items[]=${array(gear)};
constexpr Companion pets[]=${array(pets.map(p=>array([p.flowers,p.bonus,+(p.icon==='pet_atlas')])))};
constexpr Boss bosses[]=${array(foes)};`;
writeFileSync(work+'/world.inc',header);
const esc=s=>JSON.stringify(String(s||''));
const metaHeader=`constexpr const char* stageNames[]={${stages.map(s=>esc(s.title||s.name||s.id)).join(',')}};
constexpr const char* stageNpcArt[][3]={${stages.map(s=>'{'+[0,1,2].map(i=>esc(s.npc[i]?.art||'')).join(',')+'}').join(',')}};
constexpr const char* stageBossSprite[]={${stages.map(s=>{const b=bosses.find(x=>x.key===s.bossKey);return esc(b?b.spriteKey:'');}).join(',')}};
constexpr const char* petIcons[]={${pets.map(p=>esc(p.icon)).join(',')}};`;
writeFileSync(work+'/world_meta.inc',metaHeader);
const args=['-std=c++20','-Wall','-Wextra','-Werror','-I'+work];

function copyIfExists(src,dst){
 if(!existsSync(src))return;
 mkdirSync(dirname(dst),{recursive:true});
 cpSync(src,dst,{recursive:true});
}

try {
 if(process.argv.includes('--test')){
   run('g++',[...args,'-O2','-fsanitize=undefined','-fno-sanitize-recover',join(srcDir,'test.cpp'),'-o',work+'/trial'],{stdio:'inherit'});
   run(work+'/trial',[],{stdio:'inherit'});
 }else if(process.argv.includes('--exe')){
   // 1. Ensure fresh C++ WASM build
   compile([...args,'--target=wasm32-freestanding','-Oz','-ffreestanding','-nostdlib','-fno-exceptions','-fno-rtti','-Wl,--no-entry,--strip-all',join(srcDir,'game.cpp'),'-o',output]);
   // 2. Compile native Windows x64 launcher
   const outDir='dist/SERTZ-Oath';
   const appDir=join(outDir,'app');
   rmSync(outDir,{recursive:true,force:true});
   mkdirSync(appDir,{recursive:true});
   const mingw=process.env.CXX_WIN64||'x86_64-w64-mingw32-g++';
   if(spawnSync(mingw,['--version']).status!==0)throw new Error('x86_64-w64-mingw32-g++ (mingw-w64)를 설치하고 다시 실행하세요.');
   // 2a. Compile 100% Native Standalone Windows C++20 Game Executable (ZERO browser, ZERO WASM!)
   run(mingw,['-std=c++20','-O2','-Wall','-Wextra','-Wno-unused-parameter','-Wno-unused-function','-I'+work,'-static','-static-libgcc','-static-libstdc++','-mwindows','-municode','-s',join(srcDir,'native_win32.cpp'),'-o',join(outDir,'SERTZ-Oath.exe'),'-lgdiplus','-lgdi32','-lwinmm','-luser32','-lopengl32'],{stdio:'inherit'});
   // 2b. Also compile companion Studio Launcher (for full 3-tab Tilemap/Atlas/GLSL Shader Studio)
   run(mingw,['-std=c++20','-O2','-Wall','-Wextra','-Werror','-static','-static-libgcc','-static-libstdc++','-mwindows','-municode','-s',join(srcDir,'win32_launcher.cpp'),'-o',join(outDir,'SERTZ-Oath-Studio.exe'),'-lws2_32','-lshell32'],{stdio:'inherit'});
   // 3. Stage real SERTZ Oath app (exact HTML/CSS/JS/WASM/art/fonts/assets)
   copyIfExists('public/oath',join(appDir,'oath'));
   copyIfExists('public/fonts',join(appDir,'fonts'));
   copyIfExists('src/app/oath.css',join(appDir,'oath/oath.css'));
   for(const rel of ['item_coin.png','item_potion_hp.png','item_potion_mp.png','ui/ui_bag.webp','ui/ui_profession.webp','ui/ui_quest.webp','ui/ui_options.webp','ui/union/art_speed.png','story-bosses/scarlet-portrait.png']){
    copyIfExists(join('public/assets',rel),join(appDir,'assets',rel));
   }
   for(const p of pets)copyIfExists(join('public/assets',p.icon+'.png'),join(appDir,'assets',p.icon+'.png'));
   for(const b of bosses)copyIfExists(join('public/assets/story-bosses',b.spriteKey+'.png'),join(appDir,'assets/story-bosses',b.spriteKey+'.png'));
   copyIfExists('public/assets/npcportrait',join(appDir,'assets/npcportrait'));
   copyIfExists('public/assets/cutscene-cast/portraits',join(appDir,'assets/cutscene-cast/portraits'));
   copyIfExists('public/assets/skillicon',join(appDir,'assets/skillicon'));
   // 4. Stage full user-modifiable C++ Engine SDK (source + build scripts + guide)
   const sdkOut=join(outDir,'engine_sdk');
   mkdirSync(sdkOut,{recursive:true});
   for(const fn of readdirSync(srcDir)){
    if(/\.(cpp|hpp|json|mjs|bat|md|txt)$/.test(fn))copyIfExists(join(srcDir,fn),join(sdkOut,fn));
   }
   const html=`<!doctype html>
<html lang="ko">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>SERTZ — 기억의 서약</title>
<style>
@font-face{font-family:Galmuri9;src:url(/fonts/Galmuri9.woff2) format('woff2');font-display:swap}
@font-face{font-family:Galmuri11;src:url(/fonts/Galmuri11.woff2) format('woff2');font-weight:400;font-display:swap}
@font-face{font-family:Galmuri11;src:url(/fonts/Galmuri11-Bold.woff2) format('woff2');font-weight:700;font-display:swap}
@font-face{font-family:Galmuri14;src:url(/fonts/Galmuri14.woff2) format('woff2');font-display:swap}
html,body{margin:0;padding:0;width:100%;height:100%;overflow:hidden;background:#0b112c;font-family:Galmuri11,sans-serif}
</style>
<link rel="stylesheet" href="/oath/oath.css">
</head>
<body>
<main id="oath" aria-label="SERTZ 기억의 서약">
  <div id="night" aria-hidden="true"><div id="petals"></div></div>
  <section id="opening" aria-label="시작 메뉴">
    <div class="mast">
      <h1><span class="sr-only" translate="no">SERTZ</span><span>기억의 서약</span></h1>
      <nav aria-label="게임 메뉴">
        <button data-action="new" class="chosen">새 게임</button>
        <button data-action="continue" disabled>이어하기</button>
        <button data-action="settings">환경 설정</button>
        <button data-action="credits">제작진</button>
      </nav>
    </div>
    <div class="key-guide"><span><kbd>↑</kbd><kbd>↓</kbd> 선택</span><span><kbd>Z</kbd> 결정</span><span><kbd>X</kbd> 취소</span></div>
  </section>
  <canvas id="field" aria-label="하루의 모험" hidden></canvas>
  <div id="hud" hidden></div>
  <div id="hotkeys" hidden></div>
  <div id="touch" hidden></div>
  <aside id="tools" aria-label="화면과 소리">
    <button data-action="sound" aria-label="소리 끄기" title="소리 끄기"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 9h4V7h2V5h2V3h2v18h-2v-2H8v-2H6v-2H2z"/><path class="waves" d="M14 8h2v2h2v4h-2v2h-2v-2h1v-4h-1zM17 4h2v2h2v3h2v6h-2v3h-2v2h-2v-2h2v-3h2V9h-2V6h-2z"/><path class="slash" d="M15 8h2v2h3V8h2v3h-2v2h2v3h-2v-2h-3v2h-2v-3h2v-2h-2z"/></svg></button>
    <button data-action="full" title="전체 화면" aria-label="전체 화면"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 3h8v2H5v5H2zm12 0h8v7h-3V5h-5zM2 14h3v5h5v2H2zm17 0h3v7h-8v-2h5z"/></svg></button>
  </aside>
  <div id="overlay" hidden></div>
  <div id="toast" role="status" aria-live="polite" hidden></div>
</main>
<script type="module" src="/oath/host.js"></script>
</body>
</html>`;
   writeFileSync(join(appDir,'index.html'),html);
   console.log('Built SERTZ-Oath desktop bundle:',outDir);
 }else{
   compile([...args,'--target=wasm32-freestanding','-Oz','-ffreestanding','-nostdlib','-fno-exceptions','-fno-rtti','-Wl,--no-entry,--strip-all',join(srcDir,'game.cpp'),'-o',output]);
 }
}finally{rmSync(work,{recursive:true})}
