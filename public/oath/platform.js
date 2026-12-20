// Browser adapters: draw calls, PCM output and persistent byte slots. No game simulation here.
const root='/oath/', canvas=document.querySelector('#field');
const ctx=canvas.getContext('2d',{alpha:false});
const ground=document.createElement('canvas'), bg=ground.getContext('2d');
export const mapArtwork=document.createElement('canvas');
const ink=mapArtwork.getContext('2d');
let sketch=false;
const art=[], waveCells=[], themeColors={snow:'#a6dfff55',astral:'#713d9844',machine:'#2a64894a',ruin:'#60548333',castle:'#42345b29',earth:'#9a4e322e',sand:'#ffac5045'};
let stage,world,engine,gain,fx,ac,scheduled=0,beat=0,music=-1,muted=false,settings;

// ── High-Quality Lyria 44.1kHz Stereo WAV BGM + Custom GLSL Post-Processing Shader ──
let wavBgm=null;
function ensureWavBgm(){
 if(wavBgm)return wavBgm;
 wavBgm=new Audio(root+'bgm/main_theme.wav');
 wavBgm.loop=true;
 wavBgm.volume=0.72;
 return wavBgm;
}

const names=['Overworld','objects','cv_torch','haru','thought','deckhand','dokkaebi','memory_flower','save_star','sword-slash','double-slash','hit-spark'];
const load=async url=>{const image=new Image();image.src=url;await image.decode();return image};
export async function init(prefs){
 settings=prefs;
 const signal=AbortSignal.timeout(30000);
 const [module,data,mod]=await Promise.all([
  fetch(root+'engine.wasm',{signal}).then(r=>r.arrayBuffer()).then(buf=>WebAssembly.instantiate(buf,{screen:{sprite,terrain,shape,sound}})),
  fetch(root+'world.json',{signal}).then(r=>r.json()),
  fetch(root+'engine_mod.json',{signal}).then(r=>r.ok?r.json():null).catch(()=>null),
 ]);
 engine=module.instance.exports;world=data;engine.setMotion?.(prefs.motion?1:0);
 if(mod)applyEngineMod(mod);
 installEngineTuner();
 return {engine,world};
}
const cache=new Map();
function texture(url){
 if(!cache.has(url))cache.set(url,load(url).catch(err=>{cache.delete(url);throw err}));
 return cache.get(url);
}
async function image(id,url){art[id]=await texture(url)}
// Recolour the original tiny sprites once, sharing the results between the field and the journal.
async function petArt(pet,i){
 if(art[i+26])return;
 const source=await texture('/assets/'+pet.icon+'.png');
 const c=document.createElement('canvas');c.width=source.width;c.height=source.height;
 const g=c.getContext('2d');g.drawImage(source,0,0);
 if(pet.tint){
  const pixels=g.getImageData(0,0,c.width,c.height),p=pixels.data;
  for(let k=0;k<p.length;k+=4){
   const max=Math.max(p[k],p[k+1],p[k+2]),min=Math.min(p[k],p[k+1],p[k+2]);
   if(max<45||min>222)continue;
   for(let j=0;j<3;j++)p[k+j]=min*.65+((pet.tint>>(16-j*8))&255)*(max-min*.65)/255;
  }
  g.putImageData(pixels,0,0);
 }
 pet.image=c.toDataURL();art[i+26]=c;
}
export async function prepare(area){
 stage=world.stages[area];
 const boss=world.bosses.find(b=>b.key===stage.bossKey);
 await Promise.all([...names.map((n,i)=>image(i,root+'art/'+n+'.png')),
  image(12,root+'art/portal_atlas.png'),
   ...stage.npc.map(({art},i)=>image(20+i,root+'art/'+art+'.png')),
    ...world.pets.map(petArt),image(25,'/assets/item_coin.png'),
   area===0&&image(37,root+'art/square.webp'),
  boss&&image(23,'/assets/story-bosses/'+boss.spriteKey+'.png'),
  area===109&&image(24,root+'night.png')]);
}
export function paint(){
 const zoom=Math.max(.58,Math.min(innerWidth/500,innerHeight/385,Math.max(innerWidth/960,innerHeight/660)));
 const w=Math.round(innerWidth/zoom),h=Math.round(innerHeight/zoom);
 if(canvas.width!==w||canvas.height!==h){canvas.width=w;canvas.height=h;ctx.imageSmoothingEnabled=false}
 engine.draw(w,h);sketch=false;
}
function sprite(id,u,v,w,h,x,y,a,b){
 // v5.5 광장에는 분수가 그려져 있다. 기존 분수 위치에는 물방울만 그린다.
 if(id===38){
  if(!settings.motion)return;
  const t=engine.readStat(48);ctx.fillStyle='#d8ffff';
  for(let i=0;i<14;i++){
   const k=((t+i*13)%55)/55,dx=i%2?-1:1;
   ctx.fillRect(x+129+dx*(7+(36+i%4*12)*k),y-116+69*k*k-23*Math.sin(k*Math.PI)+i%3*4,2,4);
  }
  return;
 }
 const decor=id<=2;
 if(sketch&&decor)ink.drawImage(art[id],u,v,w,h,(x+engine.readStat(20)-heroX)/3,(y+engine.readStat(21)-heroY)/3,a/3,b/3);
 if(x>canvas.width||x+Math.abs(a)<0||y>canvas.height||y+b<0)return;
 if(decor&&x<heroX+14&&x+a>heroX-14&&y<heroY&&y+b>heroY-38)ctx.globalAlpha=.38;
 if(id===24){ctx.fillStyle='#321d31';ctx.fillRect(x-8,y-8,a+16,b+20);ctx.fillStyle='#db9b56';ctx.fillRect(x-6,y-6,a+12,b+12);ctx.fillStyle='#70432e';ctx.fillRect(x-3,y-3,a+6,b+6)}
 if(a<0){ctx.save();ctx.translate(x-a,0);ctx.scale(-1,1);ctx.drawImage(art[id],u,v,w,h,0,y,-a,b);ctx.restore()}
 else ctx.drawImage(art[id],u,v,w,h,x,y,a,b);
 ctx.globalAlpha=1;
}
let heroX=0,heroY=0,tint,grade;
function palette(){
 const snow=stage.terrain==='snow',future=stage.terrain==='machine',stars=stage.terrain==='astral';
 if(!(snow||future||stars))return;
 const image=bg.getImageData(0,0,ground.width,ground.height),p=image.data;
 for(let i=0;i<p.length;i+=4){
  const lum=(p[i]*3+p[i+1]*6+p[i+2])/10;
  if(snow){p[i]=65+lum*.96;p[i+1]=109+lum*.8;p[i+2]=145+lum*.64}
  else if(future){p[i]=lum*.36;p[i+1]=lum*.76;p[i+2]=23+lum*.91}
  else{p[i]=lum*.78;p[i+1]=lum*.48;p[i+2]=43+lum*.97}
 }
 bg.putImageData(image,0,0);
}
function terrain(index,n,id,layer){
 if(index===-1){
  ground.width=n;ground.height=id;bg.imageSmoothingEnabled=false;
  waveCells.length=0;tint=themeColors[stage.terrain];grade=true;
  if(layer===0)bg.drawImage(art[37],0,0,n,id);
  else{bg.fillStyle='#242445';bg.fillRect(0,0,n,id)}return;
 }
 if(index===-2){
  if(grade){
   palette();grade=false;sketch=true;
   mapArtwork.width=ground.width/3;mapArtwork.height=ground.height/3;ink.imageSmoothingEnabled=false;
   ink.drawImage(ground,0,0,mapArtwork.width,mapArtwork.height);
  }
  heroX=engine.readStat(20)-n;heroY=engine.readStat(21)-id;
  ctx.fillStyle='#0b0e22';ctx.fillRect(0,0,canvas.width,canvas.height);
  ctx.drawImage(ground,-n,-id);
  for(const [x,y,v] of waveCells)if(x>=n-24&&x<n+canvas.width&&y>=id-24&&y<id+canvas.height)
    ctx.drawImage(art[0],16*((layer+Math.floor(x/144+y/192))%4),v,16,16,x-n,y-id,24,24);
  if(tint){ctx.fillStyle=tint;ctx.fillRect(-n,-id,ground.width,ground.height)}
  drawTileEditorOverlay(n,id);
  return;
 }
 for(let k=index;k<index+n;k++){
  const x=k*24%ground.width,y=Math.floor(k*24/ground.width)*24;
  bg.drawImage(art[0],id%40*16,Math.floor(id/40)*16,16,16,x,y,24,24);
  if(layer===0&&(id===40||id===80))waveCells.push([x,y,id/40*16]);
 }
}
const originCutinImgs=['warrior','ranger','mage','thief','pirate'].map(k=>{const im=new Image();im.src=`./oath/art/origin-${k}.png`;return im;});
const originVoiceAudio=['warrior','ranger','mage','thief','pirate'].map(k=>new Audio(`./oath/voice/origin_${k}.wav`));
const seqVoiceAudio=new Audio('./oath/voice/seq_buff.wav');
let lastJsOriginV=-99,lastJsSeqV=-99;
function text(str,x,y,color,size=14){
 ctx.font=`bold ${size}px Galmuri11`;ctx.textAlign='center';ctx.lineWidth=4;ctx.lineJoin='round';ctx.strokeStyle='#101127';ctx.strokeText(str,x,y);ctx.fillStyle=color;ctx.fillText(str,x,y);
}
function shape(type,x,y,a,b,c){
 const danger='#ff446d88', gold='#ffe89e';
 ctx.beginPath();
 switch(type){
 case 1:ctx.strokeStyle=danger;ctx.lineWidth=c*2;ctx.moveTo(x,y);ctx.lineTo(a,b);ctx.stroke();ctx.lineWidth=2;ctx.strokeStyle='#ffb985';ctx.stroke();break;
 case 2:ctx.arc(x,y,a,0,Math.PI*2);if(b){ctx.moveTo(x+b,y);ctx.arc(x,y,b,0,Math.PI*2,true)}ctx.fillStyle=danger;ctx.fill();ctx.strokeStyle=c<14?'#fff5bd':'#fa496a';ctx.lineWidth=3;ctx.stroke();break;
 case 3:ctx.ellipse(x,y,a,7,0,0,Math.PI*2);ctx.fillStyle='#16142c70';ctx.fill();break;
 case 4:ctx.arc(x,y,a,0,Math.PI*2);ctx.strokeStyle=['',gold,'#ff9170','#9dffd1','#ba8bff','#ff78bb','#7eeaff'][b];ctx.lineWidth=b===1?2:5;ctx.globalAlpha=b===1?.8:c/22;ctx.stroke();ctx.globalAlpha=1;break;
 case 5:ctx.moveTo(x,y);ctx.lineTo(a,b);ctx.lineWidth=3;ctx.strokeStyle=['', '#f5ff8a','#edbaff','','#a0ecff'][c];ctx.stroke();break;
  case 6:{
   const name=stage.npc[a].name;
   ctx.font='bold 13px Galmuri11';const width=ctx.measureText(name).width+19;
   ctx.roundRect(x-width/2,y-17,width,24,6);ctx.fillStyle='#091128e8';ctx.fill();ctx.strokeStyle=b?'#7489a8':'#d9bc7e';ctx.lineWidth=1;ctx.stroke();
   text(name,x,y,b?'#eaeaff':gold,13);break;}
 case 7:ctx.fillStyle='#1d1029';ctx.fillRect(x-20,y,40,6);ctx.fillStyle=['#ff7181','#ffc65f','#ff3045','#8afcff'][c];ctx.fillRect(x-19,y+1,Math.ceil(38*a/b),4);break;
 case 8:text(['‹ 이전','다음 ›','잠김'][a],x,y+5,a===2?'#fcacc9':gold);break;
 case 9:ctx.fillStyle='#44214c';ctx.fillRect(x-15,y-9,30,20);ctx.fillStyle='#d5368c';ctx.fillRect(x-13,y-11,26,19);ctx.fillStyle=gold;ctx.fillRect(x-9,y-11,2,19);ctx.fillRect(x-3,y-6,12,3);text('스노리카의 책',x,y-19,'#b2f8ff');break;
  case 10:{
   ctx.globalAlpha=Math.min(1,c/10);
   const lbl=b===4?`+${a} G`:b===2?`−${a}`:b===3?`✦ ${a}`:b===1?`★ ${a}`:`${a}`;
   text(lbl,x,y-(b===4?25:0),['#fff4d6','#ffc44c','#ff707a','#baf6ff',gold][b],b===3?23:b===1?21:16);
   ctx.globalAlpha=1;break;}
 case 11:{const u=Math.max(28,Math.min(canvas.width-28,x)),v=Math.max(85,Math.min(canvas.height-68,y));
  ctx.save();ctx.translate(u,v+(settings.motion?a*3:0));ctx.rotate(Math.atan2(y-v,x-u)-(u===x&&v===y?0:Math.PI/2));
  ctx.moveTo(-8,-5);ctx.lineTo(8,-5);ctx.lineTo(0,4);ctx.closePath();ctx.strokeStyle='#37203d';ctx.lineWidth=3;ctx.stroke();ctx.fillStyle=b===7?'#ff856b':gold;ctx.fill();ctx.restore();break;}
 case 12:{
  const w=canvas.width,h=canvas.height;
  const light=ctx.createRadialGradient(x,y,65,x,y,Math.max(w,h)*.7);
  light.addColorStop(0,'#190f3800');light.addColorStop(1,a?'#97073499':'#090f335d');ctx.fillStyle=light;ctx.fillRect(0,0,w,h);
  if(settings.motion){
   const snow=stage.terrain==='snow';
   for(let i=0;i<(snow?130:36);i++){
    ctx.fillStyle=snow?'#fffdf0ca':i%2?'#fff4bcaf':'#fda9c8bc';
    ctx.fillRect((i*113+b*.16)%w,snow?(i*283+b*.86)%h:h-((i*283+b*.31)%h),3,2);
   }
  }
   break;}
  case 13:{
   ctx.save();ctx.moveTo(x,y);ctx.lineTo(a,b);ctx.lineWidth=6;ctx.strokeStyle='#1e305996';ctx.stroke();
   ctx.setLineDash([5,11]);ctx.lineDashOffset=settings.motion?c%16:0;ctx.strokeStyle='#9af6ff';ctx.lineWidth=4;ctx.stroke();ctx.restore();break;}
  case 14:text('기억의 꽃',x,y-28,'#a4f6ff');break;
  case 15:{
   const t=x,fam=Math.max(0,Math.min(4,y)),cx=a,cy=b,fl=c,prog=(96-t)/96;
   if(t>=92&&!muted&&performance.now()-lastJsOriginV>1500){lastJsOriginV=performance.now();const v=originVoiceAudio[fam];v.currentTime=0;v.play().catch(()=>{});}
   const w=canvas.width,h=canvas.height;
   const veilA=Math.min(.72,t>76?(96-t)/28:t<24?t/34:.68);
   ctx.fillStyle=`rgba(6,4,18,${veilA})`;ctx.fillRect(0,0,w,h);
   const prim=['#ff9240','#60e8ff','#c684ff','#ff80c6','#58f6d4'][fam];
   const acc=['#ffea8a','#fff88e','#ffeeb2','#76ece0','#ffc660'][fam];
   const names=['솔라 플레임 이그니션 (Origin)','벽력일섬 : 천뢰강림 (Origin)','성광과 심연의 마도서 (Origin)','선기 : 몽유환영분신 (Origin)','아케인 메카닉 오버드라이브 (Origin)'];
   ctx.save();ctx.globalAlpha=Math.min(1,t/32);
   for(let i=0;i<16;i++){
    const ang=i*Math.PI/8+prog*1.4,r1=35+prog*90,r2=180+prog*540;
    ctx.beginPath();ctx.strokeStyle=i%2?acc:prim;ctx.lineWidth=i%2?2.5:5;
    ctx.moveTo(cx+Math.cos(ang)*r1,cy+Math.sin(ang)*r1);ctx.lineTo(cx+Math.cos(ang)*r2,cy+Math.sin(ang)*r2);ctx.stroke();
   }
   ctx.beginPath();ctx.strokeStyle=prim;ctx.lineWidth=5;ctx.arc(cx,cy,40+prog*400,0,Math.PI*2);ctx.stroke();
   ctx.beginPath();ctx.strokeStyle=acc;ctx.lineWidth=2.5;ctx.arc(cx,cy,20+prog*250,0,Math.PI*2);ctx.stroke();
   const ci=originCutinImgs[fam];
   if(ci&&ci.complete&&ci.naturalWidth&&t>18){
    const sIn=Math.min(1,(96-t)/14),ease=1-Math.pow(1-sIn,3),ca=t<34?(t-18)/16:.94;
    const bh2=Math.round(h*.42),by2=Math.round((h-bh2)/2-12),sx2=Math.round((1-ease)*400);
    ctx.fillStyle=`rgba(8,6,18,${ca*.92})`;ctx.fillRect(0,by2-6,w,bh2+12);
    ctx.globalAlpha=ca;ctx.drawImage(ci,sx2,by2,w,bh2);ctx.globalAlpha=1;
    ctx.fillStyle=acc;ctx.fillRect(0,by2-6,w,3);ctx.fillStyle=prim;ctx.fillRect(0,by2+bh2+3,w,3);
   }
   if(fl>0){ctx.fillStyle=`rgba(255,250,238,${Math.min(.75,fl/18)})`;ctx.fillRect(0,0,w,h);}
   ctx.restore();
   const bw=350,bh=54,bx=w-bw-18,by=h-bh-34;
   ctx.fillStyle='rgba(12,14,30,.92)';ctx.fillRect(bx,by,bw,bh);
   ctx.strokeStyle=acc;ctx.lineWidth=2;ctx.strokeRect(bx,by,bw,bh);
   ctx.fillStyle=prim;ctx.globalAlpha=.35;ctx.fillRect(bx+8,by+8,38,38);ctx.globalAlpha=1;
   ctx.strokeRect(bx+8,by+8,38,38);
   text('✦',bx+27,by+34,acc,22);
   ctx.textAlign='left';ctx.font='bold 11px Galmuri11';ctx.fillStyle=acc;ctx.fillText('6차 초월 스킬 · ORIGIN',bx+56,by+20);
   ctx.font='bold 15px Galmuri11';ctx.fillStyle='#fffaf0';ctx.fillText(names[fam],bx+56,by+41);
   ctx.textAlign='center';break;}
  case 16:{
   ctx.save();ctx.strokeStyle='rgba(255,224,118,.78)';ctx.lineWidth=2.5;
   ctx.beginPath();ctx.ellipse(x,y,34,20,0,0,Math.PI*2);ctx.stroke();
   ctx.strokeStyle='rgba(132,238,255,.65)';ctx.beginPath();ctx.ellipse(x,y,42,24,0,0,Math.PI*2);ctx.stroke();
   for(let i=0;i<4;i++){const ang=c*.14+i*Math.PI/2;ctx.fillStyle=i%2?'#ffec8e':'#92f2ff';ctx.beginPath();ctx.arc(x+Math.cos(ang)*38,y+Math.sin(ang)*22,4,0,Math.PI*2);ctx.fill();}
   ctx.restore();break;}
  case 17:{
   const fam=Math.max(0,Math.min(4,a)),p2=(22-c)/22,rad=32+p2*(b===2?145:105);
   const col=['#ff8a48','#60ecff','#c684ff','#ff80c4','#5cf8d2'][fam];
   ctx.save();ctx.globalAlpha=Math.min(.88,c/18);ctx.strokeStyle=col;ctx.lineWidth=b>=2?4:3;
   ctx.beginPath();ctx.ellipse(x,y,rad,rad*.52,0,0,Math.PI*2);ctx.stroke();
   for(let i=0;i<(b>=2?6:4);i++){const ang=p2*2.5+i*1.047;ctx.beginPath();ctx.moveTo(x,y);ctx.lineTo(x+Math.cos(ang)*rad,y+Math.sin(ang)*rad*.65);ctx.stroke();}
   ctx.restore();break;}
  case 18:{
   if(x>=716&&!muted&&performance.now()-lastJsSeqV>1500){lastJsSeqV=performance.now();seqVoiceAudio.currentTime=0;seqVoiceAudio.play().catch(()=>{});}
   const sw=264,sh=38,sx=(canvas.width-sw)/2,sy=canvas.height-74;
   ctx.fillStyle='rgba(12,16,36,.88)';ctx.fillRect(sx,sy,sw,sh);
   ctx.strokeStyle='#f6d47a';ctx.lineWidth=2;ctx.strokeRect(sx,sy,sw,sh);
   ['공격+','크리+','보호막','극딜'].forEach((t2,i)=>{
    const ix=sx+8+i*42,iy=sy+6;
    ctx.fillStyle='rgba(48,36,78,.85)';ctx.fillRect(ix,iy,36,26);
    ctx.strokeStyle=['#ff7660','#ffd658','#70e0ff','#ce8aff'][i];ctx.lineWidth=1.5;ctx.strokeRect(ix,iy,36,26);
    text(t2,ix+18,iy+17,['#ff7660','#ffd658','#70e0ff','#ce8aff'][i],10);
   });
   text(`시퀀스 ${(x/60).toFixed(1)}s`,sx+222,sy+24,'#ffeca8',12);break;}
 }
}

