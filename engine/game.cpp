// SERTZ • 60 Hz simulation. No runtime library or framework; platform calls only for output.
#ifdef __wasm__
#define API(fn) extern "C" __attribute__((export_name(#fn)))
#define OUT(fn) extern "C" __attribute__((import_module("screen"),import_name(#fn)))
extern "C" void* memset(void* d,int c,unsigned n){for(unsigned i=0;i<n;++i)((char*)d)[i]=c;return d;}
extern "C" void* memcpy(void* d,const void* s,unsigned n){for(unsigned i=0;i<n;++i)((char*)d)[i]=((const char*)s)[i];return d;}
#else
#define API(fn)
#define OUT(fn)
#endif
OUT(sprite) void sprite(int,int,int,int,int,int,int,int,int);
OUT(shape) void shape(int,int,int,int,int,int);
OUT(sound) void sound(int);
OUT(terrain) void terrain(int,int,int,int);
struct Prop {int sheet,u,v,w,h,x,y,size;};
struct Room {
 int w,h,entry,focus,exit; const char* open;
 int layer,prop,props,water,prev,next,town,goal,need,boss,level,reward,before,after,npcs;
};
struct Class {int parent,family,tier,level,atk,def,crit,hp,mp,speed,boss,cd,skill;};
struct Equipment {int slot,level,price,atk,def,crit,hp;};
struct Set {int n,pattern[10];};
struct Boss {int hp,atk,speed; Set a,b,c;};
struct Companion {int flowers,bonus,magnet;};
#include "world.inc"
#include "engine_config.hpp"
constexpr int N=sizeof(rooms)/sizeof(Room), Jobs=sizeof(jobs)/sizeof(Class), Items=sizeof(items)/sizeof(Equipment);
constexpr int Pets=sizeof(pets)/sizeof(Companion);
static_assert(N==116&&Jobs==35&&Items==34&&Pets==11);
constexpr int Last=109,Book=16,Snow=110;
enum Goal {Reach,Talk,Collect,Hunt,Battle};
enum Mode {Play,Prologue,Choice,Intro,Chat,Story,Draft,Defeat,Ending,Side,Victory,Memory};
enum Point {None,Forward,Back,Resident,Find,Flower,BookGate,Enemy};
struct Vec {
 float x,y;
 Vec operator+(Vec b)const{return {x+b.x,y+b.y};}
 Vec operator-(Vec b)const{return {x-b.x,y-b.y};}
 Vec operator*(float a)const{return {x*a,y*a};}
 float dot(Vec b)const{return x*b.x+y*b.y;}
 float lenSq()const{return x*x+y*y;}
 float len()const{return __builtin_sqrtf(lenSq());}
 Vec unit()const{float d=len();return d>.01f?*this*(1/d):Vec{};}
};
int min(int a,int b){return a<b?a:b;}
int max(int a,int b){return a>b?a:b;}
int clamp(int n,int a,int b){return min(max(a,n),b);}
int absInt(int a){return a<0?-a:a;}
float absFloat(float a){return a<0?-a:a;}
int countBits(int v){return __builtin_popcount((unsigned)v);}
int pct(int a,int percent){return a*percent/100;}
void decay(int& n){if(n>0)--n;}
struct Progress {int visited,done,mask,flower;};
// Only permanent progress belongs in a checkpoint. Active runs never replace the story room.
struct Records {
 int worldTier=0,bestTowerFloor=0,bestRushTicks=0,totalKills=0,hexaLv=1,transcendLv=0;
};
struct Save {
 int version,room,level,gold,job,choice,hp,mp,pots[4],equipped[3],owned[Items],relics,x,y,finished;
 int pending,mode,line,npc;
 Progress flags[N];
 // v1 ended here with its checksum. Pet 0 means solo, 1..Pets are catalog entries.
 int pet,adopted,loot[N][8];
 Records records;
 unsigned checksum;
};
Save file{},s{},beforeTraining{};
struct Foe {
 Vec p,target,vel; int hp,full,type,wait,wind,pattern,turn,flash,shield,bossPhase;
 int bleed,mark,shock,frost,burn,poison,stun;
};
struct Marker {int kind,id;Vec p;};
struct FloatText {Vec p;int age,value,style,line;};
struct Bolt {Vec p,v;int age,life,style;};
struct Ghost {Vec p;int age,left;};
struct Field {
 int area,training,frame,cd[5],buffer,action,attack,hit,combo,comboTime,dash,iframes,perfect,counter,shield,hurt,stop,slow,shout,kills;
 Vec p,face,motion,cam; int walk,freeze,dmgIndex,camInit,boltIndex,ghostIndex;
 float shake;
 int dist[180],cacheCell; Foe mobs[12]; FloatText hits[96]; Bolt bolts[16]; Ghost ghosts[6];
 Marker near,aim; int memory,extras[4];
 Vec follower; int flowers,guide;
 int seqBuff,seqCd,originTimer,originFamily,hitFlash; Vec originCenter;
} f{};
int dirty=0,redraw=1,clockTick=0,notice=0,motionEnabled=1;
cfg::EngineTuning tuning{};
struct Endgame : Records {
 int towerFloor=0,bossRushIdx=-1,bossRushTicks=0,achievements=0,prize=0;
} eg{};
bool challenge(){return eg.towerFloor>0||eg.bossRushIdx>=0;}
void resetRun(){
 eg.towerFloor=eg.bossRushTicks=eg.prize=0;
 eg.bossRushIdx=-1;
}
void syncAchievements(){
 if(eg.totalKills>=100)eg.achievements|=1;
 if(eg.totalKills>=500)eg.achievements|=2;
 if(eg.bestTowerFloor>=10)eg.achievements|=4;
 if(eg.bestTowerFloor>=50)eg.achievements|=8;
 if(eg.bestTowerFloor>=100)eg.achievements|=16;
 if(eg.bestRushTicks>0)eg.achievements|=32;
 if(eg.hexaLv>=10)eg.achievements|=64;
 if(eg.transcendLv>=5)eg.achievements|=128;
}
int bossRoomAt(int idx){
 int found=0;
 for(int i=0;i<N;++i)if(rooms[i].boss>=0){if(found==idx)return i;++found;}
 return 13;
}
int tierHpPct(){constexpr int t[]={100,180,320,550};return t[clamp(eg.worldTier,0,3)];}
int tierAtkPct(){constexpr int t[]={100,135,175,220};return t[clamp(eg.worldTier,0,3)];}
int tierGoldPct(){constexpr int t[]={100,160,250,400};return t[clamp(eg.worldTier,0,3)];}
unsigned char cellOverride[N][180]{}; // 0=default, 1=blocked, 2=walkable
unsigned dice=673;
int randomInt(int n){dice=dice*1664525u+1013904223u;return (dice>>9)%n;}
API(setMotion) void setMotion(int enabled){motionEnabled=enabled!=0;if(!motionEnabled)f.shake=0;}
API(setTuning) void setTuning(int key,int value){cfg::applyTuning(tuning,key,value);if(key==cfg::KeyShakeScale&&value<=0)f.shake=0;}
API(getTuning) int getTuning(int key){return cfg::readTuning(tuning,key);}
API(resetTuning) void resetTuning(){tuning.reset();}
void addShake(float amount){
 if(!motionEnabled||tuning.shakeScalePct<=0)return;
 f.shake+=amount*(tuning.shakeScalePct/100.f);
 if(f.shake>14.f)f.shake=14.f;
}
void spawnBolt(Vec from,Vec to,int life,int style){
 if(life<2)life=2;
 f.bolts[f.boltIndex++%16]={from,(to-from)*(1.f/life),life,life,style};
}
const Room& map(){return rooms[f.area];}
Progress& flag(){return s.flags[s.room];}
const Class& job(){return jobs[s.job];}
bool relic(int i){return (s.relics>>i)&1;}
int bossId(){return f.training?map().boss:rooms[s.room].boss;}
int maxHP(){
 int hp=130+s.level*5+job().hp/3+(s.choice==3?25:0);
 if(s.equipped[2]>=0)hp+=items[s.equipped[2]].hp;
 constexpr int costs[]={15,0,0,12,0,40,20,0,22,30,25,28};
 for(int i=0;i<12;i++)if(relic(i))hp=pct(hp,100-costs[i]);
 if(eg.transcendLv>0)hp=pct(hp,100+eg.transcendLv*10);
 return max(hp,60);
}
int maxMP(){return 72+s.level+job().mp/3;}
int stat(int kind){
 int n=kind==0?15+s.level*2:kind==1?job().def:5+job().crit;
 for(int g:s.equipped)if(g>=0)n+=kind==0?items[g].atk:kind==1?items[g].def:items[g].crit;
 if(kind==0)n=pct(n,100+job().atk+(s.choice==1?8:0)+(eg.transcendLv*8));
 else if(kind==2)n+=eg.transcendLv*2;
 return n;
}
int cell(Vec p){return int(p.y/96)*map().w+int(p.x/96);}
Vec center(int i){return {float(i%map().w*96+48),float(i/map().w*96+48)};}
bool open(int i){if(i<0||i>=map().w*map().h)return false;unsigned char ov=cellOverride[f.area][i];if(ov)return ov==2;return map().open[i]=='1';}
bool floorAt(Vec p){return p.x>=0&&p.y>=0&&p.x<map().w*96&&p.y<map().h*96&&open(cell(p));}
bool safe(Vec p){for(float x=-8;x<=8;x+=16)for(float y=-6;y<=6;y+=12)if(!floorAt(p+Vec{x,y}))return false;return true;}
void move(Vec& p,Vec delta){
 bool mx=false,my=false;
 if(safe({p.x+delta.x,p.y})){p.x+=delta.x;mx=true;}
 if(safe({p.x,p.y+delta.y})){p.y+=delta.y;my=true;}
 // Smooth sub-step corner slide when snagging on a 96x96 cell boundary
 if(!mx&&absFloat(delta.x)>.1f){
  for(float s2=1.f;s2<=3.f;s2+=1.f){
   if(safe({p.x+delta.x*.5f,p.y+s2})){p.x+=delta.x*.5f;p.y+=s2;break;}
   if(safe({p.x+delta.x*.5f,p.y-s2})){p.x+=delta.x*.5f;p.y-=s2;break;}
  }
 }
 if(!my&&absFloat(delta.y)>.1f){
  for(float s2=1.f;s2<=3.f;s2+=1.f){
   if(safe({p.x+s2,p.y+delta.y*.5f})){p.x+=s2;p.y+=delta.y*.5f;break;}
   if(safe({p.x-s2,p.y+delta.y*.5f})){p.x-=s2;p.y+=delta.y*.5f;break;}
  }
 }
}
bool lineClear(Vec a,Vec b){
 Vec diff=b-a;int n=int(diff.len()/12)+1;
 for(int i=1;i<n;i++)if(!floorAt(a+diff*(float(i)/n)))return false;
 return true;
}
int adjacent(int i,int d){
 const auto& m=map();
 if(i<0||i>=m.w*m.h)return -1;
 int x=i%m.w,y=i/m.w;
 if(d==0)return x>0?i-1:-1;
 if(d==1)return x+1<m.w?i+1:-1;
 if(d==2)return y>0?i-m.w:-1;
 return y+1<m.h?i+m.w:-1;
}
void route(){
 int from=cell(f.p); if(from==f.cacheCell)return;
 f.cacheCell=from;
 int queue[180],size=1;queue[0]=from;
 for(int& n:f.dist)n=999;
 f.dist[from]=0;
 for(int j=0;j<size;j++)for(int d=0;d<4;d++){
  int a=queue[j],b=adjacent(a,d);
  if(b>=0&&open(b)&&f.dist[b]==999&&size<180){queue[size++]=b;f.dist[b]=f.dist[a]+1;}
 }
}
int towards(int i){int best=i;for(int d=0;d<4;d++){int j=adjacent(i,d);if(j>=0&&open(j)&&f.dist[j]<f.dist[best])best=j;}return best;}
int flowerCount(const Save& a){int n=0;for(auto& g:a.flags)n+=g.flower!=0;return n;}
bool unlocked(int id,int flowers,int adopted){
 return id>=1&&id<=Pets&&(flowers>=pets[id-1].flowers||(adopted&(1<<(id-1))));
}
bool available(int id){return unlocked(id,f.flowers,s.adopted);}
int reward(int gold){int _r = pct(gold,100+(s.pet?pets[s.pet-1].bonus:0)); return eg.worldTier ? pct(_r, tierGoldPct()) : _r;}
void earn(int amount){s.gold=min(500000000,s.gold+amount);}
void markDirty(){++dirty;}
API(accompany) int accompany(int id){
 if(f.training||s.mode!=Play||(id!=0&&!available(id)))return 0;
 s.pet=id;f.follower=f.p;markDirty();return 1;
}
API(trackFlower) int trackFlower(int enabled){
 f.guide=enabled&&!f.training&&!flag().flower&&s.mode==Play;
 return f.guide;
}
void followHero(){
 if(!s.pet)return;
 Vec dest=f.p;
 if(!lineClear(f.follower,dest)){
  int k=cell(f.follower);dest=center(towards(k));
  if(!lineClear(f.follower,dest))dest=center(k);
 }else{
  Vec offset={f.face.x<0?38.f:-38.f,18};
  if(safe(dest+offset)&&lineClear(f.follower,dest+offset))dest=dest+offset;
  else if((dest-f.follower).lenSq()<1444.f)return;
 }
 Vec v=dest-f.follower;
 float d2=v.lenSq();
 if(d2>1.f)move(f.follower,v.unit()*(d2>10000.f?6.f:d2>400.f?4.f:1.f));
}
// Find secluded reachable side pockets, never spawn a collectible on a door.
void landmarks(){
 const auto& m=map();f.cacheCell=-1;route();int best=-10000;
 for(int i=0;i<m.w*m.h;i++)if(open(i)&&f.dist[i]<999&&i!=m.exit&&i!=m.entry&&i!=m.focus){
  if(m.town&&(i==m.entry+2||i==m.entry+4||i==m.entry+6))continue;
  if(f.area==1&&i==m.entry+2)continue;
  int score=(center(i)-center(m.focus)).len()+(center(i)-center(m.entry)).len()+(center(i)-center(m.exit)).len();
  for(int d=0;d<4;d++){int nb=adjacent(i,d);if(nb<0||!open(nb))score+=130;}
  if(score>best){best=score;f.memory=i;}
 }
 f.extras[0]=m.focus;
 for(int k=1;k<4;k++){
  best=-1;
  for(int i=0;i<m.w*m.h;i++)if(open(i)&&f.dist[i]<999&&i!=f.memory&&i!=m.exit&&i!=m.entry){
   int d=min((center(i)-center(m.entry)).len(),(center(i)-center(m.exit)).len());
   for(int j=0;j<k;j++)d=min(d,(center(i)-center(f.extras[j])).len());
   if(d>best){best=d;f.extras[k]=i;}
  }
 }
}
Vec npcPoint(int i){
 if(map().town){int t=map().entry+2+i*2;return center(open(t)?t:f.extras[i]);}
 if(f.area==1)return center(map().entry+2);
 return center(map().focus);
}
void spawn(int slot,int type,int pos){
 auto& a=f.mobs[slot];a={};a.type=type;a.p=center(pos);
 int lv=f.training?s.level:min(s.level,1+f.area*2);
 if(type==3){const auto& b=bosses[bossId()];a.full=max(10,pct((16+lv*2)*(21+b.hp/9500),tuning.bossHpPct));}
 else a.full=(16+lv*2)*(f.area==2?2:3+type);
 if(eg.worldTier>0)a.full=max(10,pct(a.full,tierHpPct()));
 if(eg.towerFloor>0)a.full=max(10,pct(a.full,100+eg.towerFloor*18));
 a.hp=a.full;a.wait=40+slot*10;
}
void show(int type){s.mode=type;s.line=0;}
void hints();
void startTransition(int area,bool reverse=false,bool restore=false,int training=0){
 const bool fresh=!s.flags[area].visited;
 f={};f.area=area;f.training=training;f.face={reverse?-1.f:1.f,0};f.frame=0;
 if(!training){s.room=area;flag().visited=1;}
 const Room& m=map();
 f.p=center(reverse?m.exit:m.entry);
 if(restore&&safe({float(s.x),float(s.y)}))f.p={float(s.x),float(s.y)};
 f.cam=f.p;f.camInit=1;f.shake=0;
 f.follower=f.p;f.flowers=flowerCount(s);landmarks();
 if(!restore)show(fresh&&m.before&&!training?Intro:Play);
 if(!training&&fresh){s.level=max(s.level,m.level);s.hp=min(maxHP(),s.hp+maxHP()/4);s.mp=min(maxMP(),s.mp+maxMP()/3);}
 if(training||!flag().done){
  if(m.boss>=0)spawn(0,3,m.focus);
  else if(m.goal==Hunt||training){
   int n=training?6:m.need;
   for(int i=0;i<n;i++)if(training||!(flag().mask&(1<<i))){
    spawn(i,(area+i)%3,f.extras[i%4]);
    if(i>=4)move(f.mobs[i].p,{24,22});
   }
  }
 }
 redraw=1;hints();markDirty();
}
void returnFromTraining(int area){
 resetRun();
 s=beforeTraining;
 startTransition(area,false,area==s.room);
}
API(begin) void begin(int cls){
 eg={};
 s={};s.version=3;s.level=1;s.gold=300;s.job=cls>=0&&cls<Jobs&&jobs[cls].tier==1?cls:0;
 s.equipped[1]=14;s.equipped[2]=-1;s.owned[0]=s.owned[14]=1;s.pots[0]=4;s.pots[2]=3;
 s.hp=maxHP();s.mp=maxMP();startTransition(0);show(Prologue);
}
int offer(int k){
 if(k<0||k>=3)return -1;
 for(int i=0;i<12;i++){int a=(s.room*5+i*7)%12;if(!relic(a)&&k--==0)return a;}
 return -1;
}
void follow(){
 if(s.room==Last&&!s.finished){s.finished=1;show(Ending);sound(6);}
 else if(s.pending)show(Draft);
 else show(Play);
}
void towerStage(int floor){
 constexpr int floors[]={13,29,54,86};
 eg.towerFloor=floor;
 int room=floor%5==0?bossRoomAt((floor/5-1)%14):floors[(floor-1)%4];
 startTransition(room,false,false,100+floor);
}
void rushStage(int index){
 eg.bossRushIdx=index;
 startTransition(bossRoomAt(index),false,false,200+index);
}
void complete(){
 if(f.training){
  if(s.mode!=Play)return;
  if(challenge()){
   int gold=s.gold;
   if(eg.towerFloor){
    eg.bestTowerFloor=max(eg.bestTowerFloor,eg.towerFloor);
    earn(reward(80+eg.towerFloor*35));
    s.level=min(220,s.level+(eg.towerFloor%5==0?2:1));
   }else{
    earn(reward(250+eg.bossRushIdx*80));
    if(eg.bossRushIdx==13&&(!eg.bestRushTicks||eg.bossRushTicks<eg.bestRushTicks))
     eg.bestRushTicks=eg.bossRushTicks;
   }
   eg.prize=s.gold-gold;
   // Bank each clear immediately, even if the player closes the result or loses the next round.
   beforeTraining.gold=s.gold;beforeTraining.level=s.level;
   s.hp=min(maxHP(),s.hp+maxHP()/2);s.mp=maxMP();
   syncAchievements();markDirty();
  }
  show(Victory);sound(6);return;
 }
 if(flag().done)return;
 flag().done=1;
 earn(reward(map().reward));s.level=min(220,s.level+(map().boss>=0?3:1));
 if((map().boss>=0||s.room==2)&&countBits(s.relics)<12)s.pending=1;
 s.hp=min(maxHP(),s.hp+maxHP()/3);s.mp=min(maxMP(),s.mp+35);
 notice=1;sound(6);
 if(map().after)show(Story);else follow();
 markDirty();
}
void consider(int kind,int id,Vec p,bool target,int radius=69){
 float d2=(p-f.p).lenSq();
 if(target&&(!f.aim.kind||d2<(f.aim.p-f.p).lenSq()))f.aim={kind,id,p};
 if(d2<float(radius*radius)&&kind!=Enemy&&(!f.near.kind||d2<(f.near.p-f.p).lenSq()))f.near={kind,id,p};
}
bool gate(){return !f.training&&(flag().done||map().goal==Reach||s.room==0);}
void hints(){
 const auto& m=map();f.near={};f.aim={};
 for(int i=0;i<12;i++)if(f.mobs[i].hp>0)consider(Enemy,i,f.mobs[i].p,true);
 if(f.training)return;
 for(int i=0;i<m.npcs;i++)consider(Resident,i,npcPoint(i),m.goal==Talk&&!flag().done&&!(flag().mask&(1<<i)),86);
 if(m.goal==Collect&&!flag().done)for(int i=0;i<m.need;i++)if(!(flag().mask&(1<<i)))consider(Find,i,center(f.extras[i]),true);
 if(!flag().flower)consider(Flower,0,center(f.memory),false,55);
 if(s.room==Book)consider(BookGate,0,center(f.extras[3]),false);
 if(m.prev>=0)consider(Back,0,center(m.entry),false,52);
 consider(Forward,0,center(m.exit),!f.aim.kind,72);
}
void use(){
 if(f.training)return;
 auto a=f.near;
 switch(a.kind){
 case Forward:
  if(!gate()){notice=2;break;}
  if(!flag().done&&map().goal==Reach){complete();if(s.mode!=Play)break;}
  if(s.room==Last){show(Ending);break;}
  if(map().next>=0)startTransition(map().next);
  break;
 case Back:if(map().prev>=0)startTransition(map().prev,true);break;
 case BookGate:show(Side);break;
 case Resident:
  s.npc=a.id;
  if(map().town)show(Chat);
  else if(map().goal==Talk&&!flag().done){flag().mask=1;complete();}
  else if(map().after)show(Story);else if(map().before)show(Intro);
  break;
 case Find:flag().mask|=1<<a.id;sound(3);if(countBits(flag().mask)>=map().need)complete();break;
  case Flower:
   flag().flower=1;++f.flowers;f.guide=0;
   if(f.flowers==1&&!s.pet){s.pet=1;f.follower=f.p;}
   earn(reward(125));s.hp=maxHP();s.mp=maxMP();show(Memory);sound(3);break;
 default:notice=3;return;
 }
 hints();markDirty();
}
API(advance) void advance(int option){
 switch(s.mode){
 case Play:use();return;
 case Prologue:
  if(!s.choice&&(option<0||s.line>=4))show(Choice);
  else if(option<0||s.line>=7)show(Intro);else ++s.line;
  break;
 case Choice:if(option>=0&&option<3){s.choice=option+1;s.hp=maxHP();show(Prologue);s.line=5;}break;
 case Intro:if(option<0||++s.line>=map().before)show(Play);break;
 case Chat:
  if(s.room==0){flag().mask|=1<<s.npc;if(countBits(flag().mask)>=map().need)complete();}
  show(Play);break;
 case Story:if(option<0||++s.line>=map().after)follow();break;
 case Draft:{int i=offer(option);if(i>=0||option==-1){if(i>=0)s.relics|=1<<i;s.pending=0;show(Play);s.hp=maxHP();}break;}
 case Defeat:if(option<0&&f.training){returnFromTraining(s.room);break;}
  s.hp=maxHP();s.mp=maxMP();startTransition(f.area,false,false,f.training);break;
 case Side:if(option==0)startTransition(Snow);else show(Play);break;
 case Victory:
  if(option>=0&&eg.towerFloor&&eg.towerFloor<100)towerStage(eg.towerFloor+1);
  else if(option>=0&&eg.bossRushIdx>=0&&eg.bossRushIdx<13)rushStage(eg.bossRushIdx+1);
  else returnFromTraining(s.room);
  break;
 default:show(Play);break;
 }
 hints();markDirty();
}
API(travel) int travel(int area){
 if(s.mode!=Play||area<0||area>=N||!s.flags[area].visited)return 0;
 if(f.training)returnFromTraining(area);else startTransition(area);
 return 1;
}
API(train) int train(int id){
 constexpr int arena[]={13,7,30,59};
 if(s.mode!=Play||id<0||id>=4||f.training)return 0;
 beforeTraining=s;beforeTraining.x=f.p.x;beforeTraining.y=f.p.y;
 startTransition(arena[id],false,false,id+1);return 1;
}
API(setWorldTier) int setWorldTier(int t){
 if(s.mode!=Play||f.training)return eg.worldTier;
 // Do not let players increase the payout after fighting an easier enemy.
 for(const auto& a:f.mobs)if(a.hp)return eg.worldTier;
 eg.worldTier=clamp(t,0,3);markDirty();return eg.worldTier;
}
int hexaCost(){return 300+eg.hexaLv*220;}
int awakenCost(){return 600+eg.transcendLv*450;}
API(upgradeHexa) int upgradeHexa(){
 if(s.mode!=Play||f.training)return 0;
 if(eg.hexaLv>=30)return -1;
 int cost=hexaCost();
 if(s.gold<cost)return 0;
 s.gold-=cost;eg.hexaLv++;syncAchievements();sound(3);markDirty();
 return eg.hexaLv;
}
API(transcendAwaken) int transcendAwaken(){
 if(s.mode!=Play||f.training)return 0;
 if(eg.transcendLv>=99)return -1;
 int cost=awakenCost();
 if(s.gold<cost)return 0;
 s.gold-=cost;eg.transcendLv++;s.hp=maxHP();s.mp=maxMP();syncAchievements();sound(6);markDirty();
 return eg.transcendLv;
}
void startRun(){
 beforeTraining=s;beforeTraining.x=f.p.x;beforeTraining.y=f.p.y;
 s.hp=maxHP();s.mp=maxMP();
}
API(enterTower) int enterTower(int startFloor){
 if(s.mode!=Play)return 0;
 if(eg.towerFloor){returnFromTraining(s.room);return 0;}
 if(f.training)return 0;
 startRun();
 towerStage(clamp(startFloor,1,min(100,eg.bestTowerFloor+1)));
 return eg.towerFloor;
}
API(startBossRush) int startBossRush(){
 if(s.mode!=Play)return 0;
 if(eg.bossRushIdx>=0){returnFromTraining(s.room);return 0;}
 if(f.training)return 0;
 startRun();rushStage(0);
 return 1;
}
API(learn) int learn(int i){
 if(s.mode!=Play||!map().town||i<0||i>=Jobs||jobs[i].level>s.level||jobs[i].parent!=s.job)return 0;
 s.job=i;s.hp=maxHP();s.mp=maxMP();markDirty();return 1;
}
API(shop) int shop(int i){
 if(s.mode!=Play||i<0||i>=Items+4)return 0;
 if(i>=Items){
  int k=i-Items;constexpr int cost[]={30,70,25,60};
  if(!map().town||s.gold<cost[k]||s.pots[k]>=999)return 0;
  s.gold-=cost[k];s.pots[k]++;
 }else{
  const auto& g=items[i];if(s.level<g.level)return 0;
  if(!s.owned[i]){if(!map().town||s.gold<g.price)return 0;s.gold-=g.price;s.owned[i]=1;}
  s.equipped[g.slot]=i;s.hp=min(s.hp,maxHP());
 }
 markDirty();return 1;
}
API(drink) int drink(int k){
 if(s.mode!=Play)return 0;
 if(k==4&&map().town){s.hp=maxHP();s.mp=maxMP();}
 else if(k>=0&&k<4&&s.pots[k]){
  if(k<2){if(s.hp>=maxHP())return 0;s.hp=min(maxHP(),s.hp+(k?280:120));}
  else{if(s.mp>=maxMP())return 0;s.mp=min(maxMP(),s.mp+(k==2?40:80));}
  s.pots[k]--;
 }else return 0;
 markDirty();sound(3);return 1;
}
#include "combat.hpp"
#include "atlas.hpp"
#include "display.hpp"
API(setAnimClip) void setAnimClip(int id,int start,int count,int ticks,int loop){atlas::editClip(id,start,count,ticks,loop);}
API(getAnimClip) int getAnimClip(int id,int field){return atlas::readClipField(id,field);}
API(resetAnimClips) void resetAnimClips(){atlas::resetClips();}
API(setCellWalkable) void setCellWalkable(int area,int cell,int state){
 if(area<0||area>=N||cell<0||cell>=180)return;
 cellOverride[area][cell]=state<0?0:(state?2:1);
 f.cacheCell=-1;
}
API(getCellWalkable) int getCellWalkable(int area,int cell){
 if(area<0||area>=N||cell<0||cell>=rooms[area].w*rooms[area].h)return 0;
 unsigned char ov=cellOverride[area][cell];
 if(ov)return ov==2?1:0;
 return rooms[area].open[cell]=='1'?1:0;
}
API(resetCellOverrides) void resetCellOverrides(int area){
 if(area<0){for(int a=0;a<N;a++)for(int i=0;i<180;i++)cellOverride[a][i]=0;}
 else if(area<N){for(int i=0;i<180;i++)cellOverride[area][i]=0;}
 f.cacheCell=-1;
}
API(getMapInfo) int getMapInfo(int key){
 switch(key){
  case 0: return map().w;
  case 1: return map().h;
  case 2: return f.area;
  case 3: return ox;
  case 4: return oy;
  default: return 0;
 }
}
API(requestRedraw) void requestRedraw(){redraw=1;}
#include "score.hpp"
#include "storage.hpp"
