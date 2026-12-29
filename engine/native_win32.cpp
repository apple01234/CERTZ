// ============================================================================
// SERTZ — 기억의 서약 : 100% Native Standalone Windows C++20 Engine
// ============================================================================
// ZERO web browser, ZERO WebView, ZERO WASM, ZERO localhost server.
// Compiles engine/game.cpp directly to x86-64 native machine code and renders
// crisp pixel art via Windows GDI+ with high-quality 44.1kHz WAV BGM (WinMM).
// ============================================================================
#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objidl.h>
#include <gdiplus.h>
#include <mmsystem.h>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>
#include <unordered_map>
#include <cmath>

// Include the complete C++20 SERTZ game simulation directly (native x64)!
#undef near
#undef far
#undef OUT
#undef min
#undef max
#include "game.cpp"
#include "world_meta.inc"
#include "gl_afterlight.hpp"
#include "audio_mixer.hpp"

using namespace Gdiplus;

namespace native {

constexpr int LOGICAL_W = 960;
constexpr int LOGICAL_H = 540;

HWND hwnd = nullptr;
std::wstring baseDir;
Bitmap* backBuf = nullptr;
Graphics* backG = nullptr;
Bitmap* groundBuf = nullptr;
Graphics* groundG = nullptr;
int groundW = 0, groundH = 0;

std::unordered_map<std::wstring, Bitmap*> texCache;
Bitmap* art[48]{};
Bitmap* classCards[5]{};
Bitmap* originCutins[5]{};
Bitmap* titleImg = nullptr;
Bitmap* bossArenaImg = nullptr;
Bitmap* portraitHaru = nullptr;

int loadedArea = -1;
int heroScreenX = 0, heroScreenY = 0;
bool started = false;
bool pickingClass = false;
int selectedClass = 0;
int lastLevelSeen = 1;
bool titleVoiced = false;
bool hasSaveFile = false;
bool bgmMuted = false;
int currentBgmTrack = -1; // 0=main, 1=boss, 2=snowrika_cernium, 3=joseon
int manualBgmTrack = -1;  // -1=auto by chapter/boss, 0..3=manual [N] jukebox
int lastOriginVoiceFrame = -999;
int lastSeqVoiceFrame = -999;
bool prologueVoiced = false;
int lastModeForVoice = -1;
bool pauseMenu = false;
bool isFullscreen = false;
RECT savedWinRect{100, 100, 1380, 820};
int bgmToastTimer = 0;
std::wstring bgmToastText;
glfx::Context glCtx{};
audio::Mixer mixer{};
int lastBossIntroArea = -1;
int bossBannerTimer = 0;
std::wstring bossBannerTitle;
bool editorOpen = false;
bool collisionGrid = false;
int keyMask = 0;
int lastTickPress = 0;

std::wstring utf8ToWide(const char* s){
 if(!s || !*s) return L"";
 int len = MultiByteToWideChar(CP_UTF8, 0, s, -1, nullptr, 0);
 if(len <= 0) return L"";
 std::wstring w(len - 1, L'\0');
 MultiByteToWideChar(CP_UTF8, 0, s, -1, w.data(), len);
 return w;
}

std::wstring assetPath(const std::wstring& rel){
 return baseDir + L"\\" + rel;
}

Bitmap* loadTexture(const std::wstring& rel){
 auto it = texCache.find(rel);
 if(it != texCache.end()) return it->second;
 std::wstring full = assetPath(rel);
 Bitmap* bmp = new Bitmap(full.c_str());
 if(bmp->GetLastStatus() != Ok){
  delete bmp;
  bmp = nullptr;
 }
 texCache[rel] = bmp;
 return bmp;
}

int desiredBgmTrack(){
 if(manualBgmTrack >= 0) return manualBgmTrack;
 if(!started) return 0;
 if(eg.towerFloor > 0) return (eg.towerFloor % 5 == 0) ? 4 : 7;
 if(bossId() >= 0 && f.mobs[0].hp > 0) return f.area >= 100 ? 4 : 1;
 if(map().town && f.area > 0) return 8;
 if(f.area >= 110) return 2;
 if(f.area >= 100) return 4;
 if(f.area >= 85) return 2;
 if(f.area >= 60) return 6;
 if(f.area >= 35) return 3;
 if(f.area >= 20) return 5;
 return 0;
}

void startBgmTrack(int track){
 if(bgmMuted){ mixer.muted = true; currentBgmTrack = -1; return; }
 mixer.muted = false;
 if(track == currentBgmTrack) return;
 currentBgmTrack = track;
 static const wchar_t* rels[9] = {
  L"oath\\bgm\\main_theme.wav",
  L"oath\\bgm\\boss_theme.wav",
  L"oath\\bgm\\snowrika_cernium_theme.wav",
  L"oath\\bgm\\joseon_theme.wav",
  L"oath\\bgm\\final_zero_theme.wav",
  L"oath\\bgm\\edeliona_dark_theme.wav",
  L"oath\\bgm\\neocity_cyber_theme.wav",
  L"oath\\bgm\\infinite_tower_theme.wav",
  L"oath\\bgm\\esteban_kingdom_theme.wav"
 };
 static const wchar_t* titles[9] = {
  L"♪ 라일락 월드 — 기억의 서약 (Main Theme)",
  L"♪ 어둠의 군단 결전 (Boss Theme)",
  L"♪ 스노리카 · 신의도시 세르니움 (Celestial Theme)",
  L"♪ 조선시대 왕국 — 안개 너머의 궁 (Joseon Theme)",
  L"♪ 최종장 — 제로세계의 심판 (Final Climax)",
  L"♪ 에델리오나 — 어둠의 군단 성채 (Dark Legion)",
  L"♪ 그랜드플래닛 · 네오시티 & 리버스사이버 (Neo City)",
  L"♪ 무한의 탑 — 천공의 첨탑 (Infinite Tower)",
  L"♪ 에스테반 왕국 — 황금 광장 (Esteban Capital)"
 };
 int tIdx = clamp(track, 0, 8);
 bgmToastText = titles[tIdx];
 bgmToastTimer = 210;
 mixer.setBgm(assetPath(rels[tIdx]));
}

void startBgm(){
 mixer.muted = false;
 currentBgmTrack = -1;
 startBgmTrack(desiredBgmTrack());
}

void stopBgm(){
 currentBgmTrack = -1;
 mixer.muted = true;
}

void playVoice(const wchar_t* rel){
 if(bgmMuted) return;
 mixer.playOneShot(assetPath(rel), 1.15f);
}

void playSfx(int k){
 if(bgmMuted) return;
 static const wchar_t* sfxFiles[6] = {
  L"oath\\sfx\\sfx_ui.wav",
  L"oath\\sfx\\sfx_slash.wav",
  L"oath\\sfx\\sfx_hurt.wav",
  L"oath\\sfx\\sfx_pickup.wav",
  L"oath\\sfx\\sfx_dash.wav",
  L"oath\\sfx\\sfx_skill.wav"
 };
 int idx = k <= 0 ? 0 : k == 1 ? 1 : k == 2 ? 2 : k == 3 ? 3 : k == 4 ? 4 : 5;
 mixer.playOneShot(assetPath(sfxFiles[idx]), 0.65f);
}

void toggleFullscreen(){
 if(!hwnd) return;
 DWORD style = (DWORD)GetWindowLongW(hwnd, GWL_STYLE);
 if(!isFullscreen){
  GetWindowRect(hwnd, &savedWinRect);
  MONITORINFO mi{}; mi.cbSize = sizeof(mi);
  if(GetMonitorInfoW(MonitorFromWindow(hwnd, MONITOR_DEFAULTTOPRIMARY), &mi)){
   SetWindowLongW(hwnd, GWL_STYLE, style & ~WS_OVERLAPPEDWINDOW);
   SetWindowPos(hwnd, HWND_TOP,
    mi.rcMonitor.left, mi.rcMonitor.top,
    mi.rcMonitor.right - mi.rcMonitor.left,
    mi.rcMonitor.bottom - mi.rcMonitor.top,
    SWP_NOOWNERZORDER | SWP_FRAMECHANGED);
   isFullscreen = true;
  }
 }else{
  SetWindowLongW(hwnd, GWL_STYLE, style | WS_OVERLAPPEDWINDOW);
  SetWindowPos(hwnd, nullptr,
   savedWinRect.left, savedWinRect.top,
   savedWinRect.right - savedWinRect.left,
   savedWinRect.bottom - savedWinRect.top,
   SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_FRAMECHANGED);
  isFullscreen = false;
 }
}

void loadCoreAssets(){
 const wchar_t* names[12] = {
  L"oath\\art\\Overworld.png",
  L"oath\\art\\objects.png",
  L"oath\\art\\cv_torch.png",
  L"oath\\art\\haru.png",
  L"oath\\art\\thought.png",
  L"oath\\art\\deckhand.png",
  L"oath\\art\\dokkaebi.png",
  L"oath\\art\\memory_flower.png",
  L"oath\\art\\save_star.png",
  L"oath\\art\\sword-slash.png",
  L"oath\\art\\double-slash.png",
  L"oath\\art\\hit-spark.png"
 };
 for(int i = 0; i < 12; ++i) art[i] = loadTexture(names[i]);
 art[12] = loadTexture(L"oath\\art\\portal_atlas.png");
 art[24] = loadTexture(L"oath\\night.png");
 art[25] = loadTexture(L"assets\\item_coin.png");
 art[37] = loadTexture(L"oath\\art\\square.png");
 art[38] = loadTexture(L"oath\\art\\basin.png");

 titleImg = loadTexture(L"oath\\kingdom.png");
 bossArenaImg = loadTexture(L"oath\\art\\boss_arena.png");
 portraitHaru = loadTexture(L"assets\\npcportrait\\npc_haru.png");

 const wchar_t* clsFiles[5] = {
  L"oath\\art\\class-warrior.png",
  L"oath\\art\\class-ranger.png",
  L"oath\\art\\class-mage.png",
  L"oath\\art\\class-thief.png",
  L"oath\\art\\class-pirate.png"
 };
 for(int i = 0; i < 5; ++i) classCards[i] = loadTexture(clsFiles[i]);

 const wchar_t* cutinFiles[5] = {
  L"oath\\art\\origin-warrior.png",
  L"oath\\art\\origin-ranger.png",
  L"oath\\art\\origin-mage.png",
  L"oath\\art\\origin-thief.png",
  L"oath\\art\\origin-pirate.png"
 };
 for(int i = 0; i < 5; ++i) originCutins[i] = loadTexture(cutinFiles[i]);

 for(int i = 0; i < Pets; ++i){
  std::wstring p = L"assets\\" + utf8ToWide(petIcons[i]) + L".png";
  art[26 + i] = loadTexture(p);
 }
}

void ensureAreaAssets(int area){
 if(area == loadedArea || area < 0 || area >= N) return;
 loadedArea = area;
 for(int i = 0; i < 3; ++i){
  if(stageNpcArt[area][i][0]){
   art[20 + i] = loadTexture(L"oath\\art\\" + utf8ToWide(stageNpcArt[area][i]) + L".png");
  }else{
   art[20 + i] = nullptr;
  }
 }
 if(stageBossSprite[area][0]){
  art[23] = loadTexture(L"assets\\story-bosses\\" + utf8ToWide(stageBossSprite[area]) + L".png");
 }else{
  art[23] = nullptr;
 }
}

void saveGameToDisk(){
 std::wstring path = baseDir + L"\\save.bin";
 FILE* fp = _wfopen(path.c_str(), L"wb");
 if(!fp) return;
 Save* snap = snapshot();
 fwrite(snap, 1, sizeof(Save), fp);
 fclose(fp);
 hasSaveFile = true;
}

bool loadGameFromDisk(){
 std::wstring path = baseDir + L"\\save.bin";
 FILE* fp = _wfopen(path.c_str(), L"rb");
 if(!fp) return false;
 Save tmp{};
 size_t rd = fread(&tmp, 1, sizeof(Save), fp);
 fclose(fp);

 file = tmp;
 if(!restore(1, int(rd)))return false;
 if(rd!=V2Size)return true;
 // v2 stored progression separately. New saves include it in the checked slot.
 struct LegacyEndgame {
  int worldTier,towerFloor,bestTowerFloor,bossRushIdx,bossRushTicks,bestRushTicks,totalKills,hexaLv,transcendLv,achievements;
 };
 std::wstring egPath = baseDir + L"\\endgame.bin";
 FILE* efp = _wfopen(egPath.c_str(), L"rb");
 if(efp){
  LegacyEndgame et{};
  if(fread(&et, 1, sizeof(LegacyEndgame), efp) == sizeof(LegacyEndgame)){
   eg.worldTier = clamp(et.worldTier, 0, 3);
   eg.bestTowerFloor = clamp(et.bestTowerFloor, 0, 100);
   eg.bestRushTicks = max(0, et.bestRushTicks);
   eg.totalKills = clamp(et.totalKills, 0, 1000000000);
   eg.hexaLv = clamp(et.hexaLv, 1, 30);
   eg.transcendLv = clamp(et.transcendLv, 0, 99);
   syncAchievements();
  }
  fclose(efp);
 }
 return true;
}

void checkSaveExists(){
 std::wstring path = baseDir + L"\\save.bin";
 DWORD attr = GetFileAttributesW(path.c_str());
 hasSaveFile = (attr != INVALID_FILE_ATTRIBUTES);
}

void drawTextShadow(Graphics& g, const std::wstring& txt, float x, float y, float size, Color col, bool center = false){
 FontFamily fam(L"Malgun Gothic");
 Font font(&fam, size, FontStyleBold, UnitPixel);
 StringFormat fmt;
 if(center) fmt.SetAlignment(StringAlignmentCenter);
 SolidBrush sh(Color(210, 8, 10, 22));
 SolidBrush fg(col);
 g.DrawString(txt.c_str(), -1, &font, PointF(x + 1.5f, y + 1.5f), &fmt, &sh);
 g.DrawString(txt.c_str(), -1, &font, PointF(x, y), &fmt, &fg);
}

void drawHQ(Graphics& g, Bitmap* bmp, const Rect& dst){
 if(!bmp) return;
 InterpolationMode prev = g.GetInterpolationMode();
 g.SetInterpolationMode(InterpolationModeHighQualityBicubic);
 g.DrawImage(bmp, dst);
 g.SetInterpolationMode(prev);
}

void launchSelectedClass(int cls){
 pickingClass = false;
 started = true;
 begin(clamp(cls, 0, 4));
 s.choice = 1;   // Prevent Prologue -> Choice infinite loop bug!
 s.mode = Play;  // Enter the sunlit AAA HD-2D Royal Plaza immediately!
 lastLevelSeen = s.level;
 lastModeForVoice = Play;
 playVoice(L"oath\\voice\\voice_class_pick.wav");
 bgmToastText = L"모험 시작! 별빛 광장에서 기억의 서약이 깨어납니다";
 bgmToastTimer = 220;
}

void renderAmbientParticles(Graphics& g){
 bool boss = (bossId() >= 0 && f.mobs[0].hp > 0);
 bool snow = (f.area >= 110);
 for(int i = 0; i < (snow ? 48 : 28); ++i){
  int px = (i * 137 + clockTick * (snow ? 1 : (i % 2 ? 1 : 2))) % LOGICAL_W;
  int py = snow
   ? ((i * 89 + clockTick * 2) % LOGICAL_H)
   : (LOGICAL_H - ((i * 73 + clockTick * (boss ? 2 : 1)) % LOGICAL_H));
  BYTE a = (BYTE)(boss ? 150 : snow ? 190 : 120);
  Color c = boss ? Color(a, 255, 118, 68)
          : snow ? Color(a, 232, 248, 255)
          : (i % 2 ? Color(a, 255, 228, 148) : Color(a, 212, 168, 255));
  SolidBrush br(c);
  int sz = (i % 3 == 0) ? 4 : 2;
  g.FillEllipse(&br, px, py, sz, sz);
 }
}

void renderTitle(Graphics& g){
 SolidBrush bg(Color(255, 11, 14, 34));
 g.FillRectangle(&bg, 0, 0, LOGICAL_W, LOGICAL_H);
 drawHQ(g, titleImg, Rect(0, 0, LOGICAL_W, LOGICAL_H));
 renderAmbientParticles(g);
 LinearGradientBrush grad(Gdiplus::Point(0, 220), Gdiplus::Point(0, LOGICAL_H), Color(0, 8, 10, 24), Color(242, 8, 10, 24));
 g.FillRectangle(&grad, 0, 220, LOGICAL_W, LOGICAL_H - 220);

 drawTextShadow(g, L"SERTZ — 기억의 서약", LOGICAL_W / 2.f, 294.f, 48.f, Color(255, 255, 234, 176), true);
 drawTextShadow(g, L"v2.0 AAA HD-2D Edition · OpenGL/GLSL 2.5D · 한국어 풀더빙 18종 · 9종 WAV OST", LOGICAL_W / 2.f, 354.f, 15.f, Color(255, 214, 204, 252), true);

 // Clickable AAA Gold Button: Start Adventure
 int bx = hasSaveFile ? (LOGICAL_W / 2 - 226) : (LOGICAL_W / 2 - 120), by = 414, bw = 216, bh = 52;
 LinearGradientBrush btnG(Gdiplus::Point(bx, by), Gdiplus::Point(bx, by + bh), Color(235, 68, 46, 128), Color(245, 32, 22, 72));
 Pen btnRim(Color(255, 248, 216, 134), 2.5f);
 g.FillRectangle(&btnG, bx, by, bw, bh);
 g.DrawRectangle(&btnRim, bx, by, bw, bh);
 drawTextShadow(g, L"모험 시작 (Enter / 클릭)", bx + bw / 2.f, by + 15.f, 17.f, Color(255, 255, 246, 214), true);

 if(hasSaveFile){
  int cx = LOGICAL_W / 2 + 12;
  LinearGradientBrush cG(Gdiplus::Point(cx, by), Gdiplus::Point(cx, by + bh), Color(230, 26, 56, 98), Color(240, 14, 28, 56));
  Pen cRim(Color(255, 142, 228, 255), 2.f);
  g.FillRectangle(&cG, cx, by, bw, bh);
  g.DrawRectangle(&cRim, cx, by, bw, bh);
  drawTextShadow(g, L"이어하기 (C / 클릭)", cx + bw / 2.f, by + 15.f, 17.f, Color(255, 212, 244, 255), true);
 }
 drawTextShadow(g, L"[F11] 전체화면   ·   [F1] GLSL HDR 셰이더   ·   [M] 음악 음소거", LOGICAL_W / 2.f, 488.f, 13.f, Color(210, 198, 194, 232), true);
}

void renderClassChoice(Graphics& g){
 SolidBrush bg(Color(255, 13, 16, 36));
 g.FillRectangle(&bg, 0, 0, LOGICAL_W, LOGICAL_H);
 if(art[24]){
  ColorMatrix cm = {{{1,0,0,0,0},{0,1,0,0,0},{0,0,1,0,0},{0,0,0,0.35f,0},{0,0,0,0,1}}};
  ImageAttributes ia; ia.SetColorMatrix(&cm);
  g.DrawImage(art[24], Rect(0, 0, LOGICAL_W, LOGICAL_H), 0, 0, art[24]->GetWidth(), art[24]->GetHeight(), UnitPixel, &ia);
 }
 renderAmbientParticles(g);
 drawTextShadow(g, L"웨폰마스터 직업 선택", LOGICAL_W / 2.f, 36.f, 32.f, Color(255, 255, 234, 176), true);
 drawTextShadow(g, L"카드 클릭 · 숫자 1~5 · 방향키 + Enter / Space 로 즉시 시작", LOGICAL_W / 2.f, 80.f, 15.f, Color(255, 208, 224, 255), true);
 const wchar_t* clsNames[5] = { L"1. 전사", L"2. 궁수", L"3. 마법사", L"4. 도적", L"5. 해적" };
 const wchar_t* clsSub[5]  = { L"솔라 플레임", L"벽력일섬", L"빛과 어둠", L"몽유환영", L"마법공학" };
 int cardW = 148, cardH = 183, gap = 24;
 int startX = (LOGICAL_W - (cardW * 5 + gap * 4)) / 2;
 for(int i = 0; i < 5; ++i){
  bool sel = (i == selectedClass);
  int x = startX + i * (cardW + gap), y = sel ? 124 : 138;
  SolidBrush panel(sel ? Color(242, 46, 36, 92) : Color(216, 18, 24, 48));
  Pen border(sel ? Color(255, 255, 228, 120) : Color(190, 172, 154, 118), sel ? 3.5f : 1.5f);
  g.FillRectangle(&panel, x - 6, y - 6, cardW + 12, cardH + 68);
  g.DrawRectangle(&border, x - 6, y - 6, cardW + 12, cardH + 68);
  drawHQ(g, classCards[i], Rect(x, y, cardW, cardH));
  drawTextShadow(g, clsNames[i], x + cardW / 2.f, y + cardH + 10.f, 18.f, sel ? Color(255, 255, 240, 150) : Color(255, 245, 238, 215), true);
  drawTextShadow(g, clsSub[i], x + cardW / 2.f, y + cardH + 35.f, 13.f, Color(255, 198, 214, 252), true);
 }
 drawTextShadow(g, L"[Enter / Space / 클릭] 선택한 직업으로 바로 출발하기", LOGICAL_W / 2.f, 444.f, 18.f, Color(255, 255, 238, 178), true);
}

void renderHud(Graphics& g){
 renderAmbientParticles(g);
 // Top-left character status bar
 SolidBrush box(Color(210, 14, 20, 44));
 Pen gold(Color(255, 212, 182, 122), 2.f);
 g.FillRectangle(&box, 14, 14, 290, 76);
 g.DrawRectangle(&gold, 14, 14, 290, 76);
 if(portraitHaru) g.DrawImage(portraitHaru, Rect(20, 20, 64, 64));

 int hp = s.hp, mhp = maxHP(), mp = s.mp, mmp = maxMP();
 wchar_t info[128];
 swprintf(info, 128, L"Lv.%d 하루  |  %d G", s.level, s.gold);
 drawTextShadow(g, info, 94.f, 20.f, 15.f, Color(255, 250, 236, 196));

 // HP bar
 SolidBrush barBg(Color(255, 32, 24, 48));
 SolidBrush hpFg(Color(255, 224, 72, 98));
 SolidBrush mpFg(Color(255, 76, 156, 242));
 g.FillRectangle(&barBg, 94, 44, 198, 14);
 g.FillRectangle(&hpFg, 94, 44, mhp > 0 ? (198 * clamp(hp, 0, mhp) / mhp) : 0, 14);
 g.FillRectangle(&barBg, 94, 64, 198, 12);
 g.FillRectangle(&mpFg, 94, 64, mmp > 0 ? (198 * clamp(mp, 0, mmp) / mmp) : 0, 12);

 // Endgame Status Badge (below top-left HP/MP bar)
 {
  static const wchar_t* tierNames[4] = { L"일반", L"베테랑", L"마스터", L"초월자" };
  static const Color tierCols[4] = {
   Color(255, 198, 224, 255), Color(255, 146, 248, 176),
   Color(255, 255, 206, 112), Color(255, 255, 116, 178)
  };
  g.FillRectangle(&box, 14, 96, 290, 28);
  g.DrawRectangle(&gold, 14, 96, 290, 28);
  wchar_t egBuf[128];
  if(eg.towerFloor > 0){
   swprintf(egBuf, 128, L"무한의 탑 %d층/100층 · [%ls] · 최고 %d층", eg.towerFloor, tierNames[eg.worldTier], eg.bestTowerFloor);
  }else if(eg.bossRushIdx >= 0){
   int sec = eg.bossRushTicks / 60, dec = (eg.bossRushTicks % 60) / 6;
   swprintf(egBuf, 128, L"보스 러시 %d/14 · %02d:%02d.%d · [%ls]", eg.bossRushIdx + 1, sec / 60, sec % 60, dec, tierNames[eg.worldTier]);
  }else{
   swprintf(egBuf, 128, L"[%ls] 탑%d층 · HEXA%d · 각성%d · 업적%d/8", tierNames[eg.worldTier], eg.bestTowerFloor, eg.hexaLv, eg.transcendLv, countBits(eg.achievements));
  }
  drawTextShadow(g, egBuf, 24.f, 102.f, 12.f, tierCols[eg.worldTier]);
 }

 // Room title top-right
 std::wstring rname = utf8ToWide(stageNames[f.area]);
 g.FillRectangle(&box, LOGICAL_W - 294, 14, 280, 38);
 g.DrawRectangle(&gold, LOGICAL_W - 294, 14, 280, 38);
 drawTextShadow(g, rname, LOGICAL_W - 154.f, 23.f, 15.f, Color(255, 232, 222, 255), true);

 // Boss HP bar if boss alive
 if(bossId() >= 0 && f.mobs[0].hp > 0){
  int bw = 460, bx = (LOGICAL_W - bw) / 2, by = 22;
  g.FillRectangle(&box, bx - 6, by - 4, bw + 12, 34);
  g.DrawRectangle(&gold, bx - 6, by - 4, bw + 12, 34);
  g.FillRectangle(&barBg, bx, by + 12, bw, 12);
  g.FillRectangle(&hpFg, bx, by + 12, f.mobs[0].full > 0 ? (bw * f.mobs[0].hp / f.mobs[0].full) : 0, 12);
  wchar_t bt[96];
  swprintf(bt, 96, L"BOSS · 페이즈 %d  (%d / %d)", f.mobs[0].bossPhase + 1, f.mobs[0].hp, f.mobs[0].full);
  drawTextShadow(g, bt, LOGICAL_W / 2.f, by - 2.f, 13.f, Color(255, 255, 210, 180), true);
 }

 // Bottom key guide
 SolidBrush strip(Color(195, 10, 14, 30));
 g.FillRectangle(&strip, 0, LOGICAL_H - 28, LOGICAL_W, 28);
 wchar_t keysTxt[192];
 swprintf(keysTxt, 192, L"Z/X/C/V/Q 전투 | T 무한의탑 · U 보스러시 · G 티어 · H 헥사 · P 초월각성 | 물약(%d/%d) · N OST · M(%ls)",
  s.pots[0], s.pots[2], bgmMuted ? L"끔" : L"켬");
 drawTextShadow(g, keysTxt, LOGICAL_W / 2.f, LOGICAL_H - 23.f, 13.f, Color(255, 214, 206, 240), true);

 // Dialogue / Story / Prologue / Defeat modal overlay
 if(s.mode != Play){
  SolidBrush dim(Color(140, 8, 10, 24));
  g.FillRectangle(&dim, 0, 0, LOGICAL_W, LOGICAL_H);
  if((s.mode == Prologue || s.mode == Ending) && art[24]){
   g.DrawImage(art[24], Rect(160, 48, 640, 360));
  }
  SolidBrush dbox(Color(235, 16, 24, 52));
  g.FillRectangle(&dbox, 70, LOGICAL_H - 142, LOGICAL_W - 140, 104);
  g.DrawRectangle(&gold, 70, LOGICAL_H - 142, LOGICAL_W - 140, 104);
  if(portraitHaru) g.DrawImage(portraitHaru, Rect(84, LOGICAL_H - 130, 80, 80));
  const wchar_t* title = L"이야기";
  if(s.mode == Prologue) title = L"프롤로그 — 별빛 절벽의 서약";
  else if(s.mode == Defeat) title = L"쓰러졌습니다 (Space/Enter로 재개)";
  else if(s.mode == Ending) title = L"엔딩 — 기억의 서약";
  else if(s.mode == Victory) title = L"승리!";
  drawTextShadow(g, title, 180.f, LOGICAL_H - 130.f, 18.f, Color(255, 246, 224, 168));
  drawTextShadow(g, rname + L"  ·  [Space / Enter / Z] 다음으로 진행", 180.f, LOGICAL_H - 96.f, 16.f, Color(255, 235, 232, 250));
 }

 // Native F2 C++ Engine Editor HUD
 if(editorOpen){
  SolidBrush eb(Color(232, 16, 12, 30));
  Pen ep(Color(255, 148, 114, 235), 2.f);
  int ex = LOGICAL_W - 314, ey = 62, ew = 300, eh = 248;
  g.FillRectangle(&eb, ex, ey, ew, eh);
  g.DrawRectangle(&ep, ex, ey, ew, eh);
  drawTextShadow(g, L"C++ 자체 엔진 에디터 (F2 닫기)", ex + 12.f, ey + 10.f, 15.f, Color(255, 218, 198, 255));
  wchar_t lines[8][96];
  swprintf(lines[0], 96, L"[F3/F4] 이동 속도: %d%%", getTuning(cfg::KeyMoveSpeed));
  swprintf(lines[1], 96, L"[F5/F6] 아틀라스 속도: %d%%", getTuning(cfg::KeyAnimSpeed));
  swprintf(lines[2], 96, L"[F7/F8] 스프라이트 크기: %d%%", getTuning(cfg::KeySpriteScale));
  swprintf(lines[3], 96, L"[F9] 아틀라스 디버그 링: %ls", getTuning(cfg::KeyAtlasDebug) ? L"ON" : L"OFF");
  swprintf(lines[4], 96, L"[F10] 타일맵 충돌 편집: %ls", collisionGrid ? L"ON (좌클릭)" : L"OFF");
  swprintf(lines[5], 96, L"[F11] 고음질 WAV BGM: %ls", bgmMuted ? L"음소거" : L"재생중");
  swprintf(lines[6], 96, L"[F12] 튜닝·아틀라스 초기화");
  swprintf(lines[7], 96, L"[F1] GLSL 2.5D HDR: %ls  [R] 셰이더 리로드", (glCtx.ready && glCtx.enabled) ? L"ON" : L"OFF");
  for(int i = 0; i < 8; ++i){
   drawTextShadow(g, lines[i], ex + 14.f, ey + 38.f + i * 24.f, 13.f, i == 7 ? Color(255, 155, 236, 184) : Color(255, 236, 230, 255));
  }
 }

 // Real-Time 2.5D Mini-Map HUD (top-right below room title, when editor is closed)
 if(!editorOpen && s.mode == Play){
  const auto& m = map();
  int cellPx = 8;
  int mmW = m.w * cellPx + 10, mmH = m.h * cellPx + 10;
  int mmX = LOGICAL_W - mmW - 14, mmY = 58;
  SolidBrush mmBg(Color(200, 10, 14, 32));
  Pen mmRim(Color(220, 198, 170, 118), 1.5f);
  g.FillRectangle(&mmBg, mmX, mmY, mmW, mmH);
  g.DrawRectangle(&mmRim, mmX, mmY, mmW, mmH);
  SolidBrush flBr(Color(150, 52, 66, 112));
  SolidBrush waBr(Color(180, 18, 20, 40));
  for(int cy = 0; cy < m.h; ++cy){
   for(int cx = 0; cx < m.w; ++cx){
    bool ok = open(cy * m.w + cx);
    g.FillRectangle(ok ? &flBr : &waBr, mmX + 5 + cx * cellPx, mmY + 5 + cy * cellPx, cellPx - 1, cellPx - 1);
   }
  }
  // Exit portal (violet)
  if(!f.training){
   int ex = m.exit % m.w, ey = m.exit / m.w;
   SolidBrush pBr(Color(255, 192, 128, 255));
   g.FillEllipse(&pBr, mmX + 5 + ex * cellPx, mmY + 5 + ey * cellPx, cellPx - 1, cellPx - 1);
   if(!flag().flower){
    int fx = f.memory % m.w, fy = f.memory / m.w;
    SolidBrush fBr(Color(255, 255, 134, 206));
    g.FillEllipse(&fBr, mmX + 6 + fx * cellPx, mmY + 6 + fy * cellPx, cellPx - 3, cellPx - 3);
   }
  }
  // NPCs (gold)
  SolidBrush nBr(Color(255, 255, 224, 118));
  for(int i = 0; i < m.npcs; ++i){
   Vec np = npcPoint(i);
   g.FillEllipse(&nBr, mmX + 5 + (int)(np.x / 96.f * cellPx) - 2, mmY + 5 + (int)(np.y / 96.f * cellPx) - 2, 5, 5);
  }
  // Enemies & Boss (crimson)
  SolidBrush eBr(Color(255, 255, 78, 102));
  for(int i = 0; i < 12; ++i){
   if(!f.mobs[i].hp) continue;
   int sz = f.mobs[i].type == 3 ? 7 : 4;
   g.FillEllipse(&eBr, mmX + 5 + (int)(f.mobs[i].p.x / 96.f * cellPx) - sz / 2, mmY + 5 + (int)(f.mobs[i].p.y / 96.f * cellPx) - sz / 2, sz, sz);
  }
  // Hero (bright cyan)
  SolidBrush hBr(Color(255, 112, 248, 255));
  g.FillEllipse(&hBr, mmX + 5 + (int)(f.p.x / 96.f * cellPx) - 3, mmY + 5 + (int)(f.p.y / 96.f * cellPx) - 3, 6, 6);
 }

 // Boss Encounter Cinematic Title Banner
 if(bossBannerTimer > 0 && !bossBannerTitle.empty()){
  BYTE ba = (BYTE)clamp(bossBannerTimer < 25 ? bossBannerTimer * 10 : (bossBannerTimer > 125 ? (150 - bossBannerTimer) * 10 : 235), 0, 235);
  int by = 180, bh = 74;
  SolidBrush bbg(Color((BYTE)(ba * 0.85f), 22, 6, 18));
  Pen brim(Color(ba, 255, 96, 118), 2.5f);
  g.FillRectangle(&bbg, 0, by, LOGICAL_W, bh);
  g.DrawLine(&brim, 0, by, LOGICAL_W, by);
  g.DrawLine(&brim, 0, by + bh, LOGICAL_W, by + bh);
  drawTextShadow(g, L"⚠  BOSS ENCOUNTER  ⚠", LOGICAL_W / 2.f, by + 10.f, 14.f, Color(ba, 255, 160, 140), true);
  drawTextShadow(g, bossBannerTitle, LOGICAL_W / 2.f, by + 32.f, 26.f, Color(ba, 255, 240, 200), true);
 }

 // BGM Track Toast Banner (top-center)
 if(bgmToastTimer > 0 && !bgmToastText.empty()){
  BYTE ta = (BYTE)clamp(bgmToastTimer < 30 ? bgmToastTimer * 8 : 230, 0, 230);
  int tw = 380, th = 30, tx = (LOGICAL_W - tw) / 2, ty = 62;
  SolidBrush tb(Color((BYTE)(ta * 0.88f), 14, 16, 38));
  Pen tr(Color(ta, 238, 206, 134), 1.5f);
  g.FillRectangle(&tb, tx, ty, tw, th);
  g.DrawRectangle(&tr, tx, ty, tw, th);
  drawTextShadow(g, bgmToastText, LOGICAL_W / 2.f, ty + 6.f, 13.f, Color(ta, 255, 240, 192), true);
 }

 // ESC Release Pause / System Menu
 if(pauseMenu){
  SolidBrush dim(Color(175, 6, 8, 20));
  g.FillRectangle(&dim, 0, 0, LOGICAL_W, LOGICAL_H);
  int pw = 360, ph = 290, px = (LOGICAL_W - pw) / 2, py = (LOGICAL_H - ph) / 2;
  SolidBrush pb(Color(242, 16, 20, 44));
  Pen pr(Color(255, 236, 204, 132), 2.5f);
  g.FillRectangle(&pb, px, py, pw, ph);
  g.DrawRectangle(&pr, px, py, pw, ph);
  drawTextShadow(g, L"시스템 메뉴 · 일시정지", LOGICAL_W / 2.f, py + 18.f, 22.f, Color(255, 250, 232, 182), true);
  const wchar_t* mLines[7] = {
   L"[ESC]  게임 계속하기",
   L"[S]  지금 즉시 저장 (save.bin)",
   L"[F11 / Alt+Enter]  전체화면 전환",
   L"[F1]  OpenGL/GLSL 2.5D HDR 전환",
   L"[N]  9종 WAV OST 크로스페이드 변경",
   L"[M]  음악·음성 음소거 전환",
   L"[X]  저장 후 게임 종료"
  };
  for(int i = 0; i < 7; ++i){
   drawTextShadow(g, mLines[i], LOGICAL_W / 2.f, py + 66.f + i * 30.f, 15.f, i == 6 ? Color(255, 255, 164, 164) : Color(255, 232, 228, 250), true);
  }
 }
}

void drawCollisionOverlay(Graphics& g){
 if(!collisionGrid) return;
 int mw = map().w, mh = map().h;
 SolidBrush okBrush(Color(45, 70, 230, 150));
 SolidBrush noBrush(Color(80, 255, 70, 100));
 Pen okPen(Color(120, 110, 255, 180), 1.f);
 Pen noPen(Color(160, 255, 95, 125), 1.f);
 for(int cy = 0; cy < mh; ++cy){
  for(int cx = 0; cx < mw; ++cx){
   int x = cx * 96 - ox, y = cy * 96 - oy;
   if(x + 96 < 0 || y + 96 < 0 || x > LOGICAL_W || y > LOGICAL_H) continue;
   bool w = getCellWalkable(f.area, cy * mw + cx) != 0;
   g.FillRectangle(w ? &okBrush : &noBrush, x, y, 96, 96);
   g.DrawRectangle(w ? &okPen : &noPen, x, y, 96, 96);
  }
 }
}

} // namespace native