export function levels(prefs){
 muted=prefs.mute;settings=prefs;engine?.setMotion?.(prefs.motion?1:0);
 for(const voice of [...originVoiceAudio,seqVoiceAudio]){
  voice.muted=muted;voice.volume=prefs.fx/100;
 }
 if(ac){gain.gain.value=muted?0:prefs.music/100;fx.gain.value=muted?0:prefs.fx/100}
}
export function unlock(){
 if(!window.AudioContext||!engine)return;
 if(!ac){ac=new AudioContext();gain=ac.createGain();fx=ac.createGain();gain.connect(ac.destination);fx.connect(ac.destination);levels(settings)}
 if(ac.state==='suspended')ac.resume().catch(()=>{});
}
export function audioFrame(title){
 if(!ac||muted||ac.state!=='running'||!engine)return;
 const lane=title?0:engine.theme();
 if(lane!==music){music=lane;beat=0}
 if(ac.currentTime>scheduled)scheduled=ac.currentTime+.025;
 while(scheduled<ac.currentTime+.19){
  const n=engine.beatLength(lane),ptr=engine.score(lane,beat++%128),buf=ac.createBuffer(1,n,22050);
  buf.copyToChannel(new Float32Array(engine.memory.buffer,ptr,n),0);
  const node=ac.createBufferSource();node.buffer=buf;node.connect(gain);node.start(scheduled);scheduled+=n/22050;
 }
}
export function sound(k){
 if(!ac||muted)return;
 const f=[660,180,115,880,440,330,785,196][k],t=ac.currentTime;
 const a=ac.createOscillator(),vol=ac.createGain();a.type=k===2?'sawtooth':k===0?'sine':'triangle';
 const len=k===6||k===7?.46:k===0?.072:.18;
 a.frequency.value=f;a.frequency.exponentialRampToValueAtTime(f*([3,4,5,6].includes(k)?1.5:.43),t+len);
 vol.gain.setValueAtTime(.19,t);vol.gain.exponentialRampToValueAtTime(.001,t+len);
 a.connect(vol);vol.connect(fx);a.start(t);a.stop(t+len);
}

