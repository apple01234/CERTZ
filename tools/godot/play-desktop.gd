extends SceneTree

# PC input and layout checks. Run in a new sertz-route-* profile via review/verify.ps1.
# Screenshots use the caller's window dimensions. No OS input or system audio changes.
var failed := false
var swings := 0
var hero: CharacterBody2D
var overlay: CanvasLayer
var desktop: Control
var hud: Control

func _initialize() -> void:
	if not OS.get_user_data_dir().get_file().begins_with("sertz-route-") and not OS.get_user_data_dir().begins_with("/tmp/sertz-route-"):
		stop("Expected an isolated sertz-route-* profile")
		return
	for file in ["sertz_save.json", "sertz_save.bak.json", "desktop.cfg"]:
		if FileAccess.file_exists("user://" + file):
			stop("Expected a new profile without " + file)
			return
	create_timer(120).timeout.connect(func(): stop("PC route timed out"))
	play.call_deferred()

func stop(reason: String) -> void:
	if failed: return
	failed = true
	push_error("DESKTOP_FAIL " + reason)
	quit(1)

func settle() -> void:
	await process_frame
	await process_frame
	await process_frame

func capture(label: String) -> void:
	await settle()
	if DisplayServer.get_name() == "headless": return
	var folder := OS.get_environment("XDG_DATA_HOME")
	if folder.is_empty(): return
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	if img.save_png(folder.path_join(label + ".png")) != OK:
		stop("Could not save " + label)
	if label == "title": print("DESKTOP_VIEW ", img.get_size(), " logical ", root.get_visible_rect().size)

func fits(control: Control) -> bool:
	var rect := control.get_global_rect()
	if not control.is_visible_in_tree() or not rect.has_area() or not root.get_visible_rect().grow(1).encloses(rect):
		stop("Hidden or clipped %s  %s  viewport %s" % [control.get_path(), rect, root.get_visible_rect()])
		return false
	return true

func check_panel(container: Node) -> void:
	for panel in container.find_children("*", "PanelContainer", true, false):
		if panel.is_visible_in_tree():
			fits(panel)
			return
	stop("No visible panel in " + str(container.get_path()))

func send_key(code: Key, down: bool) -> void:
	var ev := InputEventKey.new()
	ev.keycode = code
	ev.physical_keycode = code
	ev.pressed = down
	if down and code >= KEY_A and code <= KEY_Z: ev.unicode = code + 32
	Input.parse_input_event(ev)
	Input.flush_buffered_events()

func tap(code: Key) -> void:
	send_key(code, true)
	await process_frame
	send_key(code, false)
	await settle()

func mouse(at: Vector2, which: MouseButton, down: bool) -> void:
	var ev := InputEventMouseButton.new()
	ev.position = at
	ev.global_position = at
	ev.button_index = which
	ev.pressed = down
	if down: ev.button_mask = MOUSE_BUTTON_MASK_LEFT if which == MOUSE_BUTTON_LEFT else MOUSE_BUTTON_MASK_RIGHT
	# Already in viewport coordinates. The camera and stretch transform vary with aspect ratio.
	root.push_input(ev, true)

func click(at: Vector2, which: MouseButton = MOUSE_BUTTON_LEFT) -> void:
	var move := InputEventMouseMotion.new()
	move.position = at
	move.global_position = at
	root.push_input(move, true)
	mouse(at, which, true)
	await process_frame
	mouse(at, which, false)
	await settle()

func click_button(container: Node, text: String = "") -> void:
	for b in container.find_children("*", "Button", true, false):
		if b.is_visible_in_tree() and not b.disabled and (text.is_empty() or text in b.text or text in b.accessibility_name):
			if fits(b): await click(b.get_global_rect().get_center())
			return
	stop("No enabled button " + text + " in " + str(container.get_path()))

func heading(fragment: String) -> void:
	if not paused or desktop.visible:
		stop("Expected world menu " + fragment)
		return
	for title in overlay.find_children("*", "Label", true, false):
		if title.is_visible_in_tree() and fragment in title.text:
			fits(title)
			check_panel(overlay)
			return
	stop("Missing world menu heading " + fragment)

