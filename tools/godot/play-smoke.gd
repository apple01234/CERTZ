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
	if container.name == "CombatHud" and text in ["가방", "지도", "도전"]:
		await press(container, "메뉴")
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

func touch(finger: int, at: Vector2, down: bool) -> void:
	var event := InputEventScreenTouch.new()
	event.index = finger
	event.position = at
	event.pressed = down
	root.push_input(event, true)

func touch_button(container: Node, text: String) -> void:
	var b := button(container, text)
	assert(b and root.get_visible_rect().encloses(b.get_global_rect()), "Missing touch target: " + text)
	var at := b.get_global_rect().get_center()
	touch(0, at, true)
	await process_frame
	touch(0, at, false)
	await process_frame
	await process_frame

func menu_key(code: Key) -> void:
	for down in [true, false]:
		var key := InputEventKey.new()
		key.keycode = code
		key.physical_keycode = code
		key.pressed = down
		root.push_input(key, true)
		await process_frame
	await process_frame

func check_wardrobe(hud: Node, overlay: Node) -> void:
	var sprite: Sprite2D = current_scene.get_node("Entities/Player/Sprite2D")
	var sheet := sprite.texture
	await touch_button(hud, "메뉴")
	assert(paused and not hud.get_node("VirtualTouchControls").is_visible_in_tree())
	await capture("actions")
	await touch_button(hud, "가방")
	assert(paused and not hud.is_visible_in_tree())
	assert(paused and sprite.frame_coords.y == 2)
	var attack_frame := sprite.frame
	var before := FileAccess.get_file_as_string("user://sertz_save.json")
	await touch_button(overlay, "전투 외형 변경")
	await touch_button(overlay, "하루 전투 외형")
	await touch_button(overlay, "가방으로")
	assert(sprite.texture == sheet and paused)
	await touch_button(overlay, "전투 외형 변경")
	for id in ["lilac", "vellica", "lucy", "haru", "scarlet"]:
		var item := overlay.find_child("BattleLooks", true, false).get_node(id) as Button
		await touch_button(overlay, item.accessibility_name)
		assert(item.button_pressed and sprite.texture == sheet)
		assert(overlay.find_child("FieldPreview", true, false).texture.resource_path.ends_with("/" + id + ".png"))
	if DisplayServer.get_name() != "headless": await create_timer(.4).timeout
	await capture("wardrobe")
	await touch_button(overlay, "외형 적용")
	assert(paused and sprite.texture.resource_path.ends_with("/scarlet.png"))
	assert(sprite.frame == attack_frame)
	assert(hud.find_child("BattlePortrait", true, false).texture.resource_path.ends_with("/scarlet-face.webp"))
	assert(before == FileAccess.get_file_as_string("user://sertz_save.json"))
	await touch_button(overlay, "닫기")
	assert(not paused and not Input.is_action_pressed("attack"))
	print("SERTZ_WARDROBE_TOUCH_OK")

