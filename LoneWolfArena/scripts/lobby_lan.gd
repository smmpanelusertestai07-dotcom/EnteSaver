class_name LobbyLan
extends RefCounted
## The ONLINE window's tab PLAY WITHOUT INTERNET (Tab_local, scripts/lan.gd): two phones on the same
## Wi-Fi, or one phone's hotspot that the other joins. HOST shows a pairing code and this phone's
## #TAG and waits; JOIN lists the hosts it finds with their #TAG (one of another version as UPDATE
## NEEDED, which cannot be picked), a tap on one asks for its code (CONNECT) and says which #TAG the
## host's screen shows. A good code asks the host first: "<NAME> #<TAG> WANTS TO PLAY" with ACCEPT
## and NO, while the guest waits showing its own #TAG; nobody plays without the host's OK, and the
## players compare the two tags to check that their phones are paired with each other. The match is
## LONE WOLF, the same flow and results as online, marked LOCAL. LobbyFriends makes it
## (LobbyFriends.lan) and builds the tab through build(), status_text() and fill(); the Lan's signals
## are listened to from the first time the tab opens until the lobby leaves (on_lobby_exit).
## Node names: LanHost, LanJoin, LanStop, LanCode, LanTag (the host's own #TAG), LanAsk (who asks),
## LanAccept, LanDecline, LanHost_<n> (a found host's row: JOIN, or UPDATE NEEDED and disabled),
## LanUpdate_<n> (which phone needs the update), LanCodeField, LanCheckTag, LanConnect, LanAddress.

var friends: LobbyFriends
var lobby: Lobby
var note := ""                     # what went wrong last (a wrong code, the host left)
var _picked := ""                  # JOIN: the host whose code is being typed
var _code_draft := ""
var _connected := false

## The guide behind the tab's "?": the phone settings that most often stop a hotspot match. A joining
## phone with mobile data on (or a VPN) sends its connection there, not to a hotspot without internet
## (Android prefers the network with internet); Android's microphone questions, answered in the lobby
## (MIC TEST), do not pause the match.
const GUIDE := "One phone: turn on hotspot. Other phone: join it and TURN MOBILE DATA OFF. VPN off on both. Keep the phone's microphone access on and allow the mic in SETTINGS > SOUND > VOICE CHAT > Mic test before a match. (The same Wi-Fi works too.)"
## What a JOIN that did not get through to the host adds to its note (COULD NOT CONNECT, THE OTHER
## PHONE WENT AWAY, <NAME> COULD NOT BE REACHED): the settings GUIDE names.
const RETRY_HINT := " - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"
const CONNECT_FAILED := "COULD NOT CONNECT" + RETRY_HINT


func _init(by: LobbyFriends) -> void:
	friends = by
	lobby = by.lobby


func service() -> Lan:
	var lan := Game.lan_service()
	if not _connected:
		_connected = true
		lan.hosts_changed.connect(_redraw)
		lan.code_changed.connect(_redraw)
		lan.ask_changed.connect(_on_ask_changed)
		lan.pair_failed.connect(_on_pair_failed)
		lan.invite_failed.connect(_on_invite_failed)
		lan.session_started.connect(_on_session)
		lan.session_ended.connect(_on_ended)
	return lan


## The lobby is leaving: discovery stops (a match that starts keeps its connection).
func on_lobby_exit() -> void:
	var lan := Game.lan
	if lan == null:
		friends = null
		return
	for sig in ["hosts_changed", "code_changed", "ask_changed", "pair_failed", "invite_failed", "session_started", "session_ended"]:
		for c: Dictionary in lan.get_signal_connection_list(sig):
			if (c.callable as Callable).get_object() == self:
				lan.disconnect(sig, c.callable)
	_connected = false
	if not lan.in_session:
		lan._leave_room()
	lan.stop()                      # (after the signals: a guest still asking is told, nothing redrawn here)
	friends = null                  # (LobbyFriends holds this one: no reference cycle left behind)


## Another tab or the window closed: HOST / JOIN stop.
func on_tab_closed() -> void:
	if Game.lan and not Game.lan.in_session:
		Game.lan._leave_room()
		Game.lan.stop()
	_picked = ""