// ── User-Modifiable C++ Engine Studio (F2): Tuning + Atlas Animator + Tilemap Editor ──
const TUNING_SPEC=[
 {id:0,key:'moveSpeedPct',label:'이동 속도 (%)',min:50,max:250,step:5,def:100},
 {id:1,key:'damagePct',label:'공격력 배율 (%)',min:50,max:500,step:10,def:100},
 {id:2,key:'animSpeedPct',label:'아틀라스 애니메이션 속도 (%)',min:25,max:300,step:5,def:100},
 {id:3,key:'spriteScalePct',label:'스프라이트 크기 (%)',min:60,max:160,step:5,def:100},
 {id:4,key:'cameraSmoothPct',label:'카메라 부드러움 (%)',min:20,max:250,step:10,def:100},
 {id:5,key:'shakeScalePct',label:'화면 흔들림 강도 (%)',min:0,max:250,step:10,def:100},
 {id:6,key:'bossHpPct',label:'보스 체력 배율 (%)',min:50,max:300,step:10,def:100},
 {id:7,key:'cooldownPct',label:'스킬 쿨타임 배율 (%)',min:25,max:200,step:5,def:100},
 {id:8,key:'dashGhosts',label:'대시 잔상 (0/1)',min:0,max:1,step:1,def:1},
 {id:9,key:'atlasDebug',label:'아틀라스 디버그 링 (0/1)',min:0,max:1,step:1,def:0},
];
const CLIP_NAMES=[
 '0: 하루 대기(아래)','1: 하루 대기(옆)','2: 하루 대기(위)',
 '3: 하루 걷기(아래)','4: 하루 걷기(옆)','5: 하루 걷기(위)',
 '6: 하루 공격','7: 하루 피격','8: NPC 대기',
 '9: 몬스터 이동','10: 몬스터 시전','11: 보스 이동','12: 보스 시전',
 '13: 포탈 아틀라스','14: 수집품 별/꽃','15: 기본 베기','16: 스킬 베기','17: 타격 스파크'
];
const tileMods={}; // area -> { "tx,ty": tileId }
const cellMods={}; // area -> { cellIdx: 0|1 }
let studioTab='tuning', selectedClip=3, tileEditOn=false, tileGridOn=false, tileTool='paint', selectedTile=41;
let hoverSubTile=null, paintingCanvas=false, previewTick=0, previewRaf=0;

