extends GdUnitTestSuite
## SERTZ Godot 4.8 — 설치된 플러그인 및 핵심 씬 로드 스모크 테스트 (GdUnit4)

func test_core_scenes_exist() -> void:
	var required_scenes := [
		"res://scenes/TitleScreen.tscn",
		"res://scenes/World.tscn",
		"res://scenes/Player.tscn",
		"res://scenes/BossDio.tscn",
		"res://scenes/HUD.tscn",
		"res://scenes/DialogueOverlay.tscn",
	]
	for scene_path in required_scenes:
		assert_bool(ResourceLoader.exists(scene_path)).is_true()

func test_top_plugins_installed() -> void:
	var plugin_cfgs := [
		"res://addons/beehave/plugin.cfg",
		"res://addons/godot_state_charts/plugin.cfg",
		"res://addons/sound_manager/plugin.cfg",
		"res://addons/gdUnit4/plugin.cfg",
		"res://addons/limbo_console/plugin.cfg",
		"res://addons/antialiased_line2d/plugin.cfg",
	]
	for cfg_path in plugin_cfgs:
		assert_bool(FileAccess.file_exists(cfg_path)).is_true()

func test_sertz_debug_console_script_loads() -> void:
	var script_res := load("res://src/Sertz.Godot/Autoload/SertzDebugConsole.gd")
	assert_object(script_res).is_not_null()