func title_options() -> void:
	await create_timer(1.7).timeout
	if root.content_scale_size != Vector2i(1920, 1080) or root.content_scale_factor != 1.0:
		return stop("PC design must use a native 1920x1080 canvas")
	fits(current_scene.get_node("Menu"))
	await capture("title")
	var picker := current_scene.get_node("BattleLooks")
	for id in ["vellica", "lucy", "haru", "lilac", "scarlet"]:
		var item: Button = picker.get_node(id)
		if not fits(item): return
		await click(item.get_global_rect().get_center())
		var lead := current_scene.get_node("Poster/Lead") as Sprite2D
		if not item.button_pressed or not lead.texture.resource_path.ends_with("/" + id + ".webp"):
			return stop("Battle look did not change: " + id)
		var sheet = load("res://assets/cast/" + id + ".png")
		if sheet.get_size() != Vector2(1536, 1152): return stop("Missing animation rows: " + id)
		if DisplayServer.get_name() != "headless":
			await create_timer(.22).timeout
			await capture(id)
	await click_button(current_scene.get_node("Menu/Options/Footer"), "설정")
	var settings: Control = current_scene.get_node("DesktopMenu")
	if not settings.visible: return stop("Settings did not open")
	check_panel(settings)
	var volume: HSlider = settings.find_child("volume", true, false)
	if not fits(volume): return
	volume.grab_focus()
	await tap(KEY_LEFT)
	if volume.value != 95 or AudioServer.get_bus_volume_db(0) >= 0:
		return stop("Keyboard volume change did not reach the game master bus")
	await capture("settings")
	await tap(KEY_ESCAPE)
	if settings.visible or FileAccess.file_exists("user://sertz_save.json"):
		return stop("Title settings affected campaign state")
	var config := ConfigFile.new()
	if config.load("user://desktop.cfg") != OK or config.get_value("pc", "volume", -1) != 95:
		return stop("Desktop preference did not persist")
	print("DESKTOP_CONFIG title options persisted without campaign save")

func begin_game() -> void:
	await click_button(current_scene.get_node("Menu/Options"), "새 모험")
	for i in 120:
		if current_scene != null and current_scene.has_node("Entities/Player"): break
		await process_frame
	if current_scene == null or not current_scene.has_node("Entities/Player"): return stop("World did not load")
	hero = current_scene.get_node("Entities/Player")
	if not hero.get_node("Sprite2D").texture.resource_path.ends_with("/scarlet.png"):
		return stop("Battle sprite did not follow the title selection")
	hud = current_scene.get_node("HudLayer/CombatHud")
	overlay = current_scene.get_node("OverlayLayer")
	desktop = overlay.get_node("DesktopMenu")
	if hud.has_node("VirtualTouchControls"): return stop("Touch overlay still instantiated on PC")
	var dialogue := overlay.get_node("DialogueOverlay")
	await capture("opening")
	for i in 120:
		if not dialogue.visible: break
		await click_button(dialogue)
	if dialogue.visible or paused: return stop("Opening dialogue did not finish")
	current_scene.get_node("Entities").child_entered_tree.connect(func(node):
		if node is Line2D and node.z_index == 12: swings += 1
	)
	for i in 48: await physics_frame
	await capture("world")
	for panel in hud.find_children("*", "PanelContainer", true, false):
		if panel.is_visible_in_tree(): fits(panel)

func pause_and_chat() -> void:
	var origin := hero.position
	await tap(KEY_ESCAPE)
	if not paused or not desktop.visible: return stop("Esc did not pause")
	var volume: HSlider = desktop.find_child("volume", true, false)
	if volume.value != 95: return stop("Volume not restored in world")
	check_panel(desktop)
	await capture("pause")
	send_key(KEY_W, true)
	for i in 10: await physics_frame
	send_key(KEY_W, false)
	if hero.position.distance_to(origin) > 0.1: return stop("Player moved while paused")
	await tap(KEY_ESCAPE)
	if paused or desktop.visible: return stop("Esc did not resume")
	await tap(KEY_ENTER)
	var entry := root.gui_get_focus_owner() as LineEdit
	if not entry or not fits(entry): return stop("Chat input did not receive focus")
	if entry.get_global_rect().intersects(hud.get_node("BottomCenter").get_global_rect()): return stop("Chat obscures skills")
	var before := swings
	send_key(KEY_W, true)
	send_key(KEY_J, true)
	for i in 10: await physics_frame
	send_key(KEY_W, false)
	send_key(KEY_J, false)
	if "wj" not in entry.text.to_lower(): return stop("Text did not enter chat")
	if hero.position.distance_to(origin) > 0.1 or swings != before:
		return stop("Chat typed movement or attack")
	await capture("chat")
	await tap(KEY_ESCAPE)
	if paused or desktop.visible or entry.is_visible_in_tree():
		return stop("Esc did not close just the chat")
	print("DESKTOP_INPUT pause and chat isolated")

