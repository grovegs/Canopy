# Runs the game of a project for Canopy, which stays outside of the project. The debugger connection carries the input, and a second one the picture.
extends SceneTree

enum Phase { MOVED, PRESSED, RELEASED }

const MAX_WORK := 4
const SOCKET := "game.sock"
const MAX_FPS := 60
const MAX_SILENCE := 10.0
const MAX_STEP := 0.25
const SCENE_SETTING := "application/run/main_scene"

# What Canopy takes: a mark, the width, the height and the stride, then the light of every pixel, then one color for four pixels (NV12, BT.601).
const MARK := 0x3231564E

const COMPUTE_SHADER := """#version 450
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 0) uniform sampler2D source;
layout(set = 0, binding = 1, std430) writeonly buffer Target { uint data[]; };
layout(push_constant) uniform Settings { ivec2 size; int stride; int is_linear; };

vec3 read(ivec2 place) {
	vec3 color = texelFetch(source, min(place, size - 1), 0).rgb;
	if (is_linear == 0) return color;
	color = clamp(color, 0.0, 1.0);
	return mix(1.055 * pow(color, vec3(1.0 / 2.4)) - 0.055, color * 12.92, lessThan(color, vec3(0.0031308)));
}

uint light(vec3 color) {
	return uint(dot(color, vec3(65.481, 128.553, 24.966)) + 16.5);
}

void main() {
	ivec2 group = ivec2(gl_GlobalInvocationID.xy);
	int x = group.x * 4;
	int y = group.y * 2;
	if (x >= stride || y >= size.y) return;
	uint first = 0u, second = 0u, colors = 0u;
	for (int i = 0; i < 4; i += 2) {
		vec3 a = read(ivec2(x + i, y)), b = read(ivec2(x + i + 1, y));
		vec3 c = read(ivec2(x + i, y + 1)), d = read(ivec2(x + i + 1, y + 1));
		first |= (light(a) | light(b) << 8) << (8 * i);
		second |= (light(c) | light(d) << 8) << (8 * i);
		vec3 mean = (a + b + c + d) * 0.25;
		uint u = uint(dot(mean, vec3(-37.797, -74.203, 112.0)) + 128.5);
		uint v = uint(dot(mean, vec3(112.0, -93.786, -18.214)) + 128.5);
		colors |= (u | v << 8) << (8 * i);
	}
	int row = stride / 4;
	data[y * row + group.x] = first;
	if (y + 1 < size.y) data[(y + 1) * row + group.x] = second;
	data[(size.y + group.y) * row + group.x] = colors;
}"""

# The same without compute shaders: each pixel it draws holds four bytes.
const CANVAS_SHADER := """shader_type canvas_item;
render_mode unshaded, blend_disabled;
uniform sampler2D source : filter_nearest, repeat_disable;
uniform ivec2 size;

vec3 read(ivec2 place) {
	return texelFetch(source, min(place, size - 1), 0).rgb;
}

float get_light(vec3 color) {
	return (dot(color, vec3(65.481, 128.553, 24.966)) + 16.0) / 255.0;
}

vec2 mean(ivec2 place) {
	vec3 color = (read(place) + read(place + ivec2(1, 0)) + read(place + ivec2(0, 1)) + read(place + ivec2(1, 1))) * 0.25;
	return vec2(dot(color, vec3(-37.797, -74.203, 112.0)) + 128.0, dot(color, vec3(112.0, -93.786, -18.214)) + 128.0) / 255.0;
}

void fragment() {
	ivec2 place = ivec2(FRAGCOORD.xy);
	int x = place.x * 4;
	if (place.y < size.y) {
		COLOR = vec4(get_light(read(ivec2(x, place.y))), get_light(read(ivec2(x + 1, place.y))), get_light(read(ivec2(x + 2, place.y))), get_light(read(ivec2(x + 3, place.y))));
	} else {
		int y = (place.y - size.y) * 2;
		COLOR = vec4(mean(ivec2(x, y)), mean(ivec2(x + 2, y)));
	}
}"""