func check_touch(hud: Node) -> void:
	var size := root.get_visible_rect().size
	var hero = current_scene.get_node("Entities/Player")
	var sprite: Sprite2D = hero.get_node("Sprite2D")
	var pad: Control = hud.get_node("VirtualTouchControls")
	assert(pad.is_visible_in_tree() and pad.size.is_equal_approx(size))
	var meadow := current_scene.get_node("Entities/StoryWorld/Meadow") as Sprite2D
	assert(meadow.is_visible_in_tree() and meadow.texture and not meadow.material)
	assert((meadow.texture.get_size() * meadow.scale).is_equal_approx(meadow.get_parent().get("Bounds").size))
	assert(not button(hud, "가방") and button(hud, "메뉴"))
	assert(not hud.get_node("BottomCenter").visible and not hud.get_node("TopRight").visible)
	var start: Vector2 = hero.position
	var stick := Vector2(190, size.y - 155)
	var attack := size - Vector2(110, 110)
	touch(0, stick, true)
	for i in 10: await physics_frame
	assert(hero.position.x > start.x and not Input.is_action_pressed("attack"))
	assert(sprite.hframes == 12 and sprite.frame_coords.y == 8)
	touch(1, attack, true)
	assert(Input.is_action_pressed("move_right") and Input.is_action_pressed("attack"))
	for i in 10: await physics_frame
	assert(sprite.frame_coords.y == 2)
	await capture("touch-combo")
	touch(1, attack, false)
	assert(not Input.is_action_pressed("attack") and Input.is_action_pressed("move_right"))
	touch(0, stick, false)
	assert(not Input.is_action_pressed("move_right"))
	await check_wardrobe(hud, current_scene.get_node("OverlayLayer"))
	var overlay := current_scene.get_node("OverlayLayer")
	await touch_button(current_scene.get_node("HudLayer/MmoChatBox"), "채팅")
	assert(not pad.is_visible_in_tree())
	current_scene.notification(Node.NOTIFICATION_WM_GO_BACK_REQUEST)
	await process_frame
	assert(pad.is_visible_in_tree() and not paused)
	touch(1, attack, true)
	assert(Input.is_action_pressed("attack"))
	await touch_button(hud, "메뉴")
	assert(not Input.is_action_pressed("attack") and paused)
	touch(1, attack, false)
	current_scene.notification(Node.NOTIFICATION_WM_GO_BACK_REQUEST)
	await process_frame
	assert(not paused and pad.is_visible_in_tree())
	for page in [["설정", "계속하기", "settings"], ["지도", "닫기", "map"], ["MMO", "닫기", "party"]]:
		await touch_button(hud, "메뉴")
		await touch_button(hud, page[0])
		assert(paused and not pad.is_visible_in_tree())
		if page[0] == "MMO": await touch_button(overlay, "파티 · 동료")
		for panel in overlay.find_children("*", "PanelContainer", true, false):
			if panel.is_visible_in_tree():
				assert(root.get_visible_rect().grow(1).encloses(panel.get_global_rect()), "Clipped: " + page[0])
				break
		await capture(page[2])
		if page[0] == "설정": await touch_button(overlay, "성능 표시 켜기")
		await touch_button(overlay, page[1])
		assert(not paused and pad.is_visible_in_tree())
		if page[0] == "설정":
			var meter := current_scene.find_child("PerformanceReadout", true, false) as Label
			await capture("performance")
			assert(meter.visible and "FPS" in meter.text and "전체 텍스처" in meter.text)
			assert(root.get_visible_rect().encloses(meter.get_global_rect()))
			assert(absf(meter.get_global_rect().get_center().x - root.get_visible_rect().get_center().x) < 2)
			await touch_button(hud, "메뉴")
			await touch_button(hud, "설정")
			await touch_button(overlay, "성능 표시 끄기")
			await touch_button(overlay, "계속하기")
			assert(not meter.visible and not paused)
	for pair in [["dash",278,82],["skill_1",326,210],["skill_2",246,302],["skill_3",132,326],["skill_4",62,230],["awaken",408,78]]:
		var point := size - Vector2(pair[1], pair[2])
		touch(1, point, true)
		assert(Input.is_action_pressed(pair[0]))
		touch(1, point, false)
		assert(not Input.is_action_pressed(pair[0]))
	# Exercise the HUD's awakening edge without granting any resources to the player.
	var before := hud.get_child_count()
	for i in 2:
		hero.emit_signal("StatsChanged", hero.get("CurrentHp"), hero.get("MaxHp"), 0, 0.0, 0.0, true)
	assert(hud.has_node("Awakening") and hud.get_child_count() == before + 1)
	if DisplayServer.get_name() != "headless":
		await create_timer(.2).timeout
		await capture("awakening")
	hero.emit_signal("StatsChanged", hero.get("CurrentHp"), hero.get("MaxHp"), 0, 0.0, 0.0, false)
	print("SERTZ_TOUCH_OK")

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
	var hud = current_scene.get_node("HudLayer/CombatHud")
	var before = save_data()
	hud.call("ShowSynergyBanner", "메아리 꽃", "이전 구역", 2.4)
	current_scene.call("LoadCampaignStage", "lilacworld2x3", false, false, false)
	for i in 20:
		if not dialogue.visible: break
		await press(dialogue, "")
	var boss = get_first_node_in_group("enemies")
	assert(boss != null and boss.get_script().resource_path.ends_with("BossDio2D.cs"))
	assert(not hud.get_node("TopCenter/SynergyBanner").visible)
	var first_id = boss.get_instance_id()
	await defeat_with_projectile(hero, dialogue)
	await press(dialogue, "바로 재도전")
	assert(not paused and not dialogue.visible and save_data().currentStageId == "lilacworld2x3")
	assert(Engine.time_scale == 1.0)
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