// ── Native C++ Engine Platform Callbacks (called directly by game.cpp/display.hpp) ──
void sprite(int id, int u, int v, int w, int h, int x, int y, int a, int b){
 if(!native::backG || id < 0 || id >= 48 || id == 38) return;
 Bitmap* img = native::art[id];
 if(!img) return;
 int dw = a < 0 ? -a : a;
 if(x > native::LOGICAL_W || x + dw < 0 || y > native::LOGICAL_H || y + b < 0) return;
 if(a < 0){
  GraphicsState st = native::backG->Save();
  native::backG->TranslateTransform((REAL)(x + dw), 0.f);
  native::backG->ScaleTransform(-1.f, 1.f);
  native::backG->DrawImage(img, Rect(0, y, dw, b), u, v, w, h, UnitPixel);
  native::backG->Restore(st);
 }else{
  native::backG->DrawImage(img, Rect(x, y, a, b), u, v, w, h, UnitPixel);
 }
}

void terrain(int index, int n, int id, int layer){
 if(index == -1){
  if(native::groundBuf && (native::groundW != n || native::groundH != id)){
   delete native::groundG; delete native::groundBuf;
   native::groundG = nullptr; native::groundBuf = nullptr;
  }
  if(!native::groundBuf){
   native::groundW = n; native::groundH = id;
   native::groundBuf = new Bitmap(n, id, PixelFormat32bppPARGB);
   native::groundG = new Graphics(native::groundBuf);
   native::groundG->SetInterpolationMode(InterpolationModeNearestNeighbor);
   native::groundG->SetPixelOffsetMode(PixelOffsetModeHalf);
  }
  if(layer == 0 && native::art[37]){
   native::drawHQ(*native::groundG, native::art[37], Rect(0, 0, n, id));
  }else if(bossId() >= 0 && native::bossArenaImg){
   native::drawHQ(*native::groundG, native::bossArenaImg, Rect(0, 0, n, id));
  }else{
   SolidBrush fill(Color(255, 28, 30, 58));
   native::groundG->FillRectangle(&fill, 0, 0, n, id);
  }
  return;
 }
 if(index == -2){
  if(!native::backG) return;
  SolidBrush bg(Color(255, 11, 14, 34));
  native::backG->FillRectangle(&bg, 0, 0, native::LOGICAL_W, native::LOGICAL_H);
  if(native::groundBuf){
   native::backG->DrawImage(native::groundBuf, -n, -id);
  }
  native::drawCollisionOverlay(*native::backG);
  return;
 }
 if(!native::groundG || !native::art[0]) return;
 for(int k = index; k < index + n; ++k){
  int x = (k * 24) % native::groundW;
  int y = ((k * 24) / native::groundW) * 24;
  native::groundG->DrawImage(native::art[0], Rect(x, y, 24, 24), (id % 40) * 16, (id / 40) * 16, 16, 16, UnitPixel);
 }
}

