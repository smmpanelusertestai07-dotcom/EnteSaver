extends SceneTree
## Godot-made golden of how Godot 4.7.2's mixer plays the game's sounds, for the Unity port's Audio (data lane,
## Scripts/Game/Audio/Audio.cs, Core's IAudio; autoload/audio.gd at the pin): what an AudioStreamPlayer (audio.gd
## play(), play_music(), play_ambience()) and an AudioStreamPlayer3D set up as play_at() sets it (unit_size 8.0,
## its max_distance, everything else at Godot's defaults, the project's 3D panning strength at its default) put
## out in each channel. A constant (DC) mono stream plays on a bus of its own (BUS); an AudioEffectCapture there hears
## the mix; each value is the mean of what it heard over the stream's own level. The listener is a Camera3D at
## the origin looking down -Z (Godot's current camera: play_at's sounds are heard from it).
##   gain: [volume_db, distance, where, left, right]: the 3D player at (0, 0, -distance) ("ahead") or
##         (distance, 0, 0) ("right"), max_distance 90 (play_at's default).
##   pan:  [x, y, z, left, right]: the 3D player 20 m away in direction (x, y, z), unit_size 20 and no
##         max_distance (a gain of 1 / (1 + CMP_EPSILON)).
##   plain: [left, right] of the same stream on an AudioStreamPlayer at 0 dB.
## Needs no game file (it makes its own stream), so it runs on any project folder; with --headless Godot mixes
## on its Dummy audio driver in real time (about a minute).
##
## Run it with Godot 4.7.2 on the data lane's worktree, with the lane's own user folder (<scratch> is the
## lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_audio.gd -- <empty output folder>
## Then compare <output folder>/audio.json with this folder's and copy it over when Godot's version changes. It
## writes only audio.json in the output folder. Exit code 0: written; 1: a capture failed; 2: wrong arguments.

## The stream's 16-bit sample, both bytes 0x20 (PackedByteArray.fill makes it). Godot plays a 16-bit sample s as
## s / 32767.0: that is the stream's own level.
const LEVEL := 0x2020
const RATE := 44100
## Longer than the whole run, and not looped: a WAV's loop point dips Godot's output for a frame (1.3e-4 of a
## quarter second heard), which a capture must not hear.
const STREAM_S := 120
const SETTLE_S := 0.3          # after a change: Godot moves a 3D player's volume at its next physics frame
const LISTEN_S := 0.25
## A good capture heard one value: its frames' spread, over the stream's level, is at most this (a change heard
## half-way is far more); one that heard more is heard again, up to TRIES times in all.
const SPREAD := 0.0001
const TRIES := 4
## Its own bus, sent to Master: the game's autoloads (game.gd makes "SFX" at the player's volume) never touch it.
const BUS := "AudioGolden"

var cap: AudioEffectCapture
var out_dir := ""
var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not DirAccess.dir_exists_absolute(args[0]):
		printerr("make_audio.gd: give one argument, an existing output folder")
		quit(2)
		return
	out_dir = args[0]
	_run.call_deferred()


func _dc() -> AudioStreamWAV:
	var w := AudioStreamWAV.new()
	w.format = AudioStreamWAV.FORMAT_16_BITS
	w.mix_rate = RATE
	w.stereo = false
	var data := PackedByteArray()
	data.resize(RATE * STREAM_S * 2)
	data.fill(LEVEL & 0xFF)
	w.data = data
	return w


