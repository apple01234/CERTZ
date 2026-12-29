// Standalone input replay. Link the exact same engine with no-op platform outputs.
#include <cassert>
#include <cstdio>
#include <cstdlib>
#include <initializer_list>
#include "game.cpp"
void sprite(int,int,int,int,int,int,int,int,int){}
void terrain(int,int,int,int){}
void sound(int){}
void shape(int,int,int,int,int,int){}

void checkpoint(int i){
 snapshot();assert(restore(0));
 if(const char* dir=std::getenv("SERTZ_CHECKPOINT_DIR")){
  char path[512];std::snprintf(path,sizeof path,"%s/%d.bin",dir,i);
  auto out=std::fopen(path,"wb");assert(out);assert(std::fwrite(&file,sizeof file,1,out)==1);std::fclose(out);
 }
 assert(restore(1));
}
void dismiss(){
 for(int i=0;i<30&&s.mode!=Play&&s.mode!=Ending;i++){
  assert(s.mode!=Defeat);
  if(s.mode==Draft){
   int choice=-1;
   for(int j=0;j<3;j++)if(offer(j)==1||offer(j)==2||offer(j)==4||offer(j)==7)choice=j;
   advance(choice);
  }else advance(s.mode==Choice?2:0);
 }
}
// BFS for a keyboard-only player. Never change a coordinate, health, quest or level in the replay.
Vec direction(Vec end){
 const int start=cell(f.p),goal=cell(end);
 if(start==goal)return (end-f.p).unit();
 int parents[180],q[180]={start},size=1;
 for(int& v:parents)v=-1;
 parents[start]=start;
 for(int i=0;i<size;i++)for(int j=0;j<4;j++){
  int b=adjacent(q[i],j);
  if(b>=0&&open(b)&&parents[b]<0){q[size++]=b;parents[b]=q[i];}
 }
 assert(parents[goal]>=0);
 int k=goal;while(parents[k]!=start)k=parents[k];
 Vec p=center(start),t=center(k);
 if((p.x==t.x&&absInt(f.p.x-p.x)>7)||(p.y==t.y&&absInt(f.p.y-p.y)>7))return (p-f.p).unit();
 return (t-f.p).unit();
}
void playTo(int target=0){
 const int initial=s.room;
 for(int i=0;i<8500;i++){
  if(f.training&&s.mode==Victory)return;
  dismiss();
  if(s.room!=initial||s.mode==Ending)return;
  assert(s.mode==Play);
  auto aim=f.aim;
  if(target&&flag().done)aim={BookGate,0,center(f.extras[3])};
  assert(aim.kind);
  if(f.near.kind==aim.kind&&f.near.id==aim.id){
   advance(0);
   if(target&&s.mode==Side){advance(0);return;}
   continue;
  }
  Vec delta=direction(aim.p);int input=0;
  if(aim.kind==Enemy){
   if((aim.p-f.p).len()<rangeOf(0)-14&&lineClear(f.p,aim.p)){
    delta={};input=1;
    for(int j=1;j<=3;j++)if(!f.cd[j]&&s.mp>=mana(j))input=1<<j;
   }
   for(auto& a:f.mobs)if(a.hp&&a.wind==6&&!f.cd[4])input=16;
   if(f.training&&!f.seqCd)input|=32;
   if(s.hp<maxHP()/2)drink(0);
  }
  tick(delta.x,delta.y,input);
  if(i%60==0)draw(960,540);
 }
 std::fprintf(stderr,"blocked room=%d aim=%d near=%d at=%d to=%d remaining=%d\n",s.room,f.aim.kind,f.near.kind,cell(f.p),cell(f.aim.p),f.mobs[0].hp);
 std::abort();
}
void collectFlowers(){
 // Revisit the completed save, using only movement, map and interact inputs for the full collection.
 int joined=0;
 for(int i=0;i<N;i++){
  assert(travel(i)&&trackFlower(1)&&f.flowers==i);
  for(int step=0;step<2400&&f.near.kind!=Flower;step++){
   int tile=f.memory;
   while(f.dist[tile]>1){int next=readStat(60,tile);assert(f.dist[next]<f.dist[tile]);tile=next;}
   Vec v=direction(center(tile));tick(v.x,v.y,0);
   if(step%80==0)draw(540,620);
  }
  if(f.near.kind!=Flower)std::fprintf(stderr,"Flower unreachable: room %d, cell %d\n",i,f.memory);
  assert(f.near.kind==Flower);int gold=s.gold;advance(0);
  assert(s.mode==Memory&&!f.guide&&f.flowers==i+1&&s.gold==gold+reward(125));
  if(i==0){assert(s.pet==1);checkpoint(1000);assert(s.mode==Memory&&f.flowers==1);}
  advance(0);assert(!trackFlower(1));
  if(joined<Pets&&pets[joined].flowers==i+1){
   ++joined;assert(accompany(joined));snapshot();assert(restore(1)&&s.pet==joined);
  }
  assert(!accompany(joined+1));
 }
 assert(joined==Pets&&s.finished&&s.pet==Pets&&f.flowers==N&&accompany(0));
 checkpoint(1001);assert(!s.pet&&s.finished&&f.flowers==N);
 std::puts("116 flower routes, 11 companions, solo and collection save checks passed");
}
void migrationAndLoot(){
 begin(1);dismiss();snapshot();
 file.version=1;file.pet=static_cast<int>(checksum(file,LegacySize));
 const Save legacy=file;file.gold++;assert(!restore(1,LegacySize));
 file=legacy;assert(!restore(1));assert(restore(1,LegacySize)&&s.version==3&&!s.pet&&s.gold==300);
 assert(!accompany(1)&&!accompany(-1));
 inheritPets(1|(1<<4),1);assert(s.pet==1&&available(5)&&!available(4));
 assert(accompany(0));startTransition(2);dismiss();
 assert((f.mobs[0].p-f.p).len()>54);int gold=s.gold;
 damage(f.mobs[0],f.mobs[0].hp);pickup();assert(s.loot[2][0]&&gold==s.gold);
 snapshot();assert(restore(1)&&!f.mobs[0].hp&&readStat(61,0));
 assert(accompany(5));tick(0,0,0);
 assert(!s.loot[2][0]&&s.gold==gold+reward(map().level+18));
 gold=s.gold;assert(travel(0)&&travel(2));tick(0,0,0);assert(s.gold==gold);
 assert(train(0)&&!accompany(1)&&!trackFlower(1));
 for(auto& a:f.mobs)if(a.hp)damage(a,a.hp);
 assert(s.mode==Victory);advance(0);assert(s.gold==gold&&s.pet==5&&!f.training);
 snapshot();file.pet=Pets+1;file.checksum=checksum(file);assert(!restore(1)&&s.pet==5);
 std::puts("Legacy conversion, pet import, loot persistence and training isolation passed");
}
void tightCorner(){
 begin(1);dismiss();assert(trackFlower(1));
 // Turn immediately when the marker crosses each cell boundary, as on a D-pad.
 for(int t=0;t<400&&f.near.kind!=Flower;t++){
  int k=f.memory;while(f.dist[k]>1)k=towards(k);
  Vec d=center(k)-f.p;
  if(absInt(d.x)>absInt(d.y))tick(d.x>0?1:-1,0,0);else tick(0,d.y>0?1:-1,0);
  assert(safe(f.p));
 }
 assert(f.near.kind==Flower);
}
void engineEnhancements(){
 begin(1);dismiss();
 // 1. Grid boundary wrap-around guard in adjacent()
 const auto& m=map();
 assert(adjacent(0,0)==-1&&adjacent(0,2)==-1);
 assert(adjacent(m.w-1,1)==-1);
 assert(adjacent(m.w*(m.h-1),3)==-1);
 assert(adjacent(-1,0)==-1&&adjacent(m.w*m.h,1)==-1);
 // 2. Damped camera follow, trauma shake, and setMotion(0) suppression
 Vec cam0=f.cam;
 for(int i=0;i<15;i++)tick(1,0,0);
 assert(f.cam.x>cam0.x&&(f.cam-f.p).len()<40.f);
 setMotion(0);addShake(8.f);assert(readStat(64,0)==0);
 setMotion(1);addShake(6.f);assert(readStat(64,0)>=55);
 for(int i=0;i<30;i++)tick(0,0,0);
 assert(readStat(64,0)==0);
 // 3. Dash afterimage lifecycle
 tick(1,0,16);
 int ghosts=0;for(const auto& g:f.ghosts)ghosts+=g.age>0;
 assert(ghosts>0);
 for(int i=0;i<24;i++)tick(0,0,0);
 ghosts=0;for(const auto& g:f.ghosts)ghosts+=g.age>0;
 assert(ghosts==0);
 // 4. Enemy knockback physics & separation steering
 startTransition(2);dismiss();
 assert(f.mobs[0].hp>0&&f.mobs[1].hp>0);
 Vec mobStart=f.mobs[0].p;
 damage(f.mobs[0],5,1);
 assert(f.mobs[0].vel.lenSq()>0.5f);
 for(int i=0;i<8;i++)tick(0,0,0);
 assert(safe(f.mobs[0].p)&&(f.mobs[0].p-mobStart).len()>1.f);
 f.mobs[0].p=f.mobs[1].p=center(cell(f.p));f.mobs[0].vel=f.mobs[1].vel={};
 for(int i=0;i<12;i++)tick(0,0,0);
 assert((f.mobs[0].p-f.mobs[1].p).len()>4.f);
 // 5. Projectile pool lifecycle
 spawnBolt(f.p,f.mobs[0].p,6,1);
 assert(readStat(65,0)>=1);
 for(int i=0;i<8;i++)tick(0,0,0);
 assert(readStat(65,0)==0);
 // 6. Boss phase transitions (1 -> 2 -> 3) with shield & shake
 int bossRoom=-1;
 for(int i=0;i<N;i++)if(rooms[i].boss>=0){bossRoom=i;break;}
 assert(bossRoom>=0);
 startTransition(bossRoom);dismiss();
 assert(readStat(63,0)==1&&f.mobs[0].bossPhase==0);
 damage(f.mobs[0],f.mobs[0].full/2);
 assert(readStat(63,0)==2&&f.mobs[0].bossPhase==1&&f.mobs[0].shield>=35&&readStat(64,0)>0);
 f.mobs[0].shield=0;
 damage(f.mobs[0],f.mobs[0].full/3);
 assert(readStat(63,0)==3&&f.mobs[0].bossPhase==2&&f.mobs[0].shield>=35);
 draw(960,540);
 std::puts("Engine enhancements (bounds, camera/shake, ghosts, knockback, separation, bolts, boss phases) passed");
}
void traverse(){
 begin(1);dismiss();assert(s.choice==3);assert(!travel(Last));assert(!learn(6));assert(shop(34));
 bool side=false;
 for(int n=0;n<120&&s.mode!=Ending;n++){
  int id=s.room;dismiss();
  std::fprintf(stderr,"%d ",id);
  assert(f.dist[map().exit]<999&&f.dist[map().focus]<999&&f.dist[f.memory]<999);
  for(int k=0;k<4;k++)assert(f.dist[f.extras[k]]<999);
  if(map().town){
   for(int k=0;k<Jobs;k++)if(jobs[k].parent==s.job)learn(k);
   for(int k:{1,4,5,7,8,15,16,17,19,21,22})if(items[k].price>items[s.equipped[items[k].slot]].price)shop(k);
  }
  checkpoint(id);
  if(id==Book&&!side){
   // Defeat the guards, use the optional book instead of the forward door.
   playTo(1);assert(s.room==Snow);side=true;
  }else{
   playTo();assert(s.flags[id].done);
   assert(s.room==(id==Last?id:rooms[id].next));
  }
 }
 int bossesWon=0;
 for(int i=0;i<N;i++){assert(s.flags[i].done);bossesWon+=rooms[i].boss>=0;}
 assert(side&&s.finished&&s.mode==Ending&&bossesWon==14);
 checkpoint(999);advance(0);assert(s.mode==Play&&travel(0)&&travel(Last));
 assert(s.finished&&s.choice==3&&s.relics);snapshot();file.level++;assert(!restore(1));
 std::puts("\n116 rooms, 14 bosses, side story, ending, return and save corruption checks passed");
 collectFlowers();
 // Keep the character and gold earned on the story route. Clear both modes with actual input.
 while(eg.transcendLv<16&&transcendAwaken()>0){}
 while(upgradeHexa()>0){}
 assert(enterTower(1));
 for(int floor=1;floor<=100;floor++){
  assert(eg.towerFloor==floor);
  playTo();assert(s.mode==Victory);advance(0);
 }
 assert(!f.training&&s.finished&&startBossRush());
 for(int i=0;i<14;i++){
  assert(eg.bossRushIdx==i);
  playTo();assert(s.mode==Victory);advance(0);
 }
 assert(!f.training&&s.finished&&eg.bestRushTicks>0&&eg.bestTowerFloor==100);
 std::puts("Post-story input replay: 100 tower floors and 14 consecutive bosses cleared");
}

