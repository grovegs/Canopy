# Runs the game of a project for Canopy, which stays outside of the project. The debugger connection carries the input, and a second one the picture.
extends SceneTree

enum Phase { MOVED, PRESSED, RELEASED }

# Pictures on their way from the GPU or being encoded.
const MAX_WORK := 8
const SOCKET := "game.sock"
const MAX_FPS := 60
const QUALITY := 0.85
const MAX_SILENCE := 10.0
const MAX_STEP := 0.25
const SCENE_SETTING := "application/run/main_scene"

var _buttons: Dictionary[int, bool] = {}
var _keys: Dictionary[int, int] = {}
var _pointer := Vector2.ZERO
var _last := PackedByteArray()
var _commands: Array[Array] = []
var _tasks: Array[int] = []
var _reading := 0
var _drawn := 0
var _stream := StreamPeerUDS.new()
var _sender := Thread.new()
var _ready := Semaphore.new()
var _mutex := Mutex.new()

# The mutex guards these. Only the newest picture waits.
var _picture := PackedByteArray()
var _newest := 0
var _is_closing := false

var _silence := 0.0
var _paused := false


func _initialize() -> void:
	if not EngineDebugger.is_active():
		push_error("Canopy is not connected.")
		quit(1)
		return

	EngineDebugger.register_message_capture("canopy", _receive)
	RenderingServer.frame_post_draw.connect(_on_drawn)

	if _stream.connect_to_host((get_script() as Script).resource_path.get_base_dir().path_join(SOCKET)) != OK:
		push_error("Canopy does not take the picture.")
		quit(1)
		return

	_sender.start(_send_pictures)

	if Engine.max_fps == 0:
		Engine.max_fps = MAX_FPS

	var scene := str(ProjectSettings.get_setting(SCENE_SETTING, ""))

	if scene.is_empty():
		push_error("The project has no main scene. Set %s in project.godot." % SCENE_SETTING)
		quit(1)
		return

	if change_scene_to_file(scene) != OK:
		quit(1)
		return

	EngineDebugger.send_message("canopy:ready", [])


# Canopy says something every second. Without it nobody would ever close the game.
# A long pause is a scene that loads, so a frame counts for little.
func _process(delta: float) -> bool:
	_silence += minf(delta, MAX_STEP)
	_finish_tasks()

	var commands := _commands
	_commands = []
	commands.sort_custom(_is_earlier)

	for command: Array in commands:
		_apply(command[0], command[1])

	return _silence > MAX_SILENCE


# Now and then Godot reads a message while it handles the one before, which turns their order around. So each has a number.
func _receive(message: String, data: Array) -> bool:
	_silence = 0.0

	match message:
		"alive":
			pass
		_:
			_commands.append([message, data])

	return true


func _is_earlier(a: Array, b: Array) -> bool:
	return a[1][0] < b[1][0]


func _apply(message: String, data: Array) -> void:
	match message:
		"paused":
			_set_paused(data[1])
		"size":
			root.size = Vector2i(data[1], data[2])
		"pointer":
			_send_pointer(data[1], data[2], Vector2(data[3], data[4]) * Vector2(root.size))
		"scroll":
			_send_scroll(Vector2(data[1], data[2]))
		"key":
			_send_key(data[1], data[2], data[3], data[4])
		"reset":
			_reset_input()
		"close":
			# Games save here, as if the person had closed the window.
			root.propagate_notification(Node.NOTIFICATION_WM_CLOSE_REQUEST)
			quit()


# The game goes on without a picture when nobody looks.
func _set_paused(paused: bool) -> void:
	_paused = paused
	_last = PackedByteArray()
	RenderingServer.render_loop_enabled = not paused


func _on_drawn() -> void:
	if _paused or _reading + _tasks.size() >= MAX_WORK:
		return

	_drawn += 1
	var device := RenderingServer.get_rendering_device()
	var texture := root.get_texture()

	if device != null:
		var id := RenderingServer.texture_get_rd_texture(texture.get_rid())
		var format := device.texture_get_format(id)

		if format.format == RenderingDevice.DATA_FORMAT_R8G8B8A8_UNORM:
			var size := Vector2i(format.width, format.height)

			if device.texture_get_data_async(id, 0, _on_read.bind(size, _drawn)) == OK:
				_reading += 1
				return

	# The compatibility renderer and HDR have no fast way, so the game waits for the picture.
	var image := texture.get_image()

	if image == null or image.is_empty():
		return

	image.convert(Image.FORMAT_RGBA8)
	_encode_later(image.get_data(), image.get_size(), _drawn)


func _on_read(data: PackedByteArray, size: Vector2i, number: int) -> void:
	_reading -= 1
	_encode_later(data, size, number)


