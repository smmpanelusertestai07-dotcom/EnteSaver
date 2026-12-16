extends RefCounted
## Local runs never contact the live servers (run from tests/run_tests.gd). A run that is not an
## exported build (the editor, a single test, a screenshot tour: no OS feature "template") whose
## environment names no address gets dead local ones, so nothing leaves the machine by accident; an
## address the environment names wins (the checks' mock relay, a local server, or the live one on
## purpose); an exported build (every APK) keeps the live ones whatever the environment says (the
## seams ServerApi.base_url_for, Cloud.relay_url_for, NetDirect.mode_for):
## - the game's server: ServerApi.DEAD_BASE_URL with no LW_SERVER_URL, and a call made then goes there;
## - the relay: Cloud.DEAD_RELAY_URL with no LW_MQTT_URL (tried at once, as a check's relay is);
## - the direct path: off with no LW_DIRECT (no socket, no STUN server asked), even with DIRECT
##   CONNECTION on in a run that is not an automated one; "local" and "on" as LW_DIRECT says;
## - every network address written in the game's scripts is one of the four above, and only the known
##   scripts open a connection or send a packet: a new one fails here until it follows the same rule.
## Each case puts the environment back as it was.

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._server()
	me._relay()
	me._direct()
	me._addresses()
	me._network_scripts()


func _check(cond: bool, what: String) -> void:
	t._check(cond, "local runs: " + what)


## Sets the environment variable `name` to `value` ("": unset); returns what _restore puts back.
static func _set_env(name: String, value: String) -> Array:
	var keep := [name, OS.has_environment(name), OS.get_environment(name)]
	if value == "":
		OS.unset_environment(name)
	else:
		OS.set_environment(name, value)
	return keep


static func _restore(keep: Array) -> void:
	if bool(keep[1]):
		OS.set_environment(String(keep[0]), String(keep[2]))
	else:
		OS.unset_environment(String(keep[0]))


func _server() -> void:
	var keep := _set_env("LW_SERVER_URL", "")
	_check(not OS.has_feature("template") and ServerApi.base_url() == ServerApi.DEAD_BASE_URL and ServerApi.base_path() == "",
		"no LW_SERVER_URL: the game's server is the dead local one (%s)" % ServerApi.base_url())
	var sent: Array = []
	var said: Array = []
	var api := ServerApi.new()
	api.transport = func(req: Dictionary, done: Callable) -> void:
		sent.append(req)
		done.call(0, "")                 # (nothing listens there)
	api.request("GET", ServerApi.STATUS_PATH, null, func(ok: bool, _d: Dictionary, err: String) -> void: said.append([ok, err]))
	_check(sent.size() == 1 and String(sent[0].url) == ServerApi.DEAD_BASE_URL + ServerApi.STATUS_PATH and said == [[false, "net"]],
		"... a call made then goes there and is answered as no answer (%s)" % str(sent.map(func(r: Dictionary) -> String: return String(r.url))))
	api.free()
	_restore(keep)
	keep = _set_env("LW_SERVER_URL", "http://127.0.0.1:47850/")
	_check(ServerApi.base_url() == "http://127.0.0.1:47850", "LW_SERVER_URL wins, without its trailing / (%s)" % ServerApi.base_url())
	_restore(keep)
	_check(ServerApi.base_url_for(false, "") == ServerApi.DEAD_BASE_URL
		and ServerApi.base_url_for(false, "http://127.0.0.1:8787/") == "http://127.0.0.1:8787"
		and ServerApi.base_url_for(false, "https://x.test/api") == "https://x.test/api",
		"base_url_for a run that is not an exported build: the address named, else the dead local one")
	_check(ServerApi.base_url_for(true, "") == ServerApi.BASE_URL and ServerApi.base_url_for(true, "http://127.0.0.1:8787") == ServerApi.BASE_URL
		and ServerApi.BASE_URL.begins_with("https://") and not ServerApi.BASE_URL.contains("127.0.0.1"),
		"base_url_for an exported build: the live server (BASE_URL), whatever the environment says")
	_check(ServerApi.DEAD_BASE_URL.begins_with("http://127.0.0.1:"), "the dead server is on this machine (%s)" % ServerApi.DEAD_BASE_URL)


func _relay() -> void:
	var keep := _set_env("LW_MQTT_URL", "")
	_check(Cloud.relay_url() == Cloud.DEAD_RELAY_URL, "no LW_MQTT_URL: the relay is the dead local one (%s)" % Cloud.relay_url())
	_check(Cloud.login_ready(false, 0, Cloud.relay_url() != Cloud.RELAY_URL),
		"... which the lobby tries at once (no wait for a hello the dead server never answers): its link fails at once")
	_restore(keep)
	keep = _set_env("LW_MQTT_URL", "ws://127.0.0.1:47851/mqtt")
	_check(Cloud.relay_url() == "ws://127.0.0.1:47851/mqtt", "LW_MQTT_URL wins (%s)" % Cloud.relay_url())
	_restore(keep)
	_check(Cloud.relay_url_for(false, "") == Cloud.DEAD_RELAY_URL and Cloud.relay_url_for(false, "ws://127.0.0.1:8788/mqtt") == "ws://127.0.0.1:8788/mqtt",
		"relay_url_for a run that is not an exported build: the relay named, else the dead local one")
	_check(Cloud.relay_url_for(true, "") == Cloud.RELAY_URL and Cloud.relay_url_for(true, "ws://127.0.0.1:8788/mqtt") == Cloud.RELAY_URL
		and Cloud.RELAY_URL.begins_with("wss://"), "relay_url_for an exported build: the live relay (RELAY_URL), whatever the environment says")
	_check(Cloud.DEAD_RELAY_URL.begins_with("ws://127.0.0.1:"), "the dead relay is on this machine (%s)" % Cloud.DEAD_RELAY_URL)