func menus() -> void:
	var before := swings
	var origin := hero.position
	await click_button(hud, "목표")
	if not "펼치기" in hud.get_node("Objectives/Fold").text: return stop("Cannot minimize objective")
	await click_button(hud, "목표")
	await click_button(hud, "메뉴")
	if not paused: return stop("Adventure menu did not pause")
	await capture("actions")
	var first := root.gui_get_focus_owner()
	for down in [true, false]:
		var pad := InputEventJoypadButton.new()
		pad.button_index = JOY_BUTTON_DPAD_RIGHT
		pad.pressed = down
		root.push_input(pad, true)
		await process_frame
	if not first or first == root.gui_get_focus_owner(): return stop("D-pad did not move menu focus")
	await tap(KEY_ESCAPE)
	if paused: return stop("Escape did not close adventure menu")
	await click_button(hud, "메뉴")
	await click_button(hud, "가방")
	heading("가방")
	var sprite := hero.get_node("Sprite2D") as Sprite2D
	var snapshot := FileAccess.get_file_as_string("user://sertz_save.json")
	var frame := sprite.frame
	await click_button(overlay, "전투 외형 변경")
	heading("전투 외형")
	await click_button(overlay, "하루 전투 외형")
	if not overlay.find_child("LookPreview", true, false).texture.resource_path.ends_with("/haru.webp") or not overlay.find_child("FieldPreview", true, false).texture.resource_path.ends_with("/haru.png"):
		return stop("Bag preview did not update both views")
	await tap(KEY_ESCAPE)
	heading("가방")
	var config := ConfigFile.new()
	if not sprite.texture.resource_path.ends_with("/scarlet.png") or config.load("user://desktop.cfg") != OK or config.get_value("appearance", "battle") != "scarlet":
		return stop("Cancelled preview changed selected character")
	await click_button(overlay, "전투 외형 변경")
	await click_button(overlay, "루시 전투 외형")
	await create_timer(.36).timeout
	await capture("wardrobe")
	await click_button(overlay, "외형 적용")
	heading("루시 외형을 적용했어요")
	if sprite.frame != frame or not sprite.texture.resource_path.ends_with("/lucy.png") or not hud.find_child("BattlePortrait", true, false).texture.resource_path.ends_with("/lucy-face.webp"):
		return stop("Look change reset animation or did not reach the player and HUD")
	if snapshot != FileAccess.get_file_as_string("user://sertz_save.json") or config.load("user://desktop.cfg") != OK or config.get_value("pc", "volume") != 95:
		return stop("Changing appearance affected campaign or audio settings")
	print("DESKTOP_WARDROBE cancel, apply and save isolation passed")
	await click_button(overlay, "닫기")
	for i in 8: await physics_frame
	if paused or swings != before or hero.position.distance_to(origin) > 0.1:
		return stop("Menu clicks leaked to combat")
	await tap(KEY_O)
	heading("상점")
	await click_button(overlay, "숲의 수호자 반지")
	var panel := overlay.find_child("Inspection", true, false) as Control
	if not fits(panel) or not panel.find_children("*", "Label", true, false).any(func(l): return l.text == "숲의 수호자 반지"):
		return stop("Equipment comparison failed")
	await capture("shop")
	await tap(KEY_B)
	heading("가방")
	await capture("bag")
	await tap(KEY_B)
	if paused: return stop("Second B did not close bag")
	for page in [[KEY_L, "유물", "relics"], [KEY_M, "이동", "map"], [KEY_K, "전직", "class"], [KEY_U, "도전", "challenge"]]:
		await tap(page[0])
		heading(page[1])
		await capture(page[2])
		await tap(KEY_ESCAPE)
		if paused: return stop("Could not dismiss " + page[2])
	await tap(KEY_K)
	await click_button(overlay, "마법사")
	var preview := overlay.find_child("Inspection", true, false).find_child("SkillLine", true, false) as Control
	if not preview or not fits(preview) or not preview.find_children("*", "Label", true, false).any(func(l): return l.text == "빙탄"):
		return stop("Mage skill preview unavailable")
	await capture("skill-preview")
	if root.gui_get_focus_owner().name != "Apply": return stop("Class comparison did not focus the action")
	await tap(KEY_ESCAPE)
	if not paused or root.gui_get_focus_owner().name == "Apply": return stop("Esc skipped class list")
	await tap(KEY_ESCAPE)
	await tap(KEY_P)
	await click_button(overlay, "파티 · 동료")
	await capture("party")
	await tap(KEY_ESCAPE)
	if paused: return stop("Party menu did not close")
	var journal := overlay.get_node("MemoryJournalOverlay")
	await tap(KEY_N)
	if not journal.visible or not paused: return stop("N did not open the journal")
	await capture("journal-empty")
	await click_button(journal, "메아리 꽃 찾기")
	if paused or not current_scene.get_node("Entities/StoryWorld").get("Marker").visible:
		return stop("Flower guide failed to resume the walk")
	await tap(KEY_N)
	await click_button(journal, "꽃 안내 해제")
	await tap(KEY_N)
	await tap(KEY_ESCAPE)
	if paused or journal.visible: return stop("Escape did not close the journal")
	print("DESKTOP_MENUS mouse and O B L M K U N passed")

