import {init,prepare,paint,unlock,levels,audioFrame,sound} from './platform.js';
import {album,atlas,drawMap,flower,petPicture,petSkill} from './atlas.js';

const $=id=>document.getElementById(id),root=$('oath'),menu=$('opening'),overlay=$('overlay'),hud=$('hud'),touch=$('touch'),bar=$('hotkeys');
const SLOT='sertz_oath_cpp_1',BACK=SLOT+'.previous',PREF=SLOT+'.prefs';
const get=k=>{try{return JSON.parse(localStorage.getItem(k))}catch{return null}};
const prefs={music:48,fx:65,motion:!matchMedia('(prefers-reduced-motion: reduce)').matches,mute:false,...get(PREF)};
const actions=new Set(),held=new Set(),pointers=new Map();
let e,w,area=-1,screen='',active=false,loading=true,dirty=-1,lastHud='',tickAt=0,elapsed=0,timer,axis=[0,0],errorRetry,oldSave,selectedTab='모두';
const r=(key,i=0)=>e.readStat(key,i),scene=()=>w.stages[r(13)],cls=()=>w.classes[r(4)],boss=()=>w.bosses.find(b=>b.key===scene().bossKey);
const btn=(what,label,extras='')=>`<button data-action="${what}" ${extras}>${label}</button>`;
const money=v=>v.toLocaleString('ko-KR')+' G';
const count=mask=>mask.toString(2).replaceAll('0','').length;
const portraits={'연합 안내인':'union_guide','레지스터':'register','기사단 보급관':'union_guide','하루 · 회상':'haru','하루':'haru','라일락':'lilac','도사':'riel','리엘':'riel','벨리카':'vellica','루시':'lucy','카르텔':'cartel','라시온':'rasion','아리':'ari','페르온':'feron','스칼렛':'scarlet','리틀스타':'littlestar','제이드':'jade','디오':'dio','파비앙':'fabian','힘의 부호 파비앙':'fabian','해롤드':'harold','딘':'dean','베로니카':'veronica'};
const paintedFaces=new Set(['haru','lilac','riel','lucy','cartel','ari','feron','scarlet','littlestar','jade','kayen','rian','aden','elbert']);
const portrait=face=>paintedFaces.has(face)?`/assets/npcportrait/npc_${face}.png`:`/assets/cutscene-cast/portraits/${face}.png`;
const draftNames=['신념 · 공격력 +8%','자유 · 회피 대기 시간 감소','수호 · 체력 +25'];
const interaction=['조사','이동','이전','대화','조사','꽃 수집','책 읽기'];
const labels=['','다음 구역','이전 구역','대화','조사','기억의 꽃','스노리카의 책','전투'];
const patterns=['돌진','사념체 소환','그림자 분신','마법진','연속 사격','촉수 강타','먹물 범람','충격파','저주 지대','반격','점멸 참격','혈인','잠식','광선','공간 도약','장미의 핵','지진','보호막','분신 소환','결정 폭발','강타','밀어내기','빙결 고리'];
const reactions=['옆으로 회피','소환수 주의','분신 주의','마법진 밖으로','옆으로 회피','옆으로 회피','범위 밖으로','고리 안으로','범위 밖으로','반격 주의','거리 벌리기','거리 벌리기','범위 밖으로','옆으로 회피','거리 벌리기','범위 밖으로','범위 밖으로','방어 강화','분신 주의','범위 밖으로','거리 벌리기','고리 안으로','고리 안으로'];
const hints=['','의뢰 완료','먼저 이곳의 목표를 마쳐 주세요.','표시된 대상 가까이에서 조사해요.','저스트 회피 · 반격!','혈액 폭발','연쇄 뇌관','과부하','마나가 부족해요. 기본 공격으로 회복하세요.'];
const control=()=>matchMedia('(pointer:coarse)').matches||innerWidth<740;
function toast(text){clearTimeout(timer);$('toast').textContent=text;$('toast').hidden=false;timer=setTimeout(()=>$('toast').hidden=true,2000)}
function unpress(){held.clear();pointers.clear();actions.clear();axis=[0,0];$('knob')?.removeAttribute('style')}
function changePrefs(){
 levels(prefs);root.classList.toggle('still',!prefs.motion);
 const b=$('tools').firstElementChild;b.classList.toggle('mute',prefs.mute);b.title=prefs.mute?'소리 켜기':'소리 끄기';b.setAttribute('aria-label',b.title);
 try{localStorage.setItem(PREF,JSON.stringify(prefs))}catch{toast('이 브라우저에 설정을 저장할 수 없어요.')}
}
function select(b,scroll=false){
 if(!b||b.disabled)return;
 const scope=screen?overlay:menu;
 scope.querySelectorAll('.chosen').forEach(el=>el.classList.remove('chosen'));b.classList.add('chosen');
 if(screen==='class'&&b.dataset.action.startsWith('class:'))previewClass(b);
 if(scroll){b.focus({preventScroll:true});b.scrollIntoView({block:'nearest'})}
}
function panel(id,title,content,back='back',wide=false){
 screen=id;unpress();$('toast').hidden=true;overlay.hidden=false;overlay.className='';
 overlay.innerHTML=`<section role="dialog" aria-modal="true" aria-label="${title}" class="window ${wide?'wide':''}"><header><h2>${title}</h2>${back?btn(back,'×','aria-label="닫기"'):''}</header><div class="inside">${content}</div></section>`;
 select(overlay.querySelector('.inside button:enabled'));syncVisibility();
}
function syncVisibility(){
 const title=!active;menu.hidden=!title;$('night').hidden=!title&&!['ending','prologue','choice'].includes(screen);
 $('field').hidden=title||!$('night').hidden;hud.hidden=!active||!!screen;bar.hidden=hud.hidden||control();touch.hidden=hud.hidden||!control();
 $('tools').hidden=active||!!screen;menu.inert=!!screen;
}
function hide(){screen='';overlay.hidden=true;overlay.replaceChildren();unpress();syncVisibility()}
function fail(fn){errorRetry=fn;panel('error','불러오지 못했어요',`<p>그림이나 소리를 준비하지 못했어요. 연결을 확인하고 다시 시도해 주세요. 저장한 기록은 그대로예요.</p>${btn('retry','다시 시도')}`,null)}
function valid(record,apply=0){
 try{
  if(!record?.data)return false;
  const raw=Uint8Array.from(atob(record.data),c=>c.charCodeAt(0));
  if(raw.length!==e.bytes()&&raw.length!==e.legacyBytes()&&raw.length!==e.v2Bytes())return false;
  const dest=e.snapshot();new Uint8Array(e.memory.buffer,dest,raw.length).set(raw);
  return !!e.restore(apply,raw.length);
 }catch{return false}
}
const packed=ptr=>btoa(String.fromCharCode(...new Uint8Array(e.memory.buffer,ptr,e.bytes())));
function save(force=false){
 if(!active||loading||(r(14)&&!r(73)&&!r(74))||r(0)===7||(!force&&dirty===r(19)))return;
 const ptr=e.snapshot(),data=packed(ptr);
 const state={data,room:r(1),level:r(2),time:Date.now()};
 const prior=get(SLOT);
 try{
  if(prior?.data!==data){
   // Validation normalizes the old slot in scratch memory. A format upgrade alone must not rotate the backup.
   if(valid(prior)&&(prior.data.length===data.length||packed(ptr)!==data))localStorage.setItem(BACK,JSON.stringify(prior));
   localStorage.setItem(SLOT,JSON.stringify(state));
  }
  dirty=r(19);
 }catch{dirty=r(19);root.dataset.unsaved='true';return false}
 delete root.dataset.unsaved;
 return true;
}
function available(){
 oldSave=get('sertz_save_v2');
 const latest=get(SLOT),previous=get(BACK);
 const record=valid(latest)?latest:valid(previous)?previous:null;
 const summary=menu.querySelector('.save-note');
 if(summary)summary.textContent=record?`Lv.${Number(record.level)} · ${w.stages[record.room]?.name||'저장 지점'}`:'';
 const next=menu.querySelector('[data-action="continue"]');next.disabled=!(record||oldSave?.lv);select(record?next:menu.querySelector('nav button'));
}
function records(){
 const list=[SLOT,BACK].map((k,i)=>{
  const v=get(k);if(!valid(v))return '';
  return btn('load:'+i,`<b>${i?'직전 기록':'최근 기록'}</b>　Lv.${Number(v.level)} · ${w.stages[v.room]?.name||'저장 지점'}<small>${new Date(v.time).toLocaleString('ko-KR')}</small>`);
 }).join('');
 panel('records','이어하기',`${list}${oldSave?.lv?btn('import','기존 웹판 캐릭터 가져오기'):''}<p>이 브라우저에 저장된 기록이에요. 이전 기록을 열면 현재 기록은 백업돼요.</p>`);
}
function importOld(){
 const a=oldSave;
 e.inherit(a.lv,w.classes.findIndex(j=>j.key===(a.cls??a.startCls)),a.gold??120,a.potions?.hp??3,a.potions?.mp??3,w.intro.choices.findIndex(t=>t.id===a.storyChoices?.haruWho)+1);
 const accessories=Array.isArray(a.accessories)?a.accessories:[];
 const first=accessories.find(key=>w.equipment.some(g=>g.kind==='accessory'&&g.key===key));
 const equipped=[a.weapon,a.armor,first];
 const owned=new Set([...(Array.isArray(a.owned)?a.owned:[]),...accessories,...equipped]);
 for(const [i,item] of w.equipment.entries())if(owned.has(item.key))e.inheritItem(i,+equipped.includes(item.key));
 const pets=new Set([...(Array.isArray(a.pets)?a.pets:[]),a.pet]);
 e.inheritPets(w.pets.reduce((mask,p,k)=>pets.has(p.key)?mask|1<<k:mask,0),w.pets.findIndex(p=>p.key===a.pet)+1);
 start();
}
async function loadArea(){
 loading=true;unpress();hud.hidden=bar.hidden=touch.hidden=true;
 const wait=setTimeout(()=>panel('load','기억을 잇는 중','<p>풍경을 불러오고 있어요…</p>',null),280);
 try{await prepare(r(13))}catch{clearTimeout(wait);fail(loadArea);return}
 clearTimeout(wait);area=r(13);loading=false;paint();sync();
}
function start(){active=true;area=-1;dirty=-1;lastHud='';loadArea()}
function title(){if(save(true)===false)return;active=false;hide();available()}
function recall(text){
 return text.replaceAll('{haruWho}',w.intro.choices[r(5)-1]?.label??'내가 꿈꾸던 사람');
}
function prologue(){
 let line=w.intro.lines[r(10)];
 if(r(10)===5)line={speaker:'하루',text:['누군가를 죽이는 사람이요. 더는 무력하게 지켜보고 싶지 않아요.',line.text,'저도 누군가를 살리는 사람이 되고 싶어요. 라일락처럼요.'][r(5)-1]};
 dialogue(line,'prologue');
}
function dialogue(line,id='talk'){
 line={...line,text:recall(line.text)};
 screen=id;unpress();overlay.hidden=false;overlay.className='talking';
 const face=({'카이엔':'kayen','리안':'rian','아덴':'aden','엘버트':'elbert'})[line.speaker]||portraits[line.speaker]||scene().npc.find(n=>n.name===line.speaker)?.art||'storyteller';
 overlay.innerHTML=`<section class="speech" aria-label="대화" role="dialog"><button data-action="advance" class="line"><img alt="" width="132" height="132" src="${portrait(face)}"><span><b>${line.speaker}</b><span>${line.text}</span></span><i aria-hidden="true">▼</i></button>${btn('skip','건너뛰기 »','class="skip"')}</section>`;
 select(overlay.querySelector('.line'));syncVisibility();
}
function credits(ending=false){
 const lines=['내가 돌려줄 수 있었던 건, 펜던트만이 아니었다.','도망쳐도 괜찮아. 다시 걸어갈 수 있다면.','오늘은 나도 누군가를 살리는 사람이었다.'];
 panel(ending?'ending':'credits',ending?'기억의 서약 · 끝':'제작진',`<div class="credits"><h3>SERTZ</h3>${ending?`<p>“${lines[r(5)-1]||lines[2]}”</p><p>리안과 함께 그림 앞을 떠났다.<br>지도의 빈칸은 우리의 다음 기억을 기다린다.</p>${journey()}`:''}<p>기획 · 이야기 · 캐릭터<br><b>apple01234 / CERTZ</b></p>
  <p>음악　절벽 위의 별과 아홉 가지 변주<br>서체　Galmuri · 이민서<br>시작 화면 서체　나눔명조<br>지형　ArMM1998 · 전투 효과　PixelFX<br>차원문　varkalandar · CC BY 4.0</p>
  <a href="/oath/art/CREDITS.txt" target="_blank" rel="noopener">그림 출처</a> · <a href="/oath/art/pixelfx-LICENSE.txt" target="_blank" rel="noopener">효과 이용 조건</a><br>
  <a href="/oath/art/Galmuri-OFL.txt" target="_blank" rel="noopener">Galmuri 이용 조건</a> · <a href="/oath/art/NanumMyeongjo-OFL.txt" target="_blank" rel="noopener">나눔명조 이용 조건</a></div>${btn(ending?'advance':'back',ending?'네오시티로 돌아가기':'시작 화면으로')}`,null);
}
function relicDetail(a){return `<b>${a.name}</b><small>${a.rule}<br>${a.cost}</small>`}
function sync(){
 if(area!==r(13)){loadArea();return}
 save();const s=scene();
 switch(r(0)){
 case 0:hide();updateHud();break;
 case 1:prologue();break;
 case 2:panel('choice','절벽의 약속',`<p>${w.intro.prompt}</p>`+w.intro.choices.map((v,i)=>btn('answer:'+i,`${v.label}<small>${draftNames[i]}</small>`)).join(''),null);break;
 case 3:dialogue(s.before[r(10)]);break;
 case 4:{const a=s.villageNpcs[r(11)];dialogue({speaker:a.name,text:a.lines.map(l=>l.text).join(' ')});break;}
 case 5:dialogue(s.after[r(10)]);break;
 case 6:panel('draft','유물 선택',`<p>여정에 동행할 유물을 하나 골라요.</p>`+[0,1,2].map(k=>w.relics[r(25,k)]?btn('answer:'+k,relicDetail(w.relics[r(25,k)])):'').join('')+btn('skip','받지 않기'),null,true);break;
 case 7:if(r(14)){
  panel('dead','다시 도전할까요?',`<h3>${runName()}</h3><p>체력과 마나를 회복하고 이번 전투부터 다시 시작해요.</p>${btn('advance','재도전')}${btn('skip','모험으로 돌아가기')}`,null);break;
 }
 panel('dead','쓰러졌어요',`<p>${s.name}에서 체력과 마나를 회복하고 다시 도전해요.</p>${btn('advance','저장 지점에서 재도전')}${btn('town','마을로 귀환')}${btn('title','시작 화면으로')}`,null);break;
 case 8:credits(true);break;
 case 9:panel('book','천문대의 오래된 책',`<p>눈 덮인 왕국의 풍경이 책장 사이로 번져요. 마지막 장을 지나면 이곳으로 돌아와요.</p>${btn('advance','스노리카로 들어가기')}${btn('skip','책 덮기')}`,null);break;
 case 10:if(r(73)||r(74)){result();break}panel('victory','수련 완료',`<p>원정을 마쳤어요. 이야기 진행은 수련 전과 같아요.</p>${btn('advance','모험으로 돌아가기')}`,null);break;
  case 11:bloom();break;
 }
}
function settings(){
 panel('settings','환경 설정',`<div class="range">${[['music','배경 음악'],['fx','효과음']].map(([key,label])=>`<label>${label} <output>${prefs[key]}</output><input type="range" min="0" max="100" data-pref="${key}" value="${prefs[key]}"></label>`).join('')}</div>`+
 btn('sound',`소리　${prefs.mute?'꺼짐':'켜짐'}`)+btn('motion',`배경 움직임　${prefs.motion?'켜짐':'꺼짐'}`)+btn('full',document.fullscreenElement?'전체 화면 해제':'전체 화면')+btn('help','조작 안내')+(!active?`<a class="classic" href="/?classic=1">기존 웹판 열기 ↗</a>`:''));
}
const skillCosts=[0,14,22,40];
function journal(){
 const cl=cls();const desc=cl.skills.map((n,i)=>`<small>${actionKeys[i]}　${n}　·　${skillCosts[i]} MP</small>`).join('');
 const list=w.relics.filter((_,i)=>r(12)&(1<<i));
 const lines=[...scene().before,...(r(43)?scene().after:[])];
 panel('journal','하루의 기록',`<h3>Lv.${r(2)}　${cl.name} · ${cl.title}</h3>
  <p>${draftNames[r(5)-1]||''}<br>공격 ${r(29)}　방어 ${r(29,1)}　치명타 ${r(29,2)}%</p>${desc}
  <h3>유물　${list.length} / 12</h3>${list.map(a=>`<p>${relicDetail(a)}</p>`).join('')||'<p>수련을 마치거나 보스를 쓰러뜨리면 선택할 수 있어요.</p>'}
  <h3>${scene().name}</h3>${lines.map(l=>`<p>${l.speaker}　${recall(l.text)}</p>`).join('')}`);
}
const tiers=['일반','베테랑','마스터','초월자'];
// Small line icons keep the same weight on both the phone and keyboard menus.
const glyphs={
 weapon:'M21 3l-1 6-10 9-4-4L16 4z M4 12l8 8M7 17l-4 4',
 armor:'M8 3l-6 3 2 6 3-1-1 10h12l-1-10 3 1 2-6-6-3a4 4 0 0 1-8 0z M7 15h10',
 accessory:'M9 3h6l2 3-5 5-5-5z M8 8a7 7 0 1 0 8 0',
 map:'M2 5l7-3 6 3 7-3v17l-7 3-6-3-7 3z M9 2v17M15 5v17',
 bag:'M5 8h14l2 13H3z M8 8V6a4 4 0 0 1 8 0v2 M4 12h16M11 12v3h2v-3',
 journal:'M12 6Q8 3 2 4v15q6-1 10 2 4-3 10-2V4Q16 3 12 6v15M6 9h2M6 13h2',
 pets:'M7 20c-3 0-4-3-2-5l4-4q3-3 6 0l4 4c2 2 1 5-2 5l-5-1z M3 8v2M9 3v3M15 3v3M21 8v2',
 job:'M4 12l8-9 8 9h-5v8H9v-8z M4 18v3M20 18v3',
 train:'M2 3l5 1 13 15-2 2L4 8z M14 20l6-6 M15 8l3-4 4-1-1 5-4 4 M10 16l-5 5-2-2 5-5 M3 14l6 6',
 town:'M2 11l10-9 10 9M5 9v12h14V9M10 21v-7h4v7',
 rest:'M3 5v16M3 17h18v4M21 17v-4a3 3 0 0 0-3-3h-6v7M6 13h3v-3H6z',
 settings:'M4 6h4m4 0h8M4 12h10m4 0h2M4 18h4m4 0h8M8 4h4v4H8zM14 10h4v4h-4zM8 16h4v4H8z',
 challenge:'M12 2l3 6 6 2-5 5 1 7-5-3-5 3 1-7-5-5 6-2z',
 growth:'M3 9l5-6h8l5 6-9 13z M3 9h18M12 22L9 9l3-6 3 6-3 13',
 awards:'M6 3h12v6a6 6 0 0 1-12 0z M6 5H2q0 8 6 7M18 5h4q0 8-6 7M12 15v6M7 21h10',
};
const icon=name=>`<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="${glyphs[name]}"/></svg>`;
const elapsedTime=ticks=>`${Math.floor(ticks/3600)}:${String(Math.floor(ticks/60)%60).padStart(2,'0')}.${Math.floor(ticks%60/6)}`;
const runName=()=>r(73)?`무한의 탑 · ${r(73)}층`:r(74)?`보스 러시 · ${r(74)}/14`:w.trainingRegions[r(14)-1]?.name;
function journey(){
 let done=0;
 for(let i=0;i<w.stages.length;i++)if(r(32,i)&2)done++;
 return `<div class="journey"><span>의뢰 ${done}/${w.stages.length}</span><span>${flower} ${r(55)}</span><span>유물 ${count(r(12))}/12</span></div>`;
}
function pause(){
 const village=scene().isVillage;
 const links=[
  ['map','세계 지도'],['bag',village?'가방 · 상점':'가방'],
  ['journal','기억 일지'],['pets','동행 수첩'],
  ['job','전직'],r(14)?['awards','업적']:['train','수련 원정'],
  village?['rest','여관 휴식']:['town','마을 귀환'],['settings','환경 설정']
 ];
 panel('pause','모험 메뉴',`<div class="adventure">
  <div class="hero-card" style="--portrait:url('/oath/art/class-${cls().family}.webp')">
   <div><small>Lv.${r(2)}　${cls().name}</small><h3>하루</h3><b>${money(r(3))}</b></div>
   <div class="chapter"><b>${runName()||scene().name}</b>${journey()}</div>
  </div>
  <div class="commands">
   ${btn('play','계속하기','class="resume"')}
   ${r(14)?btn('train','원정 귀환'):btn('challenge',`${icon('challenge')}도전과 성장 <span>›</span>`,'class="to-challenge"')}
   ${links.map(([action,label])=>btn(action,icon(action)+label)).join('')}
   ${btn('help','조작 안내')}${btn('title','저장 후 나가기')}
  </div>
 </div>`,'back',true);
}
function challengeMenu(){
 const next=Math.min(100,r(67)+1);
 panel('challenge','도전과 성장',`<div class="trials">
  ${btn('tower:'+next,`<b>무한의 탑</b><small>최고 ${r(67)}층 / 100층</small><span>5층마다 보스 · 레벨과 골드 획득</span><strong>${next}층 도전　›</strong>`,'class="tower"')}
  ${btn('rush',`<b>보스 러시</b><small>최단 시간　${r(68)?elapsedTime(r(68)):'기록 없음'}</small><span>보스 14연전 · 전투 시간 측정</span><strong>연전 시작　›</strong>`,'class="rush"')}
 </div>
 <div class="trial-links">${btn('growth',icon('growth')+'강화 · 난이도')}${btn('awards',icon('awards')+`업적　${count(r(72))}/8`)}</div>
 <small>승리 보상은 자동 저장돼요. 귀환하면 본편을 이어가고 러시는 처음부터 시작해요.</small>`,'back',true);
}
function growth(focus){
 const enhance=(id,name,lv,max,cost,desc)=>btn('enhance:'+id,`<span><b>${name}　Lv.${lv}</b><small>${desc}</small></span><strong>${lv===max?'최고 단계':money(cost)}</strong>`,lv===max||cost>r(3)?'disabled':'');
 panel('growth','강화 · 난이도',`<div class="growth">
  <div class="folio"><b>보유 골드</b><span>${money(r(3))}</span></div>
  ${enhance('hexa','헥사 코어',r(70),30,r(80),'필살기 피해 +12%')}
  ${enhance('awaken','초월 각성',r(71),99,r(81),'체력 +10% · 공격 +8% · 치명타 +2%')}
  <h3>월드 난이도 · ${tiers[r(66)]}</h3>
  <div class="tabs">${tiers.map((name,i)=>btn('tier:'+i,name,`aria-pressed="${i===r(66)}"`)).join('')}</div>
  <small>적 체력 ${r(77)}% · 공격 ${r(78)}% · 골드 ${r(79)}%</small>
  <small>적이 없는 곳에서 난이도를 변경할 수 있어요.</small>
 </div>${btn('challenge','도전 목록으로')}`,'challenge');
 if(focus)select(overlay.querySelector(`[data-action="${focus}"]:enabled`)||overlay.querySelector('[aria-pressed=true]'),true);
}
function awards(){
 const goals=[['적 100명 처치',r(69),100],['적 500명 처치',r(69),500],
  ['탑 10층 돌파',r(67),10],['탑 50층 돌파',r(67),50],['탑 100층 돌파',r(67),100],
  ['보스 러시 완주',+!!r(68),1],['헥사 코어 10단계',r(70),10],['초월 각성 5단계',r(71),5]];
 panel('awards',`업적　${count(r(72))} / 8`,`<ul class="awards">${goals.map(([label,n,total],i)=>
  `<li>${label}${r(72)&1<<i?'<b>✓ 달성</b>':`<span>${n} / ${total}</span>`}</li>`).join('')}</ul>${r(14)?btn('pause','모험 메뉴로'):btn('challenge','도전 목록으로')}`,r(14)?'pause':'challenge');
}
function result(){
 const more=r(73)?r(73)<100:r(74)<14;
 panel('victory',more?'전투 승리':'도전 완수',`<div class="prize">
  ${icon('awards')}<h3>${runName()}</h3>
  <b>+${money(r(76))}</b>
  <p>${r(73)?`Lv.${r(2)} 하루 · 최고 ${r(67)}층`:`전투 시간　${elapsedTime(r(75))}`}</p>
 </div>${more?btn('advance',r(73)?`${r(73)+1}층으로`:'다음 보스에 도전'):''}${btn('skip','모험으로 돌아가기')}`,null);
}
function bloom(){
 const n=r(55),id=w.pets.findIndex((p,k)=>p.flowers===n&&!r(62,k+1))+1;
 const quote=['누군가 기억해 주는 한, 사라지는 건 아니야.','꽃잎 위에 맺힌 물방울 속에 우리가 지나온 길이 보였어.','작은 꽃 한 송이가 어두운 곳에서도 길을 밝히고 있어.'][area%3];
 const reward=`체력·마나 회복　+${money(r(59))}`;
 if(!id){dialogue({speaker:'하루',text:`${quote}　기억의 꽃 ${n} / ${w.stages.length}　${reward}`});return}
 const pet=w.pets[id-1];
 panel('bloom','새로운 동행',`<div class="bloom">${petPicture(pet)}<h3>${pet.name}</h3><p>${petSkill(pet)}</p><small>“${quote}”</small><small>${flower} 기억의 꽃 ${n} / ${w.stages.length}　·　${reward}</small></div>`+
   (id===r(54)?btn('advance','함께 모험하기'):btn('join:'+id,'함께 모험하기')+btn('advance','동행 수첩에서 나중에 선택')),null);
}
function petMenu(id=r(54)||1){
 panel('pets','동행 수첩',album(w,r,btn,id),'back',true);
 select(overlay.querySelector('.profile button')||overlay.querySelector('.pet-grid [aria-pressed=true]'),true);
}
let chart;
function mapMenu(filter=0,region=-1,local=false,focus=''){
 chart={filter,region,local};
 panel('map','세계 지도',atlas(w,r,btn,filter,region,local),'back',true);
 if(local)drawMap($('map-floor'),r,true);
 select(overlay.querySelector(focus?`[data-action="${focus}"]`:'.chart-actions button'),!!focus);
}
const gearSlots=['weapon','armor','accessory'];
const attributes=[['atk','공격'],['def','방어'],['hp','체력'],['crit','치명타']];
function gearDetails(item,worn){
 const spec=[],changes=[];
 for(const [key,label] of attributes){
  const unit=key==='crit'?'%':'';
  if(item[key])spec.push(label+' +'+item[key]+unit);
  const change=item[key]-(worn?.[key]||0);
  if(change)changes.push(`<em class="${change>0?'gain':'loss'}">${label} ${change>0?'+':''}${change}${unit}</em>`);
 }
 return `<small>Lv.${item.reqLevel} · ${spec.join(' · ')||'기본 장비'}</small>`+
  (changes.length?`<small class="compare">교체 시　${changes.join('　')}</small>`:'');
}
function bag(focus=''){
 const village=scene().isVillage;
 const pots=w.consumables.map((g,i)=>{
  const full=i<2?r(6)>=r(7):r(8)>=r(9);
  const stock=r(28,i);
  const use=btn('drink:'+i,'사용',stock&&!full?'':'disabled');
  const buy=village?btn('buy:'+(w.equipment.length+i),money(g.price),r(3)<g.price||stock>=999?'disabled':''):'';
  return `<div class="row"><img alt="" src="/assets/item_potion_${i<2?'hp':'mp'}.png"><span>${g.name} × ${stock}<small>${g.healHp||g.healMp} 회복</small></span>${use}${buy}</div>`;
 }).join('');
 const kinds={weapon:'무기',armor:'방어구',accessory:'장신구'};
 const items=w.equipment.map((g,i)=>{
  const owned=r(26,i);
  if((!village&&!owned)||(selectedTab!=='모두'&&selectedTab!==kinds[g.kind]))return '';
  const current=r(27,gearSlots.indexOf(g.kind)),wear=current===i;
  const locked=wear||g.reqLevel>r(2)||(!owned&&r(3)<g.price);
  const buy=btn('buy:'+i,wear?'장착 중':owned?'장착':money(g.price),locked?'disabled':'');
  return `<div class="row ${wear?'equipped':''}">${icon(g.kind)}<span>${g.name}${gearDetails(g,w.equipment[current])}</span>${buy}</div>`;
 }).join('');
 const tabs=['모두','물약',...Object.values(kinds)].map(t=>btn('tab:'+t,t,`aria-pressed="${t===selectedTab}"`)).join('');
 panel('bag',`${village?'가방 · 상점':'가방'}　${money(r(3))}`,`<div class="inventory">
  <small>HP ${r(6)}/${r(7)}　MP ${r(8)}/${r(9)}　${village?'구입 즉시 장착해요.':'마을에서 구입할 수 있어요.'}</small>
  <div class="tabs">${tabs}</div>${['모두','물약'].includes(selectedTab)?pots:''}${items||(!['모두','물약'].includes(selectedTab)?'<p>보유한 장비가 없어요.</p>':'')}
 </div>`, 'back',true);
 if(focus)select(overlay.querySelector(`[data-action="${focus}"]:enabled`)||overlay.querySelector('[aria-pressed=true]'));
}
function jobs(){
 const paths=w.classes.map((j,i)=>j.parent===cls().key?btn('learn:'+i,`${j.name}　Lv.${j.reqLevel}<small>${j.desc}<br>${j.skills[1]}</small>`,scene().isVillage&&j.reqLevel<=r(2)?'':'disabled'):'').join('');
 panel('jobs','전직',`<p>현재 Lv.${r(2)} · ${cls().name}</p><small>${!paths?'이 계열의 마지막 직업이에요.':scene().isVillage?'직업을 선택하면 이 계열로 성장해요.':'마을로 돌아가면 전직할 수 있어요.'}</small>${paths}`);
}
function help(){panel('help','조작 안내',`<p>방향키　이동<br>Space / Enter　대화 · 조사 · 출구<br>Z　기본 공격 · 연속 입력으로 3단 연격<br>X　회피 · 공격 직전 회피하면 반격 강화<br>A / S / D　직업 기술 3종<br>C / 집중　시퀀스 발동<br>Q / W　체력 · 마나 물약<br>Esc　모험 메뉴　 M　지도　 I　가방<br>P　동행 수첩</p><p>전투 중 조사할 대상이 없으면 조사 버튼이 집중으로 바뀌어요. 집중은 1.5초간 피해를 막고 12초간 피해량을 25%, 치명타 확률을 20%p 올려요. 다시 쓰려면 20초가 필요해요.</p><p>금빛 화살표는 다음 목표예요. 지도에서 꽃길 안내를 켜고 하늘색 점선을 따라가 보세요. 기억의 꽃을 조사하면 체력과 마나가 회복되고, 모은 꽃의 수에 따라 펫이 찾아와요.</p><p>쓰러진 적이 남긴 골드는 다가가면 주워요. 펫과 동행하면 자동으로 줍는 범위가 넓어져요. 대공립천문대의 분홍색 책에서 스노리카로 들어갈 수 있어요.</p>${btn('back','돌아가기')}`)}
function previewClass(button){
 if(button.getAttribute('aria-pressed')==='true')return;
 overlay.querySelector('.paths [aria-pressed=true]')?.setAttribute('aria-pressed','false');
 button.setAttribute('aria-pressed','true');
 const job=w.classes[Number(button.dataset.action.split(':')[1])];
 const skills=job.skills.map((name,i)=>`<li><img alt="" width="42" height="42" src="${skillIcon(job,i)}"><span>${name.split(' — ')[0]}<small>${i?`MP ${skillCosts[i]}`:'기본 공격'}</small></span></li>`).join('');
 overlay.querySelector('.path-info').innerHTML=`<p><b>${job.name} · ${job.title}</b> ${job.desc.split(' — ')[0]}</p><ul>${skills}</ul>`;
 overlay.querySelector('[data-action=embark]').textContent=`${job.name}${job.key==='warrior'||job.key==='ranger'||job.key==='mage'?'로':'으로'} 시작`;
}
function newGame(){
 const paths=w.classes.map((j,i)=>j.tier===1?btn('class:'+i,
  `<img alt="" width="98" height="121" src="/oath/art/class-${j.key}.webp"><b>${j.name}</b>`,'aria-pressed="false"'):'').join('');
 panel('class','첫 직업 선택',`<div class="paths" role="group" aria-label="직업">${paths}</div><div class="path-info" aria-live="polite"></div>${btn('embark','모험 시작')}`,'back',true);
 overlay.querySelector('.paths button').focus({preventScroll:true});
}
function confirmStart(){
 if(valid(get(SLOT))||valid(get(BACK)))panel('confirm','새 여정을 시작할까요?',`<p>최근 기록은 직전 기록으로 옮겨져요. 새 게임에서 저장을 계속하면 직전 기록도 바뀌어요.</p>${btn('back','취소')}${btn('newok','새 게임 시작')}`);
 else newGame();
}
function goBack(){
 if(!screen){if(active)pause();return;}
 if(screen==='growth'||screen==='awards'){if(r(14))pause();else challengeMenu();return}
 if(['talk','prologue'].includes(screen)){run('skip');return}
 if(screen==='book'){run('skip');return}
 if(['choice','draft','dead','ending','victory','error','load','bloom'].includes(screen))return;
 if(!active||screen==='pause')hide();else pause();
}
function playAction(k){if(!screen&&active&&!loading)actions.add(k)}
function potion(i){if(!e.drink(i)&&!e.drink(i+1))toast(r(28,i)+r(28,i+1)?'이미 가득 찼어요.':'물약이 없어요. 마을에서 구입하세요.');save()}
async function run(input){
 const [cmd,raw]=input.split(':'),i=Number(raw);
 if(cmd==='retry'){errorRetry();return}
 if(loading){toast('모험을 준비하고 있어요…');return}
 unlock();if(!['strike','advance','use'].includes(cmd))sound(0);
 switch(cmd){
 case 'new':confirmStart();break;
 case 'newok':newGame();break;
 case 'class':select(overlay.querySelector(`[data-action="class:${i}"]`));break;
 case 'embark':{
  const picked=overlay.querySelector('.paths [aria-pressed=true]');
  if(picked){e.begin(Number(picked.dataset.action.split(':')[1]));start()}
  break;
 }
 case 'continue':records();break;
 case 'load':if(valid(get(i?BACK:SLOT),1))start();else toast('기록을 읽을 수 없어요. 다른 기록을 선택해 주세요.');break;
  case 'import':panel('import','웹판 기록 가져오기',`<p>레벨, 직업, 골드, 호환 장비와 물약, 보유·동행 펫, 절벽에서의 선택을 복사해요. 장신구는 첫 번째만 착용하고 나머지는 가방에 넣어요. 이야기는 연합 거점에서 시작해요.</p><p>기존 웹판 기록은 그대로 두고, 현재 모험은 직전 기록으로 옮겨요.</p>${btn('continue','취소')}${btn('copy','가져와서 시작')}`);break;
 case 'copy':importOld();break;
 case 'settings':settings();break;
 case 'credits':credits();break;
 case 'back':goBack();break;
 case 'play':hide();break;
 case 'sound':prefs.mute=!prefs.mute;changePrefs();if(screen==='settings')settings();break;
 case 'motion':prefs.motion=!prefs.motion;changePrefs();settings();break;
 case 'full':try{if(document.fullscreenElement)await document.exitFullscreen();else await root.requestFullscreen();if(screen==='settings')settings()}catch{toast('이 창에서는 전체 화면을 사용할 수 없어요.')}break;
 case 'strike':playAction(i);break;
 case 'use':
  if(!r(17)&&r(22)===7){playAction(5);break}
  e.advance(0);sync();break;
 case 'advance':case 'answer':case 'skip':e.advance(cmd==='skip'?-1:cmd==='answer'?i:0);sync();break;
  case 'map':mapMenu(i||0);break;
  case 'filter':mapMenu(i,chart.region,chart.local,input);break;
  case 'region':mapMenu(chart.filter,chart.region===i?-1:i,false,i===-1?'view':input);break;
  case 'view':mapMenu(chart.filter,-1,!chart.local,'view');break;
  case 'pets':petMenu();break;
  case 'pet':petMenu(i);break;
  case 'join':e.advance(0);e.accompany(i);sync();break;
  case 'follow':if(e.accompany(i)){sync();toast(i?w.pets[i-1].name+' 동행 시작':'혼자 모험해요.')}break;
  case 'guide':e.trackFlower(!r(57));hide();updateHud();break;
 case 'pause':pause();break;
 case 'challenge':challengeMenu();break;
 case 'growth':growth();break;
 case 'awards':awards();break;
 case 'tier':
  if(e.setWorldTier(i)!==i){toast('먼저 이곳의 적을 모두 처치하세요.');break}
  save();growth(input);break;
 case 'enhance':{
  const lv=raw==='hexa'?e.upgradeHexa():e.transcendAwaken();
  if(lv>0){const ok=save();growth(input);if(ok)toast((raw==='hexa'?'헥사 코어':'초월 각성')+' Lv.'+lv)}
  break;
 }
 case 'tower':case 'rush':
  if(save(true)!==false&&(cmd==='tower'?e.enterTower(i):e.startBossRush()))sync();
  break;
 case 'help':help();break;
 case 'journal':journal();break;
  case 'warp':case 'flower':{
   if((cmd==='flower'&&i===r(1)&&!r(14))||e.travel(i)){
    if(cmd==='flower')e.trackFlower(1);
    sync();
   }
   break;}
 case 'town':{if(r(0)===7)e.advance(0);let town=r(1)>=110?16:r(1);while(town>0&&(!w.stages[town].isVillage||!r(32,town)))town--;if(e.travel(town))sync();break;}
 case 'job':jobs();break;
 case 'learn':if(e.learn(i)){save();toast(cls().name+' 전직 완료');jobs()}break;
 case 'rest':e.drink(4);save();hide();toast('체력과 마나가 회복됐어요.');break;
 case 'bag':selectedTab='모두';bag();break;
 case 'tab':selectedTab=raw;bag(input);break;
 case 'drink':case 'buy':{
  const top=overlay.querySelector('.inside').scrollTop;
  if(cmd==='buy'?e.shop(i):e.drink(i)){save();bag(input);overlay.querySelector('.inside').scrollTop=top;toast(cmd==='buy'?(i<w.equipment.length?'장비를 장착했어요.':'물약을 구입했어요.'):'물약을 사용했어요.')}else toast('지금은 사용할 수 없어요.');break;}
 case 'hp':potion(0);break;
 case 'mp':potion(2);break;
 case 'train':if(r(14)){e.travel(r(1));sync()}else panel('training','수련 원정',`<p>이야기 진행과 별도로 연습해요. 모험 메뉴에서 복귀할 수 있어요.</p>`+w.trainingRegions.map((a,k)=>btn('arena:'+k,`${a.name.replace('수련 원정 · ','')}　<small>권장 Lv.${a.recommendedLevel}</small>`)).join(''));break;
 case 'arena':if(save(true)!==false&&e.train(i))sync();break;
 case 'title':title();break;
 }
}
const iconMenu='<svg viewBox="0 0 20 20" width="22" height="22" fill="currentColor"><path d="M2 3h16v2H2zm0 6h16v2H2zm0 6h16v2H2z"/></svg>';
hud.innerHTML=`<div class="status">
 ${btn('journal',`<img alt="" width="72" height="72" src="${portrait('haru')}">`,'class="hero-face" aria-label="하루의 기록"')}
 <b id="name"></b><div class="life"><i></i><span></span></div><div class="mana"><i></i><span></span></div>
 ${btn('pets','','id="pet-info" aria-label="동행 수첩"')}</div>
 <div class="objective"><div class="area"><b id="place"></b><span id="quest"></span></div>
  <div class="boss" hidden><span></span><div><i></i></div></div>
 </div>
 <aside>${btn('map','<canvas id="mini" width="224" height="154"></canvas>','aria-label="세계 지도" title="세계 지도 (M)"')}${btn('pause',iconMenu,'aria-label="모험 메뉴" title="모험 메뉴 (Esc)"')}</aside>
 <div id="prompt" hidden></div>`;