## The tab's head: the guidance, HOST / JOIN (or what this phone is doing), the code.
func build(v: VBoxContainer) -> void:
	var lan := service()
	if Lan.local_address() == "" and Game.autotest == "":
		var off := UI.label("NOT ON WI-FI: turn on this phone's hotspot, or join the other phone's hotspot or the same Wi-Fi.", 18, UI.ACCENT, "bold")
		off.name = "LanAddress"
		off.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(off)
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 12)
	if lan.role == "" and not lan.getting_ready():
		var h := UI.button("HOST", 22, "primary", Vector2(260, 64))
		h.name = "LanHost"
		h.pressed.connect(func() -> void:
			note = Server.local_match_why()          # (G1: not while a paid challenge holds this phone)
			if note == "":
				note = "" if service().host() else "COULD NOT OPEN THE GAME HERE: TRY AGAIN"
			_redraw())
		row.add_child(h)
		var j := UI.button("JOIN", 22, "light", Vector2(260, 64))
		j.name = "LanJoin"
		j.pressed.connect(func() -> void:
			note = Server.local_match_why()          # (G1)
			if note == "":
				note = "" if service().seek() else "COULD NOT LOOK FOR GAMES HERE: TRY AGAIN"
			_picked = ""
			_redraw())
		row.add_child(j)
	else:
		if lan.role == "host":
			var c := UI.label("CODE  %s" % (lan.code if lan.code != "" else "----"), 40, UI.TEXT, "heavy")
			c.name = "LanCode"
			c.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			row.add_child(c)
			var tg := UI.label("YOUR TAG  #%s" % lan.my_tag(), 20, UI.TEXT_DIM, "bold")
			tg.name = "LanTag"
			row.add_child(tg)
		else:
			var t := UI.label("GAMES ON THIS NETWORK", 22, UI.TEXT, "heavy")
			t.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			row.add_child(t)
		var s := UI.button("CANCEL", 19, "dark", Vector2(170, 56))
		s.name = "LanStop"
		s.pressed.connect(func() -> void:
			on_tab_closed()
			note = ""
			_redraw())
		row.add_child(s)
	v.add_child(row)
	if lan.role == "host" and not lan.asking.is_empty():
		# A guest typed the right code: it plays only with this player's OK (NO by itself after
		# Lan.ACCEPT_WAIT_MS). Its #TAG is the one its own screen shows.
		var who: Dictionary = lan.asking.who
		var ask := HBoxContainer.new()
		ask.add_theme_constant_override("separation", 12)
		var q := UI.label("%s  #%s WANTS TO PLAY" % [String(who.name), Cloud.friend_code(String(who.id))], 22, UI.ACCENT, "heavy")
		q.name = "LanAsk"
		q.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		q.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		ask.add_child(q)
		var yes := UI.button("ACCEPT", 20, "primary", Vector2(170, 56))
		yes.name = "LanAccept"
		yes.pressed.connect(func() -> void: service().answer_guest(true))
		ask.add_child(yes)
		var no := UI.button("NO", 20, "dark", Vector2(120, 56))
		no.name = "LanDecline"
		no.pressed.connect(func() -> void: service().answer_guest(false))
		ask.add_child(no)
		v.add_child(ask)
	elif lan.role == "host":
		var tell := UI.label("Tell the other player this code. They tap JOIN, pick %s #%s and type it." % [String(Game.profile.name), lan.my_tag()],
			17, UI.TEXT_DIM, "semi")
		tell.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(tell)
	if lan.role == "join" and _picked != "" and lan.hosts.has(_picked) and not lan.hosts[_picked].get("update", false):
		var r := HBoxContainer.new()
		r.add_theme_constant_override("separation", 10)
		var le: LineEdit = friends._text_field("%s'S CODE" % String(lan.hosts[_picked].name), Lan.CODE_DIGITS, true)
		le.name = "LanCodeField"
		le.text = _code_draft
		le.text_changed.connect(func(t: String) -> void: _code_draft = t)
		r.add_child(le)
		var go := UI.button("CONNECT", 20, "primary", Vector2(190, 56))
		go.name = "LanConnect"
		var go_on := func() -> void: _connect_to(le.text)
		go.pressed.connect(go_on)
		le.text_submitted.connect(func(_t: String) -> void: go_on.call())
		r.add_child(go)
		v.add_child(r)
		var chk := UI.label("CHECK: %s'S SCREEN SHOWS #%s" % [String(lan.hosts[_picked].name), Cloud.friend_code(_picked)], 17, UI.TEXT_DIM, "semi")
		chk.name = "LanCheckTag"
		chk.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(chk)