func mouse_combat() -> void:
	var before := swings
	var belt = hud.get_node("BottomCenter")
	for action in ["dash", "skill_1", "skill_2", "skill_3", "skill_4", "awaken"]:
		var slot := belt.get_node(action) as Button
		if not fits(slot) or slot.accessibility_name.is_empty(): return stop("Missing combat action: " + action)
	var first := belt.get_node("skill_1") as Button
	await click(first.get_global_rect().get_center())
	for i in 6: await physics_frame
	if not "대상 없음" in first.accessibility_name or swings != before: return stop("Skill click missed UI or leaked to attack")
	await capture("skill-miss")
	for i in 62: await physics_frame
	if "대상 없음" in first.accessibility_name: return stop("Stale target hint")
	await tap(KEY_Q)
	if not "대상 없음" in first.accessibility_name: return stop("Q and click do not agree")
	var start := hero.position
	await click(belt.get_node("dash").get_global_rect().get_center())
	for i in 6: await physics_frame
	if hero.position.distance_to(start) < 30 or swings != before: return stop("Clicking dash failed")
	await capture("skill-dash")
	for i in 55: await physics_frame
	print("DESKTOP_SKILLS six slots, click, Q, hint expiry and dodge passed")
	var aim := root.get_visible_rect().size * Vector2(.58, .53)
	await click(aim)
	for i in 4: await physics_frame
	if swings <= before: return stop("Left click did not start an attack")
	await capture("attack")
	for i in 30: await physics_frame
	var origin := hero.position
	await click(aim, MOUSE_BUTTON_RIGHT)
	for i in 6: await physics_frame
	if hero.position.distance_to(origin) < 30: return stop("Right click did not dodge")
	await capture("dodge")
	print("DESKTOP_COMBAT left click attack and right click dodge passed")

func play() -> void:
	seed(7231)
	if current_scene == null:
		change_scene_to_file("res://scenes/TitleScreen.tscn")
		await scene_changed
	await title_options()
	if failed: return
	await begin_game()
	if failed: return
	await pause_and_chat()
	if failed: return
	await menus()
	if failed: return
	await mouse_combat()
	if failed: return
	await tap(KEY_F1)
	if not paused or not desktop.visible: return stop("F1 did not open pause")
	await click_button(desktop, "저장 후 시작 화면")
	for i in 120:
		if current_scene != null and current_scene.has_node("Menu/Options"): break
		await process_frame
	if current_scene == null or not current_scene.has_node("Menu/Options"): return stop("Return to title failed")
	await settle()
	if not fits(current_scene.get_node("Menu/Options/ContinueButton")): return
	if DisplayServer.get_name() != "headless": await create_timer(1.7).timeout
	await capture("continue")
	if not current_scene.get_node("BattleLooks/lucy").button_pressed: return stop("Battle look lost after save")
	await click_button(current_scene.get_node("Menu/Options"), "이어하기")
	for i in 120:
		if current_scene != null and current_scene.has_node("Entities/Player"): break
		await process_frame
	if current_scene == null or not current_scene.has_node("Entities/Player"): return stop("Continue failed")
	if not current_scene.get_node("Entities/Player/Sprite2D").texture.resource_path.ends_with("/lucy.png"):
		return stop("Continue lost the battle look")
	if current_scene.get_node("OverlayLayer/DialogueOverlay").visible: return stop("Continue replayed the prologue")
	print("SERTZ_LOOKS_OK")
	unload_current_scene()
	root.get_node("AudioManager").call("StopAll")
	var until := Time.get_ticks_msec() + 300
	while Time.get_ticks_msec() < until: await process_frame
	await settle()
	print("SERTZ_DESKTOP_OK")
	quit(0)
