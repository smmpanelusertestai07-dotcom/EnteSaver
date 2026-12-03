extends Node
## A full custom room, a KICK and a freed place, end to end with THREE copies (Cloud through
## tests/mqtt_mock.gd, started by tools/qa/run_checks.sh, step room_full; LW_NET_ROLE host | guest |
## third). The host opens SOLO room 717171 (private, no password). The guest joins it by its ID and
## is in. The third asks while the room is full: ROOM IS FULL, and the room still holds the host and
## the guest. The host KICKs the guest: the guest is out with its notice and is not let in again
## when it asks once more; the third, asking again, takes the freed place. Prints
## "ROOM FULL CHECK DONE bad=N" and returns the number of failures.

const CODE := "717171"

var bad := 0
var at: Node


func run(autotest: Node) -> int:
	at = autotest
	var role := OS.get_environment("LW_NET_ROLE")
	var cloud := Game.cloud_service()
	cloud.start_lobby()
	if not await _until(func() -> bool: return cloud.status == "online", 30.0):
		return _done("never online")
	match role:
		"host":
			await _host(cloud)
		"guest":
			await _guest(cloud)
		_:
			await _third(cloud)
	return _done("")


func _host(cloud: Cloud) -> void:
	cloud.open_room("", {"name": "FULL CHECK"}, CODE, 1, false)
	if cloud.room_code != CODE:
		_fail("the room did not open with ID %s (%s)" % [CODE, cloud.room_code])
		return
	if not await _until(func() -> bool: return (cloud.group.get("members", []) as Array).size() == 2, 40.0):
		_fail("the guest never came into the room")
		return
	var guest := ""
	for m: Dictionary in cloud.group.members:
		if String(m.id) != cloud.my_id:
			guest = String(m.id)
	at.log_line("host: the guest is in (%s)" % Cloud.friend_code(guest))
	# the third asks meanwhile (it starts asking 15 s after it is online): the room stays the two of us
	var t := 0.0
	while t < 25.0:
		await at.wait(0.5)
		t += 0.5
		if (cloud.group.members as Array).size() != 2 or not cloud._group_has(guest):
			_fail("the full room let someone else in, or lost its guest: %s" % str(cloud.group.members))
			return
	cloud.kick_from_group(guest)
	at.log_line("host: KICK the guest")
	if cloud._group_has(guest):
		_fail("the kicked guest is still in the room")
	if not await _until(func() -> bool: return (cloud.group.members as Array).size() == 2, 40.0):
		_fail("nobody took the freed place")
		return
	for m: Dictionary in cloud.group.members:
		if String(m.id) == guest:
			_fail("the kicked guest came back into the room")
	at.log_line("host: the freed place is taken by another player")
	# the kicked guest keeps asking for a while: never let in
	t = 0.0
	while t < 20.0:
		await at.wait(0.5)
		t += 0.5
		if cloud._group_has(guest):
			_fail("the kicked guest was let in again")
			break
	cloud.close_room()


func _guest(cloud: Cloud) -> void:
	await at.wait(3.0)               # (the host's room is open by then)
	cloud.join_room(CODE, "")
	if not await _until(func() -> bool: return cloud.join_state == "in" and cloud.in_room() and not bool(cloud._grp.get("joining", true)), 30.0):
		_fail("the guest never got into room %s (%s)" % [CODE, cloud.join_state])
		return
	at.log_line("guest: in room %s" % CODE)
	if not await _until(func() -> bool: return not cloud.in_room(), 70.0):
		_fail("the guest was never put out of the room")
		return
	# (the lobby shows the room's notice at once and clears it: read it there)
	var lobby := get_tree().current_scene as Lobby
	var shown := lobby.dialogs.modal.find_child("NoticeText", true, false) as Label if lobby and lobby.dialogs.modal else null
	var notice := cloud.room_notice if cloud.room_notice != "" else (shown.text if shown else "")
	if not notice.contains("REMOVED"):
		_fail("the kicked guest's notice does not say so (%s)" % notice)
	at.log_line("guest: out (%s)" % notice)
	await at.wait(2.0)
	cloud.join_room(CODE, "")
	var t := 0.0
	while t < 16.0:
		await at.wait(0.5)
		t += 0.5
		if cloud.in_room() or cloud.join_state == "in":
			_fail("the kicked guest got into the room again")
			break
	at.log_line("guest: asking again, not let in (%s)" % cloud.join_state)
	cloud.leave_join()


func _third(cloud: Cloud) -> void:
	await at.wait(15.0)              # (the guest is in by then: the room is full)
	cloud.join_room(CODE, "")
	if not await _until(func() -> bool: return cloud.join_state == "full", 20.0):
		_fail("the full room did not say ROOM IS FULL (%s)" % cloud.join_state)
	else:
		at.log_line("third: ROOM IS FULL")
	if cloud.in_room():
		_fail("the third got into the full room")
	cloud.leave_join()
	# asking again until the freed place is its (the host KICKs the guest about 25 s after it came in)
	var t := 0.0
	while t < 70.0 and not (cloud.join_state == "in" and cloud.in_room()):
		cloud.join_room(CODE, "")
		var u := 0.0
		while u < 6.0 and cloud.join_state == "asking":
			await at.wait(0.25)
			u += 0.25
		if cloud.join_state == "in":
			await _until(func() -> bool: return cloud.in_room() and not bool(cloud._grp.get("joining", true)), 10.0)
			break
		cloud.leave_join()
		await at.wait(1.0)
		t += u + 1.0
	if not (cloud.join_state == "in" and cloud.in_room()):
		_fail("the third never took the freed place (%s)" % cloud.join_state)
		return
	at.log_line("third: in the freed place")
	await _until(func() -> bool: return not cloud.in_room(), 40.0)     # (until the host closes the room)


func _until(cond: Callable, seconds: float) -> bool:
	var t := 0.0
	while not cond.call() and t < seconds:
		await at.wait(0.25)
		t += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL " + what)


func _done(error: String) -> int:
	if error != "":
		_fail(error)
	at.log_line("ROOM FULL CHECK DONE bad=%d" % bad)
	return bad
