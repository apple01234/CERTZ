# SERTZ — Godot 4.8 .NET 리메이크

Phase 0 감사 보고서에 따라 기존 웹 클라이언트·서버를 무손상 보존한 상태에서 `godot/` 디렉터리에 구축한 **Godot 4.8.0-stable (.NET) + C# / .NET 10.0 LTS** 리메이크 버티컬 슬라이스입니다.

## 라일락 월드 첫 여덟 구역

새 게임에서 하루의 회상과 선택을 마치고 라일락에게 접근한다. WASD로 이동하고 G로 대화하거나 포털을 이용한다. 마을에서 레지스터의 수련 의뢰를 받고 J로 공격하고 Space로 회피한다. 수련을 보고한 뒤 시장과 분수 중 한쪽 길을 따라 성으로 간다. 성의 북쪽 회랑과 남쪽 계단을 지나 감옥에서 레벨 5 이상일 때 직접 검을 뽑는다. 이어지는 골목에서 디오의 사념체와 맞서고 다음 구역으로 이동한다. 기술은 Q·E·R, 궁극기는 F다. 기존 저장이 있으면 타이틀에서 이어하기를 선택할 수 있다.

`lilacworld1x1`부터 `lilacworld2x4`까지 세 개의 TileMapLayer에 지면·경계·세부 장식을 배치한다. 나머지 108개 구역에는 기존 구성을 유지한다. 길, 충돌, 적 이동, 퀘스트 안내는 같은 통행 정보를 참조한다. 편집은 저장소 루트의 `tools/godot/prepare-storyworld.mjs`와 `lilac-paths.mjs`, `stone-rooms.mjs`에서 하고 Node 24로 재생성한다.

[절벽](../docs/godot/screens/cliff.png) · [마을](../docs/godot/screens/market.png) · [성](../docs/godot/screens/castle.png) · [감옥](../docs/godot/screens/prison.png)

## 플랫폼 지원 정책
- **PC (Windows / Linux / macOS)**: 공식 안정 지원 (1차 목표)
- **Android (.NET)**: 실험적 지원 (단계적 검증)
- **Web (HTML5 / WASM)**: Godot C#/.NET 미지원 (기존 웹 버전은 `main`의 Next.js + Phaser 클라이언트가 계속 담당)

## 구조
- `src/Sertz.Core/` — Godot 런타임 비의존 순수 C# 도메인 코어 (`net10.0`)
  - `Combat/DamageModel.cs`: 합연산 버프 상한 2.0, 방어 감면 최대 75%, 최소 피해 1
  - `Combat/StatusEffects.cs`: 7종 상태이상(둔화·경직·출혈·냉기·감전·낙인·쇠약) 불변 스택/만료
  - `Combat/SynergyReactions.cs`: 상태이상 시너지 폭발 3종(**혈액 폭발**, **연쇄 뇌관**, **과부하**)
  - `Combat/ActionCombatController.cs`: 3단 콤보, 150ms 입력 버퍼, 대시 캔슬, 저스트 회피, 접근성 흔들림/섬광 강도
  - `Combat/HaruSwordsmanship.cs`: 하루 검술 계보(전사→버서커), 검기·공명 자원, 출혈→낙인→기폭→일섬 연계
  - `Relics/RelicCatalog.cs`, `RelicDraftEngine.cs`: Balatro 철학 유물 12종(고유 규칙 + 트레이드오프 + 태그 곱연산 시너지) 및 3지선다 드래프트
  - `World/WorldCatalog.cs`, `World/StoryProgressionEngine.cs`: main 정본 `Data/WorldData.json`(116구역: 시작 마을·라일락 월드 68·그랜드 플레닛 41·스노리카 외전 6) 로드, 포털/워프/마을 복귀
  - `Progression/CharacterProgression.cs`: 5계열 35직업 전직 체인, 경험치/레벨(`long`), 확정형 장비·물약, 구역 의뢰(보스 소환수 집계 제외)
  - `Ai/EnemyAi.cs`, `BossDioAi.cs`, `StoryBossAi.cs`: 사념체·도깨비·저주받은 파수꾼 3역할과 정본 보스 14종(디오 2페이즈 및 해롤드·베로딘·라시온·페르온·스칼렛 3국면·데스크니스·그랜드 플레닛·스노리카)
  - `Narrative/CanonLore.cs`, `PrologueData.cs`, `NameAudit.cs`: `Data/Prologue.json`(프롤로그 선택지 `haruWho` 포함) 및 31종 초상화 매핑, 제3자 IP·실존인물 의심 명칭 자동 감사
  - `Save/SaveSchema.cs`: `user://sertz_save.json` 확장 캠페인 스키마 + SHA-256 무결성 검증 + 레거시 웹 세이브 마이그레이션 (자동사냥·일일숙제·가챠·광고·스타포스 전면 배제)
- `src/Sertz.Godot/` & `scenes/` — Godot 4.8 네이티브 씬 트리(`TitleScreen`, `World`, `Player`, `Enemy`, `BossDio`, `HUD`, `RelicDraftOverlay`, `DialogueOverlay`), 일반화 보스(`StoryBoss2D`), 통합 월드 메뉴(`WorldMenuOverlay`: 이동 부적·전직·장비/마을 정비·선택 수련) 및 Autoload 4종
- `tools/godot/` — `extract-prologue.mjs`, `extract-world-data.mjs` (`main` TypeScript 정본 → `godot/Data/*.json` 재현성 추출기)
- `src/Sertz.Tests/` — xUnit 2.9.3 결정론적 도메인·데이터·에셋 무결성 자동화 테스트 (27개)

## 로컬 빌드 · 테스트 · 실행 (PC)
```sh
# 1. 솔루션 전체 빌드 (.NET 10.0 LTS SDK 필요)
dotnet build godot/Sertz.sln

# 2. 순수 C# 도메인 자동화 테스트 실행 (xUnit 2.9.3)
dotnet test godot/Sertz.sln

# 3. Godot 4.8 .NET 에디터에서 열기
#    godot/project.godot 선택 후 F5 실행

# 4. Android APK 원격 빌드 (GitHub Actions)
#    godot-apk-v* 태그 푸시 또는 Actions > "Godot 4.8 .NET Android APK (SERTZ Remake)" 수동 실행
```

## 구역 검증

[Linux 설치 절차](../docs/godot/TOOLCHAIN.md)에 따라 빌드 및 최초 임포트 후 저장소 루트에서 실행한다.

```sh
node tools/godot/prepare-storyworld.mjs --check
node tools/godot/extract-prologue.mjs --check
node tools/godot/extract-world-data.mjs --check
XDG_DATA_HOME=$(mktemp -d /tmp/sertz-route-XXXXXX) godot48 --headless --path godot --fixed-fps 60 res://tests/StoryRoute.tscn
```

화면 검수 시 같은 명령에서 `--headless`를 빼고 새 임시 폴더를 사용한다. 테스트는 원래 세이브 경로에서 실행되지 않는다. 대화 선택, 역주행, 의뢰 거절과 재수락, 전투, 검 획득, 디오 격퇴, 저장 재로드를 검사한다. 18,000 물리 틱 내에 완료하지 못하면 실패한다. 자동 이동 소요 시간으로 사람의 플레이 시간이나 재미를 평가할 수 없다.