var _buttons: Dictionary[int, bool] = {}
var _keys: Dictionary[int, int] = {}
var _pointer := Vector2.ZERO
var _commands: Array[Array] = []
var _reading := 0
var _size := Vector2i.ZERO
var _stream: StreamPeerSocket
var _mouse_mode := Input.MOUSE_MODE_VISIBLE
var _sender := Thread.new()
var _ready := Semaphore.new()
var _mutex := Mutex.new()

# The mutex guards these. Only the newest picture waits.
var _picture := PackedByteArray()
var _header := PackedByteArray()
var _is_new := false
var _is_closing := false

var _shader := RID()
var _pipeline := RID()
var _sampler := RID()
var _target := RID()

var _viewport := RID()
var _canvas := RID()
var _item := RID()
var _material := RID()
var _canvas_shader := RID()

var _silence := 0.0
var _paused := false


func _initialize() -> void:
	if not EngineDebugger.is_active():
		push_error("Canopy is not connected.")
		quit(1)
		return

	EngineDebugger.register_message_capture("canopy", _receive)
	RenderingServer.frame_post_draw.connect(_on_drawn)

	var secret := OS.get_environment("CANOPY_SECRET")
	var port := OS.get_environment("CANOPY_PORT")
	OS.unset_environment("CANOPY_SECRET")
	OS.unset_environment("CANOPY_PORT")

	if not secret.is_empty():
		EngineDebugger.send_message("canopy:window/%s/%d" % [secret, DisplayServer.window_get_native_handle(DisplayServer.WINDOW_HANDLE)], [])

	if not _connect_pictures(port) or (not secret.is_empty() and _stream.put_data(secret.to_ascii_buffer()) != OK):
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


func _connect_pictures(port: String) -> bool:
	if port.is_empty():
		var socket := StreamPeerUDS.new()
		_stream = socket
		return socket.connect_to_host((get_script() as Script).resource_path.get_base_dir().path_join(SOCKET)) == OK

	var connection := StreamPeerTCP.new()
	_stream = connection

	if connection.connect_to_host("127.0.0.1", port.to_int()) != OK:
		return false

	while connection.get_status() == StreamPeerSocket.STATUS_CONNECTING:
		OS.delay_msec(1)
		connection.poll()

	connection.set_no_delay(true)
	return connection.get_status() == StreamPeerSocket.STATUS_CONNECTED


# Canopy says something every second. Without it nobody would ever close the game.
# A long pause is a scene that loads, so a frame counts for little.
func _process(delta: float) -> bool:
	_silence += minf(delta, MAX_STEP)

	var commands := _commands
	_commands = []
	commands.sort_custom(_is_earlier)

	for command: Array in commands:
		_apply(command[0], command[1])

	if _mouse_mode != Input.mouse_mode:
		_mouse_mode = Input.mouse_mode
		EngineDebugger.send_message("canopy:mouse", [])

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
	_mutex.lock()
	_is_new = true
	_mutex.unlock()
	RenderingServer.render_loop_enabled = not paused


func _on_drawn() -> void:
	if _paused or _reading >= MAX_WORK:
		return

	var device := RenderingServer.get_rendering_device()

	if device == null:
		_read_canvas()
		return

	var texture := RenderingServer.texture_get_rd_texture(root.get_texture().get_rid())
	var format := device.texture_get_format(texture)
	var size := Vector2i(format.width, format.height)

	if _convert(device, texture, size, format.format == RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT) and device.buffer_get_data_async(_target, _on_read.bind(size)) == OK:
		_reading += 1


func _on_read(data: PackedByteArray, size: Vector2i) -> void:
	_reading -= 1
	_show(data, size)


func _show(data: PackedByteArray, size: Vector2i) -> void:
	_mutex.lock()
	_picture = data
	_header = PackedInt32Array([MARK, size.x, size.y, _get_stride(size)]).to_byte_array()
	_mutex.unlock()
	_ready.post()


func _get_stride(size: Vector2i) -> int:
	return (size.x + 7) & ~7


func _get_rows(size: Vector2i) -> int:
	return size.y + (size.y + 1) / 2