void atlasAndTuning(){
 // 1. Sprite Atlas frame & UV sampling checks (expanded 16-frame 1024x64 portal_atlas.png & 8-frame bosses)
 for(int i=0;i<16;i++){
  int fr=atlas::sampleFrame(atlas::PortalSpin, i*3, 100);
  assert(fr==i);
  int u=0,v=0;
  atlas::frameUV(atlas::clips[atlas::PortalSpin], fr, u, v);
  assert(u==i*64 && v==0);
 }
 // Faster animation speed (300%) advances 3x faster
 assert(atlas::sampleFrame(atlas::PortalSpin, 1, 300)==1);
 assert(atlas::sampleFrame(atlas::BossWindup, 0, 100)==24);
 assert(atlas::sampleFrame(atlas::BossWindup, 3, 100)==25);

 // 2. User-editable C++ runtime tuning checks
 resetTuning();
 assert(getTuning(cfg::KeyMoveSpeed)==100);
 setTuning(cfg::KeyMoveSpeed, 200);
 assert(getTuning(cfg::KeyMoveSpeed)==200);
 setTuning(cfg::KeyMoveSpeed, 999); // clamped to 250
 assert(getTuning(cfg::KeyMoveSpeed)==250);
 setTuning(cfg::KeyAnimSpeed, 150);
 assert(getTuning(cfg::KeyAnimSpeed)==150);
 setTuning(cfg::KeyAtlasDebug, 1);
 assert(getTuning(cfg::KeyAtlasDebug)==1);
 draw(640,360); // ensure debug overlay & atlas draw paths never crash
 resetTuning();
 assert(getTuning(cfg::KeyMoveSpeed)==100 && getTuning(cfg::KeyAtlasDebug)==0);

 // 3. Runtime sprite atlas clip editor & tilemap collision override tests
 setAnimClip(atlas::PortalSpin, 2, 4, 10, 1);
 assert(getAnimClip(atlas::PortalSpin, 0)==2);
 assert(getAnimClip(atlas::PortalSpin, 1)==4);
 assert(getAnimClip(atlas::PortalSpin, 2)==10);
 assert(atlas::sampleFrame(atlas::PortalSpin, 0, 100)==2);
 assert(atlas::sampleFrame(atlas::PortalSpin, 10, 100)==3);
 resetAnimClips();
 assert(getAnimClip(atlas::PortalSpin, 0)==0 && getAnimClip(atlas::PortalSpin, 1)==16);

 int origCell=getCellWalkable(0, 0);
 setCellWalkable(0, 0, origCell?0:1);
 assert(getCellWalkable(0, 0)==(origCell?0:1));
 resetCellOverrides(0);
 assert(getCellWalkable(0, 0)==origCell);
 std::puts("Sprite atlas & user-modifiable C++ engine tuning tests passed");
}

