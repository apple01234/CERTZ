extends "play-smoke.gd"

# Use a fresh /tmp/sertz-route-* XDG_DATA_HOME, --fixed-fps 60, optionally -- --simulate-mobile.
# Stage jumps and phase setup only. The hero must move, dodge and land a real counter via input.
var hero: Node2D
var pattern: Label
var mobile: bool
var dodges := 0
var hits := 0
var arguments := OS.get_cmdline_user_args()

func _initialize() -> void:
	if not OS.get_user_data_dir().begins_with("/tmp/sertz-route-") or FileAccess.file_exists("user://sertz_save.json") or FileAccess.file_exists("user://sertz_save.bak.json"):
		push_error("Use a fresh sertz-route-* profile")
		quit(2)
		return
	mobile = arguments.has("--simulate-mobile")
	create_timer(400).timeout.connect(func(): quit(3))
	play.call_deferred()

func frames(n: int) -> void:
	for i in n: await physics_frame

func snapshot(label: String) -> void:
	if DisplayServer.get_name() == "headless": return
	RenderingServer.force_draw()
	root.get_texture().get_image().save_png(OS.get_environment("XDG_DATA_HOME") + "/" + label + ".png")

func key(code: Key, down: bool) -> void:
	var ev := InputEventKey.new()
	ev.keycode = code
	ev.physical_keycode = code
	ev.pressed = down
	Input.parse_input_event(ev)

func move(dir: Vector2, down: bool) -> void:
	if dir == Vector2.ZERO: return
	if mobile:
		touch(1, Vector2(148, root.get_visible_rect().size.y - 162) + dir.normalized() * 85, down)
	else:
		if dir.x: key(KEY_D if dir.x > 0 else KEY_A, down)
		if dir.y: key(KEY_S if dir.y > 0 else KEY_W, down)

func action(code: Key, down: bool) -> void:
	if mobile:
		var pos := root.get_visible_rect().size
		touch(0, pos + { KEY_SPACE: Vector2(-278,-82), KEY_Q: Vector2(-326,-210), KEY_E: Vector2(-246,-302) }[code], down)
	elif arguments.has("--click-skills"):
		var belt := current_scene.get_node("HudLayer/CombatHud/BottomCenter")
		var slot: Button = belt.get_node({ KEY_SPACE: "dash", KEY_Q: "skill_1", KEY_E: "skill_2" }[code])
		var ev := InputEventMouseButton.new()
		ev.position = root.get_screen_transform() * slot.get_global_rect().get_center()
		ev.global_position = ev.position
		ev.button_index = MOUSE_BUTTON_LEFT
		ev.pressed = down
		ev.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
		# Deliver the movement key and click together, as in one OS input batch.
		Input.parse_input_event(ev)
	else: key(code, down)

func enter(stage: String) -> void:
	current_scene.call("LoadCampaignStage", stage, false, false, false)
	var dialogue := current_scene.get_node("OverlayLayer/DialogueOverlay")
	for i in 60:
		if not dialogue.visible: break
		var choice := "누군가를 살리는 사람"
		await press(dialogue, choice if button(dialogue, choice) else "")
	await frames(2)

func counter(boss: Node2D, skill: Key) -> int:
	await frames(16)
	var dir := (boss.position - hero.position).sign()
	move(dir, true)
	for i in 55:
		if hero.position.distance_to(boss.position) < 110: break
		await physics_frame
	move(dir, false)
	var before: int = boss.get("CurrentHp")
	var start := hits
	action(skill, true)
	await frames(2)
	action(skill, false)
	await frames(8)
	if hits == start or not boss.get("IsInCounterWindow"): return 0
	return before - int(boss.get("CurrentHp"))

