# Live2D Cubism SDK (GDCubism) 모델 연동 가이드

`CastPortrait`는 **듀얼 백엔드**로 동작합니다.

1. **즉시 동작 (2.5D Live2D풍 셰이더 연출)**: `.moc3` 모델이 없는 상태에서도 기존 900×880 `.webp` 일러스트(`res://assets/illustrations/{id}.webp`)에 호흡, 리듬 스웨이, 마우스 시선 추적, 2차 물리 머리카락·옷자락 흔들림, 자연 깜빡임, 대사 립싱크, 터치·감정·각성 리액션을 즉시 재생합니다.
2. **Live2D Cubism SDK 자동 전환**: 아래 절차로 `GDCubism` 애드온과 `.moc3`/`.model3.json` 모델을 배치하면 코드 수정 없이 `GDCubismBridge`가 실제 Live2D 모델로 자동 전환합니다.

## 1. GDCubism 애드온 설치 (Godot 4)
1. Live2D 공식 사이트에서 **Live2D Cubism SDK for Native**를 다운로드하고 라이선스에 동의합니다.
2. [GDCubism](https://github.com/MizunagiKB/gd_cubism) 릴리스 또는 빌드 결과물(`addons/gd_cubism/`)을 `godot/addons/gd_cubism/`에 배치합니다.
3. Godot 프로젝트 설정의 GDExtension이 `GDCubismUserModel` 클래스를 등록하면 런타임에서 자동 감지됩니다.

## 2. 캐릭터 모델 배치 경로
Live2D Cubism Editor에서 내보낸 모델 파일(`.model3.json`, `.moc3`, `.physics3.json`, `textures/`, `motions/`, `expressions/`)을 아래 경로에 넣습니다.

- `godot/assets/live2d/lilac/lilac.model3.json`
- `godot/assets/live2d/vellica/vellica.model3.json`
- `godot/assets/live2d/lucy/lucy.model3.json`
- `godot/assets/live2d/scarlet/scarlet.model3.json`
- `godot/assets/live2d/haru/haru.model3.json`

## 3. 자동 연동되는 파라미터 및 모션 그룹
- **파라미터**: `ParamAngleX`, `ParamAngleY`, `ParamAngleZ`, `ParamBodyAngleX`, `ParamEyeBallX`, `ParamEyeBallY`, `ParamEyeLOpen`, `ParamEyeROpen`, `ParamMouthOpenY`, `ParamBreath`, `ParamHairFront`, `ParamHairSide`, `ParamHairBack`
- **모션 그룹**: `Idle`, `Talk`, `Happy`, `Surprise`, `Focus`, `Sad`, `TapBody`, `Awaken`
- **표정 ID**: `exp_normal`, `exp_happy`, `exp_surprise`, `exp_focus`, `exp_sad`, `exp_smile`, `exp_awaken`