## The mean of each channel over the stream's level once the mix has settled: [left, right]. Summed in 64-bit
## floats (a Vector2 sum rounds each step to 32 bits: up to 1e-4 off over a capture).
func _listen(what: String) -> PackedFloat64Array:
	var level := float(LEVEL) / 32767.0
	for attempt in TRIES:
		await create_timer(SETTLE_S).timeout
		cap.clear_buffer()
		await create_timer(LISTEN_S).timeout
		var got := cap.get_buffer(cap.get_frames_available())
		if got.size() < 1000:
			printerr("make_audio.gd: %s: the capture heard %d frames" % [what, got.size()])
			continue
		var sum_l := 0.0
		var sum_r := 0.0
		var lo_l := INF
		var hi_l := -INF
		var lo_r := INF
		var hi_r := -INF
		for f in got:
			sum_l += f.x
			sum_r += f.y
			lo_l = minf(lo_l, f.x)
			hi_l = maxf(hi_l, f.x)
			lo_r = minf(lo_r, f.y)
			hi_r = maxf(hi_r, f.y)
		if maxf(hi_l - lo_l, hi_r - lo_r) / level <= SPREAD:
			return PackedFloat64Array([sum_l / got.size() / level, sum_r / got.size() / level])
		printerr("make_audio.gd: %s: the capture heard a change (%f to %f, %f to %f): again" % [what, lo_l, hi_l, lo_r, hi_r])
	fails += 1
	printerr("make_audio.gd: %s: no steady capture in %d tries" % [what, TRIES])
	return PackedFloat64Array([0.0, 0.0])


func _r(x: float) -> float:
	return snappedf(x, 0.000001)


func _run() -> void:
	AudioServer.add_bus()
	var idx := AudioServer.bus_count - 1
	AudioServer.set_bus_name(idx, BUS)
	AudioServer.set_bus_send(idx, "Master")
	cap = AudioEffectCapture.new()
	AudioServer.add_bus_effect(idx, cap)
	var world := Node3D.new()
	root.add_child(world)
	var cam := Camera3D.new()
	world.add_child(cam)
	cam.current = true
	var stream := _dc()

	var flat := AudioStreamPlayer.new()
	flat.stream = stream
	flat.bus = BUS
	world.add_child(flat)
	flat.play()
	var plain := await _listen("plain")
	flat.stop()
	flat.queue_free()

	var gain := []
	for vol in [0.0, 2.0, -9.0]:
		for d in [0.5, 2.0, 4.0, 8.0, 16.0, 30.0, 45.0, 60.0, 89.0, 95.0]:
			var p := AudioStreamPlayer3D.new()
			p.stream = stream
			p.bus = BUS
			p.volume_db = vol
			p.max_distance = 90.0
			p.unit_size = 8.0
			world.add_child(p)
			p.position = Vector3(0, 0, -d)
			p.play()
			var m := await _listen("gain %s dB %s m ahead" % [vol, d])
			gain.append([vol, d, "ahead", _r(m[0]), _r(m[1])])
			p.position = Vector3(d, 0, 0)
			m = await _listen("gain %s dB %s m right" % [vol, d])
			gain.append([vol, d, "right", _r(m[0]), _r(m[1])])
			p.queue_free()

	var pan := []
	var p3 := AudioStreamPlayer3D.new()
	p3.stream = stream
	p3.bus = BUS
	p3.max_distance = 0.0
	p3.unit_size = 20.0
	world.add_child(p3)
	p3.play()
	var dirs := []
	for a in range(0, 181, 15):
		dirs.append(Vector3(sin(deg_to_rad(a)), 0, -cos(deg_to_rad(a))))
	dirs.append_array([Vector3(0, 1, 0), Vector3(0, -1, 0), Vector3(0, 1, -1).normalized(),
		Vector3(1, 1, 0).normalized(), Vector3(-1, 0, 0), Vector3(-0.5, 0, 0.866025)])
	for dir: Vector3 in dirs:
		p3.position = dir * 20.0
		var m := await _listen("pan %s" % dir)
		pan.append([_r(dir.x), _r(dir.y), _r(dir.z), _r(m[0]), _r(m[1])])
	p3.stop()

	var out := {
		"about": "Godot 4.7.2's mixer output for the game's sounds (made by make_audio.gd: its header says what each entry is).",
		"godot": Engine.get_version_info().string,
		"mix_rate": AudioServer.get_mix_rate(),
		"panning_strength_3d": ProjectSettings.get_setting("audio/general/3d_panning_strength"),
		"plain": [_r(plain[0]), _r(plain[1])],
		"gain": gain,
		"pan": pan,
	}
	if fails > 0:
		quit(1)
		return
	var f := FileAccess.open(out_dir.path_join("audio.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(out, "  ", false) + "\n")
	f.close()
	print("make_audio.gd: wrote audio.json (%d gain rows, %d pan rows)" % [gain.size(), pan.size()])
	quit(0)
