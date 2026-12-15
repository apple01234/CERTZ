extends Node
## SERTZ QA/Dev Console Bridge for LimboConsole (` 키로 열기)

func _ready() -> void:
	call_deferred("_register_commands")

func _register_commands() -> void:
	var console := get_node_or_null("/root/LimboConsole")
	if console == null or not console.has_method("register_command"):
		return
	console.register_command(_cmd_heal, "sertz_heal", "하루 체력·검기·공명을 즉시 완충합니다.")
	console.register_command(_cmd_status, "sertz_status", "현재 FPS, 노드 수, 활성 플러그인 상태를 출력합니다.")
	console.register_command(_cmd_plugins, "sertz_plugins", "설치된 GitHub Top 10 플러그인·MCP·AI 스킬 목록을 출력합니다.")

func _cmd_heal() -> void:
	var player := get_tree().get_first_node_in_group("player")
	if player != null and player.has_method("FullRestore"):
		player.call("FullRestore")
		_log("하루 체력/검기/공명 완충 완료.")
	else:
		_log("플레이어 노드를 찾을 수 없습니다 (월드 씬에서 실행하세요).")

func _cmd_status() -> void:
	var fps := Engine.get_frames_per_second()
	var nodes := int(Performance.get_monitor(Performance.OBJECT_NODE_COUNT))
	_log("SERTZ Godot 4.8 | FPS: %d | Nodes: %d" % [fps, nodes])

func _cmd_plugins() -> void:
	_log("Plugins: Beehave, GodotStateCharts, SoundManager, GdUnit4, LimboConsole, AntialiasedLine2D")
	_log("MCP: Coding-Solo/godot-mcp, upstash/context7 | Skills: Game-Dev-Agentic-Skills, godot-game-dev-studio")

func _log(msg: String) -> void:
	var console := get_node_or_null("/root/LimboConsole")
	if console != null and console.has_method("info"):
		console.info(msg)
	else:
		print("[SertzDebugConsole] ", msg)
