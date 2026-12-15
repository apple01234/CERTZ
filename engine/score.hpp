// “절벽 위의 별” — original D-major / B-minor variations, 22.05 kHz mono.
// Schedule eighth notes from the same clock used to synthesize the samples.
constexpr int lead[8][8]={
 {6,0,9,8,0,5,4,0},{3,5,0,6,0,0,2,0},
 {1,0,5,4,0,3,2,0},{-1,2,0,4,0,0,5,0},
 {6,0,9,11,0,10,9,0},{8,6,0,5,0,3,5,0},
 {4,0,2,3,0,1,-1,0},{1,0,0,0,0,0,0,0}};
constexpr int roads[3][4][8]={
 {{3,5,6,0,5,0,3,0},{4,0,2,0,1,0,-1,1},{2,3,2,0,-1,0,1,0},{-3,0,1,0,2,3,5,0}},
 {{6,2,3,2,6,2,3,5},{8,4,5,4,8,4,5,6},{9,5,6,5,7,5,6,8},{9,8,6,4,3,2,-1,2}},
 {{9,0,8,0,0,4,0,0},{5,0,3,0,2,0,0,0},{4,0,1,2,3,0,0,4},{2,0,-1,0,0,1,0,0}}};
constexpr int root[4][8]={{-3,-6,1,-2,-3,-6,-2,1},{-6,-3,-5,-2,-6,-4,-3,-2},{-3,-1,-6,-2,-3,-5,-2,-6},{1,-2,-3,-6,1,-3,-2,1}};
constexpr int arps[4][8]={{0,4,9,7,4,7,9,4},{0,7,4,2,9,7,4,2},{7,4,2,4,0,4,9,4},{0,2,4,9,7,9,4,2}};
// Freestanding parabolic sine approximation on phase x in cycles.
float fastSin(float x){
 float t=x-int(x);
 if(t<0)t+=1.f;
 float p=t*2.f-1.f;
 float y=4.f*p*(1.f-absFloat(p));
 return y*(.775f+.225f*absFloat(y));
}
float wave(float x,int instrument){
 float t=x-int(x);
 if(t<0)t+=1.f;
 float tri=t<.5f?t*4-1:3-t*4;
 if(instrument==1)return ((t<.25f?1.f:-.33f)+tri)*.5f;
 if(instrument==2)return (t<.5f?.5f:-.5f)+tri*.35f;
 return tri;
}
float freq(int degree,int transpose){
 constexpr float scale[]={293.665f,329.628f,369.994f,391.995f,440.f,493.883f,554.365f};
 degree+=transpose;float multiple=1;
 while(degree<1){degree+=7;multiple*=.5f;}
 while(degree>7){degree-=7;multiple*=2;}
 return scale[degree-1]*multiple;
}
float pcm[10000];
float echoBuf[512];
int echoPos=0;
unsigned drumNoise=8123;
API(beatLength) int beatLength(int theme){
 constexpr int tempo[]={78,98,84,126,158,71,104,108,68,136};
 return 661500/tempo[clamp(theme,0,9)];
}
API(score) float* score(int theme,int beat){
 theme=clamp(theme,0,9);beat&=127;
 int n=beatLength(theme),bar=(beat/8)%8,k=beat%8,verse=beat/64;
 bool fight=theme==3||theme==4||theme==9;
 int harmony=fight?1:theme==5||theme==8?3:theme%3;
 int base=root[harmony][bar],shift=theme==7?3:theme==6?-2:theme==9?-3:0;
 int note=lead[bar][k];
 if(bar>=2&&bar<=5&&theme!=0&&theme!=8)note=roads[fight?1:theme==6||theme==5?2:0][bar-2][k];
 if(verse&&bar>0&&bar<7&&note)note+=bar%2?2:-2;
 if(fight&&!note)note=base+arps[1][k]+3;
 float tune=freq(note,shift),arp=freq(base+arps[(verse+theme)%4][k],shift),bass=freq(base-7,shift);
 float lpBass=0.f,lpArp=0.f,lpNoise=0.f;
 float arpCut=fight?.38f:.24f;
 for(int i=0;i<n;i++){
  float t=i/22050.f,u=float(i)/n,fade=1-u;
  float env=(i<66?i/66.f:1.f)*(i>n-120?(n-i)/120.f:1.f);
  float rawArp=wave(t*arp,theme==5?0:1);
  lpArp+=arpCut*(rawArp-lpArp);
  float v=lpArp*.125f*fade;
  if(note){
   float vib=1.f+.0035f*fastSin(t*5.5f)*u;
   v+=wave(t*tune*vib,fight?2:0)*.28f*(1-.52f*u);
   v+=wave(t*tune*2.005f,1)*.088f*fade*fade;
  }
  if(k%2==0||fight){
   float rawBass=wave(t*bass*(k%2?2:1),0);
   lpBass+=.18f*(rawBass-lpBass);
   v+=lpBass*.23f*fade;
  }
  if(beat>=2&&lead[(beat-2)/8%8][(beat-2)%8])v+=wave(t*freq(lead[(beat-2)/8%8][(beat-2)%8],shift)*2,0)*.052f*fade;
  if(fight||theme==1||theme==7){
   drumNoise=drumNoise*1664525u+1013904223u;
   float hiss=float(drumNoise>>16)/32768-1;
   lpNoise+=(k%4==2?.42f:.65f)*(hiss-lpNoise);
   if(k%4==0)v+=wave(t*(130-165*t),0)*.27f*fade*fade;
   else v+=lpNoise*(k%4==2?.15f:.052f)*fade*fade*fade*fade;
  }
  float wet=echoBuf[echoPos];
  echoBuf[echoPos]=v*.55f+wet*.28f;
  echoPos=(echoPos+1)&511;
  float mixed=(v+wet*(fight?.12f:.18f))*env;
  // Soft saturation guarantees strict (-1, 1) bounds without harsh digital clipping.
  pcm[i]=mixed/(1.f+absFloat(mixed)*.45f);
 }
 return pcm;
}
API(theme) int theme(){
 if(!s.version||s.mode==Prologue||s.mode==Choice)return 0;
 if(s.mode==Ending)return 8;
 if(s.mode==Defeat||(f.area>=64&&f.area<=68))return 5;
 if(bossId()>=0&&f.mobs[0].hp)return phase(f.mobs[0])?4:9;
 if(f.aim.kind==Enemy)return 3;
 if(f.area>=Snow)return 6;
 if(f.area>=69)return 7;
 return map().town?1:2;
}