# Run with a fresh profile, --disable-render-loop and -- --meadow-bench.
# Wall-clock scene setup and a forced draw are separate from the gate fade and gameplay FPS.
func measure_meadows() -> void:
	assert(DisplayServer.get_name() != "headless")
	var folder := "res://assets/story/may/"
	var stages: Array[String] = []
	for file in ResourceLoader.list_directory(folder):
		if file.ends_with(".png") and FileAccess.file_exists("res://assets/story/" + file.get_basename() + ".json"):
			stages.append(file.get_basename())
	stages.sort()
	assert(stages.size() == 24)
	var setup: Array[int] = []
	var totals: Array[int] = []
	var bytes := 0
	var peak := 0
	var dialogue := current_scene.get_node("OverlayLayer/DialogueOverlay")
	print("MEADOW_DEVICE ", RenderingServer.get_video_adapter_name(), " ", root.size)
	for stage in stages:
		var start := Time.get_ticks_usec()
		current_scene.call("LoadCampaignStage", stage, false, false, false)
		setup.append(Time.get_ticks_usec() - start)
		await process_frame
		RenderingServer.force_draw(false)
		RenderingServer.force_sync()
		totals.append(Time.get_ticks_usec() - start)
		var ground := current_scene.get_node("Entities/StoryWorld/Meadow") as Sprite2D
		assert(ground.texture.resource_path == folder + stage + ".png")
		var image := ground.texture.get_image()
		var size := image.get_data_size()
		peak = maxi(peak, size)
		bytes += size
		print("MEADOW_SAMPLE ", stage, " ", image.get_size(), " fmt=", image.get_format(), " bytes=", size,
			" all_textures=", RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TEXTURE_MEM_USED),
			" setup_us=", setup[-1], " draw_total_us=", totals[-1])
		for i in 100:
			if not dialogue.visible: break
			await press(dialogue, "")
		if stage in ["lilacworld1x1", "village", "lilacworld6x1"]:
			# Same frame, camera and actors. Only the original grass grade changes.
			RenderingServer.force_draw(false)
			root.get_texture().get_image().save_png(OS.get_environment("XDG_DATA_HOME") + "/" + stage + "-plain.png")
			var grade := ShaderMaterial.new()
			grade.shader = load("res://assets/story/Meadow.gdshader")
			ground.material = grade
			RenderingServer.force_draw(false)
			root.get_texture().get_image().save_png(OS.get_environment("XDG_DATA_HOME") + "/" + stage + "-graded.png")
			ground.material = null
	setup.sort()
	totals.sort()
	# Probe one extra uncached copy at a time after timing. Include the renderer's actual
	# allocation delta, not the PNG size or the entire scene's texture count.
	var allocated := 0
	var released := 0
	for stage in stages:
		RenderingServer.force_sync()
		var before := RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TEXTURE_MEM_USED)
		var copy := ResourceLoader.load(folder + stage + ".png", "Texture2D", ResourceLoader.CACHE_MODE_IGNORE) as Texture2D
		assert(copy and copy.get_rid().is_valid())
		RenderingServer.force_sync()
		var loaded := RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TEXTURE_MEM_USED)
		copy = null
		RenderingServer.force_sync()
		var after := RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TEXTURE_MEM_USED)
		allocated += loaded - before
		released += loaded - after
		print("MEADOW_TEXTURE ", stage, " allocated=", loaded - before, " released=", loaded - after)
	print("MEADOW_TEXTURE_TOTAL allocated=", allocated, " released=", released)
	print("SERTZ_MEADOWS_OK bytes=", bytes, " peak=", peak, " setup_us=", setup, " draw_total_us=", totals)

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

