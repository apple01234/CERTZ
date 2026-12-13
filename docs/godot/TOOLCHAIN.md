# SERTZ 개발 도구와 내보내기

## 선택 근거

| 항목 | 고정값 | 확인한 근거 |
| --- | --- | --- |
| 편집기 · 내보내기 템플릿 | Godot 4.6.3 stable .NET, Linux x86_64 | [공식 릴리스](https://github.com/godotengine/godot-builds/releases/tag/4.6.3-stable)의 mono 파일 2개. [공식 배포 메타데이터](https://api.github.com/repos/godotengine/godot-builds/releases/tags/4.6.3-stable)에서 정식 버전 여부와 SHA-256 확인 |
| C# 빌드 | Godot.NET.Sdk/4.6.3, net10.0, .NET SDK 10.0.405, 런타임 10.0.16 | [Godot C# 필수 도구](https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/c_sharp_basics.html#prerequisites), [Microsoft .NET 10 메타데이터](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)에서 Linux x64 SDK SHA-512와 LTS 상태 확인 |

클라우드 기본 `godot`은 4.7.2 일반판이었다. 엔진과 C# 빌드 도구의 버전을 분리해 관리하려고 전용 실행 파일 `godot-dotnet`을 사용한다. Godot 4.6 문서에는 4.5의 데스크톱 최소 SDK 8과 Android 최소 SDK 9가 명시되어 있다. [Microsoft의 .NET 8 지원](https://builds.dotnet.microsoft.com/dotnet/release-metadata/8.0/releases.json)이 2026년 11월 10일 종료돼 SDK 10으로 별도 실행 검증을 거쳤다.

## Linux x86_64에서 재현

Bash, curl, tar, unzip, GNU coreutils와 [런타임 시스템 의존성](https://docs.godotengine.org/en/4.6/about/system_requirements.html)이 있는 환경에서 저장소 루트로 이동한다. 최초 설치 시 다운로드 합계는 약 1.5 GB다. 설치 스크립트는 고정된 해시를 확인한 뒤 현재 사용자 폴더에 압축을 푼다. NuGet 설정 변경은 필요 없었다.

```sh
bash tools/godot/install-linux.sh
export DOTNET_ROOT="$HOME/.local/sertz/dotnet"
export PATH="$DOTNET_ROOT:$HOME/.local/sertz:$PATH"
dotnet --version
godot-dotnet --version
dotnet build godot/Sertz.csproj
godot-dotnet --path godot --editor
```

새 셸에서는 두 export 줄만 다시 적용한다. 템플릿은 `${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/4.6.3.stable.mono`에 Linux x86_64 디버그·릴리스 파일만 설치한다. 다른 버전이 설치 경로를 점유한 경우 자동으로 지우지 않는다.

## 검증 범위와 주의점

- Debian 13에서 독립적인 C# Node2D 샘플로 빌드, 헤드리스 에디터 로드, 씬 실행, Linux 릴리스 내보내기와 내보낸 실행 파일의 C# 진입을 확인했다. 원본과 배포본 모두 .NET 10.0.16에서 실행됐다. SERTZ의 프로젝트 속성 조회에서도 `Sertz`, `net10.0`, SDK 10.0.405를 확인했다. 이는 실제 게임의 조작·그래픽 검증과 별개다.
- 샘플에서 솔루션 파일이 없을 때 내보내기 프로세스가 성공으로 종료해도 로그에 C# 오류가 남고 배포본이 실행되지 않았다. `Sertz.sln`과 `Sertz.csproj`를 함께 유지한다. SDK 10에서 솔루션을 재생성해야 한다면 `dotnet new sln -n Sertz --format sln`으로 전통적인 형식을 지정한다. [Linux 내보내기](https://docs.godotengine.org/en/4.6/tutorials/export/exporting_for_linux.html) 후 실행 파일, PCK, 관리 코드 데이터 디렉터리를 함께 보존하고 실제로 실행한다.
- [플랫폼 지원표](https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/index.html#c-platform-support)상 데스크톱은 Linux·Windows·macOS에서 지원한다. 이 절차는 Linux 대상만 검증했다. Godot 4 C#은 웹 내보내기를 지원하지 않아 기존 웹 클라이언트를 유지한다.
- [Android 내보내기](https://docs.godotengine.org/en/4.6/tutorials/export/exporting_for_android.html)는 C# 지원이 실험 단계다. 별도 대상에서 OpenJDK 17, Android SDK 플랫폼 35, Build-Tools 35.0.1, Platform-Tools 35 이상, CMake 3.10.2.4988404, NDK r28b와 일치하는 Godot .NET Android 템플릿을 준비해야 한다. 초기 환경에는 Java 21 런타임만 확인됐고 javac·adb·sdkmanager는 PATH에 없었다. Android 빌드와 실기기 검증은 이 설치 절차에 포함되지 않는다.
