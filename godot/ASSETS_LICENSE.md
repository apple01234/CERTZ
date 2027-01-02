# SERTZ Godot 4.8 리메이크 에셋 라이선스 대장 (Phase 0 감사 보고서 4절 B)

## 채택 에셋 (`godot/assets/`)
| 분류 | 파일 | 출처 / 라이선스 |
|---|---|---|
| 기존 주인공·적·보스 스프라이트 | `sprites/haru.png`, `thought.png`, `dokkaebi.png`, `deckhand.png`, `dio.png` (+ `.json`) | 프로젝트 자체 제작 |
| 지형 타일 | `tiles/ground_slate.png`, `ground_forest.png`, `ground_violet.png` | DCSS (CC0 1.0) |
| UI 아이콘 | `ui/heart_full.png`, `heart_half.png`, `heart_empty.png` | ArMM1998 (CC0 1.0) |
| 기술 도트 | `ui/arts.png`, `ui/crossguard.png` | 기존 웹 `public/assets/skillicon`의 23개 아이콘을 32px로 재편집, 검 모양 장식은 프로젝트 자체 제작 |
| 한글 UI 폰트 | `fonts/Galmuri11.woff2` | quiple / Lee Minseo (SIL OFL 1.1) |
| 캐릭터·보스 14종 동작 시트, 에필로그 배경과 초상화 | `cast/*.png`, `portraits/*.png`, `sprites/*-portrait.png` | 프로젝트 자체 제작 (`tools/godot/draw-oath-cast.py`) |
| 라일락·벨리카·루시·스칼렛·하루의 상반신, 눈 깜박임과 얼굴 | `illustrations/*.webp` | 프로젝트 자체 제작 (`tools/godot/paint-oath.mjs`) |
| 정본 보스 12종 | `bosses/*.png`, `bosses/*.json` | 프로젝트 자체 정본 리소스 (`public/assets/story-bosses/`) |
| 챕터 지형 타일 13종 | `tiles/terrain_*.png` | 프로젝트 자체 정본 리소스 (`public/assets/chapter-terrain/`) |
| 배경음악 (BGM) | `audio/bgm_forest_1.ogg`, `audio/bgm_kingdom_boss.ogg` | Kevin MacLeod, incompetech.com (CC-BY 4.0) |
| 크리처 효과음 | `audio/sfx_roar.ogg`, `sfx_die.ogg`, `sfx_bossdie.ogg` | Rubberduck / SubspaceAudio (CC0 1.0) |
| 검술·스킬 효과음 | `audio/skl_sword1~3.ogg`, `skl_iainuki1.ogg`, `skl_rage1.ogg`, `skl_dark1.ogg`, `skl_heavydash1.ogg` | SoundEffect-Lab (무료 상업 이용 허용) |

## 라일락 월드와 타이틀

- `story/Overworld.png`와 `story/objects.png`는 [ArMM1998 원본](https://opengameart.org/content/zelda-like-tilesets-and-sprites) CC0 1.0이다. 원본 압축 파일의 해시는 [CREDITS](assets/story/CREDITS.txt)에, 각 PNG 해시는 준비 스크립트에 있다. 포털은 varkalandar의 CC BY 4.0 작업을 기존 웹에서 변환한 버전이다.
- `story/lil_rat_*`는 기존 0x72 CC0 계열 수련용 쥐다. 출처 기록은 커밋 `13a3f7cb`에 있다. 네 가지 전투 효과에는 [PixelFX MIT 원문](assets/story/pixelfx-LICENSE.txt)을 포함한다.
- `title/` 레이어 11개와 라일락·레지스터, 아이콘, 횃불, 그림자와 빛은 기존 웹 리소스를 사용한다. [웹 크레딧](../public/assets/CREDITS.md)을 함께 확인한다.
- `fonts/Galmuri11.ttf`는 기존 WOFF2의 압축을 해제한 파일이다. [SIL OFL 1.1](assets/fonts/Galmuri-OFL.txt)을 동봉했다.
- 배경음악 두 파일은 위 대장의 표기와 웹 크레딧 vc288의 자체 제작 표기가 다르다. 공개 배포 전 원 출처 및 권리 확인이 필요하다.

## 의도적 제외 에셋 (재배포·상업 제한 또는 미검증)
- `hero_*.png` (Mystic Woods 비상업 제한)
- 유료 Unity Asset Store 팩 (SPUM, Fantasy UI SFX `sfx_swing.ogg` 등)
- `32rogues` (재배포 금지)
- 미검증 itch.io 보스 팩
