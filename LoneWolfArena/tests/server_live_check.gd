extends Node
## End to end against a LOCAL copy of the game's server (server/README.txt, RUN LOCALLY): real HTTP,
## a real key, real signatures. Never against the live server (each run makes two new accounts).
## Run: LW_SERVER_URL=http://127.0.0.1:8787 godot --headless --path . -- \
##        --autotest=script:res://tests/server_live_check.gd
## hello (the id is the hash of the PEM sent), /v1/me, the lobby poll, /t/open (and ?code=),
## /t/create, GET /t/<tid>, INVITE ALL, /cancel (twice), /recover (own code, unknown code, a real
## move to a second key: one welcome bonus per player, the second key's goes back) and the old key's
## 403 "closed". A local server is in test mode: an account starts with 200 coins and the welcome
## bonus of 10 (the default signup_bonus).

var api: ServerApi
var cloud: Cloud
var fails := 0


var _at: Node


func run(at: Node) -> int:
	_at = at
	# (no LW_SERVER_URL: the dead local server, ServerApi.DEAD_BASE_URL, which nothing answers)
	if not ServerApi.base_url().begins_with("http://127.0.0.1") or ServerApi.base_url() == ServerApi.DEAD_BASE_URL:
		print("SERVER LIVE CHECK: skipped (LW_SERVER_URL names no local server)")
		return 0
	cloud = Cloud.new()
	cloud._use_key(Crypto.new().generate_rsa(2048))
	api = ServerApi.new()
	api.identity = cloud
	api.recovery_path = "user://e2e_recovery.json"
	add_child(api)
	print("E2E base ", ServerApi.base_url(), " id ", cloud.my_id, " pem bytes ", cloud.public_key_pem().length())
	await _run()
	api.queue_free()
	return fails


func ok(cond: bool, what: String) -> void:
	print(("PASS " if cond else "FAIL ") + what)
	if not cond:
		fails += 1


func call_api(method: String, path: String, body: Variant) -> Array:
	var out := []
	api.request(method, path, body, func(o: bool, d: Dictionary, e: String) -> void: out.append([o, d, e]))
	while out.is_empty():
		await _at.get_tree().process_frame
	return out[0]


func _run() -> void:
	var r: Array = await call_api("POST", ServerApi.HELLO_PATH, ServerApi.hello_body(cloud))
	ok(r[0] and String(r[1].get("id", "")) == cloud.my_id and bool(r[1].get("fresh", false)), "hello: account made, id = sha256(pem)[:32] (%s)" % str(r))
	var code := String(r[1].get("recovery", ""))
	ok(ServerApi.clean_code(code) == code and code != "", "hello: recovery code in the game's form " + code)
	r = await call_api("GET", "/v1/me", null)
	ok(r[0] and int(r[1].get("coins", -1)) == 210, "/v1/me: signed GET, coins 210: 200 and the welcome bonus 10 (%s)" % str(r[1].get("coins")))
	api.fetch_me()
	r = await call_api("GET", "/v1/lobby?since=0", null)
	ok(r[0], "/v1/lobby?since=0 (query in the signed path)")
	r = await call_api("GET", "/v1/t/open", null)
	ok(r[0] and r[1].get("list") is Array, "/v1/t/open")
	var room_code := "%06d" % (randi() % 1000000)
	var done := []
	api.create_challenge({"code": room_code, "name": "E2E ROOM", "size": 1, "fee": 20, "rules": "", "public": true, "pw": false},
		func(o: bool, d: Dictionary, e: String) -> void: done.append([o, d, e]))
	while done.is_empty():
		await _at.get_tree().process_frame
	cloud.room_tid = String(api.paid.get("tid", ""))     # (this phone's room carries it: the challenge stays)
	ok(done[0][0] and api.coins == 190 and String(api.paid.get("role", "")) == "host", "/v1/t/create fee 20: coins 190 (%s)" % str(done[0]))
	var got := []
	api.fetch_code(room_code, func(o: bool, list: Array) -> void: got.append([o, list]))
	while got.is_empty():
		await _at.get_tree().process_frame
	ok(got[0][0] and (got[0][1] as Array).size() == 1 and int(got[0][1][0].fee) == 20, "/v1/t/open?code=: the room's challenge")
	r = await call_api("GET", "/v1/t/%s" % String(api.paid.tid), null)
	ok(r[0] and String((r[1].get("t", {}) as Dictionary).get("state", "")) == "open", "GET /v1/t/<tid>: open")
	var ivd := []
	api.invite_all(func(o: bool, _d: Dictionary, e: String) -> void: ivd.append([o, e]))
	while ivd.is_empty():
		await _at.get_tree().process_frame
	ok(ivd[0][0], "invite all: ok")
	var tid := String(api.paid.tid)
	var dropped := []
	cloud.room_tid = ""
	api.drop_paid(func() -> void: dropped.append(true))
	while dropped.is_empty():
		await _at.get_tree().process_frame
	ok(api.coins == 210, "/cancel: the fee back (coins %d)" % api.coins)
	r = await call_api("POST", "/v1/t/%s/cancel" % tid, {})
	ok(r[0], "a repeated cancel answers ok")
	r = await call_api("POST", "/v1/recover", {"code": code})
	ok(not r[0] and String(r[2]) == "self" and ServerApi.err_text(r[2]) == "THIS IS YOUR OWN CODE", "recover own code: self (%s)" % str(r[2]))
	r = await call_api("POST", "/v1/recover", {"code": "ABCD-EFGH-JKLM"})
	ok(not r[0] and String(r[2]) == "code", "recover unknown code: code (%s)" % str(r[2]))
	r = await call_api("POST", "/v1/buy", {"pack": "p100"})
	print("INFO /v1/buy on the local server (no payment key): ", r[2])
	# a second key: a recovery moves the coins; the first account is then closed
	var c2 := Cloud.new()
	c2._use_key(Crypto.new().generate_rsa(2048))
	api.identity = c2
	r = await call_api("POST", ServerApi.HELLO_PATH, ServerApi.hello_body(c2))
	ok(r[0], "second account hello")
	var rec := []
	api.recover(code, func(o: bool, d: Dictionary, e: String) -> void: rec.append([o, d, e]))
	while rec.is_empty():
		await _at.get_tree().process_frame
	ok(rec[0][0] and int(rec[0][1].get("coins", 0)) == 410 and ServerApi.bonus_back_of(rec[0][1]) == 10 and api.bonus_due.is_empty(),
		"RESTORE COINS: 210 + 210 - 10 (one welcome bonus per player: the new account's went back) (%s)" % str(rec[0]))
	r = await call_api("GET", "/v1/tx", null)
	var back: Dictionary = (r[1].get("rows", [{}]) as Array)[0] if r[0] and not (r[1].get("rows", []) as Array).is_empty() else {}
	ok(String(back.get("kind", "")) == "bonus" and int(back.get("d", 0)) == -10 and String(back.get("reason", "")) == "Welcome bonus taken back (one per player)",
		"/v1/tx: the take-back row, newest, with its reason (%s)" % str(back))
	api.identity = cloud
	r = await call_api("GET", "/v1/me", null)
	ok(not r[0] and String(r[2]) == "closed" and api.closed, "the old phone: 403 closed, no more calls")
	c2.free()
	print("E2E DONE fails=%d" % fails)
	cloud.free()
