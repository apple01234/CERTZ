#pragma once
// ============================================================================
// SERTZ — 스프라이트 아틀라스 & 애니메이션 엔진 (atlas.hpp)
// ============================================================================
// 모든 캐릭터(하루/NPC), 몬스터, 보스, 포탈, 수집품, 타격 이펙트를
// 통합 스프라이트 아틀라스 클립 테이블로 관리합니다.
// 컴파일 타임 기본값(kDefaultClips)을 직접 수정하거나, 게임 실행 중 F2 에디터 /
// setAnimClip() API / engine_mod.json으로 실시간 편집할 수 있습니다.
// ============================================================================

namespace atlas {

enum ClipId : int {
 HeroIdleDown = 0,
 HeroIdleSide,
 HeroIdleUp,
 HeroWalkDown,
 HeroWalkSide,
 HeroWalkUp,
 HeroAttack,
 HeroHurt,
 NpcIdle,
 MobWalk,
 MobWindup,
 BossWalk,
 BossWindup,
 PortalSpin,      // 512x64 packed portal_atlas.png (8 frames x 64x64)
 CollectibleStar, // 64x16 save_star.png (4 frames x 16x16)
 SlashBasic,      // 680x520 sword-slash.png (5x5 grid, 136x104)
 SlashSkill,      // 820x540 double-slash.png (5x5 grid, 164x108)
 HitSpark,        // 544x320 hit-spark.png (4x4 grid, 136x80)
 ClipCount
};

struct Clip {
 int defaultSheet;  // 기본 스프라이트 시트 슬롯 ID (-1이면 호출 시 지정)
 int startFrame;    // 아틀라스 시작 프레임 인덱스
 int frameCount;    // 클립 총 프레임 수
 int ticksPerFrame; // 프레임당 60Hz 틱 수 (작을수록 빠름)
 int cols;          // 아틀라스 가로 열 수
 int cellW;         // 1프레임 원본 픽셀 너비
 int cellH;         // 1프레임 원본 픽셀 높이
 bool loop;         // 반복 재생 여부
};

// ── 컴파일 타임 기본 아틀라스 클립 정의 ────────────────────────────────────
constexpr Clip kDefaultClips[ClipCount] = {
 // sheet, start, count, ticks, cols, cellW, cellH, loop
 {  3,  0,  4, 15,  8,  96,  96, true  }, // HeroIdleDown  (768x384 8x4 atlas)
 {  3,  8,  4, 15,  8,  96,  96, true  }, // HeroIdleSide  (768x384 8x4 atlas)
 {  3, 16,  4, 15,  8,  96,  96, true  }, // HeroIdleUp    (768x384 8x4 atlas)
 {  3,  0,  8,  4,  8,  96,  96, true  }, // HeroWalkDown  (8-frame smooth walk)
 {  3,  8,  8,  4,  8,  96,  96, true  }, // HeroWalkSide  (8-frame smooth walk)
 {  3, 16,  8,  4,  8,  96,  96, true  }, // HeroWalkUp    (8-frame smooth walk)
 {  3, 30,  2,  4,  8,  96,  96, false }, // HeroAttack    (2-frame crisp strike)
 {  3, 28,  2,  4,  8,  96,  96, false }, // HeroHurt      (2-frame recoil)
 { -1,  0,  4, 15,  8,  96,  96, true  }, // NpcIdle       (768x384 8x4 atlas)
 { -1,  0,  8,  4,  8,  64,  64, true  }, // MobWalk       (512x128 8x2 atlas)
 { -1,  8,  8,  3,  8,  64,  64, true  }, // MobWindup     (512x128 8x2 atlas)
 { 23,  8,  8,  4,  8, 256, 256, true  }, // BossWalk      (2048x1024 8x4 atlas)
 { 23, 24,  8,  3,  8, 256, 256, true  }, // BossWindup    (2048x1024 8x4 atlas)
 { 12,  0, 16,  3, 16,  64,  64, true  }, // PortalSpin    (1024x64 16x1 atlas)
 {  8,  0,  8,  4,  8,  16,  16, true  }, // CollectibleStar (128x16 8x1 atlas)
 {  9,  0, 20,  1,  5, 136, 104, false }, // SlashBasic
 { 10,  0, 25,  1,  5, 164, 108, false }, // SlashSkill
 { 11,  0, 16,  1,  4, 136,  80, false }, // HitSpark
};

// ── 런타임 수정 가능 아틀라스 클립 테이블 (F2 에디터 / engine_mod.json 연동)
inline Clip clips[ClipCount] = {
 kDefaultClips[0],  kDefaultClips[1],  kDefaultClips[2],  kDefaultClips[3],
 kDefaultClips[4],  kDefaultClips[5],  kDefaultClips[6],  kDefaultClips[7],
 kDefaultClips[8],  kDefaultClips[9],  kDefaultClips[10], kDefaultClips[11],
 kDefaultClips[12], kDefaultClips[13], kDefaultClips[14], kDefaultClips[15],
 kDefaultClips[16], kDefaultClips[17]
};

inline void resetClips(){
 for(int i = 0; i < ClipCount; ++i) clips[i] = kDefaultClips[i];
}

inline void editClip(int clipId, int startFrame, int frameCount, int ticksPerFrame, int loop){
 if(clipId < 0 || clipId >= ClipCount) return;
 Clip& c = clips[clipId];
 c.startFrame    = startFrame < 0 ? 0 : (startFrame > 63 ? 63 : startFrame);
 c.frameCount    = frameCount < 1 ? 1 : (frameCount > 32 ? 32 : frameCount);
 c.ticksPerFrame = ticksPerFrame < 1 ? 1 : (ticksPerFrame > 120 ? 120 : ticksPerFrame);
 c.loop          = loop != 0;
}

inline int readClipField(int clipId, int field){
 if(clipId < 0 || clipId >= ClipCount) return 0;
 const Clip& c = clips[clipId];
 switch(field){
  case 0: return c.startFrame;
  case 1: return c.frameCount;
  case 2: return c.ticksPerFrame;
  case 3: return c.cols;
  case 4: return c.cellW;
  case 5: return c.cellH;
  case 6: return c.loop ? 1 : 0;
  case 7: return c.defaultSheet;
  default: return 0;
 }
}

// 현재 틱과 animSpeedPct를 반영하여 아틀라스 프레임 인덱스를 계산
inline int sampleFrame(ClipId id, int tick, int animSpeedPct){
 const Clip& c = clips[id];
 if(c.frameCount <= 1) return c.startFrame;
 int scaledTicks = (c.ticksPerFrame * 100) / (animSpeedPct > 10 ? animSpeedPct : 100);
 if(scaledTicks < 1) scaledTicks = 1;
 int step = tick / scaledTicks;
 if(c.loop) step = ((step % c.frameCount) + c.frameCount) % c.frameCount;
 else step = step < 0 ? 0 : (step >= c.frameCount ? c.frameCount - 1 : step);
 return c.startFrame + step;
}

// 아틀라스 프레임의 소스 UV 사각형(u, v) 계산
inline void frameUV(const Clip& c, int frameIndex, int& u, int& v){
 u = (frameIndex % c.cols) * c.cellW;
 v = (frameIndex / c.cols) * c.cellH;
}

// 지정된 아틀라스 클립을 화면에 그리기 (sheetOverride >= 0이면 해당 시트 사용)
inline void drawClip(
 ClipId id, int tick, int animSpeedPct, int scalePct,
 int screenX, int screenY, int baseW, int baseH,
 bool flip = false, int sheetOverride = -1, bool debugRing = false
){
 const Clip& c = clips[id];
 int sheet = sheetOverride >= 0 ? sheetOverride : c.defaultSheet;
 int frame = sampleFrame(id, tick, animSpeedPct);
 int u = 0, v = 0;
 frameUV(c, frame, u, v);
 int w = (baseW * scalePct) / 100;
 int h = (baseH * scalePct) / 100;
 if(w < 8) w = 8;
 if(h < 8) h = 8;
 sprite(sheet, u, v, c.cellW, c.cellH, screenX - w / 2, screenY - h / 2, flip ? -w : w, h);
 if(debugRing){
  shape(4, screenX, screenY, w / 2, 1, 6);
 }
}

// 재생 진행도(명시적 프레임 번호)로 원샷 이펙트 아틀라스 그리기
inline void drawManualFrame(
 ClipId id, int frameOffset, int scalePct,
 int screenX, int screenY, int baseW, int baseH,
 bool flip = false, int sheetOverride = -1
){
 const Clip& c = clips[id];
 int sheet = sheetOverride >= 0 ? sheetOverride : c.defaultSheet;
 int idx = frameOffset < 0 ? 0 : (frameOffset >= c.frameCount ? c.frameCount - 1 : frameOffset);
 int frame = c.startFrame + idx;
 int u = 0, v = 0;
 frameUV(c, frame, u, v);
 int w = (baseW * scalePct) / 100;
 int h = (baseH * scalePct) / 100;
 if(w < 8) w = 8;
 if(h < 8) h = 8;
 sprite(sheet, u, v, c.cellW, c.cellH, screenX - w / 2, screenY - h / 2, flip ? -w : w, h);
}

} // namespace atlas
