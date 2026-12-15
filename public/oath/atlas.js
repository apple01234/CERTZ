import {mapArtwork} from './platform.js';

export const flower='<i class="flower" aria-hidden="true"></i>';
export const petPicture=p=>`<div class="moon-view"><img width="96" height="96" src="${p.image}" alt="${p.name}" /></div>`;
export const petSkill=p=>`골드 +${p.bonus}%　·　${p.icon==='pet_atlas'?'구역 전체':'주변'} 골드 자동 줍기`;

export function album(w,r,btn,id){
 const pet=w.pets[id-1],n=r(55),current=r(54),owned=r(56,id),together=current===id;
 const count=w.pets.filter((_,i)=>r(56,i+1)).length;
 const slots=w.pets.map((p,i)=>{
  const k=i+1,label=k===current?'동행 중':r(56,k)?'합류':`꽃 ${p.flowers}송이`;
  return btn(`pet:${k}`,`<img alt="" width="44" height="34" src="${p.image}"><span>${label}</span>`,
   `aria-pressed="${k===id}" aria-label="${p.name} · ${label}" class="${r(56,k)?'met':'unknown'}"`);
 }).join('');
 const action=r(14)?'<small>원정에서 돌아오면 동행을 바꿀 수 있어요.</small>':owned?
  btn(`follow:${together?0:id}`,together?'혼자 걷기':'동행하기'):
  btn('map:1',n===0?'첫 꽃 찾기':'남은 꽃 찾기');
 return `<div class="spread album">
   <div class="profile">${petPicture(pet)}<h3>${pet.name}</h3><div>${petSkill(pet)}</div>
    <small>${together?'지금 하루와 함께 걷고 있어요.':r(62,id)?'기존 웹판에서 함께 온 펫이에요.':owned?'동행할 준비가 됐어요.':`기억의 꽃을 ${pet.flowers-n}송이 더 모으면 만나요.`}</small>${action}</div>
   <div class="collection"><div class="folio"><b>만난 펫　${count} / ${w.pets.length}</b><span>${flower} ${n} / ${w.stages.length}</span></div>
    <div class="pet-grid">${slots}${btn('map:1',`${flower}<span>꽃 찾기</span>`,'class="to-map"')}</div>
   </div></div>`;
}

// Pins group the story in travel order. The C++ visit bits still decide where the player may go.
const regions=[
 ['연합 거점',0,54,90],['라일락 월드',1,21,86],['에벤트',15,63,17],['연합 전선',28,57,55],
 ['어둠의 성채',43,84,35],['스타게이트',69,16,41],['프라이즈 프리즈마',80,20,65],
 ['리버스 사이버',90,74,80],['네오시티',100,34,15],['스노리카',110,83,66],
];
const regionFor=i=>regions.findLastIndex(([,first])=>i>=first);
export function atlas(w,r,btn,filter,region=-1,local=false){
 const stage=w.stages[r(13)],training=r(14),here=r(1),visited=[],missing=[],unfinished=[];
 const known=new Set();
 for(let i=w.stages.length-1;i>=0;i--){
  const flags=r(32,i);if(!flags)continue;
  const id=regionFor(i);known.add(id);
  if(region!==-1&&region!==id)continue;
  visited.push(i);if(!(flags&4))missing.push(i);if(!(flags&2))unfinished.push(i);
 }
 const groups=[visited,missing,unfinished],labels=['방문','남은 꽃','미완료'];
 const tabs=labels.map((name,i)=>btn('filter:'+i,`${name} ${groups[i].length}`,`aria-pressed="${filter===i}"`)).join('');
 const entries=groups[filter].map(i=>{
  const flags=r(32,i),s=w.stages[i],current=here===i&&!training;
  const target=filter===1?'flower:':'warp:';
  const status=current?'현재 위치':s.region==='snorika'?'외전':s.chapterNumber?`${s.chapterNumber}장`:s.isVillage?'마을':'행성';
  return btn(target+i,`<span>${status}</span><strong>${s.name}</strong>${flags&4?flower:''}<em>${flags&2?'✓':'◇'}</em>`,
   `aria-label="${s.name} · ${status} · ${flags&2?'완료':'미완료'} · 꽃 ${flags&4?'수집':'미수집'}"`);
 }).join('');
 const pins=regions.map(([name,,x,y],i)=>{
  const hereNow=regionFor(here)===i;
  return btn('region:'+i,name,`style="left:${x}%;top:${y}%" class="pin ${known.has(i)?'known':''}" aria-pressed="${region===i}" aria-current="${hereNow?'location':'false'}" aria-label="${name} · ${hereNow?'현재 위치':known.has(i)?'방문':'미방문'}"`);
 }).join('');
 const guide=training?'<small>구역을 고르면 원정을 마치고 이동해요.</small>':r(32,here)&4?
  btn('pets','이곳의 꽃 수집 완료 · 동행 수첩'):
  btn('guide',r(57)?'꽃길 안내 끄기':'꽃길 안내 켜기');
 const hint=filter===1?'구역을 고르면 꽃길 안내가 켜져요.':'가 본 곳을 고르면 입구로 바로 이동해요.';
 const empty=!visited.length?(region===9?'대공립천문대에서 분홍색 책을 조사해 보세요.':'이야기를 따라 이 지역에 도착하면 이동할 수 있어요.'):filter===1?'방문한 곳의 꽃을 모두 찾았어요.':'방문한 곳의 의뢰를 모두 마쳤어요.';
 const floor=`<canvas id="map-floor" width="688" height="352" aria-label="현재 구역의 이동 경로와 목표"></canvas>
    <small class="legend"><span>● 하루</span><span>◆ 목표</span>${training?'':`<span>■ 출구</span><span>${flower} 기억의 꽃</span>`}</small>`;
 return `<div class="spread atlas">
   <div class="local-map"><div class="folio"><b>${training?'수련 원정':stage.name}</b><span>${flower} ${r(55)} / ${w.stages.length}</span></div>
    ${local?floor:`<div class="realms" role="group" aria-label="지역별 구역 찾기">${pins}</div>`}
    <div class="chart-actions">${btn('view',local?'세계 전도':'현재 구역')}${guide}</div>
   </div><div class="destinations"><div class="folio"><b>${region===-1?'모든 지역':regions[region][0]}</b>${region!==-1?btn('region:-1','전체 보기'):'<small>지도에서 지역을 골라 보세요.</small>'}</div>
    <div class="tabs">${tabs}</div><div class="travel-list">${entries||`<p>${empty}</p>`}</div>
    <small>${visited.length?hint:''}</small><small>의뢰 완료 ${visited.length-unfinished.length} / ${visited.length}　 ✓ 완료　◇ 미완료</small></div></div>`;
}

