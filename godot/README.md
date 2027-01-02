# SERTZ — Godot 4.8 .NET 리메이크

이 작업 폴더의 플레이 대상은 `godot/` 디렉터리에 구축한 **Godot 4.8.0-stable (.NET) + C# / .NET 10.0 LTS** 리메이크입니다. 이번 빌드는 Windows에서 검증했습니다.

## 첫 플레이와 조작

새 게임에서 하루의 회상과 선택을 마치고 라일락에게 접근한다. WASD로 이동하고 G로 대화하거나 포털을 이용한다. 마을에서 레지스터의 수련 의뢰를 받고 J로 공격하고 Space로 회피한다. 수련을 보고한 뒤 시장과 분수 중 한쪽 길을 따라 성으로 간다. 성의 북쪽 회랑과 남쪽 계단을 지나 감옥에서 레벨 5 이상일 때 직접 검을 뽑는다. 이어지는 골목에서 디오의 사념체와 맞서고 다음 구역으로 이동한다. 기술은 Q·E·R, 궁극기는 F다. 기존 저장이 있으면 타이틀에서 이어하기를 선택할 수 있다.

기본 공격 J를 누르고 있어도 회피와 기술을 예약할 수 있다. 기술의 재사용 시간이 150ms 미만으로 남았을 때 누르면 준비되는 순간 한 번 발동한다. 회피 입력이 우선이다. 공명 100에서 V를 눌러 9초간 각성한다. 검을 뽑은 뒤 저스트 회피하면 현재 계열의 F 기술이 다시 준비된다.

보스의 붉은 영역 안에 있을 때 발밑 화살표가 금빛으로 좁혀지는 순간이 저스트 회피 타이밍이다. 탄막은 발사 시점이 아니라 몸에 닿기 직전에 피한다. 연속 공격의 첫 타를 저스트 회피하면 2타를 끊는다. 보스의 금빛 고리와 상단의 남은 시간이 반격 기회를 뜻한다. 이 시간은 자신의 공격 강화 시간과 다를 수 있다.

| 계열 | 추천 입력 | 노릴 기회 |
| --- | --- | --- |
| 전사 | Q → E → R → F | 검기 40에서 반격 중 서약 초신성을 일으켜 일섬으로 잇는다. |
| 궁수 | E → Q → F | 표식 대상을 관통해 화살비를 쓴다. R로 거리를 벌릴 수 있다. |
| 마법사 | Q → R → Q | 과부하로 빙탄을 다시 준비한다. Q → E → R은 초신성으로 이어진다. |
| 도적 | Space → Q → F | 회피로 적을 스쳐 감전시킨 뒤 암습으로 참수에 필요한 검기를 모은다. |
| 해적 | J 3타 → E → F → R | 연격 막타로 검기를 모으고 만조의 혈액 폭발로 연막 비용을 돌려받는다. |

- 가방(B/I)은 모험 수첩처럼 펼쳐진다. 왼쪽에서 캐릭터·능력치·착용 장비를 보고, 오른쪽에서 장비를 고르면 왼쪽이 비교 페이지로 바뀐다. 장비 교체를 눌러 적용하고, 뒤로 또는 Esc로 캐릭터 페이지로 돌아간다. 물약은 누르면 즉시 사용한다.
- PC는 오른쪽 아래 메뉴 또는 단축키를 쓴다. 상점(O)·전직(K)·유물(L)은 목록에서 선택한 항목을 오른쪽에서 비교하고 실행 버튼으로 적용한다. 실행 버튼에서 Esc를 누르면 목록으로 돌아간다. 물약은 누르면 즉시 구입한다.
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
  - `Combat/HaruSwordsmanship.cs`, `Combat/FamilyStyle.cs`: 검기·공명, 다섯 계열의 기술과 연계. 승급은 계열 기술을 계승한다.
  - `Relics/RelicCatalog.cs`, `RelicDraftEngine.cs`: 유물 15종, 신규 장착 3칸, 획득과 장착 분리, 최대 3개 후보 중 선택
  - `World/WorldCatalog.cs`, `World/StoryProgressionEngine.cs`: main 정본 `Data/WorldData.json`(116구역: 시작 마을·라일락 월드 68·그랜드 플레닛 41·스노리카 외전 6) 로드, 포털/워프/마을 복귀
  - `Progression/CharacterProgression.cs`: 5계열 35직업 전직 체인, 경험치/레벨(`long`), 확정형 장비·물약, 구역 의뢰(보스 소환수 집계 제외)
  - `Ai/EnemyAi.cs`, `BossDioAi.cs`, `StoryBossAi.cs`: 사념체·도깨비·저주받은 파수꾼 3역할과 정본 보스 14종(디오 2페이즈 및 해롤드·베로딘·라시온·페르온·스칼렛 3국면·데스크니스·그랜드 플레닛·스노리카)
  - `Narrative/CanonLore.cs`, `PrologueData.cs`, `NameAudit.cs`: `Data/Prologue.json`(프롤로그 선택지 `haruWho` 포함) 및 31종 초상화 매핑, 제3자 IP·실존인물 의심 명칭 자동 감사
  - `Save/SaveSchema.cs`: `user://sertz_save.json` 확장 캠페인 스키마 + SHA-256 무결성 검증 + 레거시 웹 세이브 마이그레이션 (자동사냥·일일숙제·가챠·광고·스타포스 전면 배제)
