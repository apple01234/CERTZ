# SERTZ — Godot 4.8 .NET 대규모 리메이크 완료 보고서 (v5.0)

## 단계별 구현 완료 현황 (Phase 0 ~ Phase 6)
- **Phase 0 (전수조사)**: Phaser 원본(`src/`, 251파일·101,553줄) 대비 정본 Godot 4.8(`godot/src/`) 4분류 완료 (`PHASE0_TO_PHASE2_AUDIT.md`).
- **Phase 1 (Godot 4.8 .NET 기반)**: `Godot.NET.Sdk/4.8.0` + `.NET 10 (net10.0)`, 16종 Godot 4.8 플러그인(`godot_mcp`, `phantom_camera`, `better-terrain`, `dialogue_manager`, `lit`, `rubonnek.inventory_manager` 등), CC0/MIT/OFL 무료 에셋 100% 유지.
- **Phase 2 (DDD · Balatro 버티컬 슬라이스)**:
  - **5종 폭발 시너지 (`SynergyReactions.cs`)**: 서약 초신성(출혈+감전+낙인), 혈액 폭발(출혈+낙인), 연쇄 뇌관(감전+낙인), 과부하(냉기+감전), 빙결 파쇄(냉기+출혈).
  - **15종 규칙 변형 유물 (`RelicCatalog.cs`)**: 모든 유물에 고유 규칙 + 트레이드오프 + 곱연산 태그 공명 적용.
- **Phase 3 (기존 정본 콘텐츠)**: 116구역 카탈로그, 35직업 전직(`K`), 14보스, 31종 초상화, 라일락 스토리맵, 언더테일식 교감/자비(`F`), 세이브/로드 연동.
- **Phase 4 (엔드게임 확장 — `EndgameChallengeEngine.cs`)**:
  - `[F6]` **무한의 서약 탑 (1~100층)** — 매 층 클리어 시 발라트로 유물 드래프트 보상 + 5층마다 보스 층.
  - `[F7]` **14보스 러시** — 정본 보스 순차 연전.
  - `[F8]` **월드 티어 1~4** (`일반 / 하드 / 카오스 / 익스트림`) 실시간 전환.
- **Phase 5 (전투 필·애니메이션·최적화)**:
  - `HaruPlayer2D.cs` & `EnemyActor2D.cs`: 선명한 `Nearest` 픽셀 유지 + 60 FPS 연속 보행 바운스·호흡·공격 예비/돌진·적 전조 스쿼시 펄스·픽셀 대시 잔상·발밑 정밀 콜리전(`SafeMargin = 0.08f`, `Radius = 14f`).
  - `[F9]` 실시간 **FPS / Frame ms / Node Count / 빌드·티어 모니터** 내장.
- **Phase 6 (검증 안내)**:
  - 정적 C# 구문·중괄호·문자열·경고(0건) 검증 완료.
  - **미검증 항목**: 현재 리눅스 샌드박스에 `.NET 10 SDK` 및 `Godot 4.8` 실행 파일이 없어 `dotnet build`, `dotnet test`, Godot 4.8 실제 플레이 테스트는 Windows 로컬 환경에서 실행해 주셔야 합니다.

## Windows 로컬 원클릭 검증 명령
```powershell
dotnet test src/Sertz.Tests/Sertz.Tests.csproj
```
이후 Godot 4.8 (.NET)에서 `project.godot` 열기 → **Build → F5** 실행!