function drawTileEditorOverlay(ox,oy){
 if(!engine?.getMapInfo)return;
 const area=engine.getMapInfo(2), mw=engine.getMapInfo(0), mh=engine.getMapInfo(1);
 // 1. Draw painted tile overrides (24x24 sub-tiles from Overworld.png art[0])
 const tmap=tileMods[area];
 if(tmap&&art[0]){
  for(const k in tmap){
   const tid=tmap[k];
   const [tx,ty]=k.split(',').map(Number);
   const dx=tx*24-ox, dy=ty*24-oy;
   if(dx+24<0||dy+24<0||dx>canvas.width||dy>canvas.height)continue;
   ctx.drawImage(art[0],(tid%40)*16,Math.floor(tid/40)*16,16,16,dx,dy,24,24);
  }
 }
 // 2. Draw collision grid & brush cursor when tilemap editor or grid is active
 if(!tileEditOn&&!tileGridOn)return;
 ctx.save();
 // 96x96 collision cells
 for(let cy=0;cy<mh;cy++){
  for(let cx=0;cx<mw;cx++){
   const x=cx*96-ox, y=cy*96-oy;
   if(x+96<0||y+96<0||x>canvas.width||y>canvas.height)continue;
   const walk=engine.getCellWalkable(area,cy*mw+cx);
   ctx.fillStyle=walk?'rgba(60,220,140,0.10)':'rgba(255,70,100,0.22)';
   ctx.fillRect(x,y,96,96);
   ctx.strokeStyle=walk?'rgba(110,255,180,0.35)':'rgba(255,95,125,0.55)';
   ctx.lineWidth=1;
   ctx.strokeRect(x+0.5,y+0.5,95,95);
  }
 }
 // Highlight brush target
 if(tileEditOn&&hoverSubTile){
  const [tx,ty]=hoverSubTile;
  if(tileTool==='collide'){
   const cx=Math.floor(tx/4), cy=Math.floor(ty/4);
   ctx.strokeStyle='#ffe873';ctx.lineWidth=3;
   ctx.strokeRect(cx*96-ox+1.5,cy*96-oy+1.5,93,93);
  }else{
   ctx.strokeStyle=tileTool==='erase'?'#ff6e8a':'#7df9ff';ctx.lineWidth=2;
   ctx.strokeRect(tx*24-ox+1,ty*24-oy+1,22,22);
   if(tileTool==='paint'&&art[0]){
    ctx.globalAlpha=0.65;
    ctx.drawImage(art[0],(selectedTile%40)*16,Math.floor(selectedTile/40)*16,16,16,tx*24-ox,ty*24-oy,24,24);
   }
  }
 }
 ctx.restore();
}