func check_epilogue() -> void:
	# Jump only in this isolated test profile. The 116-room campaign test checks unlock conditions.
	current_scene.call("LoadCampaignStage", "dlcneocity10", false, false, false)
	var hud = current_scene.get_node("HudLayer/CombatHud")
	var overlay = current_scene.get_node("OverlayLayer")
	var dialogue = overlay.get_node("DialogueOverlay")
	var room = current_scene.get_node("Entities/StoryWorld")
	var hero = current_scene.get_node("Entities/Player")
	assert(not paused and not dialogue.visible)
	hero.position = room.get("Npc") + Vector2.LEFT * 48
	await process_frame
	await process_frame
	await press(hud, "대화하기")
	assert(dialogue.visible and dialogue.get_node("Panel/Margin/HBox/Portrait").texture.resource_path.ends_with("rian.png"))
	assert("과거" in dialogue.get_node("Panel/Margin/HBox/VBox/Body").text)
	for i in 20:
		if not dialogue.visible: break
		await press(dialogue, "")
	assert(not paused and save_data().completedQuestKeys.has("dlcneocity10:gpGrandfather"))
	assert(not save_data().seenCutscenes.has("stage:dlcneocity10"))
	hero.position = room.get("Exit")
	await process_frame
	await process_frame
	await press(hud, "여정 마무리")
	assert(paused and save_data().seenCutscenes.has("ending:neocity"))
	await capture("epilogue")
	var reward = save_data().gold
	button(overlay, "시작 화면").pressed.emit()
	await scene_changed
	assert("서약 완수" in current_scene.get_node("Menu/Options/RecordLabel").text)
	current_scene.get_node("Menu/Options/ContinueButton").pressed.emit()
	await scene_changed
	await process_frame
	assert(not paused and save_data().currentStageId == "dlcneocity10")
	await press(current_scene.get_node("HudLayer/CombatHud"), "도전")
	overlay = current_scene.get_node("OverlayLayer")
	await press(overlay, "에필로그 다시 보기")
	await press(overlay, "모험 계속하기")
	assert(not paused and save_data().gold == reward)
	await press(current_scene.get_node("HudLayer/CombatHud"), "도전")
	await press(overlay, "에필로그 다시 보기")
	await press(overlay, "세계 지도 열기")
	await press(overlay, "라일락과 만난 절벽")
	assert(not paused and save_data().currentStageId == "lilacworld1x1")
	assert(save_data().seenCutscenes.has("ending:neocity") and save_data().gold == reward)
	print("SERTZ_EPILOGUE_OK")

func journal_button(node: Node, text: String) -> void:
	if node.name == "RpgActionDock": await journal_button(node.get_parent(), "메뉴")
	if OS.get_cmdline_user_args().has("--simulate-mobile"):
		await touch_button(node, text)
	else:
		await press(node, text)

