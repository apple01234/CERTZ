#pragma once
// ============================================================================
// SERTZ — 기억의 서약 : 사용자 직접 수정용 C++ 자체 엔진 설정 (engine_config.hpp)
// ============================================================================
// 이 파일의 기본값을 수정하고 build_wasm.bat / build_exe.bat (또는 npm run engine:exe)를
// 실행하면 C++ 엔진에 즉시 반영됩니다.
// 또한 게임 실행 중 F2 키를 누르거나 app/oath/engine_mod.json을 편집해
// 재컴파일 없이 실시간으로 튜닝할 수도 있습니다.
// ============================================================================

namespace cfg {

// ── 1. 기본 컴파일 타임 엔진 상수 (직접 수정 가능) ─────────────────────────
constexpr int DEFAULT_MOVE_SPEED_PCT    = 100; // 플레이어 이동 속도 (%) [50..250]
constexpr int DEFAULT_DAMAGE_PCT        = 100; // 플레이어 공격력 배율 (%) [50..500]
constexpr int DEFAULT_ANIM_SPEED_PCT    = 100; // 스프라이트 아틀라스 애니메이션 속도 (%) [25..300]
constexpr int DEFAULT_SPRITE_SCALE_PCT  = 100; // 캐릭터/보스 스프라이트 크기 (%) [60..160]
constexpr int DEFAULT_CAMERA_SMOOTH_PCT = 100; // 카메라 추적 부드러움 (%) [20..250]
constexpr int DEFAULT_SHAKE_SCALE_PCT   = 100; // 화면 흔들림 강도 (%) [0..250]
constexpr int DEFAULT_BOSS_HP_PCT       = 100; // 보스 체력 배율 (%) [50..300]
constexpr int DEFAULT_COOLDOWN_PCT      = 100; // 스킬 쿨타임 배율 (%) [25..200]
constexpr int DEFAULT_DASH_GHOSTS       = 1;   // 대시 잔상 표시 (0=끔, 1=켬)
constexpr int DEFAULT_ATLAS_DEBUG       = 0;   // 스프라이트 아틀라스 프레임/히트박스 디버그 (0=끔, 1=켬)

// ── 2. 튜닝 키 ID (WASM setTuning / getTuning & engine_mod.json 공통) ─────
enum TuningKey : int {
 KeyMoveSpeed    = 0,
 KeyDamage       = 1,
 KeyAnimSpeed    = 2,
 KeySpriteScale  = 3,
 KeyCameraSmooth = 4,
 KeyShakeScale   = 5,
 KeyBossHp       = 6,
 KeyCooldown     = 7,
 KeyDashGhosts   = 8,
 KeyAtlasDebug   = 9,
 KeyCount        = 10
};

// ── 3. 런타임 튜닝 상태 ────────────────────────────────────────────────────
struct EngineTuning {
 int moveSpeedPct    = DEFAULT_MOVE_SPEED_PCT;
 int damagePct       = DEFAULT_DAMAGE_PCT;
 int animSpeedPct    = DEFAULT_ANIM_SPEED_PCT;
 int spriteScalePct  = DEFAULT_SPRITE_SCALE_PCT;
 int cameraSmoothPct = DEFAULT_CAMERA_SMOOTH_PCT;
 int shakeScalePct   = DEFAULT_SHAKE_SCALE_PCT;
 int bossHpPct       = DEFAULT_BOSS_HP_PCT;
 int cooldownPct     = DEFAULT_COOLDOWN_PCT;
 int dashGhosts      = DEFAULT_DASH_GHOSTS;
 int atlasDebug      = DEFAULT_ATLAS_DEBUG;

 void reset(){
  moveSpeedPct    = DEFAULT_MOVE_SPEED_PCT;
  damagePct       = DEFAULT_DAMAGE_PCT;
  animSpeedPct    = DEFAULT_ANIM_SPEED_PCT;
  spriteScalePct  = DEFAULT_SPRITE_SCALE_PCT;
  cameraSmoothPct = DEFAULT_CAMERA_SMOOTH_PCT;
  shakeScalePct   = DEFAULT_SHAKE_SCALE_PCT;
  bossHpPct       = DEFAULT_BOSS_HP_PCT;
  cooldownPct     = DEFAULT_COOLDOWN_PCT;
  dashGhosts      = DEFAULT_DASH_GHOSTS;
  atlasDebug      = DEFAULT_ATLAS_DEBUG;
 }
};

inline int clampTuning(int v, int lo, int hi){
 return v < lo ? lo : (v > hi ? hi : v);
}

inline void applyTuning(EngineTuning& t, int key, int value){
 switch(key){
  case KeyMoveSpeed:    t.moveSpeedPct    = clampTuning(value, 50, 250); break;
  case KeyDamage:       t.damagePct       = clampTuning(value, 50, 500); break;
  case KeyAnimSpeed:    t.animSpeedPct    = clampTuning(value, 25, 300); break;
  case KeySpriteScale:  t.spriteScalePct  = clampTuning(value, 60, 160); break;
  case KeyCameraSmooth: t.cameraSmoothPct = clampTuning(value, 20, 250); break;
  case KeyShakeScale:   t.shakeScalePct   = clampTuning(value, 0,  250); break;
  case KeyBossHp:       t.bossHpPct       = clampTuning(value, 50, 300); break;
  case KeyCooldown:     t.cooldownPct     = clampTuning(value, 25, 200); break;
  case KeyDashGhosts:   t.dashGhosts      = value ? 1 : 0; break;
  case KeyAtlasDebug:   t.atlasDebug      = value ? 1 : 0; break;
  default: break;
 }
}

inline int readTuning(const EngineTuning& t, int key){
 switch(key){
  case KeyMoveSpeed:    return t.moveSpeedPct;
  case KeyDamage:       return t.damagePct;
  case KeyAnimSpeed:    return t.animSpeedPct;
  case KeySpriteScale:  return t.spriteScalePct;
  case KeyCameraSmooth: return t.cameraSmoothPct;
  case KeyShakeScale:   return t.shakeScalePct;
  case KeyBossHp:       return t.bossHpPct;
  case KeyCooldown:     return t.cooldownPct;
  case KeyDashGhosts:   return t.dashGhosts;
  case KeyAtlasDebug:   return t.atlasDebug;
  default:              return 0;
 }
}

} // namespace cfg
