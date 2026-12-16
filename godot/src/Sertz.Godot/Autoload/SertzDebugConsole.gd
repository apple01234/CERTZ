extends Node
## SERTZ QA/Dev Console Bridge for LimboConsole (` 키로 열기)

func _ready() -> void:
	# A checkout can be run without toggling the editor plugin that installs these.
	_bind_missing("limbo_console_toggle", KEY_QUOTELEFT)
	_bind_missing("limbo_auto_complete_reverse", KEY_TAB, true)
	_bind_missing("limbo_console_search_history", KEY_R, false, true)
	call_deferred("_register_commands")

func _bind_missing(action: StringName, code: Key, shift := false, ctrl := false) -> void:
	if InputMap.has_action(action):
		return
	var event := InputEventKey.new()
	event.keycode = code
	event.shift_pressed = shift
	event.ctrl_pressed = ctrl
	InputMap.add_action(action)
	InputMap.action_add_event(action, event)

func _register_commands() -> void:
	var console := get_node_or_null("/root/LimboConsole")
	if console == null or not console.has_method("register_command"):
		return
	if not OS.is_debug_build():
		console.set_process_input(false)
		return
	console.register_command(_cmd_heal, "sertz_heal", "하루 체력·검기·공명을 즉시 완충합니다.")
	console.register_command(_cmd_status, "sertz_status", "현재 FPS, 노드 수, 활성 보스/플레이어 상태를 출력합니다.")
	console.register_command(_cmd_plugins, "sertz_plugins", "설치된 GitHub 플러그인·MCP·AI 스킬 목록을 출력합니다.")
	console.register_command(_cmd_boss_info, "sertz_boss_info", "현재 활성 보스의 HP 및 페이즈 상태를 출력합니다.")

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
	var enemies := get_tree().get_nodes_in_group("enemies").size()
	var player := get_tree().get_first_node_in_group("player")
	var p_state := str(player.get("ActiveStateChartAction")) + "/" + str(player.get("ActiveStateChartStance")) if player != null else "N/A"
	var audio_mgr := get_node_or_null("/root/AudioManager")
	var sm_active := bool(audio_mgr.get("UsingSoundManagerPlugin")) if audio_mgr != null else false
	_log("SERTZ Godot 4.8 | FPS: %d | Nodes: %d | Enemies: %d | Haru: %s | SoundManager: %s" % [fps, nodes, enemies, p_state, "ON" if sm_active else "FALLBACK"])

func _cmd_plugins() -> void:
	_log("Plugins: Beehave, GodotStateCharts, SoundManager, GdUnit4, LimboConsole, AntialiasedLine2D")
	_log("MCP: Coding-Solo/godot-mcp, upstash/context7, github/github-mcp-server")
	_log("Skills: Game-Dev-Agentic-Skills, godot-game-dev-studio")

func _cmd_boss_info() -> void:
	for node in get_tree().get_nodes_in_group("enemies"):
		if node.has_signal("BossStatsChanged"):
			var hp = node.get("CurrentHp")
			var max_hp = node.get("MaxHp")
			var sc_state = node.get("ActiveStateChartAction")
			_log("Boss [%s] HP: %s / %s | StateChart: %s" % [node.name, str(hp), str(max_hp), str(sc_state)])
			return
	_log("현재 씬에 활성 보스가 없습니다.")

func _log(msg: String) -> void:
	var console := get_node_or_null("/root/LimboConsole")
	if console != null and console.has_method("info"):
		console.info(msg)
	else:
		print("[SertzDebugConsole] ", msg)