function applyEngineMod(mod){
 if(!engine||!mod)return;
 if(engine.setTuning){
  for(const s of TUNING_SPEC){
   if(typeof mod[s.key]==='number')engine.setTuning(s.id,Math.round(mod[s.key]));
  }
 }
 if(engine.setAnimClip&&mod.animClips&&typeof mod.animClips==='object'){
  for(const [k,c] of Object.entries(mod.animClips)){
   const id=+k;
   if(Number.isFinite(id)&&c&&typeof c==='object'){
    engine.setAnimClip(id,c.startFrame|0,c.frameCount|0,c.ticksPerFrame|0,c.loop?1:0);
   }
  }
 }
 if(mod.tileMods&&typeof mod.tileMods==='object'){
  for(const [area,entries] of Object.entries(mod.tileMods)){
   if(entries&&typeof entries==='object')tileMods[+area]={...entries};
  }
 }
 if(engine.setCellWalkable&&mod.cellMods&&typeof mod.cellMods==='object'){
  for(const [area,entries] of Object.entries(mod.cellMods)){
   const a=+area;
   if(!cellMods[a])cellMods[a]={};
   for(const [cell,st] of Object.entries(entries||{})){
    cellMods[a][+cell]=st?1:0;
    engine.setCellWalkable(a,+cell,st?1:0);
   }
  }
 }
}

function exportEngineMod(){
 const out={_comment:'SERTZ C++ 자체 엔진 설정 (튜닝 + 스프라이트 아틀라스 + 타일맵)'};
 for(const s of TUNING_SPEC)out[s.key]=engine.getTuning(s.id);
 const clips={};
 for(let i=0;i<CLIP_NAMES.length;i++){
  clips[i]={
   startFrame:engine.getAnimClip(i,0),
   frameCount:engine.getAnimClip(i,1),
   ticksPerFrame:engine.getAnimClip(i,2),
   loop:engine.getAnimClip(i,6)
  };
 }
 out.animClips=clips;
 out.tileMods=tileMods;
 out.cellMods=cellMods;
 return out;
}

