# SERTZ 개발 도구와 내보내기

## 선택 근거

| 항목 | 고정값 | 확인한 근거 |
| --- | --- | --- |
| 편집기 · 내보내기 템플릿 | Godot 4.8 stable .NET, Linux x86_64 | [공식 릴리스](https://github.com/godotengine/godot-builds/releases/tag/4.8-stable)의 mono 파일 2개. [공식 배포 메타데이터](https://api.github.com/repos/godotengine/godot-builds/releases/tags/4.8-stable)에서 정식 버전 여부와 SHA-256 확인 |
| C# 빌드 | Godot.NET.Sdk/4.8.0, net10.0, .NET SDK 10.0.405, 런타임 10.0.16 | [Godot C# 필수 도구](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html#prerequisites), [Microsoft .NET 10 메타데이터](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)에서 Linux x64 SDK SHA-512와 LTS 상태 확인 |

전용 실행 파일 `godot48`로 빌드와 실행에 같은 엔진 및 .NET SDK를 사용한다. 프로젝트의 SDK 선언은 `godot/Sertz.Godot.csproj`에 있다.

## Linux x86_64에서 재현

Bash, curl, tar, unzip, GNU coreutils와 [런타임 시스템 의존성](https://docs.godotengine.org/en/stable/about/system_requirements.html)이 있는 환경에서 저장소 루트로 이동한다. 최초 설치 시 다운로드 합계는 약 1.5 GB다. 설치 스크립트는 고정된 해시를 확인한 뒤 현재 사용자 폴더에 압축을 푼다. NuGet 설정 변경은 필요 없었다.

```sh
bash tools/godot/install-linux.sh
export DOTNET_ROOT="$HOME/.local/sertz/dotnet"
export PATH="$DOTNET_ROOT:$HOME/.local/sertz:$PATH"
dotnet --version
godot48 --version
dotnet build godot/Sertz.sln
godot48 --headless --path godot --editor --import
godot48 --path godot --editor
```

새 셸에서는 두 export 줄만 다시 적용한다. 템플릿은 `${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/4.8.stable.mono`에 Linux x86_64 디버그·릴리스 파일만 설치한다. 다른 버전이 설치 경로를 점유한 경우 자동으로 지우지 않는다.

## 검증 범위와 주의점

- 솔루션과 프로젝트 파일을 함께 유지한다. Linux 내보내기 후에는 실행 파일, PCK, 관리 코드 데이터 디렉터리를 함께 보존한다.

```sh
mkdir -p godot/build/linux
godot48 --headless --path godot --export-release Linux build/linux/Sertz.x86_64
godot/build/linux/Sertz.x86_64
```

- Debian 13에서 내보내기 종료 시 Godot 에디터가 `export/android/shutdown_adb_on_exit` 설정 조회 오류를 출력했다. 종료 코드, 파일 생성과 게임 실행을 모두 확인한다.
- [플랫폼 지원표](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/index.html#c-platform-support)상 데스크톱은 Linux·Windows·macOS에서 지원한다. 이 절차는 Linux 대상만 검증했다. Godot 4 C#은 웹 내보내기를 지원하지 않아 기존 웹 클라이언트를 유지한다.
- [Android 내보내기](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_android.html)는 C# 지원이 실험 단계다. Android 빌드는 이 스크립트의 검증 범위에 포함되지 않는다. 일치하는 Android 템플릿 및 JDK, Android SDK를 별도로 준비한다.
