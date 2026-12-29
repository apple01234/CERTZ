// Foes use the same telegraph geometry for collision and rendering.
enum Pattern {Charge,Summon,Shadows,Zones,Volley,Tentacle,Ink,Ring,Curse,Counter,Blink,Blood,Corrupt,Beam,Portal,Rose,Quake,Shield,Clones,Burst,Slam,Push,Frost};
int phase(const Foe& a){return a.hp*3>a.full*2?0:a.hp*3>a.full?1:2;}
void popup(Vec p,int value,int style,int line=0){f.hits[f.dmgIndex++%96]={p,46+line*3,value,style,line};}
// Each quest enemy drops once. The packed floor position survives travel and reload.
Vec coinPoint(int pos){return {float(pos%2048),float(pos/2048)};}
void pickup(){
 if(f.training)return;
 int range=!s.pet?54:pets[s.pet-1].magnet?4096:220;
 float rangeSq=float(range)*float(range);
 int amount=0;
 for(int& pos:s.loot[s.room])if(pos&&(coinPoint(pos)-f.p).lenSq()<=rangeSq){
  pos=0;amount+=reward((map().level+18)*(bossId()>=0?5:1));
 }
 if(amount){earn(amount);popup(f.p,amount,4);markDirty();}
}
void damageMulti(Foe& a,int amount,int lines,int style=0){
 if(a.hp<=0)return;
 if(tuning.damagePct!=100)amount=max(1,pct(amount,tuning.damagePct));
 if(relic(5))amount=pct(amount,155);
 if(relic(6))amount=pct(amount,125);
 if(relic(9))amount=pct(amount,135);
 if(a.shield>0)amount=max(1,amount/3);
 a.hp=max(0,a.hp-amount);a.flash=8;
 lines=clamp(lines,1,18);
 int rem=amount;
 for(int li=0;li<lines;++li){
  int part=(li==lines-1)?max(1,rem):max(1,amount/lines+(randomInt(5)-2)*max(1,amount/(lines*16)));
  if(li<lines-1){part=min(part,max(1,rem-(lines-1-li)));rem-=part;}
  Vec jitter={float((li%2?1:-1)*(li*2)),0.f};
  popup(a.p+jitter,part,style,li);
 }
 if(a.type!=3&&a.hp>0){
  Vec kb=(a.p-f.p).unit()*(style>=3?6.2f:style==1?4.0f:2.6f);
  a.vel=a.vel+kb;
  if(a.vel.lenSq()>81.f)a.vel=a.vel.unit()*9.f;
 }
 if(style==1)addShake(2.0f);
 else if(style==3)addShake(4.8f);
 if(a.hp){
  if(a.type==3){
   int nextPhase=phase(a);
   if(nextPhase>a.bossPhase){a.bossPhase=nextPhase;a.shield=max(a.shield,35);addShake(6.5f);sound(5);}
  }
  return;
 }
 if(a.type==3)addShake(8.5f);
 if(!f.training||challenge()){
  eg.totalKills=min(1000000000,eg.totalKills+1);syncAchievements();
 }
 if(f.training){if(a.type==3||(bossId()<0&&++f.kills>=6))complete();return;}
 if(a.type==3||map().goal==Hunt)s.loot[s.room][&a-f.mobs]=int(a.p.x)+2048*int(a.p.y);
 if(a.type==3){for(auto& other:f.mobs)other.hp=0;flag().mask=1;complete();}
 else if(map().goal==Hunt){
  flag().mask|=1<<(&a-f.mobs);if(countBits(flag().mask)>=map().need)complete();
  markDirty();
 }
}
void damage(Foe& a,int amount,int style=0){damageMulti(a,amount,1,style);}
void suffer(int hit,Vec origin,int pattern){
 if(f.perfect>0){
  f.perfect=0;f.counter=95;if(relic(2))f.shield=180;
  f.slow=16;addShake(3.2f);notice=4;sound(4);return;
 }
 if(f.iframes||f.shield)return;
 int taken=pct(hit,100+15*relic(1)+20*relic(2)+25*relic(5)+18*relic(7)+20*relic(9));
 taken=max(3,taken*100/(100+stat(1)*2));
 s.hp=max(0,s.hp-taken);f.hurt=14;f.iframes=36;
 addShake(pattern==Quake||pattern==Slam||pattern==Charge?6.5f:4.5f);
 if(pattern==Frost||pattern==Curse||pattern==Ink)f.freeze=105;
 if(pattern==Blood||pattern==Corrupt)s.mp=max(0,s.mp-20);
 if(pattern==Push||pattern==Charge||pattern==Quake)for(int i=0;i<8;i++)move(f.p,(f.p-origin).unit()*9);
 sound(2);popup(f.p,taken,2);
 if(s.hp==0){show(Defeat);sound(7);}
}
bool lane(int p){return p==Charge||p==Beam||p==Tentacle||p==Volley;}
bool ring(int p){return p==Ring||p==Push||p==Frost;}
int radius(int p){return p==Slam?55:p==Corrupt||p==Quake||p==Ink?120:p==Blink?82:72;}
int laneWidth(int p){return p==Beam?32:p==Volley?20:p==Tentacle?50:39;}
Vec laneEnd(const Foe& a){
 Vec v=a.target-a.p;
 return a.p+(v.lenSq()<1.f?Vec{1,0}:v.unit())*(a.pattern==Charge?245:a.pattern==Tentacle?300:540);
}
int fields(int p){return (p==Zones||p==Shadows||p==Burst||p==Rose)?3:1;}
Vec centerOf(const Foe& a,int i){
 if(i==0)return a.target;
 int sign=i==1?-1:1;
 return a.target+((a.turn%2)?Vec{0,float(105*sign)}:Vec{float(105*sign),0});
}
void strike(Foe& a){
 int p=a.pattern;bool contact=false;
 if(p==Quake||p==Slam||p==Ring||p==Push)addShake(a.type==3?4.5f:2.0f);
 if(p==Volley)spawnBolt(a.p+Vec{0,-20},laneEnd(a)+Vec{0,-20},14,0);
 if(lane(p)){
  Vec v=laneEnd(a)-a.p,dir=v.unit(),u=f.p-a.p;float depth=u.dot(dir);
  contact=depth>-8&&depth<=v.len()+8&&absInt(u.x*dir.y-u.y*dir.x)<laneWidth(p)+6;
  if(p==Charge)for(int i=0;i<21;i++)move(a.p,dir*10);
 }else if(p==Shield){a.shield=110;}
 else if(p==Summon||p==Clones){
  for(int i=1;i<4;i++)if(!f.mobs[i].hp){spawn(i,p==Clones?2:0,f.extras[i]);break;}
 }else if(ring(p)){
  float d2=(a.p-f.p).lenSq();contact=d2<182.f*182.f&&d2>69.f*69.f;
 }else{
  float r=radius(p)+6.f,r2=r*r;
  for(int i=0;i<fields(p);i++)contact|=(centerOf(a,i)-f.p).lenSq()<=r2;
  if((p==Blink||p==Portal)&&safe(a.target))a.p=a.target;
  if(p==Counter)a.shield=70;
 }
 if(contact){
  int atk=a.type==3?(bosses[bossId()].atk/2+2*s.level):12+s.level;
  if(eg.worldTier>0)atk=pct(atk,tierAtkPct());
  if(eg.towerFloor>0)atk=pct(atk,100+eg.towerFloor*6);
  suffer(atk,a.p,p);
  if(p==Blood)a.hp=min(a.full,a.hp+a.full/18);
 }
 a.wait=a.type==3?53-10*phase(a):66+a.type*7;
}
void updateEnemy(Foe& a){
 decay(a.flash);decay(a.shield);decay(a.stun);decay(a.mark);decay(a.shock);decay(a.frost);decay(a.burn);decay(a.poison);decay(a.bleed);
 if(a.vel.lenSq()>.04f){move(a.p,a.vel);a.vel=a.vel*.76f;}else a.vel={};
 if((a.bleed||a.burn||a.poison)&&f.frame%36==0)damage(a,stat(0)*(int(a.bleed>0)+int(a.burn>0)+int(a.poison>0))/4+1,1);
 if(!a.hp||a.stun)return;
 if(a.wind){if(--a.wind==0)strike(a);return;}
 decay(a.wait);
 float d2=(a.p-f.p).lenSq();bool boss=a.type==3;
 if(!boss&&d2>250000.f)return;
 // Soft separation keeps packs readable instead of stacking on a single pixel.
 if(!boss){
  Vec sep{};
  for(const auto& other:f.mobs){
   if(&other==&a||!other.hp)continue;
   Vec diff=a.p-other.p;float s2=diff.lenSq();
   if(s2<1296.f){
    if(s2<.01f)sep=sep+Vec{&a>&other?1.f:-1.f,.5f};
    else{float inv=1.f/__builtin_sqrtf(s2);sep=sep+diff*(inv*(36.f-s2*inv)/36.f);}
   }
  }
  if(sep.lenSq()>.01f)move(a.p,sep.unit()*1.15f);
 }
 bool visible=lineClear(a.p,f.p);
 float stopRange=boss?165.f:a.type==1?185.f:42.f;
 if(!visible||d2>stopRange*stopRange){
  Vec dest=f.p;
  if(!visible){int k=cell(a.p);dest=center(towards(k));if(!lineClear(a.p,dest))dest=center(k);}
  float speed=(boss?bosses[bossId()].speed+30:84+a.type*14)/60.f;
  move(a.p,(dest-a.p).unit()*(speed*(a.frost?.5f:1.f)));
 }else if(a.type==1&&d2<6084.f&&a.wait>12){
  // Ranged mobs step back slightly while waiting for their next volley.
  move(a.p,(a.p-f.p).unit()*(a.frost?.55f:1.1f));
 }else if(!a.wait){
  int p=a.type==1?Volley:a.type==2?Charge:Slam;
  if(boss){
   auto& b=bosses[bossId()];auto& z=phase(a)==0?b.a:phase(a)==1?b.b:b.c;
   p=z.pattern[a.turn%z.n];
  }
  a.turn++;a.pattern=p;a.wind=boss?47-phase(a)*5:38;
  a.target=ring(p)||p==Shield||p==Summon||p==Clones?a.p:f.p;
 }
}
int branch(){int i=s.job;while(jobs[i].tier>2)i=jobs[i].parent;return i;}
bool ranged(){return job().family==1||job().family==2||job().family==4;}
int rangeOf(int k){return k==0?(ranged()?295:98):k==1?(ranged()?345:172):k==2?211:370;}
int mana(int k){constexpr int costs[]={0,14,22,40};return costs[k];}
int delay(int k){constexpr int base[]={0,85,168,365};return pct(base[k],job().cd);}
void swing(int k){
 int family=job().family,b=branch();int range=rangeOf(k);float rangeSq=float(range)*float(range);
 bool connected=false;
 for(auto& a:f.mobs)if(a.hp>0&&(a.p-f.p).lenSq()<=rangeSq&&lineClear(f.p,a.p)){
  bool critical=randomInt(100)<(stat(2)+(f.seqBuff?20:0));
  int amount=pct(stat(0),k==0?(f.combo==3?182:92+f.combo*11):pct(k==1?226:k==2?304:505,job().skill));
  if(k&&relic(6))amount=pct(amount,140);
  if(f.counter){amount=pct(amount,155);if(relic(10))amount=pct(amount,135);}
  if(critical)amount=pct(amount,150+45*relic(5)+60*relic(8));
  if(f.seqBuff)amount=pct(amount,125);
  if(a.type==3)amount=pct(amount,100+job().boss);
  if(k==0){
   if(relic(1)||family==0)a.bleed=152;
   if(f.combo==3&&(relic(4)||relic(11)||family==2))a.frost=180;
   if(family==3)a.poison=160;
   if(ranged())a.mark=160;
  }
  if(k==1){
   a.mark=190;
   if(family==0||b==29)a.burn=135;
   if(family==1||family==2||b==30)a.shock=150;
   if(family==3)a.poison=240;
   if(b==4||b==10||b==29)amount=pct(amount,133);
   if(b==7||b==8||b==11)a.frost=140;
  }
  if(k==2){a.shock=150;if(family==0||family==4)a.stun=36;if(b==9)a.stun=90;}
  if(k==3){a.mark=190;a.stun=45;if(family==2||family==4)a.frost=130;else a.bleed=170;}
  if(relic(8)&&a.mark)amount=pct(amount,130);
  int reaction=a.frost&&a.shock?3:a.shock&&a.mark?2:(a.bleed&&a.mark)?1:0;
  if(reaction){
   int burst=pct(stat(0),145);
   constexpr int bonus[]={30,0,25,0,25,0,0,40,0,45,0,50};
   for(int i=0;i<12;i++)if(relic(i)&&bonus[i])burst=pct(burst,100+bonus[i]);
   amount+=burst;notice=4+reaction;
   if(reaction==1){if(!relic(0))a.bleed=0;}
   else{
    int chain=1+2*relic(3)+3*relic(7);
    for(auto& other:f.mobs)if(chain && &other!=&a && other.hp&&(other.p-a.p).lenSq()<55225.f){damage(other,burst/2,3);--chain;}
    if(reaction==3){a.stun=62;a.frost=0;}
    a.shock=0;
   }
   a.mark=0;
  }
  if(ranged()||k>=1)spawnBolt(f.p+Vec{0,-24},a.p+Vec{0,-22},k?9:7,family);
  if(k==3&&eg.hexaLv>1)amount=pct(amount,100+(eg.hexaLv-1)*12);
  int hitLines=k==3?min(18,12+(eg.hexaLv/5)):k==2?6:k==1?4:(f.combo==3?3:2);
  damageMulti(a,amount,hitLines,(reaction||k==3)?3:critical?1:0);connected=true;
 }
 if(connected){
  f.counter=0;f.stop=k?4:2;
  if(k)addShake(k==3?5.5f:2.8f);
  if(!k)s.mp=min(maxMP(),s.mp+5);
  sound(k?5:1);
 }
}
void perform(int k){
 if(k==5){
  if(!f.seqCd){f.seqBuff=720;f.seqCd=1200;f.shield=max(f.shield,90);addShake(3.2f);sound(4);}
  return;
 }
 if(k==4){
  f.dash=11;f.cd[4]=max(1,pct(s.choice==2?41:51,tuning.cooldownPct));f.iframes=22;f.perfect=9+4*relic(2)+5*relic(10);f.attack=f.hit=0;
  f.motion=f.face;sound(4);return;
 }
 if(s.mp<mana(k)){notice=8;return;}
 if(f.aim.kind==Enemy&&(f.aim.p-f.p).lenSq()<float((rangeOf(k)+70)*(rangeOf(k)+70)))f.face=(f.aim.p-f.p).unit();
 s.mp-=mana(k);f.cd[k]=max(1,pct(delay(k),tuning.cooldownPct));f.action=k;
 if(!k){f.combo=f.comboTime?f.combo%3+1:1;f.comboTime=45;}
 f.attack=k?22:pct(f.combo==3?23:16,100-18*relic(1)+8*relic(4)-15*relic(6));
 f.hit=k?7:4;
 if(k==1&&(branch()==5||branch()==9))s.hp=min(maxHP(),s.hp+maxHP()/4);
 if(k==2){f.iframes=14;for(int i=0;i<8;i++)move(f.p,f.face*11);}
 if(k==3){
  if(branch()==5)f.shield=165;
  f.originTimer=96;f.originFamily=job().family;f.originCenter=f.p;f.hitFlash=14;
  addShake(7.5f);
  static constexpr float rdx[6]={1.f,.5f,-.5f,-1.f,-.5f,.5f};
  static constexpr float rdy[6]={0.f,.86f,.86f,0.f,-.86f,-.86f};
  for(int ri=0;ri<6;++ri)spawnBolt(f.p+Vec{0,-22},f.p+Vec{rdx[ri]*220.f,rdy[ri]*220.f-22.f},12,job().family);
 }
 if(k)sound(5);
}
// At a right-angle turn the centre can enter before the edge of the foot clears the wall.
// Nudge only ordinary walking along an open lane, never a dodge, hit or forced movement.
void walkHero(Vec step){
 Vec old=f.p;
 move(f.p,step);
 if(f.p.x!=old.x||f.p.y!=old.y)return;
 Vec mid=center(cell(old));
 if(step.x==0&&floorAt(old+Vec{0,step.y+(step.y>0?6.f:-6.f)}))
  move(f.p,{mid.x>old.x?3.f:-3.f,0});
 if(step.y==0&&floorAt(old+Vec{step.x+(step.x>0?8.f:-8.f),0}))
  move(f.p,{0,mid.y>old.y?3.f:-3.f});
}
API(tick) void tick(float x,float y,int keys){
 ++clockTick;if(s.mode!=Play)return;
 // A held normal attack must not overwrite a queued skill or dodge on the next tick.
 if((keys&1)&&f.buffer<200)f.buffer=110;
 for(int k=1;k<5;k++)if(keys&(1<<k))f.buffer=(k+1)*100+10;
 if((keys&32)&&!f.seqCd)perform(5);
 if(f.stop){--f.stop;return;}
 f.frame++;
 if(eg.bossRushIdx>=0)++eg.bossRushTicks;
 for(auto& a:f.hits)decay(a.age);
 for(auto& b:f.bolts)if(b.age>0){b.p=b.p+b.v;--b.age;}
 for(auto& g:f.ghosts)decay(g.age);
 decay(f.comboTime);decay(f.attack);decay(f.iframes);decay(f.perfect);decay(f.hurt);decay(f.counter);decay(f.shield);decay(f.slow);decay(f.freeze);decay(f.seqBuff);decay(f.seqCd);decay(f.originTimer);decay(f.hitFlash);
 for(int& cd:f.cd)decay(cd);
 if(f.frame%22==0)s.mp=min(maxMP(),s.mp+2);
 Vec v={x,y};f.walk=v.lenSq()>.01f;
 if(f.walk&&!f.dash&&!f.hit)f.face=v.unit();
 if(f.buffer){
  int k=f.buffer/100-1;
  if(!f.cd[k]&&!f.dash&&(!f.attack||(k==4&&!f.hit))){perform(k);f.buffer=0;}
  else if(--f.buffer%100==0)f.buffer=0;
 }
 if(f.dash){
  if(tuning.dashGhosts&&f.dash%2==1)f.ghosts[f.ghostIndex++%6]={f.p,12,f.face.x<0};
  move(f.p,f.motion*11);--f.dash;
  if(relic(3)||relic(11))for(auto& a:f.mobs)if((a.p-f.p).lenSq()<5625.f)a.shock=150;
 }else if(f.walk)walkHero(v.unit()*((230+job().speed)/60.f*(tuning.moveSpeedPct/100.f)*(f.attack?.56f:1.f)*(f.freeze?.55f:1.f)));
 Vec camGoal=f.p+f.face*(f.walk?24.f:10.f);
 if(!f.camInit){f.cam=f.p;f.camInit=1;}
 else{float camRate=clamp(16*tuning.cameraSmoothPct/100,3,45)/100.f;f.cam=f.cam+(camGoal-f.cam)*camRate;}
 f.shake*=.84f;if(f.shake<.35f)f.shake=0;
 route();followHero();
 if(f.hit&&--f.hit==0)swing(f.action);
 if(f.slow==0||f.frame%3==0)for(auto& a:f.mobs)if(a.hp&&s.mode==Play)updateEnemy(a);
 pickup();hints();
}
