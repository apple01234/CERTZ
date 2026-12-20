extends SceneTree

# Run with an empty XDG_DATA_HOME. Do not overwrite an existing campaign.
func _initialize() -> void:
	if FileAccess.file_exists("user://sertz_save.json") or FileAccess.file_exists("user://sertz_save.bak.json"):
		push_error("Use a fresh test profile")
		quit(2)
		return
	create_timer(120).timeout.connect(func(): quit(3))
	play.call_deferred()

func capture(label: String) -> void:
	await process_frame
	await process_frame
	if DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png(OS.get_environment("XDG_DATA_HOME") + "/" + label + ".png")

func button(container: Node, text: String) -> Button:
	for b in container.find_children("*", "Button", true, false):
		if b.is_visible_in_tree() and not b.disabled and (text.is_empty() or text in b.text or text in b.accessibility_name):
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

func defeat_with_projectile(hero: Node2D, dialogue: Node) -> void:
	var shot = load("res://src/Sertz.Godot/Entities/Projectile2D.cs").new()
	shot.position = hero.position + Vector2.LEFT * 38
	shot.velocity = Vector2.RIGHT * 600
	shot.set("Damage", 1000000)
	hero.get_parent().add_child(shot)
	for i in 12:
		await physics_frame
		if paused: break
	assert(paused and button(dialogue, "바로 재도전") != null)
	assert(dialogue.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and "탄막" in l.text))

func check_story_retry() -> void:
	# The story Dio fight uses a different controller from boss rush.
	var hero = current_scene.get_node("Entities/Player")
	var dialogue = current_scene.get_node("OverlayLayer/DialogueOverlay")
	var before = save_data()
	current_scene.call("LoadCampaignStage", "lilacworld2x3", false, false, false)
	for i in 20:
		if not dialogue.visible: break
		await press(dialogue, "")
	var boss = get_first_node_in_group("enemies")
	assert(boss != null and boss.get_script().resource_path.ends_with("BossDio2D.cs"))
	var first_id = boss.get_instance_id()
	await defeat_with_projectile(hero, dialogue)
	await press(dialogue, "바로 재도전")
	assert(not paused and not dialogue.visible and save_data().currentStageId == "lilacworld2x3")
	assert(get_nodes_in_group("enemies").size() == 1 and get_first_node_in_group("enemies").get_instance_id() != first_id)
	await defeat_with_projectile(hero, dialogue)
	await press(dialogue, "마을로 돌아가기")
	for i in 20:
		if not dialogue.visible: break
		await press(dialogue, "")
	var after = save_data()
	assert(not paused and get_nodes_in_group("enemies").is_empty() and after.currentStageId == "village")
	assert(after.defeatedBossKeys == before.defeatedBossKeys and after.equippedRelicIds == before.equippedRelicIds)
	assert(after.challenges == before.challenges)

func measure_field() -> void:
	for i in 60: await process_frame
	var samples: Array[int] = []
	var start := Time.get_ticks_usec()
	var previous := start
	for i in 240:
		await process_frame
		var stamp := Time.get_ticks_usec()
		samples.append(stamp - previous)
		previous = stamp
	samples.sort()
	print("FIELD_BENCH frames=240 avg_fps=%.2f p95_ms=%.2f max_ms=%.2f" % [
		240000000.0 / (previous - start), samples[227] / 1000.0, samples[-1] / 1000.0])

