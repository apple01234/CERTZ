extends SceneTree

# Run with an empty XDG_DATA_HOME. Do not overwrite an existing campaign.
func _initialize() -> void:
	if FileAccess.file_exists("user://sertz_save.json") or FileAccess.file_exists("user://sertz_save.bak.json"):
		push_error("Use a fresh test profile")
		quit(2)
		return
	create_timer(60).timeout.connect(func(): quit(3))
	play.call_deferred()

func capture(label: String) -> void:
	await process_frame
	await process_frame
	if DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png(OS.get_environment("XDG_DATA_HOME") + "/" + label + ".png")

func button(container: Node, text: String) -> Button:
	for b in container.find_children("*", "Button", true, false):
		if b.is_visible_in_tree() and not b.disabled and (text.is_empty() or text in b.text):
			return b
	return null

func press(container: Node, text: String) -> void:
	var b = button(container, text)
	if b == null:
		push_error("Missing active button: " + text)
		quit(4)
		return
	b.pressed.emit()
	await process_frame
	await process_frame

func save_data() -> Dictionary:
	return JSON.parse_string(FileAccess.get_file_as_string("user://sertz_save.json")).payload

func play() -> void:
	if current_scene == null:
		change_scene_to_file("res://scenes/TitleScreen.tscn")
		await scene_changed
	if DisplayServer.get_name() != "headless": await create_timer(1.6).timeout
	await capture("title")
	current_scene.get_node("Menu/Options/StartButton").pressed.emit()
	await scene_changed
	var dialogue = current_scene.get_node("OverlayLayer/DialogueOverlay")
	await capture("opening")
	for i in 100:
		if not dialogue.visible: break
		await press(dialogue, "")
	assert(not paused and save_data().prologueCompleted and save_data().storyChoices.has("haruWho"))
	var hud = current_scene.get_node("HudLayer/CombatHud")
	var overlay = current_scene.get_node("OverlayLayer")
	var controls = hud.get_node("VirtualTouchControls")
	controls.show()
	hud.call("RefreshControllerIcons")
	await capture("world")
	var touch = InputEventScreenTouch.new()
	touch.pressed = true
	touch.position = root.get_visible_rect().size - Vector2(110, 110)
	controls._input(touch)
	assert(Input.is_action_pressed("attack"))
	await press(hud, "도전")
	assert(paused and not Input.is_action_pressed("attack"))
	await capture("menu")
	await press(overlay, "난이도")
	await press(overlay, "망토")
	await press(hud, "도전")
	await press(overlay, "보스 러시")
	await capture("rush")
	var boss = get_first_node_in_group("enemies")
	assert(boss != null and boss.get_script().resource_path.ends_with("StoryBoss2D.cs"))
	assert(boss.get("MaxHp") > 2000)
	await press(hud, "도전")
	assert(button(overlay, "난이도") == null and button(overlay, "서약 탑") == null)
	await press(overlay, "닫기")
	boss.call("ApplyRawDamage", 1000000)
	await capture("relic")
	await press(overlay.get_node("RelicDraftOverlay"), "규칙")
	var progress = save_data()
	assert(progress.challenges.rushIndex == 1 and progress.challenges.accessory == 2)
	assert(progress.challenges.tier == 1 and progress.equippedRelicIds.size() == 1)
	assert(progress.currentStageId == "lilacworld1x1" and progress.defeatedBossKeys.is_empty())
	await press(overlay, "서약 탑")
	assert(get_nodes_in_group("enemies").size() == 3)
	for enemy in get_nodes_in_group("enemies"):
		enemy.call("ApplyRawDamage", 1000000)
	await process_frame
	await press(overlay.get_node("RelicDraftOverlay"), "규칙")
	progress = save_data()
	assert(progress.challenges.floor == 2 and progress.challenges.bestFloor == 1)
	assert(progress.equippedRelicIds.size() == 2)
	await press(overlay, "서약 탑")
	await press(hud, "도전")
	await press(overlay, "본편으로")
	assert(get_nodes_in_group("enemies").is_empty())
	await press(hud, "도전")
	button(overlay, "시작 화면").pressed.emit()
	await scene_changed
	current_scene.get_node("Menu/Options/ContinueButton").pressed.emit()
	await scene_changed
	assert(save_data().challenges.rushIndex == 1 and save_data().equippedRelicIds == progress.equippedRelicIds)
	await process_frame
	await process_frame
	unload_current_scene()
	for player in root.get_node("AudioManager").get_children():
		if player is AudioStreamPlayer:
			player.stop()
			player.stream = null
	await create_timer(0.25).timeout
	await process_frame
	await process_frame
	print("SERTZ_PLAY_OK")
	quit(0)
