# SERTZ — Godot 4.8 .NET 대규모 리메이크 감사 및 진행 보고서

## 1. 기존 프로젝트 전수조사 요약 (Phase 0)
- **원본 Phaser/Web (`src/`)**: 251개 파일 / 101,553줄 (`src/game/` 169개 파일 · 78,397줄)
- **정본 Godot 4.8 .NET (`godot/src/`)**: 60개 파일 / 12,900+줄 (`Sertz.Core`, `Sertz.Godot`, `Sertz.Tests`)
- **에셋 라이선스**: `godot/ASSETS_LICENSE.md` 기준 CC0 1.0(ArMM1998, DCSS, 0x72, Rubberduck), MIT(PixelFX), SIL OFL 1.1(Galmuri11), CC-BY 4.0(varkalandar) 검증 무료 에셋만 사용. AI 신규 에셋 배제.

## 2. 시스템 4분류 (유지 / 개선 / 전면 재설계 / 삭제·보류)
| 분류 | 대상 시스템 | 근거 |
| :--- | :--- | :--- |
| **유지** | 정본 스토리·세계관(`CanonLore`, 116구역 카탈로그, 14보스), 검증 무료 CC0/MIT 픽셀 에셋, `Sertz.Core` 순수 C# 규칙 분리 | 정체성과 저작권 안전성 보존 |
| **개선** | 액션 전투(`ActionCombatController`, `HaruSwordsmanship`), 60 FPS 선명한 픽셀 애니메이션(`HaruPlayer2D`), 발밑 콜리전(`Radius=14`, `SafeMargin=0.08`), 16종 Godot 4.8 플러그인 연동 | 저프레임 끊김·벽 걸림·타격감 병목 해소 |
| **전면 재설계** | 장비·성장 → Balatro 철학 기반 유물 드래프트(`RelicCatalog` 15종) & 5종 폭발 시너지(`SynergyReactions`: 서약 초신성/혈액 폭발/연쇄 뇌관/과부하/빙결 파쇄), 웹 UI → 네이티브 Godot Control HUD | 단순 스탯+5% 및 반복 파밍 탈피, 빌드 발견의 도파민 극대화 |
| **삭제 또는 보류** | 강제 광고(`ads.ts`), 패스/일일숙제(`pass.ts`), 스타포스 하락·큐브 RNG, 웹 전용 에디터·구형 멀티플레이(Phase 4 이후 재검토) | DDD 원칙 위배 및 핵심 재미 저해 |

## 3. 검증 상태 (정직한 기록)
- [x] 별도 마이그레이션 브랜치 생성 (`feat/godot48-ddd-remake`) 및 기존 Phaser/Web 원본 보존
- [x] C# 구문 중괄호·문자열·API 참조 정적 검사 통과
- [x] 유물 15종 트레이드오프 규칙 및 5종 시너지 로직·유닛 테스트 코드 추가
- [ ] **미검증**: `dotnet build` / `dotnet test` / Godot 4.8 헤드리스 및 실제 플레이 테스트 (현재 클라우드 리눅스 샌드박스에 `.NET 10 SDK` 및 `Godot 4.8` 바이너리·Godot MCP 미설치 → Windows 로컬 Godot 4.8 환경에서 검증 필요)