# A picture that did not change is not sent again.
func _encode_later(data: PackedByteArray, size: Vector2i, number: int) -> void:
	_tasks.append(WorkerThreadPool.add_task(_encode.bind(data, _last, size, number)))
	_last = data


# A task nobody waits for keeps its picture in memory for good.
func _finish_tasks() -> void:
	for index: int in range(_tasks.size() - 1, -1, -1):
		if WorkerThreadPool.is_task_completed(_tasks[index]):
			WorkerThreadPool.wait_for_task_completion(_tasks[index])
			_tasks.remove_at(index)


# On another thread, where several run at once. A picture that was overtaken by a newer one is left out.
func _encode(data: PackedByteArray, last: PackedByteArray, size: Vector2i, number: int) -> void:
	if data == last or data.size() != size.x * size.y * 4:
		return

	var picture := Image.create_from_data(size.x, size.y, false, Image.FORMAT_RGBA8, data).save_jpg_to_buffer(QUALITY)
	_mutex.lock()

	if number > _newest:
		_newest = number
		_picture = picture

	_mutex.unlock()
	_ready.post()


# On a thread of its own, which may wait for Canopy. The debugger connection is too slow for this: it sleeps for 7 ms at a time.
func _send_pictures() -> void:
	while true:
		_ready.wait()
		_mutex.lock()
		var picture := _picture
		var is_closing := _is_closing
		_picture = PackedByteArray()
		_mutex.unlock()

		if is_closing:
			return

		if picture.is_empty():
			continue

		_stream.put_32(picture.size())

		if _stream.put_data(picture) != OK:
			return


func _finalize() -> void:
	for task: int in _tasks:
		WorkerThreadPool.wait_for_task_completion(task)

	if _sender.is_started():
		_mutex.lock()
		_is_closing = true
		_mutex.unlock()
		_ready.post()
		_sender.wait_to_finish()


func _send_pointer(phase: int, button: int, position: Vector2) -> void:
	if phase == Phase.MOVED:
		var motion := InputEventMouseMotion.new()
		motion.relative = position - _pointer
		motion.screen_relative = motion.relative
		motion.button_mask = _get_button_mask()
		_pointer = position
		_send_mouse(motion)
		return

	var event := InputEventMouseButton.new()
	event.button_index = button as MouseButton
	event.pressed = phase == Phase.PRESSED
	_pointer = position

	if event.pressed:
		_buttons[button] = true
	else:
		_buttons.erase(button)

	event.button_mask = _get_button_mask()
	_send_mouse(event)


# A wheel is a button for each direction, pressed once for every step.
func _send_scroll(scroll: Vector2) -> void:
	_send_wheel(MOUSE_BUTTON_WHEEL_UP if scroll.y > 0 else MOUSE_BUTTON_WHEEL_DOWN, absf(scroll.y))
	_send_wheel(MOUSE_BUTTON_WHEEL_LEFT if scroll.x > 0 else MOUSE_BUTTON_WHEEL_RIGHT, absf(scroll.x))


func _send_wheel(button: MouseButton, factor: float) -> void:
	if factor == 0:
		return

	for pressed: bool in [true, false]:
		var event := InputEventMouseButton.new()
		event.button_index = button
		event.factor = factor
		event.pressed = pressed
		event.button_mask = _get_button_mask()
		_send_mouse(event)


func _send_mouse(event: InputEventMouse) -> void:
	event.position = _pointer
	event.global_position = _pointer
	_set_modifiers(event)
	Input.parse_input_event(event)


# The place on the keyboard, and what the person's layout has there.
func _send_key(place: int, key: int, unicode: int, pressed: bool) -> void:
	var event := InputEventKey.new()
	event.echo = pressed and _keys.has(place)

	if pressed:
		_keys[place] = key
	else:
		key = _keys.get(place, key)
		_keys.erase(place)

	event.physical_keycode = place as Key
	event.keycode = key as Key
	event.key_label = key as Key
	event.unicode = unicode if pressed else 0
	event.pressed = pressed
	_set_modifiers(event)
	Input.parse_input_event(event)


func _reset_input() -> void:
	for key: int in _keys.keys():
		_send_key(key, key, 0, false)

	for button: int in _buttons.keys():
		_send_pointer(Phase.RELEASED, button, _pointer)


func _set_modifiers(event: InputEventWithModifiers) -> void:
	event.shift_pressed = _keys.has(KEY_SHIFT)
	event.ctrl_pressed = _keys.has(KEY_CTRL)
	event.alt_pressed = _keys.has(KEY_ALT)
	event.meta_pressed = _keys.has(KEY_META)


func _get_button_mask() -> int:
	var mask := 0

	for button: int in _buttons:
		mask |= 1 << (button - 1)

	return mask