function canvasClientToSubTile(ev){
 if(!engine?.getMapInfo)return null;
 const r=canvas.getBoundingClientRect();
 const sx=(ev.clientX-r.left)*(canvas.width/r.width);
 const sy=(ev.clientY-r.top)*(canvas.height/r.height);
 const ox=engine.getMapInfo(3), oy=engine.getMapInfo(4);
 const mw=engine.getMapInfo(0), mh=engine.getMapInfo(1);
 const tx=Math.floor((sx+ox)/24), ty=Math.floor((sy+oy)/24);
 if(tx<0||ty<0||tx>=mw*4||ty>=mh*4)return null;
 return [tx,ty];
}

function applyTileBrush(ev,isClick){
 if(!tileEditOn||!engine?.getMapInfo)return;
 const pos=canvasClientToSubTile(ev);
 hoverSubTile=pos;
 if(!pos)return;
 const [tx,ty]=pos;
 const area=engine.getMapInfo(2), mw=engine.getMapInfo(0);
 if(tileTool==='paint'){
  if(!tileMods[area])tileMods[area]={};
  tileMods[area][tx+','+ty]=selectedTile;
 }else if(tileTool==='erase'){
  if(tileMods[area])delete tileMods[area][tx+','+ty];
 }else if(tileTool==='collide'&&isClick){
  const cell=Math.floor(ty/4)*mw+Math.floor(tx/4);
  const next=engine.getCellWalkable(area,cell)?0:1;
  engine.setCellWalkable(area,cell,next);
  if(!cellMods[area])cellMods[area]={};
  cellMods[area][cell]=next;
 }
}