void shape(int type, int x, int y, int a, int b, int c){
 if(!native::backG) return;
 Graphics& g = *native::backG;
 switch(type){
  case 1: {
   Pen p1(Color(140, 255, 68, 109), (REAL)(c * 2));
   g.DrawLine(&p1, x, y, a, b);
   Pen p2(Color(255, 255, 185, 133), 2.f);
   g.DrawLine(&p2, x, y, a, b);
   break;
  }
  case 2: {
   SolidBrush fill(Color(115, 255, 68, 109));
   Pen rim(c < 14 ? Color(255, 255, 245, 189) : Color(255, 250, 73, 106), 3.f);
   g.FillEllipse(&fill, x - a, y - a, a * 2, a * 2);
   g.DrawEllipse(&rim, x - a, y - a, a * 2, a * 2);
   break;
  }
  case 3: {
   SolidBrush sh(Color(112, 22, 20, 44));
   g.FillEllipse(&sh, x - a, y - 7, a * 2, 14);
   break;
  }
  case 4: {
   static const Color pal[7] = {
    Color(200,255,232,158), Color(210,255,232,158), Color(190,255,145,112),
    Color(190,157,255,209), Color(190,186,139,255), Color(190,255,120,187), Color(190,126,234,255)
   };
   Pen p(pal[clamp(b, 0, 6)], b == 1 ? 2.f : 4.f);
   g.DrawEllipse(&p, x - a, y - a, a * 2, a * 2);
   break;
  }
  case 5: {
   Pen p(Color(230, 186, 232, 255), 3.f);
   g.DrawLine(&p, x, y, a, b);
   break;
  }
  case 7: {
   int w = 42, fill = b > 0 ? (w * clamp(a, 0, b) / b) : 0;
   SolidBrush bg(Color(200, 18, 14, 34));
   SolidBrush fg(Color(255, 236, 86, 112));
   g.FillRectangle(&bg, x - w / 2, y, w, 6);
   g.FillRectangle(&fg, x - w / 2, y, fill, 6);
   break;
  }
  case 10: {
   // MapleStory-style Multi-Hit Damage Skin with crisp 4-way pixel outline & crit/origin badges
   wchar_t buf[48];
   if(b == 4) swprintf(buf, 48, L"+%d G", a);
   else if(b == 2) swprintf(buf, 48, L"-%d", a);
   else if(b == 3) swprintf(buf, 48, L"✦ %d", a);
   else if(b == 1) swprintf(buf, 48, L"★ %d", a);
   else swprintf(buf, 48, L"%d", a);
   BYTE alpha = (BYTE)clamp(c * 14, 0, 255);
   float sz = b == 3 ? 21.f : (b == 1 ? 19.f : 15.f);
   Color fg = b == 3 ? Color(alpha, 186, 246, 255)
            : b == 1 ? Color(alpha, 255, 196, 76)
            : b == 2 ? Color(alpha, 255, 112, 122)
            : b == 4 ? Color(alpha, 255, 236, 134)
            : Color(alpha, 255, 244, 214);
   Color rim = b == 3 ? Color(alpha, 78, 22, 136)
             : b == 1 ? Color(alpha, 128, 22, 28)
             : Color(alpha, 22, 16, 42);
   FontFamily fam(L"Malgun Gothic");
   Font font(&fam, sz, FontStyleBold, UnitPixel);
   StringFormat fmt; fmt.SetAlignment(StringAlignmentCenter);
   SolidBrush outBr(rim), fgBr(fg);
   for(int ox2 = -2; ox2 <= 2; ox2 += 2){
    for(int oy2 = -2; oy2 <= 2; oy2 += 2){
     if(ox2 || oy2) g.DrawString(buf, -1, &font, PointF((float)x + ox2, (float)y + oy2), &fmt, &outBr);
    }
   }
   g.DrawString(buf, -1, &font, PointF((float)x, (float)y), &fmt, &fgBr);
   break;
  }
  case 15: {
   // 6th-Job Origin Fullscreen Cinematic VFX + MapleStory Bottom-Right Origin Banner
   int t = x; // 96..1
   int famId = clamp(y, 0, 4);
   int cx = a, cy = b, flash = c;
   float prog = (96.f - (float)t) / 96.f;
   BYTE veilA = (BYTE)clamp(t > 76 ? (96 - t) * 9 : (t < 24 ? t * 7 : 175), 0, 185);
   SolidBrush veil(Color(veilA, 6, 4, 18));
   g.FillRectangle(&veil, 0, 0, native::LOGICAL_W, native::LOGICAL_H);

   static const Color cPrimary[5] = {
    Color(230, 255, 146, 64),  // 0 전사: 태양 불꽃
    Color(230, 96, 232, 255),  // 1 궁수: 천뢰 전기
    Color(230, 198, 132, 255), // 2 마법사: 빛과 어둠
    Color(230, 255, 128, 198), // 3 도적: 몽유 분신/꽃잎
    Color(230, 88, 246, 212)   // 4 해적: 마공학 오버드라이브
   };
   static const Color cAccent[5] = {
    Color(220, 255, 234, 138),
    Color(220, 255, 248, 142),
    Color(220, 255, 238, 178),
    Color(220, 118, 236, 224),
    Color(220, 255, 198, 96)
   };
   static const wchar_t* originNames[5] = {
    L"솔라 플레임 이그니션 (Origin)",
    L"벽력일섬 : 천뢰강림 (Origin)",
    L"성광과 심연의 마도서 (Origin)",
    L"선기 : 몽유환영분신 (Origin)",
    L"아케인 메카닉 오버드라이브 (Origin)"
   };
   Color pCol = cPrimary[famId], aCol = cAccent[famId];
   BYTE fxA = (BYTE)clamp(t * 3, 0, 235);
   Pen rayPen(Color(fxA, pCol.GetR(), pCol.GetG(), pCol.GetB()), 5.f);
   Pen accPen(Color(fxA, aCol.GetR(), aCol.GetG(), aCol.GetB()), 2.5f);

   // Radial Origin burst beams + expanding shockwave rings
   for(int i = 0; i < 16; ++i){
    float ang = (float)i * (3.1415926f / 8.f) + prog * 1.4f;
    float r1 = 35.f + prog * 90.f;
    float r2 = 180.f + prog * 560.f;
    g.DrawLine(i % 2 ? &accPen : &rayPen,
     (REAL)(cx + cosf(ang) * r1), (REAL)(cy + sinf(ang) * r1),
     (REAL)(cx + cosf(ang) * r2), (REAL)(cy + sinf(ang) * r2));
   }
   int ringR = (int)(40.f + prog * 420.f);
   g.DrawEllipse(&rayPen, cx - ringR, cy - ringR, ringR * 2, ringR * 2);
   int ring2 = (int)(20.f + prog * 260.f);
   g.DrawEllipse(&accPen, cx - ring2, cy - ring2, ring2 * 2, ring2 * 2);

   // Class-specific extra Origin spectacle
   if(famId == 1 || famId == 4){
    // Vertical thunder pillars / orbital beams across screen
    for(int bi = 0; bi < 6; ++bi){
     int bx = ((bi * 173 + t * 11) % (native::LOGICAL_W - 120)) + 60;
     SolidBrush beam(Color((BYTE)(fxA / 3), pCol.GetR(), pCol.GetG(), pCol.GetB()));
     g.FillRectangle(&beam, bx - 12, 0, 24, native::LOGICAL_H);
     g.DrawLine(&accPen, bx, 0, bx, native::LOGICAL_H);
    }
   }else if(famId == 3){
    // Swirling ink & blossom petals
    for(int pi = 0; pi < 22; ++pi){
     float ang = pi * 0.55f + prog * 5.2f;
     float rad = 60.f + (pi * 19.f) + prog * 140.f;
     int px = (int)(cx + cosf(ang) * rad), py = (int)(cy + sinf(ang) * rad * 0.65f);
     SolidBrush pet(pi % 2 ? Color(fxA, pCol.GetR(), pCol.GetG(), pCol.GetB()) : Color(fxA, aCol.GetR(), aCol.GetG(), aCol.GetB()));
     g.FillEllipse(&pet, px - 7, py - 7, 14, 14);
    }
   }

   // Sweeping Pixel-Art 6th-Job Origin Cut-In Illustration (slides across center band!)
   if(native::originCutins[famId] && t > 18){
    Bitmap* ci = native::originCutins[famId];
    float slideIn = clamp((96 - t) * 100 / 14, 0, 100) / 100.f;
    float ease = 1.f - (1.f - slideIn) * (1.f - slideIn) * (1.f - slideIn);
    float cutAlpha = t < 34 ? (float)(t - 18) / 16.f : 0.94f;
    int bandH = 228;
    int bandY = (native::LOGICAL_H - bandH) / 2 - 14;
    int slideX = (int)((1.f - ease) * 420.f);
    // Dark cinema letterbox strip + glowing elemental rim
    SolidBrush stripBg(Color((BYTE)(cutAlpha * 235), 8, 6, 18));
    g.FillRectangle(&stripBg, 0, bandY - 8, native::LOGICAL_W, bandH + 16);
    ColorMatrix cm = {{{1,0,0,0,0},{0,1,0,0,0},{0,0,1,0,0},{0,0,0,cutAlpha,0},{0,0,0,0,1}}};
    ImageAttributes ia; ia.SetColorMatrix(&cm);
    g.DrawImage(ci, Rect(slideX, bandY, native::LOGICAL_W, bandH), 0, 0, ci->GetWidth(), ci->GetHeight(), UnitPixel, &ia);
    Pen topRim(Color((BYTE)(cutAlpha * 255), aCol.GetR(), aCol.GetG(), aCol.GetB()), 3.f);
    Pen botRim(Color((BYTE)(cutAlpha * 255), pCol.GetR(), pCol.GetG(), pCol.GetB()), 3.f);
    g.DrawLine(&topRim, 0, bandY - 6, native::LOGICAL_W, bandY - 6);
    g.DrawLine(&botRim, 0, bandY + bandH + 6, native::LOGICAL_W, bandY + bandH + 6);
   }

   // Initial white impact flash
   if(flash > 0){
    SolidBrush fl(Color((BYTE)clamp(flash * 14, 0, 200), 255, 250, 238));
    g.FillRectangle(&fl, 0, 0, native::LOGICAL_W, native::LOGICAL_H);
   }

   // Iconic MapleStory Bottom-Right 6th-Job Origin Skill Banner
   int bw = 368, bh = 56;
   int bx = native::LOGICAL_W - bw - 18, by = native::LOGICAL_H - bh - 40;
   SolidBrush banBg(Color(232, 12, 14, 30));
   Pen banRim(Color(255, aCol.GetR(), aCol.GetG(), aCol.GetB()), 2.5f);
   g.FillRectangle(&banBg, bx, by, bw, bh);
   g.DrawRectangle(&banRim, bx, by, bw, bh);
   // Glowing skill icon box on left of banner
   SolidBrush icBg(Color(245, pCol.GetR() / 2, pCol.GetG() / 2, pCol.GetB() / 2));
   g.FillRectangle(&icBg, bx + 8, by + 8, 40, 40);
   g.DrawRectangle(&banRim, bx + 8, by + 8, 40, 40);
   native::drawTextShadow(g, L"✦", bx + 28.f, by + 13.f, 24.f, aCol, true);
   native::drawTextShadow(g, L"6차 초월 스킬 · ORIGIN", bx + 58.f, by + 7.f, 11.f, aCol, false);
   native::drawTextShadow(g, originNames[famId], bx + 58.f, by + 23.f, 17.f, Color(255, 255, 250, 238), false);
   break;
  }
  case 16: {
   // Sequence Buff spinning golden/elemental aura around Haru
   float ang = (float)c * 0.14f;
   Pen aura1(Color(185, 255, 224, 118), 2.5f);
   Pen aura2(Color(150, 132, 238, 255), 2.f);
   g.DrawEllipse(&aura1, x - 34, y - 20, 68, 40);
   g.DrawEllipse(&aura2, x - 42, y - 24, 84, 48);
   for(int i = 0; i < 4; ++i){
    float a2 = ang + i * 1.570796f;
    int px = (int)(x + cosf(a2) * 38.f), py = (int)(y + sinf(a2) * 22.f);
    SolidBrush orb(i % 2 ? Color(230, 255, 236, 142) : Color(230, 146, 242, 255));
    g.FillEllipse(&orb, px - 4, py - 4, 8, 8);
   }
   break;
  }
  case 17: {
   // Class-distinct X/C skill multi-layer VFX
   int famId = clamp(a, 0, 4), act = b, rem = c;
   float p2 = (22.f - (float)rem) / 22.f;
   int rad = (int)(32.f + p2 * (act == 2 ? 150.f : 110.f));
   static const Color sc[5] = {
    Color(215, 255, 138, 72), Color(215, 96, 236, 255),
    Color(215, 198, 132, 255), Color(215, 255, 128, 196), Color(215, 92, 248, 210)
   };
   BYTE al = (BYTE)clamp(rem * 11, 0, 220);
   Pen sp(Color(al, sc[famId].GetR(), sc[famId].GetG(), sc[famId].GetB()), act >= 2 ? 4.f : 3.f);
   g.DrawEllipse(&sp, x - rad, y - rad / 2, rad * 2, rad);
   for(int i = 0; i < (act >= 2 ? 6 : 4); ++i){
    float ang = p2 * 2.5f + i * 1.047f;
    g.DrawLine(&sp, x, y, (int)(x + cosf(ang) * rad), (int)(y + sinf(ang) * rad * 0.65f));
   }
   break;
  }
  case 18: {
   // Bottom-center MapleStory Sequence Buff Strip
   int rem = x;
   int sw = 274, sh = 40;
   int sx = (native::LOGICAL_W - sw) / 2, sy = native::LOGICAL_H - 76;
   SolidBrush bg(Color(218, 12, 16, 36));
   Pen rim(Color(255, 246, 212, 122), 2.f);
   g.FillRectangle(&bg, sx, sy, sw, sh);
   g.DrawRectangle(&rim, sx, sy, sw, sh);
   const wchar_t* tags[4] = { L"공격+", L"크리+", L"보호막", L"극딜" };
   const Color cols[4] = {
    Color(255, 255, 118, 96), Color(255, 255, 214, 88),
    Color(255, 112, 224, 255), Color(255, 206, 138, 255)
   };
   for(int i = 0; i < 4; ++i){
    int ix = sx + 8 + i * 44, iy = sy + 6;
    SolidBrush ib(Color(235, cols[i].GetR() / 3, cols[i].GetG() / 3, cols[i].GetB() / 3));
    Pen ip(cols[i], 1.5f);
    g.FillRectangle(&ib, ix, iy, 38, 28);
    g.DrawRectangle(&ip, ix, iy, 38, 28);
    native::drawTextShadow(g, tags[i], ix + 19.f, iy + 6.f, 10.f, cols[i], true);
   }
   wchar_t tbuf[32];
   swprintf(tbuf, 32, L"시퀀스 %d.%ds", rem / 60, (rem % 60) / 6);
   native::drawTextShadow(g, tbuf, sx + 228.f, sy + 11.f, 12.f, Color(255, 255, 236, 168), true);
   break;
  }
  case 13: {
   Pen p(Color(170, 224, 182, 255), 2.f);
   g.DrawLine(&p, x, y, a, b);
   break;
  }
  default: break;
 }
}

