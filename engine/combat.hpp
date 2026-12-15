// Foes use the same telegraph geometry for collision and rendering.
enum Pattern {Charge,Summon,Shadows,Zones,Volley,Tentacle,Ink,Ring,Curse,Counter,Blink,Blood,Corrupt,Beam,Portal,Rose,Quake,Shield,Clones,Burst,Slam,Push,Frost};
int phase(const Foe& a){return a.hp*3>a.full*2?0:a.hp*3>a.full?1:2;}
void popup(Vec p,int value,int style){f.hits[f.dmgIndex++%20]={p,40,value,style};}
// Each quest enemy drops once. The packed floor position survives travel and reload.
Vec coinPoint(int pos){return {float(pos%2048),float(pos/2048)};}
void pickup(){
 if(f.training)return;
 int range=!s.pet?54:pets[s.pet-1].magnet?4096:220;
 int amount=0;
 for(int& pos:s.loot[s.room])if(pos&&(coinPoint(pos)-f.p).len()<=range){
  pos=0;amount+=reward((map().level+18)*(bossId()>=0?5:1));
 }
 if(amount){earn(amount);popup(f.p,amount,4);markDirty();}
}
void damage(Foe& a,int amount,int style=0){
 if(a.hp<=0)return;
 if(relic(5))amount=pct(amount,155);
 if(relic(6))amount=pct(amount,125);
 if(relic(9))amount=pct(amount,135);
 if(a.shield>0)amount=max(1,amount/3);
 a.hp=max(0,a.hp-amount);a.flash=8;popup(a.p,amount,style);
 if(a.hp)return;
 if(f.training){if(a.type==3||++f.kills>=6)complete();return;}
 if(a.type==3||map().goal==Hunt)s.loot[s.room][&a-f.mobs]=int(a.p.x)+2048*int(a.p.y);
 if(a.type==3){for(auto& other:f.mobs)other.hp=0;flag().mask=1;complete();}
 else if(map().goal==Hunt){
  flag().mask|=1<<(&a-f.mobs);if(countBits(flag().mask)>=map().need)complete();
  markDirty();
 }
}
void suffer(int hit,Vec origin,int pattern){
 if(f.perfect>0){
  f.perfect=0;f.counter=95;if(relic(2))f.shield=180;
  f.slow=16;notice=4;sound(4);return;
 }
 if(f.iframes||f.shield)return;
 int taken=pct(hit,100+15*relic(1)+20*relic(2)+25*relic(5)+18*relic(7)+20*relic(9));
 taken=max(3,taken*100/(100+stat(1)*2));
 s.hp=max(0,s.hp-taken);f.hurt=14;f.iframes=36;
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
 return a.p+(v.len()<1?Vec{1,0}:v.unit())*(a.pattern==Charge?245:a.pattern==Tentacle?300:540);
}
int fields(int p){return (p==Zones||p==Shadows||p==Burst||p==Rose)?3:1;}
Vec centerOf(const Foe& a,int i){
 if(i==0)return a.target;
 int sign=i==1?-1:1;
 return a.target+((a.turn%2)?Vec{0,float(105*sign)}:Vec{float(105*sign),0});
}
void strike(Foe& a){
 int p=a.pattern;bool contact=false;
 if(lane(p)){
  Vec v=laneEnd(a)-a.p,dir=v.unit(),u=f.p-a.p;float depth=u.x*dir.x+u.y*dir.y;
  contact=depth>-8&&depth<=v.len()+8&&absInt(u.x*dir.y-u.y*dir.x)<laneWidth(p)+6;
  if(p==Charge)for(int i=0;i<21;i++)move(a.p,dir*10);
 }else if(p==Shield){a.shield=110;}
 else if(p==Summon||p==Clones){
  for(int i=1;i<4;i++)if(!f.mobs[i].hp){spawn(i,p==Clones?2:0,f.extras[i]);break;}
 }else if(ring(p)){
  float d=(a.p-f.p).len();contact=d<182&&d>69;
 }else{
  for(int i=0;i<fields(p);i++)contact|=(centerOf(a,i)-f.p).len()<=radius(p)+6;
  if((p==Blink||p==Portal)&&safe(a.target))a.p=a.target;
  if(p==Counter)a.shield=70;
 }
 if(contact){
  int atk=a.type==3?(bosses[bossId()].atk/2+2*s.level):12+s.level;
  suffer(atk,a.p,p);
  if(p==Blood)a.hp=min(a.full,a.hp+a.full/18);
 }
 a.wait=a.type==3?53-10*phase(a):66+a.type*7;
}
void updateEnemy(Foe& a){
 decay(a.flash);decay(a.shield);decay(a.stun);decay(a.mark);decay(a.shock);decay(a.frost);decay(a.burn);decay(a.poison);decay(a.bleed);
 if((a.bleed||a.burn||a.poison)&&f.frame%36==0)damage(a,stat(0)*(int(a.bleed>0)+int(a.burn>0)+int(a.poison>0))/4+1,1);
 if(!a.hp||a.stun)return;
 if(a.wind){if(--a.wind==0)strike(a);return;}
 decay(a.wait);
 float d=(a.p-f.p).len();bool boss=a.type==3;
 if(!boss&&d>500)return;
 bool visible=lineClear(a.p,f.p);
 if(!visible||d>(boss?165:a.type==1?185:42)){
  Vec dest=f.p;
  if(!visible){int k=cell(a.p);dest=center(towards(k));if(!lineClear(a.p,dest))dest=center(k);}
  float speed=(boss?bosses[bossId()].speed+30:84+a.type*14)/60.f;
  move(a.p,(dest-a.p).unit()*(speed*(a.frost?.5f:1.f)));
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
 int family=job().family,b=branch();int range=rangeOf(k);
 bool connected=false;
 for(auto& a:f.mobs)if(a.hp>0&&(a.p-f.p).len()<=range&&lineClear(f.p,a.p)){
  bool critical=randomInt(100)<stat(2);
  int amount=pct(stat(0),k==0?(f.combo==3?182:92+f.combo*11):pct(k==1?226:k==2?304:505,job().skill));
  if(k&&relic(6))amount=pct(amount,140);
  if(f.counter){amount=pct(amount,155);if(relic(10))amount=pct(amount,135);}
  if(critical)amount=pct(amount,150+45*relic(5)+60*relic(8));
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
    for(auto& other:f.mobs)if(chain && &other!=&a && other.hp&&(other.p-a.p).len()<235){damage(other,burst/2,3);--chain;}
    if(reaction==3){a.stun=62;a.frost=0;}
    a.shock=0;
   }
   a.mark=0;
  }
  damage(a,amount,reaction?3:critical?1:0);connected=true;
 }
 if(connected){f.counter=0;f.stop=k?4:2;if(!k)s.mp=min(maxMP(),s.mp+5);sound(k?5:1);}
}
void perform(int k){
 if(k==4){
  f.dash=11;f.cd[4]=s.choice==2?41:51;f.iframes=22;f.perfect=9+4*relic(2)+5*relic(10);f.attack=f.hit=0;
  f.motion=f.face;sound(4);return;
 }
 if(s.mp<mana(k)){notice=8;return;}
 if(f.aim.kind==Enemy&&(f.aim.p-f.p).len()<rangeOf(k)+70)f.face=(f.aim.p-f.p).unit();
 s.mp-=mana(k);f.cd[k]=delay(k);f.action=k;
 if(!k){f.combo=f.comboTime?f.combo%3+1:1;f.comboTime=45;}
 f.attack=k?22:pct(f.combo==3?23:16,100-18*relic(1)+8*relic(4)-15*relic(6));
 f.hit=k?7:4;
 if(k==1&&(branch()==5||branch()==9))s.hp=min(maxHP(),s.hp+maxHP()/4);
 if(k==2){f.iframes=14;for(int i=0;i<8;i++)move(f.p,f.face*11);}
 if(k==3&&branch()==5)f.shield=165;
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
 if(f.stop){--f.stop;return;}
 f.frame++;for(auto& a:f.hits)decay(a.age);
 decay(f.comboTime);decay(f.attack);decay(f.iframes);decay(f.perfect);decay(f.hurt);decay(f.counter);decay(f.shield);decay(f.slow);decay(f.freeze);
 for(int& cd:f.cd)decay(cd);
 if(f.frame%22==0)s.mp=min(maxMP(),s.mp+2);
 Vec v={x,y};f.walk=v.len()>.1f;
 if(f.walk&&!f.dash&&!f.hit)f.face=v.unit();
 if(f.buffer){
  int k=f.buffer/100-1;
  if(!f.cd[k]&&!f.dash&&(!f.attack||(k==4&&!f.hit))){perform(k);f.buffer=0;}
  else if(--f.buffer%100==0)f.buffer=0;
 }
 if(f.dash){
  move(f.p,f.motion*11);--f.dash;
  if(relic(3)||relic(11))for(auto& a:f.mobs)if((a.p-f.p).len()<75)a.shock=150;
  }else if(f.walk)walkHero(v.unit()*((230+job().speed)/60.f*(f.attack?.56f:1.f)*(f.freeze?.55f:1.f)));
 route();followHero();
 if(f.hit&&--f.hit==0)swing(f.action);
 if(f.slow==0||f.frame%3==0)for(auto& a:f.mobs)if(a.hp&&s.mode==Play)updateEnemy(a);
 pickup();hints();
}