function installEngineTuner(){
 if(document.getElementById('sertz-engine-tuner'))return;
 const box=document.createElement('div');
 box.id='sertz-engine-tuner';
 box.setAttribute('role','region');
 box.setAttribute('aria-label','C++ 자체 엔진 에디터');
 box.style.cssText='position:fixed;top:12px;right:12px;z-index:9999;width:348px;max-height:88vh;overflow:auto;background:rgba(15,11,26,.95);color:#f2ebff;border:1px solid #8a6ad6;border-radius:10px;padding:12px 14px;font:12px/1.45 sans-serif;box-shadow:0 14px 36px rgba(0,0,0,.65);display:none;';

 canvas.addEventListener('pointerdown',e=>{
  if(!tileEditOn)return;
  e.stopPropagation();e.preventDefault();
  paintingCanvas=true;applyTileBrush(e,true);
 },true);
 canvas.addEventListener('pointermove',e=>{
  if(!tileEditOn)return;
  hoverSubTile=canvasClientToSubTile(e);
  if(paintingCanvas&&tileTool!=='collide')applyTileBrush(e,false);
 },true);
 const stopPainting=()=>{paintingCanvas=false;hoverSubTile=null;};
 for(const event of ['pointerup','pointercancel','blur'])window.addEventListener(event,stopPainting);
 const stopEditing=()=>{tileEditOn=false;stopPainting()};
 const closeEditor=()=>{
  stopEditing();cancelAnimationFrame(previewRaf);box.style.display='none';
 };
 box.addEventListener('keydown',e=>{
  if(e.key==='F2')return;
  e.stopPropagation();
  if(e.key==='Escape')closeEditor();
 });

 const setMsg=t=>{const el=box.querySelector('#tuner-msg');if(el)el.textContent=t;};

 const startAtlasPreview=()=>{
  cancelAnimationFrame(previewRaf);
  const step=()=>{
   if(box.style.display==='none'||studioTab!=='atlas')return;
   const pc=box.querySelector('#atlas-preview');
   if(pc&&engine?.getAnimClip){
    const g=pc.getContext('2d');g.imageSmoothingEnabled=false;
    g.fillStyle='#1a142d';g.fillRect(0,0,pc.width,pc.height);
    let sheet=engine.getAnimClip(selectedClip,7);
    if(sheet<0)sheet=selectedClip===8?20:4;
    const img=art[sheet];
    if(img){
     const start=engine.getAnimClip(selectedClip,0);
     const count=Math.max(1,engine.getAnimClip(selectedClip,1));
     const tpf=Math.max(1,engine.getAnimClip(selectedClip,2));
     const cols=Math.max(1,engine.getAnimClip(selectedClip,3));
     const cw=engine.getAnimClip(selectedClip,4), ch=engine.getAnimClip(selectedClip,5);
     const loop=engine.getAnimClip(selectedClip,6);
     const spd=engine.getTuning(2)||100;
     const scaled=Math.max(1,Math.floor(tpf*100/spd));
     let st=Math.floor(previewTick/scaled);
     st=loop?(st%count):Math.min(st,count-1);
     const fr=start+st;
     const u=(fr%cols)*cw, v=Math.floor(fr/cols)*ch;
     const fit=Math.min(84/cw,84/ch);
     const dw=cw*fit, dh=ch*fit;
     g.drawImage(img,u,v,cw,ch,(pc.width-dw)/2,(pc.height-dh)/2,dw,dh);
     const lbl=box.querySelector('#atlas-frame-lbl');
     if(lbl)lbl.textContent=`프레임 #${fr} (UV ${u},${v} · ${cw}×${ch})`;
    }
    previewTick++;
   }
   previewRaf=requestAnimationFrame(step);
  };
  previewRaf=requestAnimationFrame(step);
 };

 const render=()=>{
  if(!engine?.getTuning)return;
  const tabBtn=(id,label)=>`<button data-tab="${id}" style="flex:1;padding:5px 4px;border-radius:5px;cursor:pointer;border:1px solid ${studioTab===id?'#b794ff':'#4c3a75'};background:${studioTab===id?'#5a3ca6':'#231a3a'};color:#fff;font-weight:${studioTab===id?'700':'400'}">${label}</button>`;
  let body='';
  if(studioTab==='tuning'){
   body=TUNING_SPEC.map(s=>{
    const val=engine.getTuning(s.id);
    return `<label style="display:block;margin:6px 0"><div style="display:flex;justify-content:space-between"><span>${s.label}</span><b data-val="${s.id}">${val}</b></div><input type="range" data-tid="${s.id}" min="${s.min}" max="${s.max}" step="${s.step}" value="${val}" style="width:100%;accent-color:#a984ff"></label>`;
   }).join('');
  }else if(studioTab==='atlas'){
   const sf=engine.getAnimClip(selectedClip,0), fc=engine.getAnimClip(selectedClip,1), tpf=engine.getAnimClip(selectedClip,2), lp=engine.getAnimClip(selectedClip,6);
   body=`
    <div style="margin-bottom:8px">
     <select id="atlas-clip-sel" aria-label="애니메이션 클립" style="width:100%;background:#231a3a;color:#fff;border:1px solid #6b52a8;border-radius:5px;padding:5px">
      ${CLIP_NAMES.map((n,i)=>`<option value="${i}" ${i===selectedClip?'selected':''}>${n}</option>`).join('')}
     </select>
    </div>
    <div style="display:flex;gap:10px;align-items:center;margin-bottom:8px;background:#1d1532;padding:8px;border-radius:6px;border:1px solid #44336b">
     <canvas id="atlas-preview" width="96" height="96" style="background:#140f24;border:1px solid #6b52a8;border-radius:6px"></canvas>
     <div style="flex:1;font-size:11px;color:#d6c8f5">
      <div id="atlas-frame-lbl">프레임 미리보기</div>
      <div style="margin-top:6px;color:#a99bc9">실제 C++ <code>atlas::clips[]</code>가 즉시 변경됩니다.</div>
     </div>
    </div>
    <label style="display:block;margin:5px 0"><div style="display:flex;justify-content:space-between"><span>시작 프레임 (startFrame)</span><b id="v-sf">${sf}</b></div><input id="in-sf" type="range" min="0" max="31" value="${sf}" style="width:100%;accent-color:#a984ff"></label>
    <label style="display:block;margin:5px 0"><div style="display:flex;justify-content:space-between"><span>프레임 수 (frameCount)</span><b id="v-fc">${fc}</b></div><input id="in-fc" type="range" min="1" max="32" value="${fc}" style="width:100%;accent-color:#a984ff"></label>
    <label style="display:block;margin:5px 0"><div style="display:flex;justify-content:space-between"><span>재생 간격 (ticks/frame, 작을수록 빠름)</span><b id="v-tpf">${tpf}</b></div><input id="in-tpf" type="range" min="1" max="60" value="${tpf}" style="width:100%;accent-color:#a984ff"></label>
    <label style="display:flex;align-items:center;gap:6px;margin:8px 0"><input id="in-lp" type="checkbox" ${lp?'checked':''}> 반복 재생 (Loop)</label>
    <button id="atlas-reset" style="width:100%;background:#31264a;color:#eee;border:1px solid #6b52a8;border-radius:5px;padding:5px;cursor:pointer">아틀라스 클립 기본값 복원</button>
   `;
  }else{
   const area=engine.getMapInfo(2);
   const toolBtn=(id,label)=>`<button data-tool="${id}" style="flex:1;padding:5px 3px;border-radius:5px;cursor:pointer;border:1px solid ${tileTool===id?'#7df9ff':'#4c3a75'};background:${tileTool===id?'#2a5473':'#231a3a'};color:#fff;font-size:11px">${label}</button>`;
   body=`
    <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:6px">
     <label style="display:flex;align-items:center;gap:6px;cursor:pointer"><input id="tile-edit-on" type="checkbox" ${tileEditOn?'checked':''}><b>타일맵 편집 모드 (캔버스 클릭)</b></label>
     <span style="color:#a99bc9">방 #${area}</span>
    </div>
    <label style="display:flex;align-items:center;gap:6px;margin-bottom:8px;cursor:pointer"><input id="tile-grid-on" type="checkbox" ${tileGridOn?'checked':''}> 충돌(벽) 그리드 항상 표시</label>
    <div style="display:flex;gap:5px;margin-bottom:8px">
     ${toolBtn('paint','타일 그리기')}
     ${toolBtn('erase','지우기')}
     ${toolBtn('collide','충돌(벽) 토글')}
    </div>
    <div style="display:flex;align-items:center;gap:8px;margin-bottom:6px;background:#1d1532;padding:6px 8px;border-radius:6px;border:1px solid #44336b">
     <canvas id="tile-sel-preview" width="32" height="32" style="border:1px solid #7df9ff;border-radius:4px;background:#0e0b1a"></canvas>
     <div style="font-size:11px">선택된 타일 ID: <b id="tile-id-lbl">${selectedTile}</b><br><span style="color:#a99bc9">아래 타일셋에서 클릭해 선택</span></div>
    </div>
    <div style="max-height:190px;overflow:auto;border:1px solid #59448a;border-radius:6px;background:#100c1e;margin-bottom:8px">
     <canvas id="tile-palette" width="320" height="288" style="display:block;cursor:crosshair;image-rendering:pixelated"></canvas>
    </div>
    <button id="tile-clear-room" style="width:100%;background:#4a2438;color:#ffd9e2;border:1px solid #a8486e;border-radius:5px;padding:5px;cursor:pointer">현재 방(#${area}) 타일·충돌 수정 초기화</button>
   `;
  }

  box.innerHTML=`
   <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:8px">
    <b style="color:#d8c4ff">C++ 자체 엔진 에디터 (F2)</b>
    <button id="tuner-close" style="background:#2d2248;color:#fff;border:1px solid #6b52a8;border-radius:4px;cursor:pointer;padding:2px 7px">닫기</button>
   </div>
   <div style="display:flex;gap:5px;margin-bottom:10px">
    ${tabBtn('tuning','엔진 튜닝')}
    ${tabBtn('atlas','아틀라스')}
    ${tabBtn('tilemap','타일맵')}
   </div>
   <div>${body}</div>
   <div style="display:flex;gap:5px;margin-top:10px;padding-top:8px;border-top:1px solid #3c2c61">
    <button id="tuner-dl" style="flex:1;background:#5939a8;color:#fff;border:0;border-radius:5px;padding:6px;cursor:pointer">JSON 저장</button>
    <button id="tuner-load" style="flex:1;background:#2f4c7a;color:#fff;border:0;border-radius:5px;padding:6px;cursor:pointer">불러오기</button>
    <button id="tuner-reset" style="flex:1;background:#31264a;color:#ddd;border:1px solid #6b52a8;border-radius:5px;padding:6px;cursor:pointer">전체 복원</button>
   </div>
   <input id="tuner-file" type="file" accept=".json" style="display:none">
   <div id="tuner-msg" style="margin-top:6px;color:#b7f5c4;font-size:11px;min-height:14px"></div>
  `;

  box.querySelector('#tuner-close').onclick=closeEditor;
  box.querySelectorAll('button[data-tab]').forEach(b=>b.onclick=()=>{
   if(studioTab!==b.dataset.tab)stopEditing();
   studioTab=b.dataset.tab;render();
  });

  if(studioTab==='tuning'){
   box.querySelectorAll('input[data-tid]').forEach(inp=>{
    inp.oninput=()=>{
     const id=+inp.dataset.tid,v=+inp.value;
     engine.setTuning(id,v);
     box.querySelector(`b[data-val="${id}"]`).textContent=engine.getTuning(id);
    };
   });
  }else if(studioTab==='atlas'){
   box.querySelector('#atlas-clip-sel').onchange=e=>{selectedClip=+e.target.value;previewTick=0;render();};
   const syncClip=()=>{
    const sf=+box.querySelector('#in-sf').value, fc=+box.querySelector('#in-fc').value, tpf=+box.querySelector('#in-tpf').value, lp=box.querySelector('#in-lp').checked?1:0;
    engine.setAnimClip(selectedClip,sf,fc,tpf,lp);
    box.querySelector('#v-sf').textContent=engine.getAnimClip(selectedClip,0);
    box.querySelector('#v-fc').textContent=engine.getAnimClip(selectedClip,1);
    box.querySelector('#v-tpf').textContent=engine.getAnimClip(selectedClip,2);
   };
   ['#in-sf','#in-fc','#in-tpf','#in-lp'].forEach(sel=>{box.querySelector(sel).oninput=syncClip;});
   box.querySelector('#atlas-reset').onclick=()=>{engine.resetAnimClips();render();setMsg('아틀라스 클립을 기본값으로 복원했습니다.');};
   startAtlasPreview();
  }else{
   box.querySelector('#tile-edit-on').onchange=e=>{tileEditOn=e.target.checked;setMsg(tileEditOn?'타일맵 편집 활성화: 게임 화면을 클릭하세요!':'타일맵 편집 해제');};
   box.querySelector('#tile-grid-on').onchange=e=>{tileGridOn=e.target.checked;};
   box.querySelectorAll('button[data-tool]').forEach(b=>b.onclick=()=>{tileTool=b.dataset.tool;render();});
   const pal=box.querySelector('#tile-palette');
   const drawPal=()=>{
    if(!art[0]||!pal)return;
    const g=pal.getContext('2d');g.imageSmoothingEnabled=false;
    g.clearRect(0,0,pal.width,pal.height);
    g.drawImage(art[0],0,0,640,576,0,0,320,288);
    const sx=(selectedTile%40)*8, sy=Math.floor(selectedTile/40)*8;
    g.strokeStyle='#7df9ff';g.lineWidth=2;g.strokeRect(sx,sy,8,8);
    const sp=box.querySelector('#tile-sel-preview');
    if(sp){
     const sg=sp.getContext('2d');sg.imageSmoothingEnabled=false;
     sg.clearRect(0,0,32,32);
     sg.drawImage(art[0],(selectedTile%40)*16,Math.floor(selectedTile/40)*16,16,16,0,0,32,32);
    }
   };
   drawPal();
   pal.onclick=e=>{
    const r=pal.getBoundingClientRect();
    const col=Math.floor((e.clientX-r.left)*(pal.width/r.width)/8);
    const row=Math.floor((e.clientY-r.top)*(pal.height/r.height)/8);
    selectedTile=Math.max(0,Math.min(40*36-1,row*40+col));
    box.querySelector('#tile-id-lbl').textContent=selectedTile;
    drawPal();
   };
   box.querySelector('#tile-clear-room').onclick=()=>{
    const area=engine.getMapInfo(2);
    delete tileMods[area];delete cellMods[area];
    engine.resetCellOverrides(area);
    setMsg(`방 #${area} 수정 사항을 초기화했습니다.`);
   };
  }

  box.querySelector('#tuner-dl').onclick=()=>{
   const txt=JSON.stringify(exportEngineMod(),null,2);
   const a=document.createElement('a');
   a.href=URL.createObjectURL(new Blob([txt],{type:'application/json'}));
   a.download='engine_mod.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1000);
   setMsg('engine_mod.json 다운로드 완료! (app/oath/에 덮어쓰면 영구 적용)');
  };
  box.querySelector('#tuner-load').onclick=()=>box.querySelector('#tuner-file').click();
  box.querySelector('#tuner-file').onchange=async e=>{
   const file=e.target.files?.[0];if(!file)return;
   try{applyEngineMod(JSON.parse(await file.text()));render();setMsg('engine_mod.json 불러오기 완료!');}
   catch{setMsg('JSON 형식이 올바르지 않습니다.');}
  };
  box.querySelector('#tuner-reset').onclick=()=>{
   stopEditing();tileGridOn=false;
   engine.resetTuning();engine.resetAnimClips();engine.resetCellOverrides(-1);
   for(const k in tileMods)delete tileMods[k];
   for(const k in cellMods)delete cellMods[k];
   render();setMsg('모든 엔진·아틀라스·타일맵 설정을 기본값으로 복원했습니다.');
  };
 };

 document.body.appendChild(box);
 window.addEventListener('keydown',e=>{
  if(e.key==='F2'){
   e.preventDefault();
   if(e.repeat)return;
   if(box.style.display==='none'){box.style.display='block';render()}
   else closeEditor();
  }
 });
}