// The large map and HUD share the engine's walkable cells and shortest path, not a second routing graph.
export function drawMap(canvas,r,large=false){
 const c=canvas.getContext('2d'),cols=r(37),rows=r(38),w=canvas.width,h=canvas.height;
 const unit=Math.floor(Math.min((w-4)/cols,(h-4)/rows));
 c.clearRect(0,0,w,h);c.save();c.imageSmoothingEnabled=false;
 c.translate(Math.floor((w-cols*unit)/2),Math.floor((h-rows*unit)/2));
 c.drawImage(mapArtwork,0,0,cols*unit,rows*unit);
 const xy=i=>[i%cols+.5,Math.floor(i/cols)+.5];
 for(let i=0;i<cols*rows;i++){
  const floor=r(39,i);if(!large&&floor)continue;
  c.fillStyle=large?(floor?'#14193a48':'#0d10328a'):'#0b164573';
  c.fillRect(i%cols*unit,Math.floor(i/cols)*unit,unit,unit);
 }
 function dot(x,y,color,radius=8,kind=''){
  const size=large?radius:kind==='hero'?6:5,px=Math.round(x*unit),py=Math.round(y*unit);
  if(large&&kind){
   c.save();c.setLineDash([]);c.translate(px,py);c.lineWidth=4;c.strokeStyle='#09182b';c.fillStyle=color;c.beginPath();
   if(kind==='hero')c.arc(0,0,size,0,Math.PI*2);
   else if(kind==='flower'){
    for(let i=0;i<8;i++){const angle=Math.PI*i/4,len=i%2?6:17;c.lineTo(Math.cos(angle)*len,Math.sin(angle)*len)}
   }else{c.rotate(Math.PI/4);c.rect(-size,-size,2*size,2*size)}
   c.closePath();c.stroke();c.fill();c.restore();return;
  }
  c.fillStyle='#101633';c.fillRect(px-size-1,py-size-1,2*size+2,2*size+2);
  c.fillStyle=color;c.fillRect(px-size,py-size,2*size,2*size);
 }
 if(!r(14)){
  if(!(r(32,r(13))&4)){
   const cell=r(40);
   if(large||r(57)){
    c.beginPath();let i=cell;
    for(let j=0;j<cols*rows;j++){
     const [x,y]=xy(i);c.lineTo(x*unit,y*unit);
     const next=r(60,i);if(next===i||next<0)break;i=next;
    }
    c.strokeStyle='#85f7ff';c.lineWidth=large?5:2;if(large)c.setLineDash([7,5]);c.stroke();
   }
   dot(...xy(cell),'#7de4ff',10,'flower');
  }
  if(r(13)===16)dot(...xy(r(41,3)),'#ff99ed');
  dot(...xy(r(50)),'#a8ffbd');
  for(let i=0;i<8;i++){const pos=r(61,i);if(pos)dot(pos%2048/96,Math.floor(pos/2048)/96,'#fbad43',6)}
 }
 if(r(22))dot(r(23)/96,r(24)/96,r(22)===7?'#ff747c':'#ffdf7e',8,'goal');
 dot(r(20)/96,r(21)/96,'#fff',9,'hero');c.restore();
}
