// Browser adapters: draw calls, PCM output and persistent byte slots. No game simulation here.
const root='/oath/', canvas=document.querySelector('#field');
const ctx=canvas.getContext('2d',{alpha:false});
const ground=document.createElement('canvas'), bg=ground.getContext('2d');
export const mapArtwork=document.createElement('canvas');
const ink=mapArtwork.getContext('2d');
let sketch=false;
const art=[], waveCells=[], themeColors={snow:'#a6dfff55',astral:'#713d9844',machine:'#2a64894a',ruin:'#60548333',castle:'#42345b29',earth:'#9a4e322e',sand:'#ffac5045'};
let stage,world,engine,gain,fx,ac,scheduled=0,beat=0,music=-1,muted=false,settings;
const names=['Overworld','objects','cv_torch','haru','thought','deckhand','dokkaebi','memory_flower','save_star','sword-slash','double-slash','hit-spark'];
const load=async url=>{const image=new Image();image.src=url;await image.decode();return image};
export async function init(prefs){
 settings=prefs;
 const [module,data]=await Promise.all([fetch(root+'engine.wasm').then(r=>r.arrayBuffer()).then(buf=>WebAssembly.instantiate(buf,{screen:{sprite,terrain,shape,sound}})),fetch(root+'world.json').then(r=>r.json())]);
 engine=module.instance.exports;world=data;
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
  ...Array.from({length:8},(_,i)=>image(12+i,root+'art/portal'+i+'.webp')),
   ...stage.npc.map(({art},i)=>image(20+i,root+'art/'+art+'.png')),
    ...world.pets.map(petArt),image(25,'/assets/item_coin.png'),
   area===0&&image(37,root+'art/square.webp'),area===0&&image(38,root+'art/basin.webp'),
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
 const decor=id<=2||id===38;
 if(sketch&&decor)ink.drawImage(art[id],u,v,w,h,(x+engine.readStat(20)-heroX)/3,(y+engine.readStat(21)-heroY)/3,a/3,b/3);
 if(x>canvas.width||x+Math.abs(a)<0||y>canvas.height||y+b<0)return;
 if(decor&&x<heroX+14&&x+a>heroX-14&&y<heroY&&y+b>heroY-38)ctx.globalAlpha=.38;
 if(id===24){ctx.fillStyle='#321d31';ctx.fillRect(x-8,y-8,a+16,b+20);ctx.fillStyle='#db9b56';ctx.fillRect(x-6,y-6,a+12,b+12);ctx.fillStyle='#70432e';ctx.fillRect(x-3,y-3,a+6,b+6)}
 if(a<0){ctx.save();ctx.translate(x-a,0);ctx.scale(-1,1);ctx.drawImage(art[id],u,v,w,h,0,y,-a,b);ctx.restore()}
 else ctx.drawImage(art[id],u,v,w,h,x,y,a,b);
 if(id===38&&settings.motion){
  const t=engine.readStat(48);ctx.fillStyle='#d8ffff';
  for(let i=0;i<14;i++){
   const k=((t+i*13)%55)/55,dx=i%2?-1:1;
   ctx.fillRect(x+109+dx*(7+(36+i%4*12)*k),y+47+69*k*k-23*Math.sin(k*Math.PI)+i%3*4,2,4);
  }
 }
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
  return;
 }
 for(let k=index;k<index+n;k++){
  const x=k*24%ground.width,y=Math.floor(k*24/ground.width)*24;
  bg.drawImage(art[0],id%40*16,Math.floor(id/40)*16,16,16,x,y,24,24);
  if(layer===0&&(id===40||id===80))waveCells.push([x,y,id/40*16]);
 }
}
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
  case 10:ctx.globalAlpha=Math.min(1,c/10);text(b===4?`+${a} G`:(b===2?'−':'')+a,x,y-(b===4?25:0),['#fff9e4',gold,'#ff8086','#aaffff',gold][b],b===1?22:16);ctx.globalAlpha=1;break;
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
 }
}

export function levels(prefs){
 muted=prefs.mute;settings=prefs;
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