- `src/Sertz.Godot/` & `scenes/` — Godot 4.8 네이티브 씬 트리(`TitleScreen`, `World`, `Player`, `Enemy`, `BossDio`, `HUD`, `RelicDraftOverlay`, `DialogueOverlay`), 일반화 보스(`StoryBoss2D`), 통합 월드 메뉴(`WorldMenuOverlay`: 이동 부적·전직·가방·상점·유물·도전·선택 수련) 및 프로젝트 설정에 등록된 Autoload
- `tools/godot/` — `extract-prologue.mjs`, `extract-world-data.mjs` (`main` TypeScript 정본 → `godot/Data/*.json` 재현성 추출기)
- `src/Sertz.Tests/` — xUnit 2.9.3 결정론적 도메인·데이터·에셋 무결성 자동화 테스트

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

Linux에서 Godot 4.8 .NET으로 `godot/project.godot`의 에셋 임포트를 마친 뒤 저장소 루트에서 실행한다. `GODOT_BIN`에는 .NET 버전 실행 파일의 이름이나 절대 경로를 지정한다.

```sh
dotnet build godot/Sertz.sln -c Debug
dotnet test godot/src/Sertz.Tests --no-build
GODOT_BIN=godot48 bash tools/godot/verify-routes.sh
```

[검증 스크립트](../tools/godot/verify-routes.sh)는 시나리오마다 빈 임시 폴더를 `XDG_DATA_HOME`으로 사용하고 종료 시 삭제한다. 각 단계는 240초 안에 성공 표식을 남겨야 한다. 오류가 발생하면 해당 로그를 출력하고 중단한다.

- `WorldRoute`는 116개 구역의 입구에서 출발해 게임 내 길찾기와 플레이어 충돌체로 시작점, NPC, 주요 목표, 저장 별, 메아리 꽃, 출구를 거쳐 입구로 돌아온다. 보스 14종은 각 전장에서 첫 공격까지 추적하게 하고, 정지 시 피격과 대시 회피를 검사한다. 별도 시도에서 조준 직후 임시 벽을 세워 피해가 차단되는지도 확인한다.
- `CombatRoute`는 같은 장비의 다섯 계열로 공통 입력과 추천 연계를 비교한다. 기술 예약, 표식 우선 관통과 범위 공격, 투사체 접촉·빗나감·벽 차단, 일제 사격당 피해 횟수와 화면 효과 초기화도 검사한다.
- `SaveRoute`와 `QuitRoute`는 저장 실패와 복구를 검사한다. 임시 저장 경로를 의도적으로 막으므로 쓰기 실패 경고가 발생한다. 종료 취소 시 일시 정지 상태를 복원하고 재시도 성공 시 최신 진행과 이전 백업을 확인한다.
- `StoryRoute`는 36,000 물리 틱 안에 입력으로 대화, 의뢰 거절과 재수락, 전투, 저장 및 재로드를 검사한다. 별도 `--campaign-route`는 이동과 처치를 단축해 엔딩까지 퀘스트 진행을 확인한다. 이 결과로 실제 완주 시간이나 보스의 모든 공격 패턴을 평가할 수는 없다.
- `KeyboardDuels`와 `TouchDuels`는 [같은 18가지 상황](../tools/godot/play-duels.gd)에서 정지·보행·저스트 회피 후 반격을 각각 시험한다. 전장과 위치, 일부 단계의 체력은 지정하고 이후에는 키보드 또는 모의 터치로 조작한다. 반격 안내와 실제 판정이 일치해야 하며, 두 방식의 체력 손실·저스트 회피 횟수·반격 피해를 대조한다. 실제 휴대폰 입력 지연을 재는 검사는 아니다.