func trial(row: Array, mode: String) -> bool:
	var id: String = row[0]
	var charged := id == "guard-hit"
	var perfect := mode == "perfect"
	var walking := mode == "walk"
	var tap: int = row[3]
	var dash_dir := Vector2.DOWN if id in ["blood", "seal", "guard-hit", "ice"] else Vector2.RIGHT
	await enter(row[1])
	hero.call("FullRestore")
	var boss := get_first_node_in_group("enemies") as Node2D
	boss.position = current_scene.get_node("Entities/StoryWorld").get("Focus")
	hero.position = boss.position + Vector2.LEFT * row[2]
	if id in ["jade", "ice", "rose2", "cross2", "abyss2", "rush2"]:
		boss.call("ApplyRawDamage", int(boss.get("MaxHp") * .48))
	for i in 300:
		if pattern.text.begins_with("!"): break
		await physics_frame
	if not pattern.text.begins_with("!"): return false
	var tell := pattern.text
	var hp: int = hero.get("CurrentHp")
	var began := dodges
	var pos := hero.position
	var lock_distance := roundi(pos.distance_to(boss.position))
	var at_tap := -1
	var second := -1
	var impact := -1
	var opening := -1
	var pause_seen := false
	var in_flight := false
	var hud_matches := true
	for t in 265:
		if t == tap: at_tap = roundi(hero.position.distance_to(boss.position))
		if charged and t in [5,7]: action(KEY_Q, t == 5)
		if walking:
			if t == 0 or t == row[5]: move(row[4], t == 0)
			if row.size() > 6 and second >= 0 and (t == second or t == second + row[7]): move(row[6], t == second)
		if perfect and (t == tap or t == tap + 2):
			move(dash_dir, t == tap)
			action(KEY_SPACE, t == tap)
		if t == (43 if id == "volley" else tap - 12) and mode == "stand": snapshot(id + "-warning")
		if t == tap - 1 and perfect: snapshot(id + "-timing")
		if t == 24 and walking: snapshot(id + "-step")
		if second >= 0 and t == second + 26 and walking: snapshot(id + "-second")
		await physics_frame
		if impact == -1 and (dodges != began or hp != hero.get("CurrentHp")): impact = t
		if "탄막 접근" in pattern.text: in_flight = true
		if not pattern.text.begins_with("!"): pause_seen = true
		elif pause_seen and second == -1:
			second = t + 1
			tell += " / " + pattern.text
		var can_counter: bool = boss.get("IsInCounterWindow")
		if can_counter != ("반격 기회" in pattern.text): hud_matches = false
		if can_counter:
			if opening == -1: opening = t
			# Keep watching long enough to detect an early opening while shots are in flight.
			if t >= tap + (24 if id == "volley" else 2): break
	var lost: int = hp - hero.get("CurrentHp")
	var delta := (hero.position - pos).round()
	if perfect: snapshot(id + "-counter")
	var dealt := await counter(boss, KEY_E if charged else KEY_Q) if perfect else 0
	if perfect and dealt > 0 and id == "dio": snapshot("skill-hit")
	var ok := hud_matches and opening >= 0 and (lost > 0 if mode == "stand" else lost == 0) and (second >= 0) == (row.size() > 6 and not perfect)
	ok = ok and (dodges - began == 1 and dealt > 0 if perfect else dodges == began)
	if perfect: ok = ok and opening == impact
	if second >= 0 and mode == "stand": ok = ok and impact >= 0 and impact < second
	if id == "volley": ok = ok and in_flight and (opening > tap if walking else opening >= impact)
	if not hud_matches: print("HUD mismatch: ", id, " ", mode)
	print("DUEL ", id, " ", mode, " lost=", lost, " just=", dodges-began, " counter=", dealt, " impact=", impact, " open=", opening, " second=", second, " move=", delta, " lock=", lock_distance, " at_tap=", at_tap, " ok=", ok, " ", tell)
	await enter("village")
	await frames(158 if perfect or charged else 28)
	return ok

func play() -> void:
	seed(7231)
	if current_scene == null:
		change_scene_to_file("res://scenes/TitleScreen.tscn")
		await scene_changed
	current_scene.get_node("Menu/Options/StartButton").pressed.emit()
	await scene_changed
	hero = current_scene.get_node("Entities/Player")
	pattern = current_scene.get_node("HudLayer/CombatHud/TopCenter/BossPanel/VBox/BossPattern")
	hero.connect("PerfectDodged", func(): dodges += 1)
	hero.connect("HitLanded", func(_x, _c): hits += 1)
	var dlg := current_scene.get_node("OverlayLayer/DialogueOverlay")
	while dlg.visible:
		var choice := "누군가를 살리는 사람"
		await press(dlg, choice if button(dlg, choice) else "")
	root.get_node("AccessibilitySettings").call("Apply", 0, .85, false)
	await enter("village")
	var down := Vector2.DOWN
	var up := Vector2.UP
	var left := Vector2.LEFT
	var right := Vector2.RIGHT
	# Key, room, setup distance, late dash frame, ordinary movement vector and
	# frame count for each separate warning. "2" rows start in phase two.
	var cases := [
		# Dio closes to 44 px before the tell. Walk past the actual 145 px edge.
		["dio", "lilacworld2x3", 110, 31, left, 28],
		["wave", "lilacworld7x3", 154, 66, down, 34],
		["volley", "lilacworld7x4", 154, 74, down, 32],
		["rush", "lilacworld7x5", 154, 54, down, 16],
		["twin", "lilacworld8x4", 154, 54, down, 16, up, 16],
		["blood", "lilacworld11x4", 154, 54, right, 16],
		["dark", "lilacworld12x4", 154, 60, left, 16, right, 42],
		["seal", "lilacworld13x4", 109, 60, right, 16],
		["guard-hit", "lilacworld13x4", 109, 60, right, 16, left, 38],
		["abyss2", "lilacworld14x5", 214, 46, left + down, 30, down, 10],
		["rose", "dlcstargate10", 176, 54, down, 16],
		["rose2", "dlcstargate10", 230, 48, down, 19, up, 19],
		["jade", "dlcprisma10", 272, 48, down, 21, up, 21],
		["cross", "dlcreverse8", 154, 54, right + down, 20],
		["cross2", "dlcreverse8", 240, 48, right + down, 16, right + down, 18],
		["jab", "dlcneocity4", 154, 39, down, 16, down, 36],
		# Start outside the safe center even after the phase-transition approach.
		["ice", "snorika5", 216, 48, right, 21, left, 32],
		["rush2", "lilacworld7x5", 230, 46, down, 16, down, 36],
	]
	var failed := []
	var trials := 0
	for row in cases:
		if arguments.has("--subset") and not arguments.has(row[0]): continue
		for mode in ["stand", "walk", "perfect"]:
			trials += 1
			if not await trial(row, mode): failed.append(row[0] + ":" + mode)
	if not failed.is_empty() or trials == 0:
		push_error("Duel failures: " + str(failed))
		quit(5)
		return
	print("SERTZ_DUELS_OK trials=", trials, " touch=", mobile)
	await finish_play()