## The status line under the tabs.
func status_text() -> String:
	return line_for(Game.lan, note)


## The status line for `lan` (null: not used yet) and the tab's `last_note` (what went wrong last).
static func line_for(lan: Lan, last_note: String) -> String:
	if lan == null:
		return last_note
	if lan.paired_with() != "":
		if lan.is_host:
			return "%s IS JOINING..." % lan.paired_with()
		if lan.waiting_accept:
			return "WAITING FOR %s TO ACCEPT...  YOUR TAG #%s" % [lan.paired_with(), lan.my_tag()]
		return "CONNECTING TO %s..." % lan.paired_with()
	if lan.role == "host" and not lan.asking.is_empty():
		return "ACCEPT OR NO? NO BY ITSELF IN %d S" % lan.ask_left_s()
	if lan.role == "host" and lan.lock_left_s() > 0:
		return ("SOMEONE TYPED A WRONG CODE %d TIMES. NEW CODE BELOW; NEW TRIES IN %d S. "
			+ "IF IT KEEPS HAPPENING, USE A PHONE'S HOTSPOT") % [Lan.MAX_TRIES, lan.lock_left_s()]
	if last_note != "":
		return last_note
	if lan.getting_ready():
		return "GETTING READY..."
	if lan.role == "host":
		if lan.other_version_looking():
			return "A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE."
		return "WAITING FOR THE OTHER PHONE..."
	if lan.role == "join":
		if lan.hosts.is_empty():
			return "LOOKING FOR GAMES..."
		if lan.hosts.values().all(func(h: Dictionary) -> bool: return h.get("update", false)):
			return "UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"
		return "TAP A GAME, THEN TYPE ITS CODE"
	var why := Server.local_match_why()      # (G1: in a paid room, or its START went: HOST / JOIN wait)
	return why if why != "" else "PLAY WITHOUT INTERNET"


## What the list shows (redrawn when it changes).
func signature() -> String:
	var lan := Game.lan
	if lan == null:
		return "none"
	var s := "%s|%s|%s|%s|%s" % [lan.role, lan.code, _picked, lan.paired_with(), lan.getting_ready()]
	for id in lan.hosts:
		s += "|%s:%s:%s" % [id, lan.hosts[id].name, lan.hosts[id].get("update", false)]
	return s


## JOIN's list: every host found, a tap picks it (its code is typed above). A host of another
## version of the game is listed too, as UPDATE NEEDED (it cannot be picked), with which phone needs it.
func fill(list: VBoxContainer) -> void:
	var lan := Game.lan
	if lan == null or lan.role != "join":
		return
	var i := 0
	for id: String in lan.hosts:
		var h: Dictionary = lan.hosts[id]
		var old: bool = h.get("update", false)
		var row := HBoxContainer.new()
		row.add_theme_constant_override("separation", 14)
		var col := VBoxContainer.new()
		col.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		col.add_child(UI.label("%s   #%s" % [String(h.name), Cloud.friend_code(id)], 22, UI.TEXT_DIM if old else UI.TEXT, "bold"))
		if old:
			var why := UI.label(update_text(h, lan.proto), 16, UI.TEXT_DIM, "semi")
			why.name = "LanUpdate_%d" % i
			why.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
			col.add_child(why)
		row.add_child(col)
		if old:
			var u := UI.button("UPDATE NEEDED", 17, "dark", Vector2(210, 56))
			u.name = "LanHost_%d" % i
			u.disabled = true
			row.add_child(u)
		else:
			var b := UI.button("PICKED" if id == _picked else "JOIN", 19, "dark" if id == _picked else "primary", Vector2(170, 56))
			b.name = "LanHost_%d" % i
			b.pressed.connect(func() -> void:
				_picked = id
				_code_draft = ""
				note = ""
				_redraw())
			row.add_child(b)
		list.add_child(row)
		i += 1


