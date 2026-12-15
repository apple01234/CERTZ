import {readFileSync,writeFileSync,mkdtempSync,rmSync,statSync,readdirSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {execFileSync as run,spawnSync} from 'node:child_process';
import {strict as assert} from 'node:assert';
const output='public/oath/engine.wasm';
const inputs=[...readdirSync('engine').filter(n=>/\.(cpp|hpp|json|mjs)$/.test(n)).map(n=>'engine/'+n),'public/oath/world.json'];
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
const {stages,classes,bosses,equipment,pets}=JSON.parse(readFileSync('public/oath/world.json'));
const rooms=JSON.parse(readFileSync('engine/rooms.json'));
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
const args=['-std=c++20','-Wall','-Wextra','-Werror','-I'+work];
try {
 if(process.argv.includes('--test')){
   run('g++',[...args,'-O2','-fsanitize=undefined','-fno-sanitize-recover','engine/test.cpp','-o',work+'/trial'],{stdio:'inherit'});
   run(work+'/trial',[],{stdio:'inherit'});
 }else{
   compile([...args,'--target=wasm32-freestanding','-Oz','-ffreestanding','-nostdlib','-fno-exceptions','-fno-rtti','-Wl,--no-entry,--strip-all','engine/game.cpp','-o',output]);
 }
}finally{rmSync(work,{recursive:true})}
