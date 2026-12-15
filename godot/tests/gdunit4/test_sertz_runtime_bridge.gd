extends GdUnitTestSuite
## SERTZ Godot 4.8 — 설치된 플러그인·StateCharts 브리지·핵심 씬 로드 스모크 테스트 (GdUnit4)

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

func test_state_charts_and_beehave_core_scripts_load() -> void:
	var core_scripts := [
		"res://addons/godot_state_charts/state_chart.gd",
		"res://addons/godot_state_charts/parallel_state.gd",
		"res://addons/godot_state_charts/compound_state.gd",
		"res://addons/godot_state_charts/atomic_state.gd",
		"res://addons/godot_state_charts/transition.gd",
		"res://addons/beehave/nodes/beehave_tree.gd",
		"res://src/Sertz.Godot/Autoload/SertzDebugConsole.gd",
		"res://src/Sertz.Godot/Ai/SertzEnemyBehaviorTree.gd",
		"res://addons/antialiased_line2d/antialiased_line2d.gd",
		"res://addons/sound_manager/sound_manager.gd",
	]
	for script_path in core_scripts:
		var script_res := load(script_path)
		assert_object(script_res).is_not_null()
