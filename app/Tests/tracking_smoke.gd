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
