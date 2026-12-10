extends SceneTree

const LAB = preload("res://Diagnostics/TrackingLab.tscn")
var _failed := false

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var directory := OS.get_environment("VOLLEYLAB_TEST_DATA")
	if directory.is_empty():
		push_error("Set VOLLEYLAB_TEST_DATA to an isolated, existing directory")
		quit(2)
		return
	var calibration := directory.path_join("simulated-calibration.json")
	if FileAccess.file_exists(calibration):
		push_error("Smoke test requires isolated user data without prior calibration")
		quit(2)
		return
	var lab = LAB.instantiate()
	root.add_child(lab)
	var status: Label3D = lab.get_node("Panel/Status")
	await create_timer(0.5).timeout
	check(lab.get_node("Panel/Title").text == "VOLLEYLAB  /  ТРЕНИРОВКА", "opens the training menu")
	press(KEY_D)
	await create_timer(0.3).timeout
	check("СИМУЛЯЦИЯ" in status.text and "Скорректируйте" in status.text, "simulated, uncalibrated")
	press(KEY_T)
	await create_timer(0.3).timeout
	press(KEY_SPACE)
	await create_timer(0.3).timeout
	check("Сначала запишите образец" in status.text and not lab.get_node("Origin/ServeDrill/Ball").visible,
		"uncalibrated practice does not serve")
	press(KEY_T)
	await create_timer(0.3).timeout
	press(KEY_C)
	await create_timer(3.0).timeout
	check("Платформа распознана" in status.text and FileAccess.file_exists(calibration), "capture and persistence")
	var capture_path := OS.get_environment("VOLLEYLAB_CAPTURE")
	if not capture_path.is_empty() and DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		var capture := root.get_texture().get_image()
		check(capture.save_png(capture_path) == OK, "desktop image")
	press(KEY_2)
	await create_timer(0.5).timeout
	check("Руки разъединены" in status.text, "separated")
	press(KEY_3)
	await create_timer(0.5).timeout
	check("Отслеживание недоступно" in status.text, "loss")
	press(KEY_1)
	await create_timer(0.5).timeout
	check("Платформа распознана" in status.text, "reacquisition")
	root.remove_child(lab)
	lab.queue_free()
	lab = LAB.instantiate()
	root.add_child(lab)
	status = lab.get_node("Panel/Status")
	press(KEY_D)
	await create_timer(0.5).timeout
	check("Образцы 1/3" in status.text and "Платформа распознана" in status.text, "reload")
	press(KEY_L)
	await create_timer(1.2).timeout
	check(FileAccess.file_exists(directory.path_join("tracking-summary.log")), "opt-in diagnostics")
	press(KEY_6)
	await create_timer(0.5).timeout
	press(KEY_C)
	await create_timer(3.0).timeout
	check("Образцы 2/3" in status.text, "reception pose calibrated")
	var timing_path := directory.path_join("frame-timing.csv")
	check(not FileAccess.file_exists(timing_path), "frame timing is opt-in")
	press(KEY_M)
	await create_timer(0.25).timeout
	press(KEY_F3)
	await create_timer(0.25).timeout
	check("Замер включён" in status.text and FileAccess.file_exists(timing_path), "settings turn on frame timing")
	var drill: Node3D = lab.get_node("Origin/ServeDrill")
	var ball: MeshInstance3D = drill.get_node("Ball")
	var contact: MeshInstance3D = drill.get_node("Contact")
	var desktop: Camera3D = lab.get_node("Desktop")
	desktop.position += Vector3(0.4, 0, 0.65)
	press(KEY_T)
	await create_timer(0.3).timeout
	check(drill.visible and "Выберите «Подать»" in status.text and not ball.visible and
		"Подача 1/5 · Принято 0 · В цель 0" in status.text, "practice opens with an empty series")
	check(drill.position.is_equal_approx(Vector3(desktop.position.x, 0, desktop.position.z)),
		"practice anchors to the offset standing position")
	press(KEY_SPACE)
	await create_timer(0.3).timeout
	check(ball.visible and "Подача через" in status.text, "manual serve starts countdown")
	check(ball.position.z < -10 and ball.position.is_equal_approx(drill.get_node("Source").position),
		"the serve starts at the visible machine beyond ten metres")
	await create_timer(1.8).timeout
	check(ball.visible and "Подача через" in status.text, "extra preparation time before launch")
	await create_timer(1.45).timeout
	check(ball.visible and "Мяч в полёте" in status.text, "ball follows serve in scene")
	var practice_capture := OS.get_environment("VOLLEYLAB_PRACTICE_CAPTURE")
	if not practice_capture.is_empty() and DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		check(root.get_texture().get_image().save_png(practice_capture) == OK, "practice desktop image")
	await create_timer(3.45).timeout
	check(not ball.visible and contact.visible and "Попадание в зону" in status.text and
		"Подача 1/5 · Принято 1 · В цель 1" in status.text,
		"recognized pose produces a reception result: " + status.text.replace("\n", " | "))
	var journal := directory.path_join("last-serve.json")
	var trace = JSON.parse_string(FileAccess.get_file_as_string(journal))
	check(trace is Dictionary and trace.get("ContactPoint") is Dictionary and
		trace.get("Frames", []).size() > 1 and trace.Frames[0].After == "Incoming" and
		trace.Frames[-1].After == "Target", "opt-in serve log captures launch, contact and result")
	press(KEY_3)
	await create_timer(0.5).timeout
	press(KEY_SPACE)
	await create_timer(3.65).timeout
	check("ждём платформу" in status.text and ball.position.is_equal_approx(drill.get_node("Source").position) and
		"Подача 2/5 · Принято 1 · В цель 1" in status.text,
		"the second serve waits at the source with hands out of view")
	press(KEY_6)
	await create_timer(0.7).timeout
	check("Мяч в полёте" in status.text, "serve launches when the platform becomes valid")
	press(KEY_3)
	await create_timer(0.7).timeout
	check(not ball.visible and "Отслеживание недоступно" in status.text, "tracking loss interrupts serve")
	press(KEY_6)
	await create_timer(0.5).timeout
	check("Потерян трекинг · повторите подачу" in status.text and
		"Подача 2/5 · Принято 1 · В цель 1" in status.text and
		lab.get_node("Panel/Calibration").text == "Повтор", "interruption keeps the score and serve number")
	trace = JSON.parse_string(FileAccess.get_file_as_string(journal))
	check(trace is Dictionary and trace.get("ContactPoint") == null and
		trace.get("Frames", []).size() > 1 and trace.Frames[-1].After == "TrackingLost" and
		not trace.Frames[-1].Fresh, "serve log records tracking loss without inventing contact")
	press(KEY_SPACE)
	await create_timer(3.65).timeout
	press(KEY_2)
	await create_timer(2.4).timeout
	check(not contact.visible and "Без контакта" in status.text and
		"Подача 2/5 · Принято 1 · В цель 1" in status.text, "a missed retry advances without adding a reception")
	press(KEY_1)
	await create_timer(0.5).timeout
	press(KEY_SPACE)
	await create_timer(7.0).timeout
	check(contact.visible and ("Контакт · отскок к игроку" in status.text or "Контакт · мяч вне зоны" in status.text) and
		"Подача 3/5 · Принято 2 · В цель 1" in status.text, "contact outside the target counts as a reception")
	press(KEY_6)
	await create_timer(0.5).timeout
	for i in range(2):
		press(KEY_SPACE)
		await create_timer(7.0).timeout
	check("Итог 5/5 · Принято 4 · В цель 3" in status.text and
		lab.get_node("Panel/Calibration").text == "Новая серия", "the fifth result closes and summarizes the series")
	press(KEY_SPACE)
	await create_timer(0.3).timeout
	check("Подача 1/5 · Принято 0 · В цель 0" in status.text and ball.visible and not contact.visible,
		"starting a new series clears the previous score and markers")
	press(KEY_L)
	await create_timer(0.3).timeout
	check("Выберите «Подать»" in status.text and not ball.visible, "reset cancels the active serve and clears the series")
	press(KEY_T)
	await create_timer(0.3).timeout
	check(not drill.visible and "Образцы 2/3" in status.text, "return to calibration preserves profiles")
	press(KEY_B)
	await create_timer(0.3).timeout
	var block: Node3D = lab.get_node("Origin/BlockDrill")
	check(block.visible and not drill.visible and "Выберите «Пуск»" in status.text, "block opens from diagnostics")
	var striking_hand: Node3D = block.get_node("Attacker/StrikeHand")
	var resting_hand := striking_hand.position
	press(KEY_7)
	await create_timer(0.5).timeout
	check("Ладони готовы" in status.text, "block recognizes both simulated palms")
	press(KEY_SPACE)
	await create_timer(2.95).timeout
	check("Нападающий разбегается" in status.text and striking_hand.position.distance_to(resting_hand) > 0.2,
		"the attacker moves into the strike before the ball enters play")
	await create_timer(0.60).timeout
	check("Мяч в полёте" in status.text, "block launches a single ball")
	press(KEY_8)
	await create_timer(2.0).timeout
	check("Блок · мяч вернулся за сетку" in status.text or "Контакт · мяч остался вне зоны блока" in status.text,
		"a palm that tilts during flight still blocks the ball: " + status.text.replace("\n", " | "))
	var block_trace = JSON.parse_string(FileAccess.get_file_as_string(directory.path_join("last-block.json")))
	var hit_logged := false
	if block_trace is Dictionary:
		for frame in block_trace.get("Frames", []):
			if frame.After == "Rebounded" and frame.LeftHit != null and frame.Fresh:
				hit_logged = true
				break
	check(hit_logged and block_trace.get("Contact") is Dictionary, "opt-in block trace records the resolved left-palm collision")
	check("Атака 1/5 · Касания 1 · За сетку 1" in status.text and
		lab.get_node("Panel/Calibration").text == "Следующая", "first block records a contact and return")
	press(KEY_7)
	await create_timer(0.35).timeout
	press(KEY_SPACE)
	await create_timer(3.55).timeout
	press(KEY_4)
	await create_timer(0.55).timeout
	check("Атака 2/5 · Касания 1 · За сетку 1" in status.text and
		lab.get_node("Panel/Calibration").text == "Повтор", "tracking loss keeps the attack number and score")
	press(KEY_7)
	await create_timer(0.35).timeout
	press(KEY_SPACE)
	await create_timer(3.55).timeout
	press(KEY_8)
	await create_timer(1.7).timeout
	block_trace = JSON.parse_string(FileAccess.get_file_as_string(directory.path_join("last-block.json")))
	var right_hit := false
	if block_trace is Dictionary:
		for frame in block_trace.get("Frames", []):
			if frame.After == "Rebounded" and frame.RightHit != null:
				right_hit = true
				break
	check(right_hit and "Атака 2/5 · Касания 2 · За сетку 2" in status.text,
		"retry keeps the right-side attack and counts it once")
	press(KEY_7)
	await create_timer(0.35).timeout
	press(KEY_SPACE)
	await create_timer(3.55).timeout
	press(KEY_9)
	await create_timer(2.0).timeout
	check("Промах · без контакта" in status.text and "Атака 3/5 · Касания 2 · За сетку 2" in status.text,
		"a missed block still consumes one attack")
	for i in range(2):
		press(KEY_7)
		await create_timer(0.35).timeout
		press(KEY_SPACE)
		await create_timer(3.55).timeout
		press(KEY_8)
		await create_timer(1.7).timeout
	check("Итог 5/5 · Касания 4 · За сетку 4" in status.text and
		lab.get_node("Panel/Calibration").text == "Новая серия", "the block series ends after five results")
	press(KEY_SPACE)
	await create_timer(0.35).timeout
	check("Атака 1/5 · Касания 0 · За сетку 0" in status.text and "Мяч через" in status.text,
		"new block series starts at zero")
	press(KEY_L)
	await create_timer(0.35).timeout
	check("Выберите «Пуск»" in status.text and "Атака 1/5 · Касания 0 · За сетку 0" in status.text,
		"reset cancels the current attack and clears the block series")
	press(KEY_T)
	await create_timer(0.3).timeout
	check(not block.visible and "Образцы 2/3" in status.text, "block exits to the existing calibration")
	var timing := FileAccess.get_file_as_string(timing_path)
	var receive_flight := false
	var block_flight := false
	var rows_valid := true
	for row in timing.strip_edges().split("\n"):
		if row.begins_with("utc,"):
			continue
		var columns := row.split(",")
		if columns.size() != 10 or columns[1] != "simulated" or columns[2] not in ["receive", "block"]:
			rows_valid = false
			continue
		if columns[4].to_int() < 1000000 or columns[7].to_int() > columns[3].to_int():
			rows_valid = false
		if columns[7].to_int() > 0:
			receive_flight = receive_flight or columns[2] == "receive"
			block_flight = block_flight or columns[2] == "block"
	check(rows_valid and receive_flight and block_flight, "timing separates reception and block and captures their flights")
	press(KEY_H)
	await create_timer(0.25).timeout
	check("Блок · касания 4/5 · за сетку 4/5" in status.text and
		"Приём · принято 4/5 · в цель 3/5" in status.text, "history shows one completed series per drill")
	press(KEY_M)
	await create_timer(0.25).timeout
	press(KEY_F1)
	press(KEY_F2)
	await create_timer(0.25).timeout
	check("Подготовка · 5 с" in status.text and "Темп · быстрый" in status.text, "setting controls change preparation and speed")
	root.remove_child(lab)
	lab.queue_free()
	lab = LAB.instantiate()
	root.add_child(lab)
	status = lab.get_node("Panel/Status")
	press(KEY_M)
	await create_timer(0.25).timeout
	check("Подготовка · 5 с" in status.text and "Темп · быстрый" in status.text, "settings survive restart")
	check("Замер выключен" in status.text, "frame timing is off after restart")
	press(KEY_H)
	await create_timer(0.25).timeout
	check("Блок · касания 4/5 · за сетку 4/5" in status.text, "history survives restart")
	press(KEY_B)
	press(KEY_7)
	await create_timer(0.35).timeout
	press(KEY_SPACE)
	await create_timer(3.8).timeout
	check("Мяч через" in status.text, "block uses saved five-second preparation")
	press(KEY_P)
	await create_timer(0.3).timeout
	check("Пауза · выберите" in status.text and lab.get_node("Panel/Block").text == "Продолжить", "manual pause is available during a drill")
	await create_timer(2.0).timeout
	press(KEY_P)
	await create_timer(0.2).timeout
	check("Мяч через" in status.text, "manual pause freezes the countdown")
	press(KEY_M)
	press(KEY_F4)
	press(KEY_F5)
	await create_timer(0.3).timeout
	check("Средний · 10 попыток" in status.text, "difficulty and series size are configurable")
	press(KEY_T)
	await create_timer(0.25).timeout
	check("Подача 1/10" in status.text, "a new drill uses the configured series size")
	press(KEY_H)
	press(KEY_DELETE)
	await create_timer(0.25).timeout
	check("Очистить все результаты" in status.text, "history requests confirmation before clearing")
	press(KEY_DELETE)
	await create_timer(0.25).timeout
	check("Завершите серию" in status.text, "history can be cleared without clearing calibration")
	var training := FileAccess.open(directory.path_join("simulated-training.json"), FileAccess.WRITE)
	training.store_string('{"Preparation":0,"Fast":false,"History":[{"Block":true,"Contacts":4,"Successes":3}]}')
	training.close()
	root.remove_child(lab)
	lab.queue_free()
	lab = LAB.instantiate()
	root.add_child(lab)
	status = lab.get_node("Panel/Status")
	press(KEY_H)
	await create_timer(0.25).timeout
	check("касания 4/5 · за сетку 3/5" in status.text, "history from 0.7 still loads as a series of five")
	Engine.time_scale = 2.0
	press(KEY_M)
	press(KEY_F5)
	press(KEY_T)
	press(KEY_1)
	press(KEY_A)
	check(await wait_status(status, "Мяч в полёте", 5) >= 0, "automatic reception launches from its own control")
	press(KEY_4)
	check(await wait_status(status, "повторите подачу", 2) >= 0, "automatic reception waits for explicit retry after tracking loss")
	press(KEY_1)
	await create_timer(3.5).timeout
	check("Подача 1/5" in status.text and "повторите подачу" in status.text, "tracking loss does not count or start the next ball")
	press(KEY_SPACE)
	var start_control: Label3D = lab.get_node("Panel/Calibration")
	var wait_for_result := 0.0
	while start_control.visible and wait_for_result < 7:
		await process_frame
		wait_for_result += root.get_process_delta_time()
	check(not start_control.visible, "retry keeps the automatic series active")
	var gap := await wait_status(status, "Мяч в полёте", 4)
	check(gap >= 2.7 and gap <= 3.3, "automatic reception waits about three seconds after a result (%.2f s)" % gap)
	check(await wait_status(status, "Итог 5/5", 28) >= 0, "automatic reception ends after five scored attempts")
	press(KEY_SPACE)
	await create_timer(0.3).timeout
	check("Подача 1/10" in status.text, "automatic mode leaves the configured manual series size intact")
	press(KEY_B)
	press(KEY_7)
	press(KEY_A)
	check(await wait_status(status, "Блок · мяч вернулся за сетку", 7) >= 0, "automatic block launches the first attack")
	press(KEY_P)
	await create_timer(3.5).timeout
	check("Пауза · выберите" in status.text and "Атака 1/5" in status.text, "pausing between automatic attacks keeps the queue stopped")
	press(KEY_P)
	check(await wait_status(status, "Итог 5/5", 25) >= 0, "automatic block ends after five scored attacks")
	await create_timer(4.0).timeout
	check("Итог 5/5" in status.text and lab.get_node("Panel/Extra").text == "Авто ×5", "no sixth automatic attack starts")
	Engine.time_scale = 1.0
	quit(1 if _failed else 0)

func wait_status(status: Label3D, text: String, timeout: float) -> float:
	var elapsed := 0.0
	while text not in status.text and elapsed < timeout:
		await process_frame
		elapsed += root.get_process_delta_time()
	return elapsed if text in status.text else -1.0

func press(code: Key) -> void:
	var event := InputEventKey.new()
	event.keycode = code
	event.pressed = true
	Input.parse_input_event(event)

func check(condition: bool, title: String) -> void:
	if condition:
		print("PASS ", title)
	else:
		_failed = true
		push_error("FAIL " + title)
