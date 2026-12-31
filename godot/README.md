# SERTZ — Godot 4.8 .NET 리메이크

이 작업 폴더의 플레이 대상은 `godot/` 디렉터리에 구축한 **Godot 4.8.0-stable (.NET) + C# / .NET 10.0 LTS** 리메이크입니다. 이번 빌드는 Windows에서 검증했습니다.

## 첫 플레이와 조작

새 게임에서 하루의 회상과 선택을 마치고 라일락에게 접근한다. WASD로 이동하고 G로 대화하거나 포털을 이용한다. 마을에서 레지스터의 수련 의뢰를 받고 J로 공격하고 Space로 회피한다. 수련을 보고한 뒤 시장과 분수 중 한쪽 길을 따라 성으로 간다. 성의 북쪽 회랑과 남쪽 계단을 지나 감옥에서 레벨 5 이상일 때 직접 검을 뽑는다. 이어지는 골목에서 디오의 사념체와 맞서고 다음 구역으로 이동한다. 기술은 Q·E·R, 궁극기는 F다. 기존 저장이 있으면 타이틀에서 이어하기를 선택할 수 있다.

기본 공격 J를 누르고 있어도 회피와 기술을 예약할 수 있다. 공명 100에서 V를 눌러 9초간 각성한다. 저스트 회피는 한 번만 보상한다. 검을 뽑은 뒤 저스트 회피하면 일섬을 다시 쓸 수 있다.

- PC는 오른쪽 아래 메뉴 또는 단축키를 쓴다. 가방(B/I)·상점(O)·전직(K)·유물(L)은 목록에서 선택한 항목을 오른쪽에서 비교하고 실행 버튼으로 적용한다. 실행 버튼에서 Esc를 누르면 목록으로 돌아간다. 물약은 누르면 즉시 구입하거나 사용한다.
- 모바일 가로 화면은 왼쪽 스틱과 오른쪽 공격·회피·기술 버튼을 함께 쓴다. 오른쪽 위 메뉴에서 가방 등을 열고, 상세 화면에서 뒤로 가면 목록으로 돌아온다. 채팅이나 메뉴를 열면 가상 패드의 입력을 놓는다.
- 유물 탭에서 전투가 끝난 후 장착을 바꾼다. 첫 수련 결과를 레지스터에게 보고하면 첫 유물을 고를 수 있다. 카드 선택 후 장착 또는 보관을 눌러 확정한다. 기존 저장의 초과 장착은 직접 해제할 때까지 유지된다.
- K로 전직 화면을 연다. 1차 계열은 첫 승급 전까지 자유롭게 전환할 수 있다. M은 지도, Tab은 미니맵 토글, N은 일지, C는 HP 물약, H는 마을 귀환, T는 교감이다.
- 116개 구역의 맵 데이터와 충돌, 이동은 같은 통행 정보를 참조한다. 잔디·꽃 밀도는 StoryWorld의 표시 단계에서 줄인다. 탑과 러시는 별도의 석조 바닥을 쓴다. 정본 재추출에는 이 폴더에 없는 원본 데이터가 필요할 수 있다.

## 플랫폼 지원 정책
- **PC (Windows / Linux / macOS)**: PC 우선 개발, 이번 빌드는 Windows에서 확인
- **Android (.NET)**: 실험적 지원 (단계적 검증)
- **Web (HTML5 / WASM)**: 이 체크아웃에 Godot 웹 빌드 없음

