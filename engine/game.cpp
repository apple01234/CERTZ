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
 float len()const{return __builtin_sqrtf(x*x+y*y);}
 Vec unit()const{float d=len();return d>.01f?*this*(1/d):Vec{};}
};
int min(int a,int b){return a<b?a:b;}
int max(int a,int b){return a>b?a:b;}
int clamp(int n,int a,int b){return min(max(a,n),b);}
int absInt(int a){return a<0?-a:a;}
int countBits(int v){return __builtin_popcount((unsigned)v);}
int pct(int a,int percent){return a*percent/100;}
void decay(int& n){if(n>0)--n;}
struct Progress {int visited,done,mask,flower;};
struct Save {
 int version,room,level,gold,job,choice,hp,mp,pots[4],equipped[3],owned[Items],relics,x,y,finished;
 int pending,mode,line,npc;
 Progress flags[N];
 // v1 ended here with its checksum. Pet 0 means solo, 1..Pets are catalog entries.
 int pet,adopted,loot[N][8];
 unsigned checksum;
};
Save file{},s{},beforeTraining{};
struct Foe {
 Vec p,target; int hp,full,type,wait,wind,pattern,turn,flash,shield;
 int bleed,mark,shock,frost,burn,poison,stun;
};
struct Marker {int kind,id;Vec p;};
struct FloatText {Vec p;int age,value,style;};
struct Field {
 int area,training,frame,cd[5],buffer,action,attack,hit,combo,comboTime,dash,iframes,perfect,counter,shield,hurt,stop,slow,shout,kills;
 Vec p,face,motion; int walk,freeze,dmgIndex;
 int dist[180],cacheCell; Foe mobs[12]; FloatText hits[20];
 Marker near,aim; int memory,extras[4];
 Vec follower; int flowers,guide;
} f{};
int dirty=0,redraw=1,clockTick=0,notice=0;
unsigned dice=673;
int randomInt(int n){dice=dice*1664525u+1013904223u;return (dice>>9)%n;}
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
 return max(hp,60);
}
int maxMP(){return 72+s.level+job().mp/3;}
int stat(int kind){
 int n=kind==0?15+s.level*2:kind==1?job().def:5+job().crit;
 for(int g:s.equipped)if(g>=0)n+=kind==0?items[g].atk:kind==1?items[g].def:items[g].crit;
 return kind==0?pct(n,100+job().atk+(s.choice==1?8:0)):n;
}
int cell(Vec p){return int(p.y/96)*map().w+int(p.x/96);}
Vec center(int i){return {float(i%map().w*96+48),float(i/map().w*96+48)};}
bool open(int i){return i>=0&&i<map().w*map().h&&map().open[i]=='1';}
bool floorAt(Vec p){return p.x>=0&&p.y>=0&&p.x<map().w*96&&p.y<map().h*96&&open(cell(p));}
bool safe(Vec p){for(float x=-8;x<=8;x+=16)for(float y=-6;y<=6;y+=12)if(!floorAt(p+Vec{x,y}))return false;return true;}
void move(Vec& p,Vec delta){
 if(safe({p.x+delta.x,p.y}))p.x+=delta.x;
 if(safe({p.x,p.y+delta.y}))p.y+=delta.y;
}
bool lineClear(Vec a,Vec b){
 Vec diff=b-a;int n=int(diff.len()/12)+1;
 for(int i=1;i<n;i++)if(!floorAt(a+diff*(float(i)/n)))return false;
 return true;
}
int adjacent(int i,int d){return i+(d==0?-1:d==1?1:d==2?-map().w:map().w);}
void route(){
 int from=cell(f.p); if(from==f.cacheCell)return;
 f.cacheCell=from;
 int queue[180],size=1;queue[0]=from;
 for(int& n:f.dist)n=999;
 f.dist[from]=0;
 for(int j=0;j<size;j++)for(int d=0;d<4;d++){
  int a=queue[j],b=adjacent(a,d);
  if(open(b)&&f.dist[b]==999){queue[size++]=b;f.dist[b]=f.dist[a]+1;}
 }
}
int towards(int i){int best=i;for(int d=0;d<4;d++){int j=adjacent(i,d);if(open(j)&&f.dist[j]<f.dist[best])best=j;}return best;}
int flowerCount(const Save& a){int n=0;for(auto& g:a.flags)n+=g.flower!=0;return n;}
bool unlocked(int id,int flowers,int adopted){
 return id>=1&&id<=Pets&&(flowers>=pets[id-1].flowers||(adopted&(1<<(id-1))));
}
bool available(int id){return unlocked(id,f.flowers,s.adopted);}
int reward(int gold){return pct(gold,100+(s.pet?pets[s.pet-1].bonus:0));}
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
  else if((dest-f.follower).len()<38)return;
 }
 Vec v=dest-f.follower;
 if(v.len()>1)move(f.follower,v.unit()*(v.len()>100?6.f:v.len()>20?4.f:1.f));
}
// Find secluded reachable side pockets, never spawn a collectible on a door.
void landmarks(){
 const auto& m=map();f.cacheCell=-1;route();int best=-10000;
 for(int i=0;i<m.w*m.h;i++)if(open(i)&&f.dist[i]<999&&i!=m.exit&&i!=m.entry&&i!=m.focus){
  if(m.town&&(i==m.entry+2||i==m.entry+4||i==m.entry+6))continue;
  if(f.area==1&&i==m.entry+2)continue;
  int score=(center(i)-center(m.focus)).len()+(center(i)-center(m.entry)).len()+(center(i)-center(m.exit)).len();
  for(int d=0;d<4;d++)if(!open(adjacent(i,d)))score+=130;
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
 if(type==3){const auto& b=bosses[bossId()];a.full=(16+lv*2)*(21+b.hp/9500);}
 else a.full=(16+lv*2)*(f.area==2?2:3+type);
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
 s=beforeTraining;
 startTransition(area,false,area==s.room);
}
API(begin) void begin(int cls){
  s={};s.version=2;s.level=1;s.gold=300;s.job=cls>=0&&cls<Jobs&&jobs[cls].tier==1?cls:0;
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
void complete(){
 if(f.training){show(Victory);sound(6);return;}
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
 float d=(p-f.p).len();
 if(target&&(!f.aim.kind||d<(f.aim.p-f.p).len()))f.aim={kind,id,p};
 if(d<radius&&kind!=Enemy&&(!f.near.kind||d<(f.near.p-f.p).len()))f.near={kind,id,p};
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
 case Defeat:s.hp=maxHP();s.mp=maxMP();startTransition(f.area,false,false,f.training);break;
 case Side:if(option==0)startTransition(Snow);else show(Play);break;
 case Victory:returnFromTraining(s.room);break;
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
#include "display.hpp"
#include "score.hpp"
#include "storage.hpp"