func _direct() -> void:
	var keep := _set_env("LW_DIRECT", "")
	var auto := Game.autotest
	var setting: Variant = Game.settings.get("direct_connect", true)
	Game.autotest = ""                       # (a run by hand, not an automated one: no --autotest)
	Game.settings.direct_connect = true
	_check(NetDirect.mode() == "off", "no LW_DIRECT: no direct path (no STUN server asked), even with DIRECT CONNECTION on")
	OS.set_environment("LW_DIRECT", "local")
	_check(NetDirect.mode() == "local", "LW_DIRECT=local: loopback only")
	OS.set_environment("LW_DIRECT", "on")
	var on := NetDirect.mode()
	Game.settings.direct_connect = false
	_check(on == "on" and NetDirect.mode() == "off", "LW_DIRECT=on: the player's DIRECT CONNECTION setting")
	OS.set_environment("LW_DIRECT", "off")
	Game.settings.direct_connect = true
	_check(NetDirect.mode() == "off", "LW_DIRECT=off: off")
	Game.settings.direct_connect = setting
	Game.autotest = auto
	_restore(keep)
	var wrong: Array = []
	for c: Array in [[false, "", true, "off"], [false, "", false, "off"], [false, "off", true, "off"], [false, "yes", true, "off"],
			[false, "local", true, "local"], [false, "local", false, "local"], [false, "on", true, "on"], [false, "on", false, "off"],
			[true, "", true, "on"], [true, "", false, "off"], [true, "local", true, "on"], [true, "off", true, "on"], [true, "on", false, "off"]]:
		if NetDirect.mode_for(c[0], c[1], c[2]) != c[3]:
			wrong.append(str(c))
	_check(wrong.is_empty(), "mode_for: off unless LW_DIRECT says local or on; an exported build follows the setting (%s)" % ", ".join(wrong))


## Every network address written in the game's scripts (a "ws://", "wss://", "http://" or "https://"
## string literal in scripts/ or autoload/) is the live server or relay, which only an exported build
## talks to, or the dead local ones.
func _addresses() -> void:
	var re := RegEx.create_from_string("\"((?:wss?|https?)://[^\"]+)\"")
	var known := [ServerApi.BASE_URL, Cloud.RELAY_URL, ServerApi.DEAD_BASE_URL, Cloud.DEAD_RELAY_URL]
	var found := {}
	var other: Array = []
	for dir: String in ["res://scripts", "res://autoload"]:
		for f: String in DirAccess.get_files_at(dir):
			if not f.ends_with(".gd"):
				continue
			for m: RegExMatch in re.search_all(FileAccess.get_file_as_string(dir + "/" + f)):
				found[m.get_string(1)] = true
				if not m.get_string(1) in known:
					other.append("%s in %s" % [m.get_string(1), f])
	_check(other.is_empty() and found.size() == known.size(),
		"the scripts name no network address but the live server and relay and the dead local ones (%s)" % ", ".join(other))


## The scripts that open a connection, send a packet, look a name up or open a link are the known
## ones, each under the rule or kept off the internet: server_api.gd (base_url), cloud.gd (relay_url),
## net_direct.gd (mode: STUN only when on), lan.gd (PLAY WITHOUT INTERNET: the local network only,
## after HOST or JOIN), lobby_coins.gd (UPDATE opens the link the server's settings gave, on a tap:
## none comes from a dead server).
func _network_scripts() -> void:
	const KNOWN := ["server_api.gd", "cloud.gd", "net_direct.gd", "lan.gd", "lobby_coins.gd"]
	var opens := ["HTTPRequest.new(", "HTTPClient.new(", "WebSocketPeer.new(", "WebSocketMultiplayerPeer", "PacketPeerUDP.new(",
		"StreamPeerTCP.new(", "StreamPeerTLS.new(", "TCPServer.new(", "UDPServer.new(", "ENetConnection", "ENetMultiplayerPeer",
		"WebRTCPeerConnection", "IP.resolve_hostname", "OS.shell_open(", "OS.execute", "OS.create_process"]
	var found := {}
	var other: Array = []
	for dir: String in ["res://scripts", "res://autoload"]:
		for f: String in DirAccess.get_files_at(dir):
			if not f.ends_with(".gd"):
				continue
			var text := FileAccess.get_file_as_string(dir + "/" + f)
			for what: String in opens:
				if text.contains(what):
					found[f] = true
					if not f in KNOWN:
						other.append("%s in %s" % [what, f])
	_check(other.is_empty() and found.has("server_api.gd") and found.has("cloud.gd") and found.has("net_direct.gd"),
		"only the known scripts reach the network (%s): a new one follows the rule first (%s)" % [", ".join(found.keys()), ", ".join(other)])