## 구조
- `src/Sertz.Core/` — Godot 런타임 비의존 순수 C# 도메인 코어 (`net10.0`)
  - `Combat/DamageModel.cs`: 합연산 버프 상한 2.0, 방어 감면 최대 75%, 최소 피해 1
  - `Combat/StatusEffects.cs`: 7종 상태이상(둔화·경직·출혈·냉기·감전·낙인·쇠약) 불변 스택/만료
  - `Combat/SynergyReactions.cs`: 시너지 5종(혈액 폭발, 연쇄 뇌관, 과부하, 빙결 파쇄, 서약 초신성)
  - `Combat/ActionCombatController.cs`: 3단 콤보, 150ms 입력 버퍼, 대시 캔슬, 저스트 회피, 접근성 흔들림/섬광 강도
  - `Combat/HaruSwordsmanship.cs`: 하루 검술 계보(전사→버서커), 검기·공명 자원, 출혈→낙인→기폭→일섬 연계
  - `Relics/RelicCatalog.cs`, `RelicDraftEngine.cs`: 유물 15종, 신규 장착 3칸, 획득과 장착 분리, 최대 3개 후보 중 선택
  - `World/WorldCatalog.cs`, `World/StoryProgressionEngine.cs`: main 정본 `Data/WorldData.json`(116구역: 시작 마을·라일락 월드 68·그랜드 플레닛 41·스노리카 외전 6) 로드, 포털/워프/마을 복귀
  - `Progression/CharacterProgression.cs`: 5계열 35직업 전직 체인, 경험치/레벨(`long`), 확정형 장비·물약, 구역 의뢰(보스 소환수 집계 제외)
  - `Ai/EnemyAi.cs`, `BossDioAi.cs`, `StoryBossAi.cs`: 사념체·도깨비·저주받은 파수꾼 3역할과 정본 보스 14종(디오 2페이즈 및 해롤드·베로딘·라시온·페르온·스칼렛 3국면·데스크니스·그랜드 플레닛·스노리카)
  - `Narrative/CanonLore.cs`, `PrologueData.cs`, `NameAudit.cs`: `Data/Prologue.json`(프롤로그 선택지 `haruWho` 포함) 및 31종 초상화 매핑, 제3자 IP·실존인물 의심 명칭 자동 감사
  - `Save/SaveSchema.cs`: `user://sertz_save.json` 확장 캠페인 스키마 + SHA-256 무결성 검증 + 레거시 웹 세이브 마이그레이션 (자동사냥·일일숙제·가챠·광고·스타포스 전면 배제)
- `src/Sertz.Godot/` & `scenes/` — Godot 4.8 네이티브 씬 트리(`TitleScreen`, `World`, `Player`, `Enemy`, `BossDio`, `HUD`, `RelicDraftOverlay`, `DialogueOverlay`), 일반화 보스(`StoryBoss2D`), 통합 월드 메뉴(`WorldMenuOverlay`: 이동 부적·전직·가방·상점·유물·도전·선택 수련) 및 프로젝트 설정에 등록된 Autoload
- `tools/godot/` — `extract-prologue.mjs`, `extract-world-data.mjs` (`main` TypeScript 정본 → `godot/Data/*.json` 재현성 추출기)
- `src/Sertz.Tests/` — xUnit 2.9.3 결정론적 도메인·데이터·에셋 무결성 자동화 테스트 (이번 검증 65개)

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

Windows에서는 저장소 루트에서 [격리 검증 도구](../review/verify.ps1)에 Godot 4.8 .NET 콘솔 실행 파일의 절대 경로를 전달한다. PowerShell에서 .\review\verify.ps1 -Godot $GodotExe 로 실행한다. 첫 실행은 별도 프로젝트를 복사하고 임포트하므로 수 분이 걸릴 수 있다. 화면 캡처와 실시간 계측은 -Graphics -Benchmark -Cases smoke 옵션으로 실행한다. 매 시나리오는 새로운 사용자 디렉터리에서 시작한다. [검증 기록과 제한](../review/REPORT.md)도 확인한다.

Linux에서 빌드와 임포트를 마친 경우 다음과 같이 실행한다.

```sh
XDG_DATA_HOME=$(mktemp -d /tmp/sertz-route-XXXXXX) godot48 --headless --path godot --fixed-fps 60 res://tests/StoryRoute.tscn
```

화면 검수 시 같은 명령에서 `--headless`를 빼고 새 임시 폴더를 사용한다. 테스트는 원래 세이브 경로에서 실행되지 않는다. 대화 선택, 역주행, 의뢰 거절과 재수락, 전투, 검 획득, 디오 격퇴, 저장 재로드를 검사한다. 18,000 물리 틱 내에 완료하지 못하면 실패한다. 자동 이동 소요 시간으로 사람의 플레이 시간이나 재미를 평가할 수 없다.