## A listed host of another version (another Lan.PROTOCOL than `mine`): which phone needs the update.
static func update_text(h: Dictionary, mine: int) -> String:
	var ver := String(h.get("v", ""))
	var shown := " (%s)" % ver if ver != "" else ""
	return ("NEWER GAME%s: UPDATE THIS PHONE" if int(h.get("proto", 0)) > mine else "OLDER GAME%s: UPDATE THAT PHONE") % shown


func _connect_to(text: String) -> void:
	var lan := service()
	if text.strip_edges().length() != Lan.CODE_DIGITS:
		note = "THE CODE HAS %d DIGITS" % Lan.CODE_DIGITS
	elif not lan.join(_picked, text):
		note = "THAT GAME IS GONE: TAP JOIN AGAIN" if not lan.hosts.has(_picked) else CONNECT_FAILED
	else:
		note = ""
	_redraw()


func _redraw() -> void:
	if friends:
		friends.redraw_local()


func _on_pair_failed(why: String) -> void:
	note = pair_failed_note(why, Game.lan.refused_by if Game.lan and Game.lan.refused_by != "" else "THE HOST")
	_code_draft = ""
	_redraw()


## The note for a JOIN the host refused (`why`: Lan.pair_failed's) or whose connection went ("gone",
## anything else: RETRY_HINT).
static func pair_failed_note(why: String, host_name: String) -> String:
	return {"code": "WRONG CODE: ASK FOR IT AGAIN", "busy": "THAT GAME IS BUSY", "declined": "%s SAID NO" % host_name,
		"slow": "%s DID NOT ACCEPT IN TIME: TRY AGAIN" % host_name}.get(why, "THE OTHER PHONE WENT AWAY" + RETRY_HINT)


## HOST: a guest asks to play (the ACCEPT prompt is drawn) or that ask is over: why, when it was
## not this player's tap.
func _on_ask_changed() -> void:
	var lan := Game.lan
	if lan and lan.asking.is_empty():
		var who := String(lan.last_ask.get("name", "PLAYER"))
		match String(lan.last_ask.get("why", "")):
			"slow":
				note = "NO ANSWER IN TIME: %s CAN ASK AGAIN" % who
			"gone":
				note = "%s STOPPED ASKING" % who
	else:
		note = ""
	_redraw()


func _on_invite_failed(who: String) -> void:
	note = unreachable_note(who)
	_redraw()


## The note for a JOIN whose connection to `who` never got going (Cloud.JOIN_TIMEOUT_MS).
static func unreachable_note(who: String) -> String:
	return "%s COULD NOT BE REACHED%s" % [who, RETRY_HINT]


## Both phones are paired: the match loads as an online one does (LobbyFriends._on_net_session).
## Never while a paid challenge holds this phone (G1, ServerApi.local_match_why).
func _on_session(_host: bool) -> void:
	var lan := Game.lan
	if lobby.start_btn.disabled:
		lan.end_session("left")         # a match against the bot is loading already: tell the other phone
		return
	var why := Server.local_match_why()
	if why != "":
		lan.end_session("left")
		note = why
		_redraw()
		return
	Game.team_match = {}                # PLAY WITHOUT INTERNET is the 1 vs 1 (no team matches over LAN yet)
	lan.stop()
	Game.online = true
	Game.session = lan
	Game.room_rules = {}
	lobby.dialogs.close_modal()
	lobby.start_btn.disabled = true
	UI.set_caption(lobby.start_btn, "LOADING")
	Loading.start_match(lobby)


func _on_ended(reason: String) -> void:
	note = "THE OTHER PLAYER LEFT" if reason == "left" else "CONNECTION LOST"
	if not (Game.online and lobby.start_btn.disabled):
		Game.online = false
	_redraw()
