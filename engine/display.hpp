int ox,oy;
int X(Vec p){return int(p.x)-ox;}
int Y(Vec p){return int(p.y)-oy;}
void pic(int id,int frame,int columns,int w,int h,Vec p,int width,int height,bool flip=false){
 sprite(id,(frame%columns)*w,(frame/columns)*h,w,h,X(p)-width/2,Y(p)-height/2,flip?-width:width,height);
}
void tileMap(){
 const auto& m=map();int j=m.layer;
 terrain(-1,m.w*96,m.h*96,f.area);
 if(f.area==0){redraw=0;return;}
 for(int k=0;k<3;k++){
  int n=m.w*m.h*16;
  for(int t=0;t<n;){int len=tiles[j++],id=tiles[j++];
   if(id>=0)terrain(t,len,id,k);
   t+=len;
  }
 }
 redraw=0;
}
void warn(const Foe& a){
 int p=a.pattern;
 if(lane(p)){Vec v=laneEnd(a);shape(1,X(a.p),Y(a.p),X(v),Y(v),laneWidth(p));}
 else if(ring(p))shape(2,X(a.p),Y(a.p),182,69,a.wind);
 else for(int i=0;i<fields(p);i++){
  Vec v=centerOf(a,i);shape(2,X(v),Y(v),radius(p),0,a.wind);
 }
}
void drawProp(const Prop& a){
 int h=a.size*a.h/a.w;
 int animU=a.u;
 if(a.sheet==2){
  int fIdx=atlas::sampleFrame(atlas::CollectibleStar,clockTick,tuning.animSpeedPct);
  animU+=fIdx*16;
 }
 sprite(a.sheet,animU,a.v,a.w,a.h,a.x-ox-a.size/2,a.y-oy-h,a.size,h);
}
void actor(int i){
 int breath=(clockTick/31)%2;
 bool dbg=tuning.atlasDebug!=0;
 if(i==0){
  bool left=f.face.x<0;
  atlas::ClipId clip;
  if(f.attack)clip=atlas::HeroAttack;
  else if(f.hurt)clip=atlas::HeroHurt;
  else if(f.face.y>.68f)clip=f.walk?atlas::HeroWalkDown:atlas::HeroIdleDown;
  else if(f.face.y<-.68f)clip=f.walk?atlas::HeroWalkUp:atlas::HeroIdleUp;
  else clip=f.walk?atlas::HeroWalkSide:atlas::HeroIdleSide;
  bool flipHero=left&&(clip==atlas::HeroIdleSide||clip==atlas::HeroWalkSide||clip==atlas::HeroIdleUp||clip==atlas::HeroWalkUp||clip==atlas::HeroAttack||clip==atlas::HeroHurt);
  shape(3,X(f.p),Y(f.p),17,0,0);
  if(f.seqBuff)shape(16,X(f.p),Y(f.p)-18,f.seqBuff,job().family,f.frame);
  if(f.shield||f.counter)shape(4,X(f.p),Y(f.p)-18,35,1,0);
  if(!f.iframes||clockTick%6<4){
   Vec hp=f.p+Vec{0,-23};
   atlas::drawClip(clip,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(hp),Y(hp),76,76,flipHero,-1,dbg);
  }
  if(f.attack){
   int span=rangeOf(f.action);
   Vec end=f.p+f.face*49+Vec{0,-23};
   if(ranged()&&f.aim.kind==Enemy&&(f.aim.p-f.p).lenSq()<=float(span*span))
    shape(5,X(f.p),Y(f.p)-24,X(f.aim.p),Y(f.aim.p)-24,job().family);
   if(f.action){
    atlas::drawManualFrame(atlas::SlashSkill,clamp(23-f.attack,0,24),tuning.spriteScalePct,X(end),Y(end),170,118,left);
    if(!f.hit)shape(4,X(f.p),Y(f.p),span*(22-f.attack)/22,2+job().family,f.attack);
    shape(17,X(f.p),Y(f.p)-22,job().family,f.action,f.attack);
   }else{
    atlas::drawManualFrame(atlas::SlashBasic,clamp(22-f.attack,0,19),tuning.spriteScalePct,X(end),Y(end),103,78,left);
   }
  }
 }else if(i==17){
  // The plaza basin is the blocked two-cell island south of the guides.
  sprite(38,0,0,218,194,371-ox,385-oy,218,194);
 }else if(i==16){
  bool star=pets[s.pet-1].magnet;
  shape(3,X(f.follower),Y(f.follower),10,0,0);
  pic(25+s.pet,0,1,star?24:26,star?24:20,f.follower+Vec{0,-23.f-breath*3},star?36:39,star?36:30,f.face.x<0);
 }else if(i<=3){
  Vec p=npcPoint(i-1);shape(3,X(p),Y(p),16,0,0);
  Vec np=p+Vec{0,-23};
  atlas::drawClip(atlas::NpcIdle,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(np),Y(np),74,74,false,20+i-1,dbg);
  shape(6,X(p),Y(p)-59,i-1,(flag().mask>>(i-1))&1,0);
 }else{
  const Foe& a=f.mobs[i-4];bool boss=a.type==3,left=f.p.x<a.p.x;int size=boss?124:69;
  shape(3,X(a.p),Y(a.p),boss?30:16,0,0);
  Vec v=a.p+Vec{0,boss?-36.f:-22.f};
  if(boss){
   atlas::drawClip(a.wind?atlas::BossWindup:atlas::BossWalk,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(v),Y(v),size,size,left,23,dbg);
  }else{
   atlas::drawClip(a.wind?atlas::MobWindup:atlas::MobWalk,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(v),Y(v),size,size,left,4+a.type,dbg);
  }
  if(a.flash)atlas::drawManualFrame(atlas::HitSpark,(8-a.flash)*2,tuning.spriteScalePct,X(v),Y(v),62,38,false);
  if(a.shield)shape(4,X(v),Y(v),48,1,0);
  if(boss&&(a.stun||a.frost||a.shock||a.bleed||a.burn))
   shape(4,X(v),Y(v),54,a.stun?1:a.frost?6:a.shock?4:2,12);
  if(!boss)shape(7,X(v),Y(v)-32,a.hp,a.full,a.stun?1:(a.bleed||a.burn)?2:(a.shock||a.frost)?3:0);
 }
}
API(draw) void draw(int width,int height){
 const auto& m=map();if(redraw)tileMap();
 int sx=0,sy=0;
 if(f.shake>0&&motionEnabled&&tuning.shakeScalePct>0){
  int mag=max(1,int(f.shake));
  sx=((clockTick*37%11)-5)*mag/5;
  sy=((clockTick*53%11)-5)*mag/5;
 }
 Vec view=f.camInit?f.cam:f.p;
 ox=clamp(int(view.x)-width/2,0,max(0,m.w*96-width))+sx;
 oy=clamp(int(view.y)-height/2,0,max(0,m.h*96-height))+sy;
 if(width>m.w*96)ox=(m.w*96-width)/2+sx;
 if(height>m.h*96)oy=(m.h*96-height)/2+sy;
 terrain(-2,ox,oy,clockTick/13%4);
 if(!f.training){
  if(m.prev>=0)shape(8,X(center(m.entry)),Y(center(m.entry)),0,0,0);
  Vec out=center(m.exit);
  // Packed 512x64 portal_atlas.png (8 frames x 64x64) driven by atlas::PortalSpin
  atlas::drawClip(atlas::PortalSpin,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(out),Y(out),80,80,false,12,tuning.atlasDebug!=0);
  shape(8,X(out),Y(out),gate()?1:2,0,0);
  if(s.room==Book)shape(9,X(center(f.extras[3])),Y(center(f.extras[3])),0,0,0);
  if(s.room==Last)pic(24,0,1,640,360,center(m.focus)+Vec{113,-78},174,98);
  if(m.goal==Collect&&!flag().done)for(int i=0;i<m.need;i++)if(!(flag().mask&(1<<i))){
   Vec cp=center(f.extras[i]);
   atlas::drawClip(atlas::CollectibleStar,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(cp),Y(cp),40,40,false,8,false);
  }
 }
 for(auto& a:f.mobs)if(a.hp&&a.wind)warn(a);
 for(const auto& g:f.ghosts)if(g.age)shape(4,X(g.p),Y(g.p)-20,14+g.age,6,g.age);
 // Painter's order by foot position, with overhead props fading near the player.
 struct Entry{int id,y;};Entry depth[256];int n=0;
 auto add=[&](int id,int y){if(n>=256)return;int j=n++;while(j&&depth[j-1].y>y){depth[j]=depth[j-1];--j;}depth[j]={id,y};};
 if(f.area==0)add(17,576);
 else for(int i=0;i<m.props;i++){const Prop& p=decor[m.prop+i];add(-1-i,p.y);}
 for(int i=0;i<m.npcs;i++)add(1+i,npcPoint(i).y);
 for(int i=0;i<12;i++)if(f.mobs[i].hp)add(i+4,f.mobs[i].p.y);
 if(s.pet)add(16,f.follower.y);
 add(0,f.p.y);
 for(int j=0;j<n;j++){int id=depth[j].id;if(id<0)drawProp(decor[m.prop-1-id]);else actor(id);}
 for(const auto& b:f.bolts)if(b.age){
  Vec tail=b.p-b.v*1.8f;
  shape(5,X(tail),Y(tail),X(b.p),Y(b.p),b.style?b.style:1);
 }
 // Markers stay legible even under a canopy at the edge of a clearing.
 if(!f.training){
  if(f.guide){
   int k=f.memory;
   while(f.dist[k]>0&&f.dist[k]<999){
    int next=towards(k);if(k==next)break;
    Vec p=center(k),q=center(next);
    if(f.dist[next]==0){
     if((q-f.p).lenSq()>576.f)shape(13,X(q),Y(q),X(f.p),Y(f.p),f.frame);
     else q=f.p+(p-f.p).unit()*22;
    }
    shape(13,X(p),Y(p),X(q),Y(q),f.frame);k=next;
   }
  }
  for(int pos:s.loot[s.room])if(pos)pic(25,0,1,32,32,coinPoint(pos)+Vec{0,-8},32,32);
  if(!flag().flower){
   Vec flower=center(f.memory);
   atlas::drawClip(atlas::CollectibleStar,clockTick,tuning.animSpeedPct,tuning.spriteScalePct,X(flower),Y(flower),38,38,false,7,false);
   if(f.guide&&f.near.kind!=Flower)shape(14,X(flower),Y(flower),0,0,0);
  }
 }
 for(auto& a:f.hits)if(a.age)shape(10,X(a.p),Y(a.p)-76-a.line*19+(a.age/2),a.value,a.style,a.age);
 if(f.aim.kind&&(!f.guide||f.aim.kind==Enemy)){Vec v=f.aim.p;shape(11,X(v),Y(v)-(f.aim.kind==Resident?88:45),clockTick/14%2,f.aim.kind,0);}
 shape(12,X(f.p),Y(f.p),f.hurt,f.frame,m.water);
 if(f.originTimer)shape(15,f.originTimer,f.originFamily,X(f.originCenter),Y(f.originCenter),f.hitFlash);
 if(f.seqBuff)shape(18,f.seqBuff,job().family,f.frame,0,0);
}