void sound(int k){
 native::playSfx(k);
}

LRESULT CALLBACK WndProc(HWND h, UINT msg, WPARAM wp, LPARAM lp){
 switch(msg){
  case WM_ERASEBKGND:
   return 1;
  case WM_PAINT: {
   PAINTSTRUCT ps{};
   BeginPaint(h, &ps);
   EndPaint(h, &ps);
   return 0;
  }
  case WM_DESTROY:
   native::stopBgm();
   if(native::started && s.version) native::saveGameToDisk();
   PostQuitMessage(0);
   return 0;
  case WM_LBUTTONDOWN: {
   RECT rc{}; GetClientRect(h, &rc);
   int cw = max(1, (int)(rc.right - rc.left)), ch = max(1, (int)(rc.bottom - rc.top));
   int lx = (int)((short)LOWORD(lp)) * native::LOGICAL_W / cw;
   int ly = (int)((short)HIWORD(lp)) * native::LOGICAL_H / ch;
   if(!native::started && !native::pickingClass){
    if(native::hasSaveFile && lx >= native::LOGICAL_W / 2 + 12 && lx <= native::LOGICAL_W / 2 + 228 && ly >= 410 && ly <= 470){
     if(native::loadGameFromDisk()){ native::started = true; native::lastLevelSeen = s.level; }
    }else{
     native::pickingClass = true;
     native::playSfx(0);
    }
    return 0;
   }
   if(native::pickingClass){
    int cardW = 148, gap = 24, startX = (native::LOGICAL_W - (cardW * 5 + gap * 4)) / 2;
    for(int i = 0; i < 5; ++i){
     int x = startX + i * (cardW + gap);
     if(lx >= x - 8 && lx <= x + cardW + 8 && ly >= 116 && ly <= 396){
      native::selectedClass = i;
      native::launchSelectedClass(i);
      return 0;
     }
    }
    if(ly >= 420) native::launchSelectedClass(native::selectedClass);
    return 0;
   }
   if(native::started && s.mode != Play && !native::pauseMenu){
    advance(0);
    return 0;
   }
   if(native::collisionGrid && native::started && s.mode == Play){
    int cx = (lx + ox) / 96, cy = (ly + oy) / 96;
    if(cx >= 0 && cy >= 0 && cx < map().w && cy < map().h){
     int cell = cy * map().w + cx;
     setCellWalkable(f.area, cell, getCellWalkable(f.area, cell) ? 0 : 1);
    }
   }
   return 0;
  }
  case WM_SYSKEYDOWN:
   if(wp == VK_RETURN && (lp & (1 << 29))){ native::toggleFullscreen(); return 0; }
   break;
  case WM_KEYDOWN: {
   if(wp == 'M'){
    native::bgmMuted = !native::bgmMuted;
    if(native::bgmMuted) native::stopBgm(); else native::startBgm();
    return 0;
   }
   if(wp == 'N'){
    native::manualBgmTrack = (native::manualBgmTrack + 1) % 9;
    native::startBgmTrack(native::manualBgmTrack);
    return 0;
   }
   if(wp == VK_F11){
    native::toggleFullscreen();
    return 0;
   }
   if(wp == VK_ESCAPE && native::started){
    native::pauseMenu = !native::pauseMenu;
    return 0;
   }
   if(native::pauseMenu){
    if(wp == 'S'){ native::saveGameToDisk(); native::bgmToastText = L"저장 완료 (save.bin)"; native::bgmToastTimer = 140; }
    else if(wp == 'X'){ native::saveGameToDisk(); PostQuitMessage(0); }
    return 0;
   }
   if(wp == VK_F1){ native::glCtx.enabled = !native::glCtx.enabled; return 0; }
   if(wp == VK_F2){ native::editorOpen = !native::editorOpen; return 0; }
   if(native::editorOpen){
    if(wp == VK_F3) setTuning(cfg::KeyMoveSpeed, getTuning(cfg::KeyMoveSpeed) - 10);
    if(wp == VK_F4) setTuning(cfg::KeyMoveSpeed, getTuning(cfg::KeyMoveSpeed) + 10);
    if(wp == VK_F5) setTuning(cfg::KeyAnimSpeed, getTuning(cfg::KeyAnimSpeed) - 10);
    if(wp == VK_F6) setTuning(cfg::KeyAnimSpeed, getTuning(cfg::KeyAnimSpeed) + 10);
    if(wp == VK_F7) setTuning(cfg::KeySpriteScale, getTuning(cfg::KeySpriteScale) - 10);
    if(wp == VK_F8) setTuning(cfg::KeySpriteScale, getTuning(cfg::KeySpriteScale) + 10);
    if(wp == VK_F9) setTuning(cfg::KeyAtlasDebug, getTuning(cfg::KeyAtlasDebug) ? 0 : 1);
    if(wp == VK_F10) native::collisionGrid = !native::collisionGrid;
    if(wp == VK_F11){ native::bgmMuted = !native::bgmMuted; if(native::bgmMuted) native::stopBgm(); else native::startBgm(); }
    if(wp == VK_F12){ resetTuning(); resetAnimClips(); resetCellOverrides(-1); }
    if(wp == 'R'){ native::glCtx.reloadShader(); }
   }
   if(!native::started && !native::pickingClass){
    if(wp == VK_RETURN || wp == VK_SPACE || wp == 'Z'){
     native::pickingClass = true;
     native::playSfx(0);
    }else if(wp == 'C' && native::hasSaveFile){
     if(native::loadGameFromDisk()){ native::started = true; native::lastLevelSeen = s.level; }
    }
    return 0;
   }
   if(native::pickingClass){
    if(wp == VK_LEFT || wp == 'A'){ native::selectedClass = (native::selectedClass + 4) % 5; native::playSfx(0); }
    else if(wp == VK_RIGHT || wp == 'D'){ native::selectedClass = (native::selectedClass + 1) % 5; native::playSfx(0); }
    else if(wp >= '1' && wp <= '5'){ native::launchSelectedClass((int)(wp - '1')); }
    else if(wp >= VK_NUMPAD1 && wp <= VK_NUMPAD5){ native::launchSelectedClass((int)(wp - VK_NUMPAD1)); }
    else if(wp == VK_RETURN || wp == VK_SPACE || wp == 'Z'){ native::launchSelectedClass(native::selectedClass); }
    else if(wp == VK_ESCAPE){ native::pickingClass = false; }
    return 0;
   }
   if(s.mode != Play){
    if(wp == VK_SPACE || wp == VK_RETURN || wp == 'Z' || (wp >= '1' && wp <= '3')){
     int opt = (wp >= '1' && wp <= '3') ? (int)(wp - '1') : 0;
     advance(opt);
    }
    return 0;
   }
   if(wp == '1') drink(0);
   else if(wp == '2') drink(1);
   else if(wp == '3') drink(2);
   else if(wp == '4') drink(3);
   else if(wp == '5') drink(4);
   else if(wp == 'E') trackFlower(f.guide ? 0 : 1);
   else if(wp == 'T'){
    int fl = enterTower(max(1, eg.bestTowerFloor));
    if(fl) native::playVoice(L"oath\\voice\\voice_tower_enter.wav");
    native::bgmToastText = fl ? (L"무한의 탑 제 " + std::to_wstring(fl) + L"층 입장! (T: 귀환)") : L"스토리 월드로 귀환했습니다";
    native::bgmToastTimer = 180;
   }
   else if(wp == 'U'){
    int br = startBossRush();
    native::bgmToastText = br ? L"14연전 보스 러시 시작! (U: 중단)" : L"보스 러시 종료 — 스토리 월드 귀환";
    native::bgmToastTimer = 180;
   }
   else if(wp == 'G'){
    int nt = setWorldTier((eg.worldTier + 1) % 4);
    static const wchar_t* tn[4] = { L"일반 (100%)", L"베테랑 (HP 180% / 보상 160%)", L"마스터 (HP 320% / 보상 250%)", L"초월자 (HP 550% / 보상 400%)" };
    native::bgmToastText = std::wstring(L"월드 티어 변경: ") + tn[nt];
    native::bgmToastTimer = 180;
   }
   else if(wp == 'H'){
    int cost = hexaCost();
    int lv = upgradeHexa();
    if(lv > 0) native::bgmToastText = L"6차 헥사 코어 강화 성공! Lv." + std::to_wstring(lv) + L" (오리진 " + std::to_wstring(min(18, 12 + lv / 5)) + L"타)";
    else if(lv == -1) native::bgmToastText = L"6차 헥사 코어 최대 레벨 (Lv.30) 달성!";
    else native::bgmToastText = L"골드 부족! 헥사 코어 강화 비용: " + std::to_wstring(cost) + L" G";
    native::bgmToastTimer = 170;
   }
   else if(wp == 'P'){
    int cost = awakenCost();
    int lv = transcendAwaken();
    if(lv > 0) native::bgmToastText = L"초월 각성 Lv." + std::to_wstring(lv) + L" 돌파! (공격력+" + std::to_wstring(lv * 8) + L"% · HP+" + std::to_wstring(lv * 10) + L"%)";
    else if(lv == -1) native::bgmToastText = L"초월 각성 최대치 (Lv.99) 달성!";
    else native::bgmToastText = L"골드 부족! 초월 각성 비용: " + std::to_wstring(cost) + L" G";
    native::bgmToastTimer = 170;
   }
   return 0;
  }
 }
 return DefWindowProcW(h, msg, wp, lp);
}