void challenges(){
 inherit(15,0,50000,4,3,1);dismiss();
 snapshot();file.version=2;file.records.worldTier=int(checksum(file,V2Size));
 const Save old=file;
 file.gold++;assert(!restore(1,V2Size));file=old;
 assert(restore(1,V2Size)&&eg.hexaLv==1&&!eg.bestTowerFloor);
 assert(setWorldTier(2)==2&&upgradeHexa()==2&&transcendAwaken()==1);
 assert(s.gold==50000-520-600);
 const int startGold=s.gold,startLevel=s.level;
 assert(enterTower(99)==1&&!startBossRush()&&!upgradeHexa()&&!transcendAwaken());
 assert(setWorldTier(0)==2);
 for(int floor=1;floor<=100;floor++){
  assert(eg.towerFloor==floor&&s.room==0&&s.mode==Play);
  assert((bossId()>=0)==(floor%5==0));
  for(auto& a:f.mobs)if(a.hp)damage(a,a.hp);
  assert(s.mode==Victory&&eg.bestTowerFloor==floor&&eg.prize==reward(80+35*floor));
  if(floor==1){
   int banked=s.gold;advance(-1);
   assert(!challenge()&&!f.training&&s.gold==banked&&s.level==startLevel+1);
   assert(enterTower(2)==2);s.hp=0;show(Defeat);advance(-1);
   assert(!challenge()&&s.hp>0&&s.gold==banked&&s.room==0);
   assert(enterTower(2)==2);
  }else advance(0);
 }
 assert(!challenge()&&s.mode==Play&&s.room==0&&s.gold>startGold&&s.level==startLevel+120);
 for(int i=1;i<N;i++)assert(!s.flags[i].visited);
 assert(startBossRush());
 for(int i=0;i<14;i++){
  assert(eg.bossRushIdx==i&&f.area==bossRoomAt(i));
  tick(0,0,0);
  for(int n=0;n<6;n++){spawn(1,0,f.extras[1]);damage(f.mobs[1],f.mobs[1].hp);}
  assert(s.mode==Play);
  damage(f.mobs[0],f.mobs[0].hp);
  assert(s.mode==Victory&&eg.prize==reward(250+80*i));advance(0);
 }
 assert(!challenge()&&eg.bestRushTicks==14&&eg.achievements==63);
 assert(startBossRush());tick(0,0,0);damage(f.mobs[0],f.mobs[0].hp);
 int gold=s.gold;const Save won=*snapshot();assert(won.room==0&&won.mode==Play&&won.gold==gold);
 begin(0);assert(!eg.achievements&&eg.hexaLv==1&&!challenge());
 file=won;file.records.hexaLv=31;file.checksum=checksum(file);assert(!restore(1));
 file=won;assert(restore(0)&&!eg.achievements);assert(restore(1));
 assert(!challenge()&&!f.training&&s.room==0&&s.gold==gold&&eg.hexaLv==2&&eg.transcendLv==1);
 assert(eg.worldTier==2&&eg.achievements==63&&eg.bestTowerFloor==100&&eg.bestRushTicks==14);
 assert(startBossRush()&&travel(0)&&!challenge()&&!f.training);
 std::puts("100 floors, 14 boss rush rounds, rewards, return, v2 migration and challenge records passed");
}