func play() -> void:
	seed(7231)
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
	await capture("world")
	if OS.get_environment("SERTZ_BENCHMARK") == "1":
		await measure_field()
		await capture("exploration")
	await press(hud, "도전")
	assert(paused and not Input.is_action_pressed("attack"))
	await capture("menu")
	await press(overlay, "난이도")
	await press(overlay, "망토")
	await press(hud, "도전")
	await press(overlay, "보스 러시")
	await capture("rush")
	var hero = current_scene.get_node("Entities/Player")
	for i in 65: await physics_frame
	await capture("telegraph")
	assert(root.get_visible_rect().has_point(hero.get_global_transform_with_canvas().origin))
	var boss = get_first_node_in_group("enemies")
	assert(boss != null and boss.get_script().resource_path.ends_with("StoryBoss2D.cs"))
	assert(boss.get("MaxHp") > 2000)
	var first_id = boss.get_instance_id()
	await defeat_with_projectile(hero, dialogue)
	await capture("retry")
	await press(dialogue, "바로 재도전")
	assert(not paused and hero.get("CurrentHp") == hero.get("MaxHp") and hero.get("ActiveStateChartAction") != "Defeated")
	assert(get_nodes_in_group("enemies").size() == 1 and save_data().challenges.rushIndex == 0)
	boss = get_first_node_in_group("enemies")
	assert(boss.get_instance_id() != first_id and boss.get("CurrentHp") == boss.get("MaxHp"))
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
	await defeat_with_projectile(hero, dialogue)
	await press(dialogue, "바로 재도전")
	assert(not paused and save_data().challenges.floor == 1 and save_data().challenges.rushIndex == 1)
	assert(get_nodes_in_group("enemies").size() == 3)
	for enemy in get_nodes_in_group("enemies"):
		enemy.call("ApplyRawDamage", 1000000)
	await process_frame
	await press(overlay.get_node("RelicDraftOverlay"), "보관만")
	assert(save_data().unlockedRelicIds.size() == 2 and save_data().equippedRelicIds.size() == 1)
	await press(overlay, "유물")
	await capture("relics")
	await press(overlay, "해제")
	assert(save_data().equippedRelicIds.is_empty())
	await press(overlay, "장착")
	await press(overlay, "장착")
	await press(overlay, "도전")
	progress = save_data()
	assert(progress.challenges.floor == 2 and progress.challenges.bestFloor == 1)
	assert(progress.equippedRelicIds.size() == 2)
	await press(overlay, "서약 탑")
	await press(hud, "도전")
	await press(overlay, "유물")
	assert(button(overlay, "해제") == null)
	await press(overlay, "도전")
	await press(overlay, "본편으로")
	assert(get_nodes_in_group("enemies").is_empty())
	await press(hud, "가방")
	await press(overlay, "전직")
	assert(button(overlay, "마법사").icon != null)
	await press(overlay, "마법사")
	assert(save_data().classKey == "mage")
	await capture("family")
	await press(overlay, "전사")
	assert(save_data().classKey == "warrior")
	await press(overlay, "가방")
	await capture("bag-empty")
	await press(overlay, "상점 가기")
	assert(button(overlay, "숲의 수호자 갑옷").icon != null)
	await capture("shop")
	await press(overlay, "숲의 수호자 갑옷")
	assert(save_data().equippedArmorKey == "sfa_forest")
	await press(overlay, "방어구")
	await capture("armor")
	assert(button(overlay, "왕국 기사검") == null)
	await press(overlay, "전체")
	await press(overlay, "왕국 기사검")
	await press(overlay, "숲의 수호자 반지")
	var pots = save_data().mpPotions
	await press(overlay, "검기 물약 구매")
	assert(save_data().mpPotions == pots + 1)
	await press(overlay, "내 가방 보기")
	assert(save_data().equippedWeaponKey == "sfw_kingdom" and save_data().equippedAccessoryKey == "sfr_forest")
	assert(button(overlay, "검기 물약 사용").icon != null)
	await capture("inventory")
	pots = save_data().mpPotions
	await press(overlay, "검기 물약 사용")
	assert(save_data().mpPotions == pots - 1)
	await press(overlay, "닫기")
	await check_story_retry()
	await press(hud, "도전")
	button(overlay, "시작 화면").pressed.emit()
	await scene_changed
	current_scene.get_node("Menu/Options/ContinueButton").pressed.emit()
	await scene_changed
	assert(save_data().challenges.rushIndex == 1 and save_data().equippedRelicIds == progress.equippedRelicIds)
	assert(save_data().currentStageId == "village")
	assert(save_data().equippedArmorKey == "sfa_forest" and save_data().mpPotions == pots - 1)
	await process_frame
	await process_frame
	unload_current_scene()
	root.get_node("AudioManager").call("StopAll")
	# A fixed FPS run can advance simulated time faster than the mixer.
	var stop := Time.get_ticks_msec() + 300
	while Time.get_ticks_msec() < stop:
		await process_frame
	await process_frame
	await process_frame
	print("SERTZ_PLAY_OK")
	quit(0)
