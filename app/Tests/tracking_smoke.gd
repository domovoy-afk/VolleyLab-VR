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
	var drill: Node3D = lab.get_node("Origin/ServeDrill")
	var ball: MeshInstance3D = drill.get_node("Ball")
	var contact: MeshInstance3D = drill.get_node("Contact")
	var desktop: Camera3D = lab.get_node("Desktop")
	desktop.position += Vector3(0.4, 0, 0.65)
	press(KEY_T)
	await create_timer(0.3).timeout
	check(drill.visible and "Выберите «Подать»" in status.text and not ball.visible, "practice opens idle")
	check(drill.position.is_equal_approx(Vector3(desktop.position.x, 0, desktop.position.z)),
		"practice anchors to the offset standing position")
	press(KEY_SPACE)
	await create_timer(0.3).timeout
	check(ball.visible and "Подача через" in status.text, "manual serve starts countdown")
	await create_timer(1.8).timeout
	check(ball.visible and "Подача через" in status.text, "extra preparation time before launch")
	await create_timer(1.45).timeout
	check(ball.visible and "Мяч в полёте" in status.text, "ball follows serve in scene")
	var practice_capture := OS.get_environment("VOLLEYLAB_PRACTICE_CAPTURE")
	if not practice_capture.is_empty() and DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		check(root.get_texture().get_image().save_png(practice_capture) == OK, "practice desktop image")
	await create_timer(2.6).timeout
	check(not ball.visible and contact.visible and "Попадание в зону" in status.text,
		"recognized pose produces a reception result: " + status.text.replace("\n", " | "))
	var journal := directory.path_join("last-serve.json")
	var trace = JSON.parse_string(FileAccess.get_file_as_string(journal))
	check(trace is Dictionary and trace.get("ContactPoint") is Dictionary and
		trace.get("Frames", []).size() > 1 and trace.Frames[0].After == "Incoming" and
		trace.Frames[-1].After == "Target", "opt-in serve log captures launch, contact and result")
	press(KEY_2)
	await create_timer(0.5).timeout
	press(KEY_SPACE)
	await create_timer(3.65).timeout
	check("ждём платформу" in status.text and ball.position.is_equal_approx(drill.get_node("Source").position),
		"ball waits at source until a recognized pose is presented")
	press(KEY_6)
	await create_timer(0.7).timeout
	check("Мяч в полёте" in status.text, "serve launches when the platform becomes valid")
	press(KEY_3)
	await create_timer(0.7).timeout
	check(not ball.visible and "Отслеживание недоступно" in status.text, "tracking loss interrupts serve")
	press(KEY_6)
	await create_timer(0.5).timeout
	check("Попытка прервана" in status.text, "interruption remains neutral after reacquisition")
	trace = JSON.parse_string(FileAccess.get_file_as_string(journal))
	check(trace is Dictionary and trace.get("ContactPoint") == null and
		trace.get("Frames", []).size() > 1 and trace.Frames[-1].After == "TrackingLost" and
		not trace.Frames[-1].Fresh, "serve log records tracking loss without inventing contact")
	press(KEY_T)
	await create_timer(0.3).timeout
	check(not drill.visible and "Образцы 2/3" in status.text, "return to calibration preserves profiles")
	quit(1 if _failed else 0)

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
