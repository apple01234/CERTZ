// One-time conversion of the archived maps into portable tile runs and story data.
// The engine, compiler and player use only the converted files.
import {readFileSync as read, writeFileSync as write, copyFileSync as copy, mkdirSync} from 'node:fs';
// Keep Phaser's IDs, art and bonuses. Only the flower milestones are specific to this edition.
const original=read('src/game/data.ts','utf8').split('export const PET_DEFS:')[1].split('\n};')[0];
// Append only: the order is part of the v2 save, independent of changes to Phaser prices or bonuses.
const thresholds={sakura:1,mermaid:3,slime:6,pixie:10,atlas:15,wisp:22,ember:30,frost:42,golem:58,unicorn:80,reaper:116};
const catalog=new Map(Array.from(original.matchAll(/key: "(pet_\w+)", name: "([^"]+)", icon: "(pet_\w+)"(?:, tint: (0x\w+))?, desc: "[^"]+", bonusGoldPct: (\d+)/g),
  ([,key,name,icon,tint,bonus])=>[key,{key,name,icon,tint:Number(tint||0),bonus:+bonus}]));
const pets=Object.entries(thresholds).map(([key,flowers])=>{
  const pet=catalog.get('pet_'+key);
  if(!pet)throw Error('Missing Phaser PET_DEFS entry: '+key);
  return {...pet,flowers};
});
if(process.argv.includes('--pets')){
  const file='public/oath/world.json';
  write(file,JSON.stringify({...JSON.parse(read(file)),pets}));
  process.exit(0);
}
const load = name => JSON.parse(read('godot/'+name+'.json','utf8'));
const {stages,classes,bosses,equipment,consumables,trainingRegions} = load('Data/WorldData');
for(const g of equipment)g.hp=({ring_vital:25,ring_guard:60,pendant_vital:45})[g.key]??g.hp;
const intro = load('Data/Prologue').steps[0];
const dest = 'public/oath/';
mkdirSync(dest+'art',{recursive:true});
const copyArt = path => copy('godot/assets/'+path,dest+'art/'+path.split('/').pop());
for(const file of ['haru','deckhand','thought','dokkaebi'])copyArt(`sprites/${file}.png`);
for(const file of ['Overworld','objects','cv_torch','memory_flower','save_star','sword-slash','double-slash','hit-spark'])copyArt(`story/${file}.png`);
for(let i=0;i<8;i++)copyArt(`story/portal${i}.webp`);
for(const file of ['CREDITS.txt','pixelfx-LICENSE.txt'])copyArt('story/'+file);
copyArt('fonts/Galmuri-OFL.txt');
const runs = a => {
  const out=[];
  for (let i=0;i<a.length;){let j=i+1;while(a[j]===a[i])j++;out.push(j-i,a[i]);i=j}
  return out;
};
const tiles = [];
const known=new Set();
function connected(open,w,entry){
  const cells=new Set([entry]);
  for(const i of cells)for(const t of [i-1,i+1,i-w,i+w])if(open[t])cells.add(t);
  return cells.size===open.filter(Boolean).length;
}
for (const [i,s] of stages.entries()) {
  const m=load('assets/story/'+s.id);
  const {Cols:w,Rows:h,Entry:entry,Focus:focus,Exit:exit,Open,Props,Ground,Border,Detail,Npcs}=m;
  const cell=n=>[Math.round(n.X*w*96/m.Width),Math.round(n.Y*h*96/m.Height),Math.round(n.Width*w*96/m.Width)];
  const props=Props.map(p=>[p.Key,...cell(p)]);
  if(i===0)props.push(['house',320,215,160],['planter',230,220,28],['planter',407,220,28],['stall',592,228,133],['crate',678,223,41],['barrel',723,222,32],['flag',170,266,60],['flag',801,277,60],['fountain',488,562,119],['fence',353,475,78],['fence',630,475,78],['tree',195,568,109],['tree',751,544,93],['produce',524,237,34]);
  if(i===0)for(const k of [13,15,16,54,55])Open[k]=false;
  // Turn recurring layouts into distinct short routes, without changing the first eight rooms.
  const seen=()=>known.has(Open.map(Number).join(''));
  if(i>8&&seen()){
    const blocked=[],field=m.Theme==='meadow';
    for(let k=0;k<Open.length*3&& (blocked.length<3||seen());k++){
      const j=(i*83+31*k+k*k*7+Math.floor(k/w))%Open.length;
      if(!Open[j]||[entry,focus,exit].includes(j)||Math.abs(j-entry)<2||Math.abs(j-exit)<2||s.isVillage&&Math.floor(j/w)===Math.floor(entry/w))continue;
      if(s.bossKey&&(Math.abs(j%w-focus%w)<3&&Math.abs(Math.floor(j/w)-Math.floor(focus/w))<2))continue;
      const x=j%w,y=Math.floor(j/w);
      Open[j]=false;
      if(!connected(Open,w,entry)){Open[j]=true;continue}
      blocked.push(j);
      for(let a=0;a<4;a++)for(let b=0;b<4;b++){
        const idx=(y*4+a)*4*w+x*4+b;
        Ground[idx]=field?1201:63;Detail[idx]=-1;
      }
      props.push([field?(i%2?'tree':'oak'):(i%2?'statue':'rocks'),x*96+48,y*96+90,field?102:86]);
      if(!field)props.push(['torch',x*96+18,y*96+84,31]);
    }
  }
  known.add(Open.map(Number).join(''));
  if(i===16)props.push(['tower',548,353,117],['tower',1020,352,117]);
  if(i>=110)for(const prop of props)if(prop[0]==='tree')prop[0]='oak';
  tiles.push({open:Open.map(Number).join(''),entry,focus,exit,w,h,props,layers:[Border,Ground,Detail].map(runs),water:m.WaterAnim});
  s.npc = Npcs.map(n=>({name:n.Name,art:n.Sprite.split('.')[0]}));
  for(const n of Npcs) if(!['haru','dio'].includes(n.Id))copyArt('story/'+n.Sprite);
  if(i===0){
    s.introLines=[{speaker:'레지스터',text:'하루, 잘 왔다! 방향키나 왼쪽 조작판으로 내게 와 봐. 가까이서 조사하면 이야기를 나눌 수 있어.'},{speaker:'연합 안내인',text:'거점의 세 사람에게 인사해 봐. 바로 출발하려면 오른쪽 차원문으로 가도 좋아.'}];
    s.npc.push({name:'카이엔',art:'storyteller'});
    s.villageNpcs.push({name:'카이엔',lines:[{speaker:'카이엔',text:'이제 너도 기사단의 일원이구나. 동쪽 빛을 따라가면 라일락을 만났던 절벽이야.'}]});
  }
  if(s.id==='dlcstargatev'){
    s.villageNpcs[0].lines=[{speaker:'별의 기록관',text:'이곳은 스타게이트야. 네가 지나온 별들은 세계 지도에서 다시 찾아갈 수 있어.'}];
    s.villageNpcs[1].lines=[{speaker:'게이트 파수꾼',text:'저 문을 나서면 장미가 피는 길이야. 낯선 행성에서는 동료들의 말에 귀를 기울여.'}];
  }
  if(i===1)s.quests=[{type:'talk',actionNeed:1,title:'절벽의 약속',targetLabel:'라일락',rewardGold:90,lines:[{speaker:'라일락',text:'기억하니? 펜던트를 돌려주기로 한 약속. 수련터의 레지스터가 기다리고 있어.'}]}];
  if(i===2){
    s.introLines.push({speaker:'레지스터',text:'가까이 가서 공격을 이어 봐. 붉은 공격 범위가 보이면 회피해. 기술은 마나를 쓰니 기본 공격으로 채워야 해.'});
    s.quests=[{type:'hunt',actionNeed:2,title:'레지스터의 수련',targetLabel:'수련 상대',rewardGold:180,lines:[{speaker:'레지스터',text:'상대가 움직이기 직전에 피하면 바로 반격할 수 있지. 이제 성의 뒷문으로 가 보거라.'}]}];
  }
  if(i===4)s.quests[1].actionNeed=1;
  if(!s.next && s.id!=='dlcneocity10')s.next=stages[i+1].id;
  if(s.next)stages.find(t=>t.id===s.next).prev=i===115?'lilacworld4x1':s.id;
  if(s.id==='snorika1')s.prev='lilacworld4x2';
  s.name=s.name.replace('DLC 1 — 제1행성 ','');
  const action=s.quests.find(q=>q.type!=='level'&&q.type!=='reach');
  s.action=action?.type??'reach';
  s.target=action?.targetLabel||'동쪽 출구';
  s.title=action?.title||s.quests.find(q=>q.type==='reach')?.title||s.name;
  s.count=action?.actionNeed||1;
  // Keep quiet passages between fights. The level gates become guaranteed story rewards.
  s.minLevel=Math.max(1,...s.quests.filter(q=>q.type==='level').map(q=>q.rawNeed));
  s.reward=Math.max(100,Math.min(3000,s.quests.reduce((a,q)=>a+q.rewardGold,0)));
  const lines=s.quests.flatMap(q=>q.lines);
  const unique=seq=>seq.filter((l,j)=>l.text&&seq.findIndex(v=>v.text===l.text)===j);
  s.after=unique(lines).filter(l=>s.action==='talk'||!s.introLines.some(a=>a.text===l.text));
  s.before=i===1?[]:unique([...s.introLines,...s.bossIntroLines]).filter(l=>!s.after.some(a=>a.text===l.text));
  if(s.id==='lilacworld15x1'){
    // In this version Haru answers directly, rather than asking the player a second time.
    for(const line of s.before){
      if(line.text.startsWith('그때 나는 두려움에'))line.text='그때 나는 {haruWho}이 되고 싶다고 답했어.';
      else if(line.text.includes('{haruWho}'))line.text='이제는 알아. 답은 한 번 정해지고 마는 게 아니라는 걸.';
    }
  }
  if(i===68)s.after.push({speaker:'리안',text:'마을도, 우리가 돌아갈 집도 다시 세웠어. 이제 워프 아일랜드에서 그랜드 플레닛으로 떠나자.'});
  if(i===1)s.before=[];
  for (const key of ['introLines','bossIntroLines','quests','enemyRoles','bgColor','entranceLevel','returnVillage'])delete s[key];
}
const relics=[...read('godot/src/Sertz.Core/Relics/RelicCatalog.cs','utf8').matchAll(/Name: "(.+?)",[\s\S]*?RuleSummary: "(.+?)",\s+TradeoffSummary: "(.+?)"/g)].map(([,name,rule,cost])=>({name,rule,cost}));
write(dest+'world.json',JSON.stringify({stages,classes,bosses,equipment,consumables,trainingRegions,intro,relics,pets}));
write('engine/rooms.json',JSON.stringify(tiles));
