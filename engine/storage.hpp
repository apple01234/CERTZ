// Save is POD, 32-bit integers only. Validate the scratch copy before replacing live state.
constexpr int LegacySize=__builtin_offsetof(Save,pet)+4;
constexpr int V2Size=__builtin_offsetof(Save,records)+4;
static_assert(LegacySize==2088&&V2Size==5808);
unsigned checksum(const Save& a,unsigned size=sizeof(Save)){
 unsigned h=2166136261u;
 auto p=reinterpret_cast<const unsigned char*>(&a);
 for(unsigned i=0;i<size-4;++i)h=(h^p[i])*16777619u;
 return h;
}
API(bytes) int bytes(){return sizeof(Save);}
API(legacyBytes) int legacyBytes(){return LegacySize;}
API(v2Bytes) int v2Bytes(){return V2Size;}
API(snapshot) Save* snapshot(){
 file=f.training?beforeTraining:s;
 if(!f.training){file.x=f.p.x;file.y=f.p.y;}
 if(file.mode==Defeat||file.hp==0){file.hp=maxHP();file.mp=maxMP();file.mode=Play;file.x=file.y=0;}
 file.records=eg;file.checksum=checksum(file);return &file;
}
bool valid(const Save& a){
 if(checksum(a)!=a.checksum||a.version!=3||a.room<0||a.room>=N||a.job<0||a.job>=Jobs||a.level<1||a.level>220||a.gold<0||a.gold>500000000)return false;
 const auto& r=a.records;
 if(r.worldTier<0||r.worldTier>3||r.bestTowerFloor<0||r.bestTowerFloor>100||r.bestRushTicks<0||
    r.totalKills<0||r.totalKills>1000000000||r.hexaLv<1||r.hexaLv>30||r.transcendLv<0||r.transcendLv>99)return false;
 if(a.adopted<0||a.adopted>=(1<<Pets)||(a.pet&&!unlocked(a.pet,flowerCount(a),a.adopted)))return false;
 for(int i=0;i<N;i++){
  const auto& g=a.flags[i];
  if((g.visited&~1)||(g.done&~1)||(g.flower&~1)||(!g.visited&&(g.done||g.flower||g.mask)))return false;
  for(int k=0;k<8;k++)if(int pos=a.loot[i][k]){
   const auto& m=rooms[i];
   if(!(g.mask&(1<<k))||!(m.goal==Hunt||(m.boss>=0&&k==0))||pos<0||pos/2048>=m.h*96||pos%2048>=m.w*96)return false;
   if(m.open[pos/2048/96*m.w+pos%2048/96]!='1')return false;
  }
 }
 if(a.mode<0||a.mode>Memory||a.npc<0||a.npc>2||a.line<0||a.line>200||a.choice<0||a.choice>3||a.hp<=0||a.hp>100000||a.mp<0||a.mp>100000)return false;
 const auto& room=rooms[a.room];
 if((a.mode==Chat&&(!room.town||a.npc>=room.npcs))||(a.mode==Intro&&a.line>=room.before)||(a.mode==Story&&a.line>=room.after)||(a.mode==Prologue&&a.line>=8))return false;
 if(a.mode==Victory||a.mode==Defeat||(a.mode==Draft&&!a.pending))return false;
 for(int i=0;i<3;i++){int e=a.equipped[i];if(e< -1||e>=Items||(e>=0&&(items[e].slot!=i||!a.owned[e])))return false;}
 for(int p:a.pots)if(p<0||p>999)return false;
 if(!a.flags[a.room].visited||a.relics<0||a.relics>=4096||a.x<0||a.x>3000||a.y<0||a.y>2000)return false;
 return true;
}
API(restore) int restore(int apply,int size=sizeof(Save)){
 if(size==LegacySize){
  if(file.version!=1||checksum(file,LegacySize)!=static_cast<unsigned>(file.pet))return 0;
  file.pet=file.adopted=0;
  for(auto& drops:file.loot)for(int& pos:drops)pos=0;
 }else if(size==V2Size){
  if(file.version!=2||checksum(file,V2Size)!=static_cast<unsigned>(file.records.worldTier))return 0;
 }else if(size!=sizeof(Save))return 0;
 if(size!=sizeof(Save)){
  file.version=3;file.records={};file.checksum=checksum(file);
 }
 if(!valid(file))return 0;
 if(apply){
  eg={};static_cast<Records&>(eg)=file.records;syncAchievements();
  s=file;s.hp=min(s.hp,maxHP());s.mp=min(s.mp,maxMP());startTransition(s.room,false,true);
 }
 return 1;
}
API(inherit) void inherit(int level,int jobId,int gold,int hpPots,int mpPots,int choice){
 begin(0);s.job=clamp(jobId,0,Jobs-1);s.level=clamp(level,1,220);s.gold=clamp(gold,0,100000000);
 s.choice=clamp(choice,0,3);s.pots[0]=clamp(hpPots,0,999);s.pots[2]=clamp(mpPots,0,999);s.hp=maxHP();s.mp=maxMP();
 if(s.choice)show(Intro);
}
API(inheritItem) void inheritItem(int i,int equip){
 if(i<0||i>=Items)return;
 s.owned[i]=1;
 if(equip){s.equipped[items[i].slot]=i;s.hp=maxHP();}
}
API(inheritPets) void inheritPets(int owned,int id){
 s.adopted=owned&((1<<Pets)-1);s.pet=available(id)?id:0;
}
// Narrow host interface. All values are copies, including UI projections and cooldowns.
API(readStat) int readStat(int key,int i){
 switch(key){
 case 0:return s.mode;case 1:return s.room;case 2:return s.level;case 3:return s.gold;case 4:return s.job;case 5:return s.choice;
 case 6:return s.hp;case 7:return maxHP();case 8:return s.mp;case 9:return maxMP();case 10:return s.line;case 11:return s.npc;
 case 12:return s.relics;case 13:return f.area;case 14:return f.training;case 15:return flag().mask;case 16:return gate();
 case 17:return f.near.kind;case 18:return f.near.id;case 19:return dirty;case 20:return f.p.x;case 21:return f.p.y;
 case 22:return f.aim.kind;case 23:return f.aim.p.x;case 24:return f.aim.p.y;case 25:return offer(i);
 case 26:return i>=0&&i<Items?s.owned[i]:0;case 27:return s.equipped[clamp(i,0,2)];case 28:return s.pots[clamp(i,0,3)];
 case 29:return stat(i);case 30:return f.cd[clamp(i,0,4)];case 31:return s.finished;
 case 32:if(i>=0&&i<N){auto g=s.flags[i];return g.visited+g.done*2+g.flower*4;}return 0;
 case 33:return bossId()>=0?f.mobs[0].hp:0;case 34:return f.mobs[0].full;case 35:return f.mobs[0].pattern;case 36:return f.mobs[0].wind;
 case 37:return map().w;case 38:return map().h;case 39:return open(i);case 40:return f.memory;
 case 41:return f.extras[clamp(i,0,3)];case 42:return f.kills;case 43:return flag().done;case 44:return f.comboTime?f.combo:0;
 case 45:{int n=notice;notice=0;return n;}case 46:return f.aim.id;case 47:return f.counter;case 48:return f.frame;
 case 49:return f.mobs[clamp(i,0,11)].hp;case 50:return map().exit;case 51:return map().entry;
 case 52:return npcPoint(clamp(i,0,2)).x;case 53:return npcPoint(clamp(i,0,2)).y;
 case 54:return s.pet;case 55:return f.flowers;case 56:return available(i);
 case 57:return f.guide;case 58:return reward(map().reward);case 59:return reward(125);
 case 60:return open(i)?towards(i):-1;
 case 61:return !f.training&&i>=0&&i<8?s.loot[s.room][i]:0;
 case 62:return i>0&&i<=Pets&&(s.adopted&(1<<(i-1)))!=0;
 case 63:return bossId()>=0&&f.mobs[0].hp?phase(f.mobs[0])+1:0;
 case 64:return int(f.shake*10);
 case 65:{int n=0;for(const auto& b:f.bolts)n+=b.age>0;return n;}
 case 66:return eg.worldTier;case 67:return eg.bestTowerFloor;case 68:return eg.bestRushTicks;
 case 69:return eg.totalKills;case 70:return eg.hexaLv;case 71:return eg.transcendLv;
 case 72:return eg.achievements;case 73:return eg.towerFloor;case 74:return eg.bossRushIdx+1;
 case 75:return eg.bossRushTicks;case 76:return eg.prize;
 case 77:return tierHpPct();case 78:return tierAtkPct();case 79:return tierGoldPct();
 case 80:return hexaCost();case 81:return awakenCost();
 case 82:return f.seqBuff;case 83:return f.seqCd;
 default:return 0;
 }
}