const shortcuts=[['bag','가방','bag'],['job','전직','profession'],['journal','일지','quest'],['settings','설정','options']];
const actionNames=['공격','기술 1','기술 2','필살','회피'];
const actionKeys=['Z','A','S','D','X'];
bar.innerHTML=btn('use','<kbd>Space</kbd> 조사')+actionKeys.map((key,k)=>btn('strike:'+k,`<kbd>${key}</kbd><span></span>`)).join('')+
 btn('hp','<kbd>Q</kbd><span>HP</span>')+btn('mp','<kbd>W</kbd><span>MP</span>')+btn('pause','<kbd>Esc</kbd> 메뉴')+
 `<div class="shortcuts">${shortcuts.map(([key,name,icon])=>btn(key,`<img width="32" height="32" alt="" src="/assets/ui/ui_${icon}.webp">${name}`)).join('')}</div>`;
touch.innerHTML=`<div id="stick"><i id="knob"></i></div><div class="pads">${actionNames.map((v,i)=>btn('strike:'+i,v)).join('')}${btn('use','조사')}${btn('hp','HP')}${btn('mp','MP')}</div>`;
const pad=touch.lastElementChild;
function skillIcon(j,i){
 const icons=j.tier===1&&j.key!=='pirate'?[1,2,5,'5b']:[1,2,3,4];
 return i===4?'/assets/ui/union/art_speed.png':`/assets/skillicon/${j.key}_s${icons[i]}.webp`;
}
function skillArt(j){
 if(bar.dataset.job===j.key)return;
 bar.dataset.job=j.key;
 for(let i=0;i<5;i++){
  const image=skillIcon(j,i);
  const name=i===4?'회피':j.skills[i];
  for(const b of [bar.children[i+1],pad.children[i]]){
   b.style.setProperty('--art',`url(${image})`);
   b.title=`${name} (${actionKeys[i]})`;
   b.setAttribute('aria-label',actionNames[i]+' · '+name);
  }
  bar.children[i+1].lastElementChild.textContent='';
 }
}
function updateHud(){
 if(loading||screen||!active)return;
 const s=scene(),j=cls(),key=[area,r(2),r(4),r(6),r(8),r(15),r(17),r(18),r(22),r(33),r(35),!!r(36),r(43),r(46),r(42),r(47)>0,r(14),r(54),r(55),r(57),r(28),r(28,1),r(28,2),r(28,3)].join(':');
 const useSkill=!r(17)&&r(22)===7;
 const n=r(45);if(n)toast(n===1?`의뢰 완료　+${money(r(58))}　Lv.${r(2)}`:hints[n]);
 if(lastHud!==key){
   lastHud=key;skillArt(j);$('name').textContent=`Lv.${r(2)} 하루 · ${j.name}`;
   const pet=w.pets[r(54)-1],petInfo=$('pet-info');
   const petKey=r(54)+':'+r(55);
   if(petInfo.dataset.key!==petKey){
    petInfo.dataset.key=petKey;
    petInfo.innerHTML=`${pet?`<img alt="" width="25" height="23" src="${pet.image}">`:''}<span>${pet?pet.name:'동행 수첩'}</span>${flower} ${r(55)}`;
    petInfo.title=`동행 수첩 (P) · 기억의 꽃 ${r(55)}송이`;
    petInfo.setAttribute('aria-label',petInfo.title+(pet?' · '+pet.name:''));
   }
  for(const [css,k,tag] of [['life',6,'HP'],['mana',8,'MP']]){
   hud.querySelector(`.${css} i`).style.width=100*r(k)/r(k+1)+'%';hud.querySelector(`.${css} span`).textContent=`${tag} ${r(k)} / ${r(k+1)}`;
  }
  $('place').textContent=runName()||s.name;
  const left=count(r(15)),t=r(22),id=r(46);
  const q=r(14)?(r(33)?'공격 직전에 회피하세요':`적 처치 ${r(42)} / 6`):t===1?(area===109?'여정의 끝':area===115?'천문대로 돌아가기':'동쪽 출구로 이동'):t===3?`${s.npc[id].name} · 대화 ${left}/${s.count}`:t===4?`${s.target} · 조사 ${left}/${s.count}`:t===7&&s.action==='hunt'?`${s.target} ${left}/${s.count}`:s.bossKey?'공격을 피해 빈틈을 노리세요':s.title;
   $('quest').textContent=r(74)?'':r(57)?'기억의 꽃 · 하늘색 점선을 따라가세요':area===16?`${q} · 분홍색 책은 외전`:q;
  const near=r(17);$('prompt').hidden=!near;
  for(const button of [bar.firstElementChild,pad.children[5]]){
   button.classList.toggle('sequence',useSkill);
   button.title=useSkill?'집중 (C) · 12초간 피해 +25%, 치명타 +20%, 발동 시 1.5초 보호막':'조사 (Space)';
  }
  if(near)$('prompt').textContent=(control()?'':'Space  ·  ')+(near===1&&!r(16)?'먼저 목표를 완료하세요':near===3?'대화: '+s.npc[r(18)].name:labels[near]);
  for(const [id,i] of [['hp',0],['mp',2]]){
   const amount=r(28,i)+r(28,i+1);
   for(const tray of [bar,pad]){
    const button=tray.querySelector(`[data-action="${id}"]`);
    button.dataset.amount=amount;
    button.setAttribute('aria-label',`${i?'마나':'체력'} 물약 ${amount}개`);
   }
  }
  const bp=hud.querySelector('.boss');bp.hidden=!r(33);bp.classList.toggle('danger',!!r(36));
  if(r(33)){
   bp.querySelector('span').textContent=r(36)?`◆ ${patterns[r(35)]} · ${reactions[r(35)]}`:`${boss().name.split(/ · | — /)[0]} · ${r(63)}단계　${Math.ceil(100*r(33)/r(34))}%`;
   bp.querySelector('i').style.width=100*r(33)/r(34)+'%';
  }
 }
 const seconds=Math.ceil((r(82)||r(83))/60);
 const verb=r(17)===1&&!r(16)?'조사':interaction[r(17)]||'조사';
 const focus=seconds?((r(82)?'강화 ':'')+seconds+'초'):'집중';
 const command=useSkill?focus:verb;
 if(pad.children[5].textContent!==command){
  pad.children[5].textContent=command;
  bar.firstElementChild.innerHTML=`<kbd>${useSkill?'C':'Space'}</kbd> ${command}`;
 }
 if(r(74)){
  const time='전투 시간　'+elapsedTime(r(75));
  if($('quest').textContent!==time)$('quest').textContent=time;
 }
 for(let i=0;i<5;i++){
  const cd=Math.ceil(r(30,i)/6)/10,txt=cd?cd+'초':actionNames[i];
  const a=bar.children[i+1],b=pad.children[i];
  if(b.textContent!==txt||!a.lastElementChild.textContent){
   a.classList.toggle('cooling',!!cd);b.classList.toggle('cooling',!!cd);
   a.lastElementChild.textContent=cd||i===4?txt:j.skills[i].split(' · ')[0].split(' — ')[0];
   b.textContent=txt;
  }
 }
 drawMap($('mini'),r);
}
const attacks={KeyC:5,KeyZ:0,KeyA:1,KeyS:2,KeyD:3,KeyX:4,ShiftLeft:4};
document.addEventListener('keydown',ev=>{
 const k=ev.code;
 if(ev.ctrlKey||ev.altKey||ev.metaKey||ev.target.matches?.('input,a')&&k!=='Escape')return;
 if(!['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Space','Enter','Escape','KeyQ','KeyW','KeyM','KeyI','KeyP',...Object.keys(attacks)].includes(k))return;
 ev.preventDefault();
 if(loading){
  if(screen==='error'&&['Enter','Space','KeyZ'].includes(k)&&!ev.repeat)run('retry');
  else if(!active&&!screen&&!ev.repeat&&['Enter','Space','KeyZ'].includes(k)){
   menu.dataset.pending=ev.target.closest?.('nav button:enabled')?.dataset.action||menu.querySelector('nav .chosen')?.dataset.action||'new';
  }
  return;
 }
 unlock();
 if(screen||!active){
   if(ev.repeat)return;
   if((screen==='bag'&&k==='KeyI')||(screen==='pets'&&k==='KeyP')||(screen==='map'&&k==='KeyM')){hide();return}
  if(k==='Escape'||k==='KeyX'){goBack();return}
  const scope=screen?overlay:menu;
  const buttons=[...scope.querySelectorAll(screen?'button:enabled:not(header button)':'nav button:enabled')];
  const i=buttons.findIndex(v=>v.classList.contains('chosen'));
  if(screen==='class'&&(k==='ArrowUp'||k==='ArrowDown')){
   select(overlay.querySelector(k==='ArrowDown'?'[data-action=embark]':'.paths [aria-pressed=true]'),true);sound(0);
  }
  else if((screen==='pause'||(screen==='challenge'&&innerWidth>680))&&(k==='ArrowUp'||k==='ArrowDown')){
   select(buttons[(i+(k==='ArrowUp'?-2:2)+buttons.length)%buttons.length],true);sound(0)
  }
  else if(k.startsWith('Arrow')){const delta=k==='ArrowUp'||k==='ArrowLeft'?-1:1;select(buttons[(i+delta+buttons.length)%buttons.length],true);sound(0)}
  else if(['Space','Enter','KeyZ'].includes(k)){
   const b=ev.target.matches?.('button:focus-visible')?ev.target:buttons[Math.max(0,i)];
   if(screen==='class'&&b?.closest('.paths'))run('embark');else b?.click();
  }
 }else{
  held.add(k);if(ev.repeat)return;
  if(k in attacks){
   if(k!=='KeyC'||r(22)===7)playAction(attacks[k]);
  }else if(k==='Space'||k==='Enter')run('use');
  else if(k==='Escape')pause();
  else if(k==='KeyM')mapMenu();
  else if(k==='KeyP')petMenu();
  else if(k==='KeyI')run('bag');
  else if(k==='KeyQ'||k==='KeyW')potion(k==='KeyQ'?0:2);
 }
});
document.addEventListener('keyup',ev=>held.delete(ev.code));
root.addEventListener('click',ev=>{const b=ev.target.closest('button[data-action]:enabled');if(b)run(b.dataset.action)});
root.addEventListener('pointerover',ev=>{if(screen==='class')return;const b=ev.target.closest('nav button,.inside button');if(b&&!b.disabled&&ev.pointerType==='mouse'&&!b.classList.contains('chosen')){select(b);sound(0)}});
root.addEventListener('focusin',ev=>{const b=ev.target.closest('nav button,.inside button');if(b)select(b)});
root.addEventListener('input',ev=>{const t=ev.target;if(t.dataset.pref){t.previousElementSibling.textContent=t.value;prefs[t.dataset.pref]=Number(t.value);prefs.mute=false;changePrefs()}});
const stick=$('stick');
function steer(ev){if(!stick.hasPointerCapture(ev.pointerId))return;const a=stick.getBoundingClientRect(),x=(ev.clientX-a.left)/a.width*2-1,y=(ev.clientY-a.top)/a.height*2-1;axis=[x,y];$('knob').style.transform=`translate(${x*85}%,${y*85}%)`}
stick.onpointerdown=ev=>{stick.setPointerCapture(ev.pointerId);steer(ev)};stick.onpointermove=steer;stick.onlostpointercapture=()=>{axis=[0,0];$('knob').removeAttribute('style')};
root.addEventListener('pointerdown',ev=>{unlock();if(ev.target.closest('[data-action="strike:0"]'))pointers.set(ev.pointerId,0)});
for(const event of ['pointerup','pointercancel'])window.addEventListener(event,ev=>pointers.delete(ev.pointerId));
window.addEventListener('blur',unpress);
window.addEventListener('pagehide',()=>save(true));
document.addEventListener('visibilitychange',()=>{unpress();if(document.hidden){save(true);if(active&&!screen&&!loading)pause()}});
window.addEventListener('resize',syncVisibility);
function frame(now){
 const dt=Math.min(90,now-tickAt);tickAt=now;
 if(e&&!document.hidden)audioFrame(!active);
 if(active&&!loading&&!screen&&!document.hidden){
  elapsed+=dt;
  while(elapsed>=1000/60){
   elapsed-=1000/60;
   const x=+held.has('ArrowRight')-held.has('ArrowLeft')+axis[0],y=+held.has('ArrowDown')-held.has('ArrowUp')+axis[1];
   let bits=held.has('KeyZ')||pointers.size?1:0;for(const k of actions)bits|=1<<k;actions.clear();
   e.tick(x,y,bits);if(r(0)!==0){sync();break}
  }
  paint();if(!screen){updateHud();save()}
 }
 requestAnimationFrame(frame);
}
for(let i=0;i<44;i++){
 const el=document.createElement('i');el.style.cssText=`left:${(i*29%76)+28}%;top:${(i*17%91)-5}%;animation-delay:-${i*1.3}s;animation-duration:${5+i%8}s`;$('petals').appendChild(el);
}
async function boot(){
 if(screen==='error')hide();
 try{({engine:e,world:w}=await init(prefs));changePrefs();loading=false;hide();available()}
 catch{fail(boot);return}
 menu.onclick=null;
 menu.dataset.ready='true';
 const pending=menu.dataset.pending;
 delete menu.dataset.pending;
 if(pending)run(pending);
}
boot();requestAnimationFrame(frame);
