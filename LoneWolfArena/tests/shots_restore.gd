extends Node
## RESTORE AFTER A REINSTALL screenshot tour, with checks:
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_restore.gd
## The restore is off on a desktop (DeviceRestore.phone_id), so the tour gives the game's Cloud a
## DeviceRestore on a made-up phone id whose calls go to a fake server (a ServerApi with its own
## transport, never the network) holding the copy of an account's progress made here. Then, as a
## player sees it: the guest login's note (the progress comes back after a reinstall); PLAY AS GUEST
## on a phone with no key finds the copy, and WELCOME BACK shows its name, look and level on the card
## with the new player ID; the lobby after it (no second WELCOME BACK); the lobby's own quiet WELCOME
## BACK toast (progress that came back after the login was gone); Settings, ACCOUNT; DELETE MY DATA
## when the game's server cannot be reached (it is asked again later). Returns the number of failed
## checks.

const ID := "5e2c7a19d04b83f6"
const STATE := "user://shots_restore_state.json"
const OWED := "user://shots_restore_forget.owed"

var _fails := 0
var _at: Node
var _rows := {}                # the fake server's copies: dev -> blob
var _down := false             # the fake server cannot be reached


func run(at: Node) -> int:
	_at = at
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	await _wait_scene("Lobby", 30.0)
	var cloud := Game.cloud_service()
	var api := ServerApi.new()
	api.transport = _transport
	# The account this phone had before the reinstall, and the copy of its progress on the server.
	var old_id := Crypto.new().generate_random_bytes(16).hex_encode()
	var before: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	before.merge({"name": "NIGHTFANG", "xp": 5300, "matches": 40, "wins": 22, "kills": 95, "banner": "gold_rush"}, true)
	var keys := DeviceRestore.derive(ID, 1000)
	_rows[String(keys.dev)] = DeviceRestore.seal(DeviceRestore.fields_of(before, old_id, "before", DeviceRestore._now_ms()), keys)
	# The reinstall: no key, a new profile, the restore on.
	cloud.forget_me()
	for f: String in [Cloud._key_path(), STATE, OWED]:
		if FileAccess.file_exists(f):
			DirAccess.remove_absolute(f)
	var restore := DeviceRestore.new(ID, api)
	restore.rounds = 1000
	restore.state_path = STATE
	restore.owed_path = OWED
	cloud.restore = restore
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	get_tree().change_scene_to_file("res://scenes/login.tscn")
	var login := await _wait_scene("Login", 15.0)
	if login == null:
		return _fails
	await _settle(0.8)
	await _at.shot("r01_guest_note")
	_check(_texts(login).contains(Login.GUEST_NOTE_BACK), "the guest login says the progress comes back after a reinstall")
	(login.find_child("GuestButton", true, false) as Button).pressed.emit()
	var hi: Label = null
	var t := 0.0
	while hi == null and t < 20.0:
		await _at.wait(0.1)
		t += 0.1
		hi = login.find_child("Welcome", true, false) as Label
	_check(hi != null and hi.text == "WELCOME BACK", "PLAY AS GUEST finds this phone's copy: WELCOME BACK (%.1fs)" % t)
	await _settle(0.7)
	await _at.shot("r02_welcome_back")
	_check(cloud.my_id != "" and cloud.my_id != old_id and String(Game.profile.name) == "NIGHTFANG" and _texts(login).contains("NIGHTFANG")
		and _texts(login).contains(Cloud.friend_code(cloud.my_id)) and not _texts(login).contains(Cloud.friend_code(old_id))
		and _texts(login).contains("LV 11") and _texts(login).contains("YOUR PROGRESS WAS RESTORED"),
		"the card shows the progress that came back (its name and level) with the new player ID")
	var lobby := await _wait_scene("Lobby", 15.0) as Lobby
	await _settle(1.0)
	await _at.shot("r03_lobby")
	_check(lobby != null and lobby.find_child("LobbyToast", true, false) == null and not restore.notice,
		"the lobby after it does not say WELCOME BACK again")
	# Progress that came back after the login was gone: the lobby says it, once and quietly.
	restore.notice = true
	Game.goto_lobby()
	await _at.wait(0.3)
	lobby = await _wait_scene("Lobby", 15.0) as Lobby
	await _settle(0.6)
	await _at.shot("r04_lobby_toast")
	var toast := lobby.find_child("LobbyToast", true, false) if lobby else null
	_check(toast != null and _texts(toast).contains("WELCOME BACK") and _texts(toast).contains("YOUR PROGRESS WAS RESTORED")
		and not restore.notice, "the lobby's WELCOME BACK toast, once")
	if lobby == null:
		return _fails
	lobby._open_settings()
	await _settle(0.3)
	var panel := lobby._find_settings()
	panel._show_tab(5)
	await _settle(0.5)
	await _at.shot("r05_account")
	_check(_texts(panel).contains("a reinstall on it brings your progress back, under a new ID"), "ACCOUNT says the progress comes back after a reinstall")
	# DELETE MY DATA with the game's server out of reach: the copy's deletion is owed.
	_down = true
	(panel.find_child("DeleteData", true, false) as Button).pressed.emit()
	await _settle(0.3)
	await _at.shot("r06_delete_ask")
	_check(_texts(panel).contains("the copy that would bring your progress back after a reinstall"), "DELETE MY DATA's question names the server's copy")
	(panel.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	await _settle(0.3)
	(panel.find_child("Confirm", true, false).find_child("ConfirmOk", true, false) as Button).pressed.emit()
	var ok: Button = null
	t = 0.0
	while t < 20.0 and (ok == null or not ok.visible):
		await _at.wait(0.2)
		t += 0.2
		ok = panel.find_child("EraseOk", true, false) as Button
	await _settle(0.3)
	await _at.shot("r07_deleted")
	var said := (panel.find_child("EraseText", true, false) as Label).text
	_check(ok != null and ok.visible and said.contains("the game asks again the next time it is online") and FileAccess.file_exists(OWED),
		"DELETE MY DATA says the server is asked again later, and keeps the signed forgets")
	Game.profile = saved_profile
	api.free()
	return _fails


func _transport(req: Dictionary, done: Callable) -> void:
	if _down:
		done.call(0, "")
		return
	var json := JSON.new()
	var body: Dictionary = json.data if json.parse(String(req.body)) == OK and json.data is Dictionary else {}
	if String(req.path) == DeviceRestore.FIND_PATH and _rows.has(String(body.get("dev", ""))):
		done.call(200, JSON.stringify({"ok": true, "blob": _rows[String(body.dev)]}))
	elif String(req.path) == DeviceRestore.FIND_PATH:
		done.call(404, JSON.stringify({"ok": false, "err": "none"}))
	else:
		done.call(200, JSON.stringify({"ok": true}))


func _texts(root: Node) -> String:
	var out := PackedStringArray()
	for l in root.find_children("*", "Label", true, false):
		out.append((l as Label).text)
	return "|".join(out)


func _settle(sec: float) -> void:
	var t := 0.0
	var frames := 0
	while t < sec or frames < 3:
		await get_tree().process_frame
		t += get_process_delta_time()
		frames += 1


func _wait_scene(scene_name: String, timeout: float) -> Node:
	var t := 0.0
	while t < timeout:
		var s := get_tree().current_scene
		if s and s.name == scene_name:
			return s
		await _at.wait(0.1)
		t += 0.1
	_check(false, "scene %s within %.0fs" % [scene_name, timeout])
	return null


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
	_at.log_line(("ok   " if ok else "FAIL ") + what)
