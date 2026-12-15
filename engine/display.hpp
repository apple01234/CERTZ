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
 sprite(a.sheet,a.u+(a.sheet==2?clockTick/8%4*16:0),a.v,a.w,a.h,a.x-ox-a.size/2,a.y-oy-h,a.size,h);
}
void actor(int i){
 int step=(clockTick/8)%4,breath=(clockTick/31)%2;
 if(i==0){
  bool left=f.face.x<0;int frame=(f.face.y>.68?0:f.face.y<-.68?8:4)+(f.walk?step:breath);
  if(f.attack)frame=15;else if(f.hurt)frame=14;
  shape(3,X(f.p),Y(f.p),17,0,0);
  if(f.shield||f.counter)shape(4,X(f.p),Y(f.p)-18,35,1,0);
  if(!f.iframes||clockTick%6<4)pic(3,frame,4,96,96,f.p+Vec{0,-23},76,76,left&&frame>=4);
  if(f.attack){
   int span=rangeOf(f.action);
   Vec end=f.p+f.face*49+Vec{0,-23};
   if(ranged()&&f.aim.kind==Enemy&&(f.aim.p-f.p).len()<=span)
    shape(5,X(f.p),Y(f.p)-24,X(f.aim.p),Y(f.aim.p)-24,job().family);
   if(f.action){
    pic(10,clamp(23-f.attack,0,24),5,164,108,end,170,118,left);
    if(!f.hit)shape(4,X(f.p),Y(f.p),span*(22-f.attack)/22,2+job().family,f.attack);
   }else pic(9,clamp(22-f.attack,0,19),5,136,104,end,103,78,left);
  }
 }else if(i==17){
  // The plaza basin is the blocked two-cell island south of the guides.
  sprite(38,0,0,218,194,371-ox,385-oy,218,194);
 }else if(i==16){
  bool star=pets[s.pet-1].magnet;
  shape(3,X(f.follower),Y(f.follower),10,0,0);
  pic(25+s.pet,0,1,star?24:26,star?24:20,f.follower+Vec{0,-23.f-breath*3},star?36:39,star?36:30,f.face.x<0);
 }else if(i<=3){
  Vec p=npcPoint(i-1);shape(3,X(p),Y(p),16,0,0);pic(20+i-1,breath,4,96,96,p+Vec{0,-23},74,74);
  shape(6,X(p),Y(p)-59,i-1,(flag().mask>>(i-1))&1,0);
 }else{
  const Foe& a=f.mobs[i-4];bool boss=a.type==3,left=f.p.x<a.p.x;int size=boss?124:69;
  shape(3,X(a.p),Y(a.p),boss?30:16,0,0);
  Vec v=a.p+Vec{0,boss?-36.f:-22.f};
  if(boss)pic(23,(a.wind?12:4)+step,4,256,256,v,size,size,left);
  else pic(4+a.type,step+(a.wind?4:0),4,64,64,v,size,size,left);
  if(a.flash)pic(11,(8-a.flash)*2,4,136,80,v,62,38);
  if(a.shield)shape(4,X(v),Y(v),48,1,0);
  if(!boss)shape(7,X(v),Y(v)-32,a.hp,a.full,a.stun?1:a.bleed?2:a.shock?3:0);
 }
}
API(draw) void draw(int width,int height){
 const auto& m=map();if(redraw)tileMap();
 ox=clamp(int(f.p.x)-width/2,0,max(0,m.w*96-width));oy=clamp(int(f.p.y)-height/2,0,max(0,m.h*96-height));
 if(width>m.w*96)ox=(m.w*96-width)/2;
 if(height>m.h*96)oy=(m.h*96-height)/2;
 terrain(-2,ox,oy,clockTick/13%4);
 if(!f.training){
  if(m.prev>=0)shape(8,X(center(m.entry)),Y(center(m.entry)),0,0,0);
  Vec out=center(m.exit);
  pic(12+clockTick/6%8,0,1,64,64,out,80,80);
  shape(8,X(out),Y(out),gate()?1:2,0,0);
  if(s.room==Book)shape(9,X(center(f.extras[3])),Y(center(f.extras[3])),0,0,0);
  if(s.room==Last)pic(24,0,1,640,360,center(m.focus)+Vec{113,-78},174,98);
  if(m.goal==Collect&&!flag().done)for(int i=0;i<m.need;i++)if(!(flag().mask&(1<<i)))
   pic(8,clockTick/8%4,4,16,16,center(f.extras[i]),40,40);
 }
 for(auto& a:f.mobs)if(a.hp&&a.wind)warn(a);
 // Painter's order by foot position, with overhead props fading near the player.
 struct Entry{int id,y;};Entry depth[256];int n=0;
 auto add=[&](int id,int y){int j=n++;while(j&&depth[j-1].y>y){depth[j]=depth[j-1];--j;}depth[j]={id,y};};
 if(f.area==0)add(17,576);
 else for(int i=0;i<m.props;i++){const Prop& p=decor[m.prop+i];add(-1-i,p.y);}
 for(int i=0;i<m.npcs;i++)add(1+i,npcPoint(i).y);
 for(int i=0;i<12;i++)if(f.mobs[i].hp)add(i+4,f.mobs[i].p.y);
 if(s.pet)add(16,f.follower.y);
 add(0,f.p.y);
 for(int j=0;j<n;j++){int id=depth[j].id;if(id<0)drawProp(decor[m.prop-1-id]);else actor(id);}
 // Markers stay legible even under a canopy at the edge of a clearing.
 if(!f.training){
  if(f.guide){
   int k=f.memory;
   while(f.dist[k]>0&&f.dist[k]<999){
    int next=towards(k);if(k==next)break;
    Vec p=center(k),q=center(next);
    if(f.dist[next]==0){
     if((q-f.p).len()>24)shape(13,X(q),Y(q),X(f.p),Y(f.p),f.frame);
     else q=f.p+(p-f.p).unit()*22;
    }
    shape(13,X(p),Y(p),X(q),Y(q),f.frame);k=next;
   }
  }
  for(int pos:s.loot[s.room])if(pos)pic(25,0,1,32,32,coinPoint(pos)+Vec{0,-8},32,32);
  if(!flag().flower){
   Vec flower=center(f.memory);
   pic(7,clockTick/9%4,4,16,16,flower,38,38);
   if(f.guide&&f.near.kind!=Flower)shape(14,X(flower),Y(flower),0,0,0);
  }
 }
 for(auto& a:f.hits)if(a.age)shape(10,X(a.p),Y(a.p)-88+a.age,a.value,a.style,a.age);
 if(f.aim.kind&&(!f.guide||f.aim.kind==Enemy)){Vec v=f.aim.p;shape(11,X(v),Y(v)-(f.aim.kind==Resident?88:45),clockTick/14%2,f.aim.kind,0);}
 shape(12,X(f.p),Y(f.p),f.hurt,f.frame,m.water);
}