int WINAPI wWinMain(HINSTANCE hInst, HINSTANCE, PWSTR, int nShow){
 // Resolve executable directory
 wchar_t exePath[MAX_PATH]{};
 GetModuleFileNameW(nullptr, exePath, MAX_PATH);
 std::wstring exeStr(exePath);
 size_t slash = exeStr.find_last_of(L"\\/");
 native::baseDir = (slash != std::wstring::npos) ? exeStr.substr(0, slash) + L"\\app" : L"app";

 GdiplusStartupInput gdipIn;
 ULONG_PTR gdipTok = 0;
 GdiplusStartup(&gdipTok, &gdipIn, nullptr);

 native::checkSaveExists();
 native::loadCoreAssets();
 native::mixer.init();
 for(const wchar_t* sfx : {L"oath\\sfx\\sfx_ui.wav", L"oath\\sfx\\sfx_slash.wav", L"oath\\sfx\\sfx_hurt.wav", L"oath\\sfx\\sfx_pickup.wav", L"oath\\sfx\\sfx_dash.wav", L"oath\\sfx\\sfx_skill.wav"})
  native::mixer.preload(native::assetPath(sfx));
 native::startBgm();

 native::backBuf = new Bitmap(native::LOGICAL_W, native::LOGICAL_H, PixelFormat32bppPARGB);
 native::backG = new Graphics(native::backBuf);
 native::backG->SetInterpolationMode(InterpolationModeNearestNeighbor);
 native::backG->SetPixelOffsetMode(PixelOffsetModeHalf);

 WNDCLASSEXW wc{};
 wc.cbSize = sizeof(wc);
 wc.lpfnWndProc = WndProc;
 wc.hInstance = hInst;
 wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
 wc.hbrBackground = nullptr;
 wc.lpszClassName = L"SERTZ_NATIVE_CPP_ENGINE";
 RegisterClassExW(&wc);

 RECT wr = { 0, 0, 1280, 720 };
 AdjustWindowRect(&wr, WS_OVERLAPPEDWINDOW, FALSE);
 native::hwnd = CreateWindowExW(
  0, wc.lpszClassName, L"SERTZ — 기억의 서약 v2.0 AAA HD-2D Edition (Native C++20 · GLSL 2.5D)",
  WS_OVERLAPPEDWINDOW, CW_USEDEFAULT, CW_USEDEFAULT,
  wr.right - wr.left, wr.bottom - wr.top, nullptr, nullptr, hInst, nullptr
 );
 ShowWindow(native::hwnd, nShow);
 UpdateWindow(native::hwnd);
 native::glCtx.init(native::hwnd, native::LOGICAL_W, native::LOGICAL_H, native::assetPath(L"oath\\shaders\\afterlight_25d.frag"));

 LARGE_INTEGER freqQ{}, lastQ{}, nowQ{};
 QueryPerformanceFrequency(&freqQ);
 QueryPerformanceCounter(&lastQ);
 double accum = 0.0;
 constexpr double STEP = 1.0 / 60.0;

 MSG msg{};
 bool running = true;
 while(running){
  while(PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)){
   if(msg.message == WM_QUIT){ running = false; break; }
   TranslateMessage(&msg);
   DispatchMessageW(&msg);
  }
  if(!running) break;

  QueryPerformanceCounter(&nowQ);
  double dt = double(nowQ.QuadPart - lastQ.QuadPart) / double(freqQ.QuadPart);
  lastQ = nowQ;
  if(dt > 0.1) dt = 0.1;
  accum += dt;

  while(accum >= STEP){
   accum -= STEP;
   if(native::bgmToastTimer > 0) --native::bgmToastTimer;
   if(native::bossBannerTimer > 0) --native::bossBannerTimer;
   if(native::started && !native::pauseMenu && s.mode == Play){
    float mx = 0.f, my = 0.f;
    if(GetAsyncKeyState('A') & 0x8000 || GetAsyncKeyState(VK_LEFT)  & 0x8000) mx -= 1.f;
    if(GetAsyncKeyState('D') & 0x8000 || GetAsyncKeyState(VK_RIGHT) & 0x8000) mx += 1.f;
    if(GetAsyncKeyState('W') & 0x8000 || GetAsyncKeyState(VK_UP)    & 0x8000) my -= 1.f;
    if(GetAsyncKeyState('S') & 0x8000 || GetAsyncKeyState(VK_DOWN)  & 0x8000) my += 1.f;
    int keys = 0;
    if((GetAsyncKeyState('Z') & 0x8000) || (GetAsyncKeyState('J') & 0x8000) || (GetAsyncKeyState(VK_SPACE) & 0x8000)) keys |= 1;
    if((GetAsyncKeyState('X') & 0x8000) || (GetAsyncKeyState('K') & 0x8000)) keys |= 2;
    if((GetAsyncKeyState('C') & 0x8000) || (GetAsyncKeyState('L') & 0x8000)) keys |= 4;
    if(GetAsyncKeyState('V') & 0x8000) keys |= 8;
    if((GetAsyncKeyState('Q') & 0x8000) || (GetAsyncKeyState('B') & 0x8000)) keys |= 32;
    if(GetAsyncKeyState(VK_SHIFT) & 0x8000) keys |= 16;
    tick(mx, my, keys);
    if(dirty){ dirty = 0; native::saveGameToDisk(); }
   }else{
    ++clockTick;
   }
  }

  // Render logical frame into backBuf
  if(!native::started && !native::pickingClass){
   if(!native::titleVoiced){ native::titleVoiced = true; native::playVoice(L"oath\\voice\\voice_title_welcome.wav"); }
   native::renderTitle(*native::backG);
  }else if(native::pickingClass){
   native::renderClassChoice(*native::backG);
  }else{
   native::ensureAreaAssets(f.area);
   native::startBgmTrack(native::desiredBgmTrack());
   if(bossId() >= 0 && f.mobs[0].hp > 0 && native::lastBossIntroArea != f.area){
    native::lastBossIntroArea = f.area;
    native::bossBannerTitle = native::utf8ToWide(stageNames[f.area]);
    native::bossBannerTimer = 150;
    static const wchar_t* bv[3] = {
     L"oath\\voice\\boss_scarlet.wav",
     L"oath\\voice\\boss_peron.wav",
     L"oath\\voice\\boss_junseok.wav"
    };
    native::playVoice(bv[bossId() % 3]);
   }
   if(s.mode == Prologue && !native::prologueVoiced){
    native::prologueVoiced = true;
    native::playVoice(L"oath\\voice\\prologue_intro.wav");
   }
   if(s.mode != native::lastModeForVoice){
    native::lastModeForVoice = s.mode;
    if(s.mode == Ending) native::playVoice(L"oath\\voice\\voice_ending_epilogue.wav");
    else if(s.mode == Victory) native::playVoice(L"oath\\voice\\victory_clear.wav");
    else if(s.mode == Defeat) native::playVoice(L"oath\\voice\\defeat_retry.wav");
    else if(s.mode == Chat || s.mode == Intro || s.mode == Story) native::playVoice(L"oath\\voice\\voice_story_chat.wav");
   }
   if(s.level > native::lastLevelSeen){
    native::lastLevelSeen = s.level;
    native::playVoice(L"oath\\voice\\voice_level_up.wav");
   }
   if(f.originTimer >= 92 && (clockTick - native::lastOriginVoiceFrame) > 30){
    native::lastOriginVoiceFrame = clockTick;
    static const wchar_t* ov[5] = {
     L"oath\\voice\\origin_warrior.wav",
     L"oath\\voice\\origin_ranger.wav",
     L"oath\\voice\\origin_mage.wav",
     L"oath\\voice\\origin_thief.wav",
     L"oath\\voice\\origin_pirate.wav"
    };
    native::playVoice(ov[clamp(f.originFamily, 0, 4)]);
   }else if(f.seqBuff >= 716 && (clockTick - native::lastSeqVoiceFrame) > 30){
    native::lastSeqVoiceFrame = clockTick;
    native::playVoice(L"oath\\voice\\seq_buff.wav");
   }
   draw(native::LOGICAL_W, native::LOGICAL_H);
   native::renderHud(*native::backG);
  }

  // Present backBuf through OpenGL / GLSL 2.5D Afterlight Shader (or GDI+ fallback)
  RECT rc{}; GetClientRect(native::hwnd, &rc);
  int cw = max(1, (int)(rc.right - rc.left)), ch = max(1, (int)(rc.bottom - rc.top));
  if(native::glCtx.ready){
   BitmapData bd{};
   Rect lockR(0, 0, native::LOGICAL_W, native::LOGICAL_H);
   if(native::backBuf->LockBits(&lockR, ImageLockModeRead, PixelFormat32bppPARGB, &bd) == Ok){
    float hu = 0.5f, hv = 0.5f;
    if(native::bgmToastTimer > 0) --native::bgmToastTimer;
   if(native::bossBannerTimer > 0) --native::bossBannerTimer;
   if(native::started && !native::pauseMenu && s.mode == Play){
     hu = clamp(X(f.p), 0, native::LOGICAL_W) / (float)native::LOGICAL_W;
     hv = clamp(Y(f.p) - 24, 0, native::LOGICAL_H) / (float)native::LOGICAL_H;
    }
    float oBoost = f.originTimer > 0 ? (float)f.originTimer / 96.f : 0.f;
    float bBoost = f.seqBuff > 0 ? 1.f : 0.f;
    // Zone Multi-Bounce Diffuse GI color (C++ computed per realm!)
    float giR = 1.06f, giG = 0.96f, giB = 1.14f; // Lilac Kingdom warm violet-gold
    if(bossId() >= 0 && f.mobs[0].hp > 0){ giR = 1.18f; giG = 0.82f; giB = 0.88f; }
    else if(f.area >= 110){ giR = 0.86f; giG = 1.04f; giB = 1.22f; } // Snowrika icy cyan
    else if(f.area >= 85){ giR = 1.12f; giG = 1.06f; giB = 0.92f; }  // Cernium celestial gold
    static const float lRGB[5][3] = {
     {1.0f, 0.62f, 0.30f}, {0.38f, 0.90f, 1.0f}, {0.82f, 0.58f, 1.0f}, {1.0f, 0.52f, 0.78f}, {0.35f, 0.96f, 0.84f}
    };
    int fam = clamp(native::started ? job().family : 0, 0, 4);
    native::glCtx.present(bd.Scan0, bd.Stride, cw, ch, hu, hv, (float)clockTick / 60.f,
     oBoost, bBoost, giR, giG, giB, lRGB[fam][0], lRGB[fam][1], lRGB[fam][2]);
    native::backBuf->UnlockBits(&bd);
   }
  }else{
   HDC hdc = GetDC(native::hwnd);
   Graphics winG(hdc);
   winG.SetInterpolationMode(InterpolationModeNearestNeighbor);
   winG.SetPixelOffsetMode(PixelOffsetModeHalf);
   winG.DrawImage(native::backBuf, Rect(0, 0, cw, ch));
   ReleaseDC(native::hwnd, hdc);
  }

  Sleep(1);
 }

 native::mixer.shutdown();
 native::glCtx.shutdown(native::hwnd);
 delete native::groundG; delete native::groundBuf;
 delete native::backG; delete native::backBuf;
 for(auto& kv : native::texCache) delete kv.second;
 GdiplusShutdown(gdipTok);
 return 0;
}