func _convert(device: RenderingDevice, texture: RID, size: Vector2i, is_linear: bool) -> bool:
	if not _shader.is_valid():
		var source := RDShaderSource.new()
		source.source_compute = COMPUTE_SHADER
		_shader = device.shader_create_from_spirv(device.shader_compile_spirv_from_source(source))

		if not _shader.is_valid():
			return false

		_pipeline = device.compute_pipeline_create(_shader)
		_sampler = device.sampler_create(RDSamplerState.new())

	var stride := _get_stride(size)

	if _size != size:
		if _target.is_valid():
			device.free_rid(_target)

		_target = device.storage_buffer_create(stride * _get_rows(size))
		_size = size

	var input := RDUniform.new()
	input.uniform_type = RenderingDevice.UNIFORM_TYPE_SAMPLER_WITH_TEXTURE
	input.binding = 0
	input.add_id(_sampler)
	input.add_id(texture)
	var output := RDUniform.new()
	output.uniform_type = RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER
	output.binding = 1
	output.add_id(_target)
	var list := device.compute_list_begin()
	device.compute_list_bind_compute_pipeline(list, _pipeline)
	device.compute_list_bind_uniform_set(list, UniformSetCacheRD.get_cache(_shader, 0, [input, output]), 0)
	device.compute_list_set_push_constant(list, PackedInt32Array([size.x, size.y, stride, int(is_linear)]).to_byte_array(), 16)
	device.compute_list_dispatch(list, (stride / 4 + 7) / 8, ((size.y + 1) / 2 + 7) / 8, 1)
	device.compute_list_end()
	return true


# The compatibility renderer has no way to read without waiting, but this is a third of the data.
func _read_canvas() -> void:
	var size := root.size

	if _size == size:
		var image := RenderingServer.texture_2d_get(RenderingServer.viewport_get_texture(_viewport))

		if image != null and not image.is_empty():
			_show(image.get_data(), size)

		return

	_size = size
	var area := Vector2i(_get_stride(size) / 4, _get_rows(size))

	if not _viewport.is_valid():
		_canvas_shader = RenderingServer.shader_create()
		RenderingServer.shader_set_code(_canvas_shader, CANVAS_SHADER)
		_material = RenderingServer.material_create()
		RenderingServer.material_set_shader(_material, _canvas_shader)
		_canvas = RenderingServer.canvas_create()
		_item = RenderingServer.canvas_item_create()
		RenderingServer.canvas_item_set_parent(_item, _canvas)
		RenderingServer.canvas_item_set_material(_item, _material)
		_viewport = RenderingServer.viewport_create()
		RenderingServer.viewport_attach_canvas(_viewport, _canvas)
		RenderingServer.viewport_set_transparent_background(_viewport, true)
		RenderingServer.viewport_set_update_mode(_viewport, RenderingServer.VIEWPORT_UPDATE_ALWAYS)
		RenderingServer.viewport_set_active(_viewport, true)

	RenderingServer.material_set_param(_material, "source", root.get_texture().get_rid())
	RenderingServer.material_set_param(_material, "size", size)
	RenderingServer.canvas_item_clear(_item)
	RenderingServer.canvas_item_add_rect(_item, Rect2(Vector2.ZERO, area), Color.WHITE)
	RenderingServer.viewport_set_size(_viewport, area.x, area.y)


# On a thread of its own, which may wait for Canopy. The debugger connection is too slow for this: it sleeps for 7 ms at a time.
func _send_pictures() -> void:
	var last := PackedByteArray()

	while true:
		_ready.wait()
		_mutex.lock()
		var picture := _picture
		var header := _header
		var is_new := _is_new
		var is_closing := _is_closing
		_picture = PackedByteArray()
		_is_new = _is_new and picture.is_empty()
		_mutex.unlock()

		if is_closing:
			return

		if picture.is_empty() or (picture == last and not is_new):
			continue

		last = picture
		_stream.put_32(header.size() + picture.size())

		if _stream.put_data(header) != OK or _stream.put_data(picture) != OK:
			return


func _finalize() -> void:
	if _sender.is_started():
		_mutex.lock()
		_is_closing = true
		_mutex.unlock()
		_ready.post()
		_sender.wait_to_finish()

	var device := RenderingServer.get_rendering_device()

	for id: RID in [_target, _sampler, _pipeline, _shader]:
		if device != null and id.is_valid():
			device.free_rid(id)

	for id: RID in [_viewport, _item, _canvas, _material, _canvas_shader]:
		if id.is_valid():
			RenderingServer.free_rid(id)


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
