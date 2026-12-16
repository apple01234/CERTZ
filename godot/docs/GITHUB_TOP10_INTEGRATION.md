# SERTZ Godot 4.8 — GitHub 플러그인 · MCP · AI 스킬 통합 내역

| # | 프로젝트 | 유형 | GitHub ★ | 라이선스 | 설치 경로 및 SERTZ 적용 |
| --- | --- | --- | --- | --- | --- |
| 1 | `upstash/context7` | MCP | 66,444 | MIT | `.mcp.json`, `godot/.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json` (`@upstash/context7-mcp@latest` 최신 Godot 4.8/.NET 10 공식 문서 조회) |
| 2 | `github/github-mcp-server` | MCP | 35,292 | MIT | `.mcp.json`, `godot/.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json` (`https://api.githubcopilot.com/mcp/` 리모트 MCP — 리포·PR·이슈·Actions APK 빌드 자동화) |
| 3 | `Coding-Solo/godot-mcp` | MCP | 7,081 | MIT | `.mcp.json`, `godot/.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json` (`@coding-solo/godot-mcp` 에디터 실행·씬 조작·디버그 로그 수집) |
| 4 | `bitbrain/beehave` | Godot Plugin | 3,349 | MIT | `godot/addons/beehave/` (보스·적 Behavior Tree AI 확장용, `project.godot` 활성화) |
| 5 | `derkork/godot-statecharts` | Godot Plugin | 1,640 | MIT | `godot/addons/godot_state_charts/` (계층형 상태 머신 HFSM, C# 래퍼 포함, `project.godot` 활성화) |
| 6 | `MikeSchulze/gdUnit4` | Godot Plugin | 1,348 | MIT | `godot/addons/gdUnit4/` (Godot 4 씬·노드 단위 테스트 프레임워크, `project.godot` 활성화) |
| 7 | `thedivergentai/Game-Dev-Agentic-Skills` | AI Skills | 1,071 | LGPL-3.0 | `godot/.ai_skills/game-dev-agentic-skills/` (`godot-master`, 어빌리티·2D·성능·모바일 스킬) |
| 8 | `nathanhoad/godot_sound_manager` | Godot Plugin | 844 | MIT | `godot/addons/sound_manager/` (`SoundManager` 오토로드 + C# 래퍼, `project.godot` 활성화) |
| 9 | `limbonaut/limbo_console` | Godot Plugin | 474 | MIT | `godot/addons/limbo_console/` + `SertzDebugConsole.gd` (`` ` `` 키 인게임 QA 콘솔 연동) |
| 10 | `godot-extended-libraries/godot-antialiased-line2d` | Godot Plugin | 196 | MIT | `godot/addons/antialiased_line2d/` (선명한 2D 검기 궤적·전조 라인, `project.godot` 활성화) |
| 11 | `bgrenat/godot-game-dev-studio` | AI Skills | 30 | LGPL-3.0 | `godot/.ai_skills/godot-game-dev-studio/` (멀티에이전트 스튜디오 오케스트레이션 스킬) |

## MCP 클라이언트별 적용 파일

- **Claude Code / 공통**: `.mcp.json`, `godot/.mcp.json` (`godot`, `context7`, `github`)
- **VS Code (1.101+)**: `.vscode/mcp.json` (`github`는 브라우저 OAuth 로그인 자동 지원, PAT 불필요)
- **Cursor**: `.cursor/mcp.json` (`godot`, `context7`, `github`)

## GitHub MCP 인증 설정

1. **VS Code**: 워크스페이스를 열면 `.vscode/mcp.json`이 자동 인식되며, 첫 실행 시 GitHub OAuth 로그인 팝업으로 바로 연결됩니다.
2. **Claude Code / Cursor**: GitHub PAT를 환경변수로 설정한 뒤 에디터를 실행합니다.
   - Windows PowerShell: `$env:GITHUB_PERSONAL_ACCESS_TOKEN="ghp_..."`
   - macOS / Linux: `export GITHUB_PERSONAL_ACCESS_TOKEN="ghp_..."`
3. **로컬 Docker 실행이 필요한 경우** (원격 HTTP MCP 미지원 클라이언트):
   ```json
   "github": {
     "command": "docker",
     "args": ["run", "-i", "--rm", "-e", "GITHUB_PERSONAL_ACCESS_TOKEN", "ghcr.io/github/github-mcp-server"],
     "env": { "GITHUB_PERSONAL_ACCESS_TOKEN": "${GITHUB_PERSONAL_ACCESS_TOKEN}" }
   }
   ```