int main(){
 challenges();
 engineEnhancements();
 atlasAndTuning();
 tightCorner();
 migrationAndLoot();
 for(int j=0;j<Jobs;j++){
  int path[5],n=0;
  for(int a=j;a>=0;a=jobs[a].parent)path[n++]=a;
  inherit(100,path[--n],120,3,3,2);dismiss();
  while(n)assert(learn(path[--n]));
  assert(s.job==j&&maxHP()>0);
 }
 begin(0);dismiss();
 for(int i=0;i<24;i++)tick(1,0,0);
 const Save original=*snapshot();
 assert(train(1));
 for(int i=0;i<12;i++)tick(0,0,1);
 tick(0,0,3);
 for(int i=0;i<8;i++)tick(0,0,1);
 assert(f.cd[1]>0&&drink(2));
 assert(snapshot()->checksum==original.checksum);
 for(int k=0;k<5400&&s.mode==Play;k++)tick(0,0,0);
 assert(s.mode==Defeat);advance(0);assert(s.hp==maxHP()&&f.training&&s.mode==Play);
 assert(travel(0)&&!f.training&&snapshot()->checksum==original.checksum);
 for(int t=0;t<10;t++){
  float peak=0;
  for(int k=0;k<128;k++){auto a=score(t,k);for(int i=0;i<beatLength(t);i++){
   assert(a[i]<1&&a[i]>-1);if(a[i]>peak)peak=a[i];
  }}assert(peak>.1f);
 }
 traverse();
}