func check_landmarks() -> void:
	var room = current_scene.get_node("Entities/StoryWorld")
	var hero = current_scene.get_node("Entities/Player")
	var dialogue = current_scene.get_node("OverlayLayer/DialogueOverlay")
	var hud = current_scene.get_node("HudLayer/CombatHud")
	var book = current_scene.get_node("OverlayLayer/MemoryJournalOverlay")
	var echo := ""
	for landmark in [["save_star.png", "기억의 별", "라일락 향기"], ["memory_flower.png", "메아리 꽃", "푸른 꽃잎"]]:
		var art = room.find_children("*", "Sprite2D", true, false).filter(func(s): return s.texture and s.texture.resource_path.ends_with(landmark[0]))
		assert(art.size() == 1)
		await journal_button(hud.get_node("RpgActionDock"), "기억")
		assert(paused and book.visible)
		await journal_button(book, landmark[1] + " 찾기")
		assert(not paused and not book.visible)
		var goal: Vector2 = art.front().global_position
		var walked := 0
		# Walk with the actual player body instead of placing it on the collectible.
		while hero.position.distance_to(goal) > 58 and walked < 650:
			var direction: Vector2 = hero.position.direction_to(room.call("Waypoint", hero, goal))
			Input.action_press("move_right" if direction.x > 0 else "move_left", abs(direction.x))
			Input.action_press("move_down" if direction.y > 0 else "move_up", abs(direction.y))
			await physics_frame
			for axis in ["move_left", "move_right", "move_up", "move_down"]: Input.action_release(axis)
			walked += 1
			if walked == 42 and landmark[1] == "메아리 꽃":
				assert(room.get("Marker").visible)
				await capture("flower-guide")
		assert(walked < 650)
		await process_frame
		await process_frame
		await journal_button(hud, landmark[1])
		assert(dialogue.visible and not dialogue.get_node("Panel/Margin/HBox/Portrait").visible)
		echo = dialogue.get_node("Panel/Margin/HBox/VBox/Body").text
		assert(landmark[2] in echo)
		if landmark[1] == "기억의 별": assert("꽃" in echo)
		for i in 6:
			if not dialogue.visible: break
			await press(dialogue, "")
		assert(not paused)
		if landmark[1] == "기억의 별":
			await journal_button(hud, landmark[1])
			assert(not paused and not dialogue.visible)
	var journal = save_data().journal
	assert(journal.stars.has("lilacworld1x1") and journal.flowers.has("lilacworld1x1"))
	await journal_button(hud.get_node("RpgActionDock"), "기억")
	if OS.get_cmdline_user_args().has("--simulate-mobile"):
		await touch_button(book, "라일락과 만난 절벽")
	assert(book.find_children("*", "Label", true, false).any(func(l): return l.is_visible_in_tree() and l.text == echo))
	await capture("journal")
	if OS.get_cmdline_user_args().has("--simulate-mobile"): await touch_button(book, "목록으로")
	await journal_button(book, "오르골")
	assert(button(book, "라일락의 기억") and button(book, "배경음으로 되돌리기"))
	await capture("journal-music")
	await journal_button(book, "꽃 다시 읽기")
	assert(not button(book, "라일락의 기억"))
	await journal_button(book, "닫기")
	assert(not paused)
	print("SERTZ_JOURNAL_OK")

# Optional accelerated route: skip walking and deal lethal damage, but use real
# quest interactions, drops, doors and map buttons. Never grant a stage or edit a save.
func campaign_route() -> void:
	var hero = current_scene.get_node("Entities/Player")
	var hud = current_scene.get_node("HudLayer/CombatHud")
	var overlay = current_scene.get_node("OverlayLayer")
	var dialogue = overlay.get_node("DialogueOverlay")
	var draft = overlay.get_node("RelicDraftOverlay")
	var last := ""
	var actions := 0
	var side_story := false
	var cast := {"라일락": "lilac", "벨리카": "vellica", "루시": "lucy", "스칼렛": "scarlet", "하루": "haru"}
	var speakers := {}
	var moods := {}
	await press(hud, "지도")
	await press(overlay, "연합 거점")
	while true:
		await process_frame
		if hero.get_parent().process_mode == Node.PROCESS_MODE_DISABLED: continue
		if dialogue.visible:
			var name: String = dialogue.get_node("Panel/Margin/HBox/VBox/Speaker").text
			if cast.has(name):
				var art := dialogue.get_node("SpeakerArt") as Sprite2D
				assert(art.visible and art.texture.resource_path.ends_with("/" + cast[name] + ".webp"))
				var mat := art.material as ShaderMaterial
				assert(mat.get_shader_parameter("expression_sheet").resource_path.ends_with("/" + cast[name] + "-expressions.webp"))
				var frame: int = mat.get_shader_parameter("face_frame")
				moods[ceili(frame / 2.0)] = true
				speakers[name] = true
			await press(dialogue, "")
			continue
		if draft.visible:
			await press(draft, "규칙")
			await press(draft, "보관만")
			continue
		var state = save_data()
		var stage: String = state.currentStageId
		if stage != last:
			last = stage
			actions = 0
		if side_story and stage == "lilacworld4x2":
			assert(state.visitedStages.size() == 116 and state.defeatedBossKeys.size() == 14)
			assert(state.completedQuestKeys.size() == 128)
			assert(state.seenCutscenes.has("ending:neocity"))
			assert(speakers.size() == cast.size() and moods.size() == 5)
			print("SERTZ_CAST_OK speakers=5 moods=5")
			print("SERTZ_ROUTE_OK rooms=116 quests=128 bosses=14")
			await finish_play()
			return
		if paused and button(overlay, "세계 지도 열기"):
			assert(stage == "dlcneocity10" and state.youngPrincessCleared)
			await capture("campaign-complete")
			await press(overlay, "세계 지도 열기")
			await press(overlay, "천문대의 수상한 책")
			side_story = true
			continue
		actions += 1
		if actions > 30 or paused:
			push_error("Campaign blocked: " + stage + " after " + str(actions) + " actions")
			quit(5)
			return
		var fought := false
		for enemy in get_nodes_in_group("enemies"):
			if enemy.get("IsAlive"):
				enemy.call("ApplyRawDamage", 1000000)
				fought = true
		if fought: continue
		var room = current_scene.get_node("Entities/StoryWorld")
		var target := "Exit" if room.get("Gate").visible else "Npc"
		if target == "Npc" and (room.get("Sword") or stage in ["snorika1", "lilacworld6x4"]): target = "Focus"
		hero.position = room.get(target)
		await process_frame
		await process_frame
		var action := ""
		for label in ["다음 구역", "대화하기", "검 뽑기", "조사", "여정 마무리"]:
			if button(hud, label):
				action = label
				break
		if action.is_empty():
			push_error("No interaction at " + stage + " / " + target)
			quit(5)
			return
		await press(hud, action)

func play() -> void:
	seed(7231)
	if current_scene == null:
		change_scene_to_file("res://scenes/TitleScreen.tscn")
		await scene_changed
	if DisplayServer.get_name() != "headless": await create_timer(1.6).timeout
	await capture("title")
	var simulated := OS.get_cmdline_user_args().has("--simulate-mobile")
	if simulated:
		await touch_button(current_scene, "외형 변경")
		await capture("outfits")
		var pick := current_scene.get_node("BattleLooks/vellica") as Button
		var at := pick.get_global_rect().get_center()
		touch(0, at, true)
		await process_frame
		touch(0, at, false)
		await process_frame
		assert(pick.button_pressed and not FileAccess.file_exists("user://sertz_save.json"))
		assert(current_scene.get_node("Poster/Lead").texture.resource_path.ends_with("/vellica.webp"))
	current_scene.get_node("Menu/Options/StartButton").pressed.emit()
	await scene_changed
	var dialogue = current_scene.get_node("OverlayLayer/DialogueOverlay")
	var speaker := dialogue.get_node("SpeakerArt") as Sprite2D
	assert(speaker.is_visible_in_tree() and speaker.texture.resource_path.ends_with("/haru.webp"))
	await capture("opening")
	var met_lilac := false
	var expressions := {"두려움에 도망치는 사람이 되고 싶어요": 7, "나는 네가 누군가를": 1, "이 펜던트가 너를": 5}
	var body := dialogue.get_node("Panel/Margin/HBox/VBox/Body") as Label
	for i in 100:
		if not dialogue.visible: break
		for cue in expressions.keys():
			if not body.text.begins_with(cue): continue
			var expected: int = expressions[cue]
			var actor := "haru" if expected == 7 else "lilac"
			var mat := speaker.material as ShaderMaterial
			assert(mat.get_shader_parameter("expression_sheet").resource_path.ends_with(actor + "-expressions.webp"))
			assert(mat.get_shader_parameter("face_frame") in [expected, expected + 1])
			if DisplayServer.get_name() != "headless": await create_timer(.48).timeout
			await capture("expression-" + str(expected))
			expressions.erase(cue)
		if not met_lilac and dialogue.get_node("Panel/Margin/HBox/VBox/Speaker").text == "라일락":
			assert(speaker.visible and speaker.texture.resource_path.ends_with("/lilac.webp"))
			met_lilac = true
			if DisplayServer.get_name() != "headless": await create_timer(1.2).timeout
			await capture("lilac")
		if button(dialogue, "1."):
			assert(root.get_visible_rect().encloses(dialogue.get_node("Panel").get_global_rect()))
			await capture("decision")
		await press(dialogue, "")
	assert(met_lilac and expressions.is_empty())
	print("SERTZ_EXPRESSIONS_OK")
	assert(not paused and save_data().prologueCompleted and save_data().storyChoices.has("haruWho"))
	var hud = current_scene.get_node("HudLayer/CombatHud")
	var overlay = current_scene.get_node("OverlayLayer")
	await capture("world")
	if OS.get_cmdline_user_args().has("--meadow-bench"):
		await measure_meadows()
		await finish_play()
		return
	if simulated:
		assert(current_scene.get_node("Entities/Player/Sprite2D").texture.resource_path.ends_with("/vellica.png"))
		assert(hud.find_child("BattlePortrait", true, false).texture.resource_path.ends_with("vellica-face.webp"))
		await check_touch(hud)
	if OS.get_cmdline_user_args().has("--campaign-route"):
		await campaign_route()
		return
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
	assert(hud.get_node("TopCenter/BossPanel").visible and not button(hud, "길 확인"))
	var boss_sprite: Sprite2D = boss.find_children("*", "Sprite2D", false, false).filter(func(s): return s.hframes == 12).front()
	assert(boss_sprite.vframes == 7 and boss_sprite.texture.resource_path.ends_with("boss-dio.png"))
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
	var draft := overlay.get_node("RelicDraftOverlay") as Control
	await process_frame
	await process_frame
	assert(not button(draft, "장착하기") and not button(draft, "보관만"))
	if simulated: await touch_button(draft, "규칙")
	else: await press(draft, "규칙")
	assert(paused and draft.visible and save_data().equippedRelicIds.is_empty())
	await capture("relic")
	if simulated: await touch_button(draft, "장착하기")
	else: await press(draft, "장착하기")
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
	await press(draft, "규칙")
	await press(draft, "보관만")
	assert(save_data().unlockedRelicIds.size() == 2 and save_data().equippedRelicIds.size() == 1)
	await press(overlay, "유물")
	await capture("relics")
	await press(overlay, "유물 빼기")
	await press(overlay, "해제")
	assert(save_data().equippedRelicIds.is_empty())
	for i in 2:
		await press(overlay, "유물 넣기")
		await press(overlay.find_child("Inspection", true, false), "장착")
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
	await press(overlay, "계열 전환")
	assert(save_data().classKey == "mage")
	await capture("family")
	await press(overlay, "전사")
	await press(overlay, "계열 전환")
	assert(save_data().classKey == "warrior")
	await press(overlay, "가방")
	await capture("bag-empty")
	await press(overlay, "상점 가기")
	assert(button(overlay, "숲의 수호자 갑옷").icon != null)
	await capture("shop")
	if simulated:
		var list := button(overlay, "왕국 기사검").get_parent().get_parent() as ScrollContainer
		list.scroll_vertical = 92
		await process_frame
		var offset := list.scroll_vertical
		assert(offset > 0)
		await touch_button(overlay, "왕국 기사검")
		assert(button(overlay, "구매 후 장착"))
		await touch_button(overlay, "뒤로")
		assert(list.is_visible_in_tree() and list.scroll_vertical == offset)
		list.scroll_vertical = 0
		await process_frame
	if simulated: await touch_button(overlay, "숲의 수호자 갑옷")
	else: await press(overlay, "숲의 수호자 갑옷")
	await capture("compare")
	assert(save_data().get("equippedArmorKey") != "sfa_forest")
	if simulated:
		await touch_button(overlay, "뒤로")
		assert(not button(overlay, "구매 후 장착"))
		await press(overlay, "숲의 수호자 갑옷")
		current_scene.notification(Node.NOTIFICATION_WM_GO_BACK_REQUEST)
		await process_frame
		assert(paused and not button(overlay, "구매 후 장착"))
		await press(overlay, "숲의 수호자 갑옷")
		await touch_button(overlay, "구매 후 장착")
	else: await press(overlay, "구매 후 장착")
	assert(save_data().equippedArmorKey == "sfa_forest")
	await press(overlay, "방어구")
	await capture("armor")
	assert(button(overlay, "왕국 기사검") == null)
	await press(overlay, "전체")
	await press(overlay, "왕국 기사검")
	await press(overlay, "구매 후 장착")
	await press(overlay, "숲의 수호자 반지")
	await press(overlay, "구매 후 장착")
	var pots = save_data().mpPotions
	await press(overlay, "검기 물약 구매")
	assert(save_data().mpPotions == pots + 1)
	await press(overlay, "내 가방 보기")
	assert(save_data().equippedWeaponKey == "sfw_kingdom" and save_data().equippedAccessoryKey == "sfr_forest")
	assert(button(overlay, "검기 물약 사용").icon != null)
	await capture("inventory")
	var inspection := overlay.find_child("Inspection", true, false) as Control
	assert(not inspection.visible)
	var sword := button(overlay, "왕국 기사검")
	assert("왕국 기사검" in sword.text and "희귀" in sword.text and "장착 중" in sword.text)
	var slots := sword.get_parent() as GridContainer
	print("SERTZ_SLOTS cols=",slots.columns," size=",sword.size," screen=",root.size)
	if simulated:
		await touch_button(overlay, "왕국 기사검")
	else:
		assert(root.gui_get_focus_owner() == slots.get_child(0))
		await menu_key(KEY_RIGHT)
		assert(root.gui_get_focus_owner() == slots.get_child(1))
		await menu_key(KEY_RIGHT)
		assert(root.gui_get_focus_owner() == sword and not inspection.visible)
		await menu_key(KEY_ENTER)
	assert(inspection.is_visible_in_tree() and inspection.find_children("*", "Label", true, false).any(func(l): return l.text == "왕국 기사검"))
	assert(inspection.find_child("Apply", true, false).disabled and button(overlay, "검기 물약 사용"))
	await capture("inventory-compare")
	if simulated: await touch_button(overlay, "뒤로")
	else:
		await menu_key(KEY_ESCAPE)
		assert(root.gui_get_focus_owner() == sword)
	assert(not inspection.visible and button(overlay, "전투 외형 변경") and save_data().equippedWeaponKey == "sfw_kingdom")
	pots = save_data().mpPotions
	if simulated: await touch_button(overlay, "검기 물약 사용")
	else: await press(overlay, "검기 물약 사용")
	assert(save_data().mpPotions == pots - 1)
	await press(overlay, "닫기")
	await check_story_retry()
	await press(hud, "도전")
	button(overlay, "시작 화면").pressed.emit()
	await scene_changed
	if simulated: assert(current_scene.get_node("BattleLooks/scarlet").button_pressed)
	current_scene.get_node("Menu/Options/ContinueButton").pressed.emit()
	await scene_changed
	if simulated: assert(current_scene.get_node("Entities/Player/Sprite2D").texture.resource_path.ends_with("/scarlet.png"))
	assert(save_data().challenges.rushIndex == 1 and save_data().equippedRelicIds == progress.equippedRelicIds)
	assert(save_data().currentStageId == "village")
	assert(save_data().equippedArmorKey == "sfa_forest" and save_data().mpPotions == pots - 1)
	if OS.get_cmdline_user_args().has("--menu-stress"):
		# Reproduce 4.8's intermittent RefCounted finalizer crash between the village and ending.
		var orphans := Performance.get_monitor(Performance.OBJECT_ORPHAN_NODE_COUNT)
		for i in 20:
			hud = current_scene.get_node("HudLayer/CombatHud")
			overlay = current_scene.get_node("OverlayLayer")
			await press(hud, "가방")
			for n in 5:
				await press(overlay, "상점 가기")
				await press(overlay, "내 가방 보기")
				await press(overlay, "왕국 기사검")
				await press(overlay, "뒤로")
			await press(overlay, "도전")
			button(overlay, "시작 화면").pressed.emit()
			await scene_changed
			current_scene.get_node("Menu/Options/ContinueButton").pressed.emit()
			await scene_changed
			await process_frame
			assert(save_data().currentStageId == "village")
		assert(Performance.get_monitor(Performance.OBJECT_ORPHAN_NODE_COUNT) <= orphans)
		print("SERTZ_MENU_STRESS_OK reloads=20 comparisons=100")
	await check_epilogue()
	await check_landmarks()
	await finish_play()

func finish_play() -> void:
	await process_frame
	await process_frame
	unload_current_scene()
	root.get_node("AudioManager").call("StopAll")
	# A fixed FPS run can advance simulated time faster than the mixer.
	# Yield wall time between frames so teardown cannot exhaust the route watchdog.
	for i in 30:
		OS.delay_msec(10)
		await process_frame
	await process_frame
	await process_frame
	print("SERTZ_PLAY_OK")
	quit(0)
