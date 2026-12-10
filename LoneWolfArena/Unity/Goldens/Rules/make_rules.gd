## Goldens/Rules/make_rules.gd (foundation lane of the Unity port): what the Godot game's own rules scripts answer,
## for their C# ports in WolfArena.Core.Rules: RoomRules (scripts/room_rules.gd), TeamReferee
## (scripts/team_referee.gd), RoundRules (scripts/round_rules.gd), SecureNum (scripts/secure_num.gd, with the
## masks, checksum and flag of the Guard autoload, autoload/guard.gd), ArenaRules (the pure functions of
## scripts/arena.gd, run on arena.gd and team_arena.gd instances outside the tree: arena_rules.json) and BotRules (the
## pure maths of scripts/bot.gd, run on a real Bot in the tree with a stand-in arena: bot_rules.json). Every expected
## value in Goldens/Rules/*.json is computed here by the game's own code at the pin (19eeff1), run by the real Godot
## 4.7.2, together with what Godot reported while computing it; a golden whose Godot file the integrator had caught
## up past the pin (CAUGHT_UP below: secure_num.json, from scripts/secure_num.gd at 4469e3c) comes from that file at
## that commit and names it as its "pin".
##
## RUN IT on the foundation lane's worktree (its Godot files are the pin's), with the lane's own user folder
## (<scratch> is the port's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/foundation/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/foundation/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Rules/make_rules.gd -- <empty output folder>
## While CAUGHT_UP names a file, run it instead on a copy of the worktree's game (LoneWolfArena without Unity/, in
## <scratch>/foundation/) whose CAUGHT_UP files are taken from their commits
## (git show <commit>:LoneWolfArena/<path> > <copy>/<path>): import the copy once, then -s this file as above with
## --path <copy>. The run checks those files' SHA-256 and fails on any other.
## Then diff the output folder with this one (nothing but make_rules.gd may differ) and, when the pin moved and a
## file of index.json's "sources" changed, copy it over (PLAN 0.1: regenerate). It needs the game's own project
## (RoomRules reads the Game autoload's clean_text and weapons.gd's tables), so the game's autoloads start around
## it: it does all its work in its first frame and quits, before any of them could ask the network for anything
## (the Server autoload asks only while the lobby shows). An -s script compiles before the autoloads exist, so it
## reaches the game's scripts with load() at run time. Exit code 0: written, and Godot reported nothing that no
## case expected; 1: something failed (printed); 2: wrong arguments. Deterministic: a second run writes the same
## bytes.
##
## THE ENCODING (Goldens/Core/make_core.gd's): every file is ASCII JSON with one case per line.
##   text   "abc" when every character is printable ASCII, tab, LF or CR, else {"u": [code points]}
##   float  the IEEE-754 bits as 16 hex digits ("3ff8000000000000" is 1.5)
##   value  ["nil"] ["bool", b] ["int", "<int64>"] ["float", "<bits>"] ["str", <text>] ["arr", [<value>...]]
##          ["dict", [[<key value>, <value>]...]] in Godot's own key order; ["v2", [<x bits>, <y bits>]],
##          ["v3", [<x>, <y>, <z>]] and ["rect2", [<position x>, <position y>, <size x>, <size y>]] for a Vector2,
##          a Vector3 and a Rect2 (their float32 components, each as the bits of the double that holds it exactly)
##   log    what Godot reported while the case ran, in order: ["script", <text>, <function>, <line>] for a GDScript
##          runtime error (the editor this runs in, and a debug build, then leave that function, which returns its
##          return type's default: {}, "", false, 0, 0.0, []; a release export prints nothing and goes on: see
##          the port's ScriptError.cs), ["error", <text>] for an engine error (its message), ["warning", <text>].
extends SceneTree

const PIN := "19eeff1"
const MAKER := "Goldens/Rules/make_rules.gd"
## The Godot files these goldens come from (index.json keeps their SHA-256 at the run).
const SOURCES := ["scripts/room_rules.gd", "scripts/team_referee.gd", "autoload/game.gd", "scripts/weapons.gd",
	"scripts/round_rules.gd", "scripts/arena.gd", "scripts/map_builder.gd", "scripts/hud_minimap.gd",
	"scripts/hud_draw.gd", "scripts/secure_num.gd", "autoload/guard.gd", "scripts/team_arena.gd", "scripts/fighter.gd",
	"scripts/bot.gd"]
## Godot files caught up past the pin before it moves (the integrator ports a fix the Godot game made after the pin;
## PLAN 0.1): path -> [the commit, the file's SHA-256 at that commit]. The golden made from such a file names that
## commit as its "pin", and index.json lists them under "caught_up". Empty again once the pin moves past them.
## scripts/secure_num.gd at 4469e3c (its last commit: db1e007's RAW_MAX, then a NaN kept as 0): autoload/guard.gd, the
## other file secure_num.json comes from, is the same there.
const CAUGHT_UP := {
	"scripts/secure_num.gd": ["4469e3c", "1a502d6b6fc39eb559e0ff30e23df9877631ec4d487434ce59eb8341a95fbb03"]}


class Cap extends Logger:
	## Every error and warning Godot reports while the goldens are made, as log entries.
	var got: Array = []

	func _log_error(function: String, _file: String, line: int, code: String, rationale: String,
			_editor_notify: bool, error_type: int, _script_backtraces: Array[ScriptBacktrace]) -> void:
		var text := rationale if rationale != "" else code
		if error_type == ERROR_TYPE_SCRIPT:
			got.append(["script", code, function, line])
		elif error_type == ERROR_TYPE_WARNING:
			got.append(["warning", text])
		else:
			got.append(["error", text])

	func _log_message(_message: String, _error: bool) -> void:
		pass


var _out := ""
var _cap: Cap
var _index := {}
var _failed := false
var _maker := ""
var RR             # scripts/room_rules.gd (RoomRules)
var TR             # scripts/team_referee.gd (TeamReferee)
var RoundR         # scripts/round_rules.gd (RoundRules)
var WeaponsCode    # scripts/weapons.gd (Weapons)
var SN             # scripts/secure_num.gd (SecureNum)
var ArenaCode      # scripts/arena.gd (no class name)
var TeamCode       # scripts/team_arena.gd (TeamArena)
var FighterCode    # scripts/fighter.gd (Fighter)
var BotCode        # scripts/bot.gd (Bot)
var MapCode        # scripts/map_builder.gd (MapBuilder)
var game           # the Game autoload (autoload/game.gd)
var guard          # the Guard autoload (autoload/guard.gd)
var _sn: Variant = null      # the SecureNum secure_num.json's ops work on
var _sn_heard := []          # what the ops' Guard.tampered listener read of it


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_rules.gd -- <output folder>")
		quit(2)
		return
	_out = args[0]
	DirAccess.make_dir_recursive_absolute(_out)
	_cap = Cap.new()
	OS.add_logger(_cap)
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	game = root.get_node("Game")
	guard = root.get_node("Guard")
	RR = load("res://scripts/room_rules.gd")
	TR = load("res://scripts/team_referee.gd")
	RoundR = load("res://scripts/round_rules.gd")
	WeaponsCode = load("res://scripts/weapons.gd")
	SN = load("res://scripts/secure_num.gd")
	ArenaCode = load("res://scripts/arena.gd")
	TeamCode = load("res://scripts/team_arena.gd")
	FighterCode = load("res://scripts/fighter.gd")
	BotCode = load("res://scripts/bot.gd")
	MapCode = load("res://scripts/map_builder.gd")
	var stray := _take()
	if not stray.is_empty():
		_fail("Godot reported problems while the game started: %s" % str(stray))
	for m: Callable in [_make_room_rules, _make_team_referee, _make_round_rules, _make_secure_num, _make_arena_rules,
			_make_bot_rules]:
		_maker = m.get_method()
		m.call()
		stray = _take()
		if not stray.is_empty():
			_fail("%s: Godot reported problems no case took: %s" % [_maker, str(stray)])
	_write_index()
	OS.remove_logger(_cap)
	var total := 0
	for k in _index:
		if k != "index.json":
			total += int(_index[k])
	print("make_rules: %d golden files and index.json, %d cases, failed=%s" % [_index.size() - 1, total, str(_failed)])
	quit(1 if _failed else 0)


func _fail(why: String) -> void:
	_failed = true
	printerr("make_rules: " + why)


## What Godot reported since the last call, as log entries (texts encoded).
func _take() -> Array:
	var out := []
	for g: Array in _cap.got:
		var e := g.duplicate()
		e[1] = T(String(e[1]))
		out.append(e)
	_cap.got.clear()
	return out


## Before a case whose log is taken: nothing may be waiting (a report between two cases would be lost).
func _quiet() -> void:
	var stray := _take()
	if not stray.is_empty():
		_fail("%s: Godot reported problems no case took: %s" % [_maker, str(stray)])


# --- the encoding ------------------------------------------------------------------------------------------------

static func T(s: String) -> Variant:
	for i in s.length():
		var c := s.unicode_at(i)
		if c != 9 and c != 10 and c != 13 and (c < 32 or c > 126):
			var cps := []
			for j in s.length():
				cps.append(s.unicode_at(j))
			return {"u": cps}
	return s


static func F(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


static func V(v: Variant) -> Array:
	match typeof(v):
		TYPE_NIL:
			return ["nil"]
		TYPE_BOOL:
			return ["bool", v]
		TYPE_INT:
			return ["int", str(v)]
		TYPE_FLOAT:
			return ["float", F(v)]
		TYPE_STRING:
			return ["str", T(v)]
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY:
			var a := []
			for e in v:
				a.append(V(e))
			return ["arr", a]
		TYPE_DICTIONARY:
			var d := []
			for k in v:
				d.append([V(k), V(v[k])])
			return ["dict", d]
		TYPE_VECTOR2:
			return ["v2", [F(v.x), F(v.y)]]
		TYPE_VECTOR3:
			return ["v3", [F(v.x), F(v.y), F(v.z)]]
		TYPE_RECT2:
			return ["rect2", [F(v.position.x), F(v.position.y), F(v.size.x), F(v.size.y)]]
	return ["other", type_string(typeof(v)), T(str(v))]


## pin: the commit the golden's Godot files are at (PIN, or a CAUGHT_UP file's commit: _source_commit).
func _write(name: String, about: String, sections: Dictionary, pin: String = PIN) -> void:
	var vi := Engine.get_version_info()
	var head := {"about": about, "godot": "%d.%d.%d.%s.%s.%s" % [vi.major, vi.minor, vi.patch, vi.status, vi.build,
		String(vi.hash).left(9)], "pin": pin, "maker": MAKER}
	var lines := PackedStringArray(["{"])
	for k in head:
		lines.append("%s: %s," % [JSON.stringify(k), JSON.stringify(head[k], "", false)])
	var keys := sections.keys()
	var total := 0
	for si in keys.size():
		var rows: Array = sections[keys[si]]
		total += rows.size()
		lines.append(JSON.stringify(keys[si]) + ": [")
		for i in rows.size():
			lines.append(JSON.stringify(rows[i], "", false) + ("," if i < rows.size() - 1 else ""))
		lines.append("]" + ("," if si < keys.size() - 1 else ""))
	lines.append("}")
	var text := "\n".join(lines) + "\n"
	for i in text.length():
		if text.unicode_at(i) > 126:
			_fail("%s is not ASCII at %d" % [name, i])
			break
	var f := FileAccess.open(_out.path_join(name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + name)
		return
	f.store_string(text)
	f.close()
	_index[name] = total


func _write_index() -> void:
	var rows := []
	var total := 0
	for k in _index:
		rows.append([k, _index[k]])
		total += int(_index[k])
	var sources := []
	for s: String in SOURCES:
		sources.append([s, FileAccess.get_sha256("res://" + s)])
	var caught := []
	for s: String in CAUGHT_UP:
		caught.append([s, CAUGHT_UP[s][0]])
	_write("index.json", "Each golden file of Goldens/Rules and how many cases (rows) it holds, the SHA-256 of " +
		"each Godot file they come from (when one changes at a pin move, regenerate), and the files of them taken " +
		"from a commit after the pin (caught_up: [path, commit]; a golden made from one names that commit as its " +
		"pin). Total: %d." % total, {"files": rows, "sources": sources, "caught_up": caught})


## The commit a golden made from this Godot file comes from: the pin, or the commit CAUGHT_UP names for it, whose
## file the project must hold (its SHA-256). Any other file fails the run and gives "": that golden is not written.
func _source_commit(path: String) -> String:
	if not CAUGHT_UP.has(path):
		return PIN
	var want: Array = CAUGHT_UP[path]
	var got := FileAccess.get_sha256("res://" + path)
	if got != want[1]:
		_fail("%s is not the file of %s (SHA-256 %s here): run this on a copy of the game with that file taken from %s" %
			[path, want[0], got, want[0]])
		return ""
	return want[0]


# --- room_rules.json ---------------------------------------------------------------------------------------------

## Rules as a room's host, an older build, a hand-typed text or a broken phone could send them (JSON-shaped values
## only: the C# port's GDict holds those).
func _rule_inputs() -> Array:
	var ins: Array = [null, 5, "x", [], [1, 2], {}, RR.DEFAULTS.duplicate()]
	var bad_nums := [NAN, INF, -INF, 1e20, -1e20, 9223372036854775807, -9223372036854775807 - 1]
	for r in [0, 1, 2, 3, 4, 5, 6, 7, 8, 99, -5, 1.0, 4.0, 6.9, 7.5, -0.5, 0.5, 0.0, _f64(I64_MIN), "3", true, false,
			null, [3], {"x": 1}] + bad_nums:
		ins.append({"rounds": r})
	for k in ["ammo", "walls", "frags"]:
		for v in [true, false, null, 1, 0, 1.0, 0.0, "true", "", [], {}, [true]]:
			ins.append({k: v})
	for k in ["throw", "zone", "aim"]:
		for v in [true, false, null, 0, 1, 0.0, "false", "", [], {}]:
			ins.append({k: v})
	for v in [200, 150, 100, 50, 200.0, 100.0, 100.5, 50.000000001, 75, 0, -50, 1000, 300, "100", true, null, [100]] \
			+ bad_nums:
		ins.append({"hp": v})
	for v in [100, 50, 75, 125, 150, 120, 75.0, 74.9, 0, 200, "125"]:
		ins.append({"speed": v})
	for v in [100, 150, 200, 77, 200.0, 250, 50, "150"]:
		ins.append({"jump": v})
	for v in ["pick", "fixed", "random", "laser", "FIXED", "Random", "", " fixed", 1, true, null, ["fixed"]]:
		ins.append({"gun": v})
	for v in WeaponsCode.PICKABLE + ["side", "fists", "rocket", "AR", "", " ar", 5, null, ["ar"]]:
		ins.append({"gun": "fixed", "gun_id": v})
	ins.append({"gun": "random", "gun_id": "kar98k"})
	ins.append({"gun": "pick", "gun_id": "sniper"})
	for v in ["FRIDAY CUP", "friday cup", "", "   ", "A\nVERY LONG ROOM NAME THAT GOES ON AND ON", "NIGHTFOX21'S ROOM",
			"nightfox21\u2019s room", "'QUOTED'", "JOS\u00c9'S ROOM", "\u00fcber stra\u00dfe", "\U01F600 PARTY",
			"W".repeat(24), "W".repeat(25), "X".repeat(40), 5, true, null, ["A"]]:
		ins.append({"name": v})
	# whole sets: room_rules_unit.gd's, every option off its default, a key order of their own, unknown keys
	ins.append({"rounds": 99, "hp": 1000, "speed": 300, "jump": 77, "gun": "laser", "gun_id": "rocket", "zone": "no",
		"evil": true, "name": "A\nVERY LONG ROOM NAME THAT GOES ON AND ON"})
	ins.append({"rounds": 3, "ammo": true, "walls": false, "frags": true, "throw": true, "hp": 100, "speed": 125,
		"jump": 200, "gun": "fixed", "gun_id": "sniper", "zone": false, "aim": false, "name": "FRIDAY CUP"})
	ins.append({"rounds": 7, "ammo": true, "walls": true, "frags": true, "throw": false, "hp": 50, "speed": 50,
		"jump": 150, "gun": "random", "gun_id": "smg", "zone": false, "aim": false, "name": "ALL OFF"})
	ins.append({"name": "ORDER", "aim": false, "zone": false, "gun_id": "ak", "gun": "fixed", "jump": 150,
		"speed": 75, "hp": 150, "throw": true, "frags": true, "walls": true, "ammo": true, "rounds": 1})
	ins.append({"rounds": 3, "ammo": true, "walls": true, "frags": true})
	ins.append({"rounds": 4})
	ins.append({"rounds": 4, "name": "SQUAD NIGHT"})
	ins.append({"rounds": 5, "name": "SOLO"})
	ins.append({"evil": true, "Rounds": 3, "HP": 50})
	ins.append({"throw": false, "walls": true, "frags": true})
	ins.append({"throw": false, "walls": true})
	ins.append({"rounds": 3, "ammo": 1, "hp": 50})
	ins.append({"hp": 50, "frags": "x", "walls": 1})
	return ins


func _make_room_rules() -> void:
	var s := {}
	_quiet()
	s["consts"] = [["DEFAULTS", V(RR.DEFAULTS)], ["ROUNDS", V(RR.ROUNDS)], ["HP", V(RR.HP)], ["SPEED", V(RR.SPEED)],
		["JUMP", V(RR.JUMP)], ["GUNS", V(RR.GUNS)], ["TEXT_V", V(RR.TEXT_V)], ["NAME_MAX", V(RR.NAME_MAX)],
		["NEW_KEYS", V(RR.NEW_KEYS)]]
	var ins := _rule_inputs()
	var rows := []
	for v in ins:
		_quiet()
		var out: Variant = RR.sanitize(v)
		rows.append([V(v), V(out), _take()])
	s["sanitize"] = rows
	rows = []
	for v in ins:
		if not v is Dictionary:
			continue
		_quiet()
		var out: Variant = RR.text(v)
		rows.append([V(v), T(out), _take()])
	s["text"] = rows
	rows = []
	for t in _parse_inputs():
		_quiet()
		var out: Variant = RR.parse(t)
		rows.append([V(t), V(out), _take()])
	s["parse"] = rows
	var dicts := []
	for v in ins:
		if v is Dictionary:
			dicts.append(v)
	for size in [1, 2, 4]:
		dicts.append(RR.classic(size))
	rows = []
	for v in dicts:
		_quiet()
		var out: Variant = RR.needs_new(v)
		rows.append([V(v), out, _take()])
	s["needs_new"] = rows
	rows = []
	for team in [false, true]:
		for v in dicts:
			_quiet()
			var out: Variant = RR.is_classic(v, team)
			rows.append([V(v), team, out, _take()])
	s["is_classic"] = rows
	rows = []
	for size in [-1, 0, 1, 2, 3, 4, 5, 8]:
		for n in ["", "SQUAD NIGHT", "not cleaned \u00e9"]:
			_quiet()
			rows.append([size, T(n), V(RR.classic(size, n)), _take()])
	_quiet()
	rows.append([1, null, V(RR.classic(1)), _take()])
	s["classic"] = rows
	rows = []
	for team in [false, true]:
		for v in _table_inputs():
			_quiet()
			var out: Variant = RR.table(v, team)
			rows.append([V(v), team, V(out), _take()])
	s["table"] = rows
	rows = []
	for team in [false, true]:
		for v in dicts:
			_quiet()
			var out: Variant = RR.summary(v, team)
			rows.append([V(v), team, V(out), _take()])
	s["summary"] = rows
	rows = []
	for n in _name_inputs():
		_quiet()
		var out: Variant = RR.clean_name(n)
		rows.append([T(n), T(out), _take()])
	s["clean_name"] = rows
	rows = []
	for n in ["NIGHTFOX21", "", "ABCDEFGHIJKL", "W".repeat(14), "j\u00f6rg", "A'B"]:
		_quiet()
		rows.append([T(n), T(RR.default_name(n)), _take()])
	s["default_name"] = rows
	s["instance"] = _instances(ins)
	s["forced_gun"] = _draws()
	s["active"] = _active()
	_write("room_rules.json", "scripts/room_rules.gd (RoomRules) at the pin. consts: [name, value]. sanitize: [in, out, " +
		"log]. text: [in, text, log]. parse: [in, out, log]. needs_new: [in, out, log]. is_classic: [in, team, out, " +
		"log]. classic: [size, room_name (null: left out), out, log]. table: [in, team, rows, log]. summary: [in, " +
		"team, lines, log]. clean_name: [text, out, log]. default_name: [who, out, log]. instance: [from, custom, " +
		"rules, log, calls] for RoomRules.new(from), calls [[method, args, result, log]...] in order. forced_gun: " +
		"[draw, gun] of RoomRules.new({\"gun\": \"random\"}). active: [Game.online, Game.room_rules, custom, rules, " +
		"log] of RoomRules.active().", s)


## The rule sets the RULE TABLE is checked with: each row's every value and colour, the gun names, the errors.
func _table_inputs() -> Array:
	var ins: Array = [{}, RR.DEFAULTS.duplicate(), RR.classic(1), RR.classic(2), RR.classic(4, "SQUAD NIGHT"),
		{"rounds": 4}, {"rounds": 1}, {"rounds": 7}, {"hp": 50}, {"hp": 150}, {"speed": 50}, {"speed": 125},
		{"jump": 150}, {"jump": 200}, {"gun": "random"}, {"gun": "pick", "gun_id": "sniper"}, {"throw": false},
		{"throw": false, "walls": true, "frags": true}, {"walls": true}, {"frags": true}, {"ammo": true},
		{"zone": false}, {"aim": false}, {"evil": true, "name": "X"}, {"ammo": 1}, {"hp": 50, "frags": "x"},
		{"rounds": 7, "ammo": true, "walls": true, "frags": true, "throw": false, "hp": 50, "speed": 50, "jump": 150,
			"gun": "random", "gun_id": "smg", "zone": false, "aim": false, "name": "ALL OFF"},
		{"rounds": 3, "ammo": true, "walls": false, "frags": true, "throw": true, "hp": 100, "speed": 125,
			"jump": 200, "gun": "fixed", "gun_id": "sniper", "zone": false, "aim": false, "name": "FRIDAY CUP"}]
	for g in WeaponsCode.PICKABLE + ["rocket"]:
		ins.append({"gun": "fixed", "gun_id": g})
	return ins


func _parse_inputs() -> Array:
	var ts: Array = [null, 42, 1.5, true, [], {}, ["[1]"], "", "[", "]", "x", "x".repeat(500), "[9,1]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]",
		" [1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"] ",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\",]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\",\"extra\",99]",
		"[1.0,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"FRIDAY CUP\"]",
		"[1.9,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[2,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[0,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[-1,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[\"1\",3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[null,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[true,3,true,false,true,true,100,125,200,\"fixed\",\"sniper\",false,false,\"X\"]",
		"[1,3,1,0,1,1,100,125,200,\"fixed\",\"sniper\",0,0,\"X\"]",
		"[1,3,null,null,null,null,null,null,null,null,null,null,null,null]",
		"[1,1e999,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]",
		"[1,-1e999,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]",
		"[1,2.5e0,false,false,false,true,2e2,1.5e2,1E2,\"random\",\"groza\",true,true,\"E\"]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"JOS\\u00c9's room\"]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\\ud83d\\ude00 x\"]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"JOS\u00c9\u2019S ROOM\"]",
		"[1,5,false,false,false,true,200,100,100,[\"pick\"],{\"a\":1},true,true,\"\"]",
		"[1, 5, false, false, false, true, 200, 100, 100, \"pick\", \"ar\", true, true, \"SPACED\"]",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]x",
		"[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"",
		"[1,5,false,false,false,true,200,100,100,'pick',\"ar\",true,true,\"\"]",
		"{\"rounds\": 3}", "[[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]]"]
	# around the 400-character limit (code points): a name padded to make the text 400 / 401 long, in ASCII and
	# in emoji (one code point, two UTF-16 units each)
	var head := "[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\""
	for n in [399, 400, 401]:
		ts.append(head + "W".repeat(n - head.length() - 2) + "\"]")
		ts.append(head + "\U01F600".repeat(n - head.length() - 2) + "\"]")
	for r in [{"rounds": 3, "ammo": true, "walls": false, "frags": true, "throw": true, "hp": 100, "speed": 125,
			"jump": 200, "gun": "fixed", "gun_id": "sniper", "zone": false, "aim": false, "name": "FRIDAY CUP"},
			RR.classic(1), RR.classic(4, "SQUAD NIGHT"), {"gun": "random", "throw": false, "name": "nightfox's room"}]:
		ts.append(RR.text(r))
	return ts


func _name_inputs() -> Array:
	return ["nightfox21's room", "NIGHTFOX21'S ROOM", "  'a' ", "''", "'", "' '", "ABC '", "' ABC", "A''B", "A' 'B",
		"A ' B", "a  ' b", "A\u2019B", "\u2019\u2019", "'\u2019'", "AB'CD'EF", "x".repeat(30), "ABCDEFGHIJKLMNOPQRSTUVW'XYZ",
		"ABCDEFGHIJKLMNOPQRSTUVWX'YZ", "ABCDEFGHIJKLMNOPQRSTUVW 'XYZ", "W".repeat(24), "W".repeat(25),
		"\u00dcn\u00efc\u00f6d\u00e9 \u00df \u00c6 \u0133", "\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u0101\u0103\u0105",
		"\u00e7\u00f0\u00e8\u00ec\u00f1\u00f2\u00f8\u00f9\u00fd\u00ff\u00fe\u00e6\u0153", "\u0130\u0131 i",
		"\u00d7\u00f7\u00c0\u00bf", "\U01F600 abc", "\U01F600", "\u03b1\u03b2\u03b3 GREEK", "\u4e2d\u6587 CJK",
		"tab\there", "new\nline", "A_B-C.D", "a!b@c#d$e%f", "  spaced  out  ", "\u00a0nbsp\u00a0", "\u3000wide\u3000",
		"\u017f long s", "\u1e9e capital sharp s", "\ufb01 ligature", "", " ", "'''", "ROOM'", "'ROOM", "O'BRIEN'S"]


## RoomRules.new(from) and what the arenas read of it.
func _instances(ins: Array) -> Array:
	var froms: Array = [null, {}, 5, "x", [1], RR.DEFAULTS.duplicate(), {"hp": 50}, {"hp": 150}, {"speed": 150},
		{"speed": 50}, {"jump": 200}, {"jump": 150}, {"throw": false}, {"walls": true}, {"frags": true},
		{"walls": true, "frags": true}, {"walls": true, "frags": true, "throw": false}, {"gun": "fixed", "gun_id": "sniper"},
		{"gun": "fixed"}, {"gun": "random"}, {"gun": "pick", "gun_id": "smg"}, {"zone": false}, {"aim": false},
		{"ammo": true}, {"rounds": 3}, {"rounds": 99}, {"ammo": 1}, {"walls": "x", "hp": 50}]
	for v in ins:
		if v is Dictionary and v.size() > 4:
			froms.append(v)
	var rows := []
	for from in froms:
		_quiet()
		var r: Variant = RR.new(from) if from != null else RR.new()
		var made := _take()
		var calls := []
		for c: Array in [["get_rounds", []], ["speed_mult", []], ["jump_mult", []], ["hp", []], ["throwables", []],
				["zone", []], ["aim_assist", []], ["unlimited_ammo", []], ["throw_cap", ["wall", 3, 30]],
				["throw_cap", ["grenade", 1, 30]], ["throw_cap", ["frag", 2, 7]], ["throw_cap", ["", 0, -1]],
				["gun_forced", []], ["forced_gun", [0]], ["forced_gun", [5]], ["forced_gun", [1234]],
				["forced_gun", [-1]]]:
			_quiet()
			var res: Variant = r.callv(c[0], c[1])
			calls.append([c[0], V(c[1]), V(res), _take()])
		rows.append([V(from), r.custom, V(r.rules), made, calls])
	return rows


## The gun RANDOM gives for a draw (Cloud.match_seed's value, or the arena's own randi()).
func _draws() -> Array:
	var r: Variant = RR.new({"gun": "random"})
	var rows := []
	var draws: Array = []
	for i in 120:
		draws.append(i)
	draws += [-1, -2, -12, 2147483647, 2147483648, 4294967295, 4294967296, 4294967297, 9007199254740993,
		12345678901234, 9223372036854775807, -9223372036854775807 - 1, -4294967296]
	for d in draws:
		_quiet()
		var g: Variant = r.forced_gun(d)
		var log := _take()
		if not log.is_empty():
			_fail("forced_gun(%d) reported %s" % [d, str(log)])
		rows.append([str(d), g])
	return rows


func _active() -> Array:
	var saved_online: bool = game.online
	var saved_rules: Dictionary = game.room_rules
	var rows := []
	for c: Array in [[false, {}], [false, {"hp": 50}], [true, {}], [true, {"hp": 50}], [true, {"gun": "random"}],
			[true, {"ammo": 1}], [true, {"evil": true}], [false, {"ammo": 1}]]:
		game.online = c[0]
		game.room_rules = c[1]
		_quiet()
		var r: Variant = RR.active()
		rows.append([c[0], V(c[1]), r.custom, V(r.rules), _take()])
	game.online = saved_online
	game.room_rules = saved_rules
	return rows


# --- team_referee.json -------------------------------------------------------------------------------------------

func _make_team_referee() -> void:
	var s := {}
	s["consts"] = [["UP", TR.UP], ["KNOCKED", TR.KNOCKED], ["OUT", TR.OUT]]
	var rows := []
	var shapes: Array = [
		{0: 0, 1: 1},
		{0: 0, 1: 0, 2: 1, 3: 1},
		{0: 0, 1: 0, 2: 0, 3: 0, 4: 1, 5: 1, 6: 1, 7: 1},
		{3: 1, 0: 0, 7: 1, 2: 0},
		{0: 0, 1: 1, 2: 1, 3: 1},
		{6: 1, 4: 0, 5: 1, 1: 0, 2: 0, 3: 1},
	]
	var scenario := 0
	for shape: Dictionary in shapes:
		for seed in [11, 12, 13]:
			_scenario(rows, scenario, shape, seed, 50)
			scenario += 1
	_fixed_scenarios(rows, scenario)
	s["ops"] = rows
	_write("team_referee.json", "scripts/team_referee.gd (TeamReferee) at the pin, driven step by step. consts: " +
		"[name, value]. ops: [scenario, step, op, args, result, state, log], each scenario starting from " +
		"TeamReferee.new() (op \"new\"). ops: setup [[slot, team]...] in the order given; reset_round; down [slot, " +
		"killer, headshot, cause, finished] and leave [slot] and _wipe [team] give decisions [[kind, slot, killer, " +
		"headshot, cause]...]; revive [reviver, target] a bool; up_count [team] and winner [] an int; " +
		"timeout_winner [[slot, hp value]...] an int; set_status / set_knocker [slot, value] and set_left [slot] " +
		"are the direct writes team_arena_net.gd's resumed host makes. state after the op: team, status, knocker, " +
		"knock_cause (pairs in Godot's order) and left (its slots); null after an op that changed nothing (a query, " +
		"a revive that did not stand).", s)


func _state(r: Variant) -> Dictionary:
	var st := {}
	for k in ["team", "status", "knocker", "knock_cause"]:
		var pairs := []
		var d: Dictionary = r.get(k)
		for slot in d:
			pairs.append([slot, T(d[slot]) if d[slot] is String else d[slot]])
		st[k] = pairs
	st["left"] = (r.left as Dictionary).keys()
	return st


func _op(rows: Array, scenario: int, r: Variant, op: String, args: Array) -> void:
	_quiet()
	var res: Variant = null
	match op:
		"setup":
			var d := {}
			for p: Array in args:
				d[p[0]] = p[1]
			r.setup(d)
		"reset_round":
			r.reset_round()
		"down":
			res = r.down(args[0], args[1], args[2], args[3], args[4])
		"revive":
			res = r.revive(args[0], args[1])
		"leave":
			res = r.leave(args[0])
		"up_count":
			res = r.up_count(args[0])
		"winner":
			res = r.winner()
		"timeout_winner":
			var hp := {}
			for p: Array in args:
				hp[p[0]] = p[1]
			res = r.timeout_winner(hp)
		"_wipe":
			res = r._wipe(args[0])
		"set_status":
			r.status[args[0]] = args[1]
		"set_knocker":
			r.knocker[args[0]] = args[1]
		"set_left":
			r.left[args[0]] = true
	var log := _take()
	var shown_args: Variant = args
	if op == "timeout_winner":
		shown_args = []
		for p: Array in args:
			shown_args.append([p[0], V(p[1])])
	var shown: Variant = res
	if res is Array:
		shown = []
		for d: Array in res:
			shown.append([d[0], d[1], d[2], d[3], T(d[4])])
	var changed: bool = not op in ["up_count", "winner", "timeout_winner", "revive"] or (res is bool and res)
	rows.append([scenario, rows.size(), op, shown_args, shown, _state(r) if changed else null, log])


func _scenario(rows: Array, scenario: int, shape: Dictionary, seed: int, steps: int) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = seed
	var r: Variant = TR.new()
	rows.append([scenario, rows.size(), "new", [], null, _state(r), _take()])
	var setup := []
	for slot in shape:
		setup.append([slot, shape[slot]])
	_op(rows, scenario, r, "setup", setup)
	var slots: Array = shape.keys()
	var causes := ["gun", "frag", "zone", "bleed", "fall", "melee", "left", ""]
	for i in steps:
		var pick := rng.randi_range(0, 99)
		var who: int = slots[rng.randi_range(0, slots.size() - 1)]
		var other: int = slots[rng.randi_range(0, slots.size() - 1)]
		if rng.randi_range(0, 9) == 0:
			other = [-1, 99, who][rng.randi_range(0, 2)]
		if rng.randi_range(0, 19) == 0:
			who = [-1, 99][rng.randi_range(0, 1)]
		if pick < 40:
			_op(rows, scenario, r, "down", [who, other, rng.randi_range(0, 1) == 1, causes[rng.randi_range(0, causes.size() - 1)],
				rng.randi_range(0, 1) == 1])
		elif pick < 55:
			_op(rows, scenario, r, "revive", [other, who])
		elif pick < 60:
			_op(rows, scenario, r, "leave", [who])
		elif pick < 66:
			_op(rows, scenario, r, "reset_round", [])
		elif pick < 74:
			_op(rows, scenario, r, "winner", [])
		elif pick < 78:
			_op(rows, scenario, r, "up_count", [rng.randi_range(-1, 2)])
		elif pick < 88:
			var hp := []
			for slot in slots:
				if rng.randi_range(0, 4) != 0:
					var v: Variant = [rng.randi_range(-50, 250), rng.randf_range(-20.0, 220.0), 0.0, 200.0, 0.25,
						NAN, INF][rng.randi_range(0, 6) if rng.randi_range(0, 3) == 0 else rng.randi_range(0, 1)]
					hp.append([slot, v])
			if rng.randi_range(0, 4) == 0:
				hp.append([99, 1000.0])
			_op(rows, scenario, r, "timeout_winner", hp)
		elif pick < 91:
			_op(rows, scenario, r, "_wipe", [rng.randi_range(0, 1)])
		elif pick < 95:
			_op(rows, scenario, r, "set_status", [who, rng.randi_range(0, 2)])
		elif pick < 97:
			_op(rows, scenario, r, "set_knocker", [who, other])
		elif pick < 99:
			_op(rows, scenario, r, "set_left", [who])
		else:
			var again := []
			for slot in slots:
				again.append([slot, shape[slot]])
			again.reverse()
			_op(rows, scenario, r, "setup", again)


## The corners the random walks may miss: team values other than 0 and 1 (timeout_winner indexes its two sums
## with them: -1 and -2 count from the end, 2 is out of bounds), a setup with nobody, a second setup (left is kept).
func _fixed_scenarios(rows: Array, scenario: int) -> void:
	var r: Variant = TR.new()
	rows.append([scenario, rows.size(), "new", [], null, _state(r), _take()])
	_op(rows, scenario, r, "setup", [[0, 0], [1, -1], [2, 1], [3, -2]])
	_op(rows, scenario, r, "timeout_winner", [[0, 10.0], [1, 20.0], [2, 5.0], [3, 1.0]])
	_op(rows, scenario, r, "timeout_winner", [[0, 30.0], [1, 20.0], [2, 5.0], [3, 1.0]])
	_op(rows, scenario, r, "up_count", [-1])
	_op(rows, scenario, r, "winner", [])
	_op(rows, scenario, r, "down", [1, 0, true, "gun", false])
	_op(rows, scenario, r, "down", [3, 0, false, "gun", false])
	scenario += 1
	r = TR.new()
	rows.append([scenario, rows.size(), "new", [], null, _state(r), _take()])
	_op(rows, scenario, r, "setup", [[0, 0], [1, 2], [2, 1]])
	_op(rows, scenario, r, "timeout_winner", [[0, 10.0], [1, 20.0], [2, 5.0]])
	_op(rows, scenario, r, "timeout_winner", [[0, 10.0], [2, 5.0]])
	_op(rows, scenario, r, "setup", [[0, 0], [1, -3], [2, 1]])
	_op(rows, scenario, r, "timeout_winner", [[0, 10.0], [1, 20.0], [2, 5.0]])
	scenario += 1
	r = TR.new()
	rows.append([scenario, rows.size(), "new", [], null, _state(r), _take()])
	_op(rows, scenario, r, "winner", [])
	_op(rows, scenario, r, "timeout_winner", [])
	_op(rows, scenario, r, "down", [0, 1, false, "gun", false])
	_op(rows, scenario, r, "setup", [])
	_op(rows, scenario, r, "winner", [])
	_op(rows, scenario, r, "setup", [[0, 0], [1, 0], [2, 1], [3, 1]])
	_op(rows, scenario, r, "leave", [1])
	_op(rows, scenario, r, "setup", [[0, 0], [1, 0], [2, 1], [3, 1], [4, 1]])
	_op(rows, scenario, r, "down", [0, 2, true, "gun", false])
	_op(rows, scenario, r, "setup", [[2, 1], [0, 0], [2, 0], [1, 1]])
	_op(rows, scenario, r, "down", [1, 0, false, "zone", false])
	_op(rows, scenario, r, "down", [1, -1, true, "bleed", true])


# --- round_rules.json --------------------------------------------------------------------------------------------

const I64_MAX := 9223372036854775807
const I64_MIN := -9223372036854775807 - 1


## The double next to the finite `x` > 0, toward +INF (dir 1) or toward 0 (dir -1): a boundary's two neighbours.
static func _nudge(x: float, dir: int) -> float:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.encode_s64(0, b.decode_s64(0) + dir)
	return b.decode_double(0)


## The float with these IEEE-754 bits, made at run time. GDScript's compiler keeps ONE constant for the literals of a
## function that compare equal (0.0 and -0.0, every NaN): whichever comes first stands for both, so a -0.0 or -NAN
## literal beside 0.0 or NAN never reaches the code it is meant for (nor does a vector or rect of signed zeros
## beside an equal one): _f64(I64_MIN) is -0.0.
static func _f64(bits: int) -> float:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_s64(0, bits)
	return b.decode_double(0)


## Times into a fight (elapsed, s): every boundary of the clock and the zone with its neighbours, and the edges.
func _round_times() -> Array:
	return [-INF, -1e300, -20.0, -1.0, _f64(I64_MIN), 0.0, 5e-324, 0.5, 5.0, 19.9, 19.99, _nudge(20.0, -1), 20.0,
		_nudge(20.0, 1), 20.5, 30.0, 41.0, 61.0, 65.0, 100.0, 109.99, _nudge(110.0, -1), 110.0, _nudge(110.0, 1), 115.0,
		139.99, 140.0, 200.0, 1e300, INF, NAN]


## Stage 2 lengths (s): the arenas' and the edges (zone_t divides by maxf(stage2, 0.01)).
func _round_stage2s() -> Array:
	return [-INF, -5.0, _f64(I64_MIN), 0.0, 0.001, 0.01, _nudge(0.01, 1), 1.0, 90.0, 120.0, 1e300, INF, NAN]


## Pick rounds as the picks dictionaries of the arenas hold them (pick round -> gun): the shapes the 1 vs 1 makes,
## a key order of their own, and rounds an arena never makes (an even one, 0, negatives, the int64 ends: the
## cooldown's sums wrap around there).
func _picks_sets() -> Array:
	return [{}, {1: "ar"}, {1: "ar", 3: "smg"}, {3: "smg", 1: "ar"}, {1: "ar", 3: "ar"},
		{1: "ar", 3: "smg", 5: "lever", 7: "sg"}, {2: "ar"}, {-1: "ar", 0: "smg"}, {I64_MAX - 1: "ar"},
		{I64_MAX: "ar", I64_MIN: "smg"}, {9: "ar", 1: "ar"}, {1: ""}]


func _make_round_rules() -> void:
	var s := {}
	_quiet()
	var rows := []
	var cmap: Dictionary = RoundR.get_script_constant_map()
	for k in cmap:
		rows.append([k, V(cmap[k])])
	s["consts"] = rows
	rows = []
	for x in _round_stage2s() + [20.0, 1e308, -20.0]:
		_quiet()
		var out: Variant = RoundR.fight_time(x)
		rows.append([V(x), V(out), _take()])
	s["fight_time"] = rows
	rows = []
	for e in _round_times():
		_quiet()
		var out: Variant = RoundR.stage_at(e)
		rows.append([V(e), V(out), _take()])
	s["stage_at"] = rows
	for fn in ["stage_left", "zone_t", "zone_next"]:
		rows = []
		for e in _round_times():
			for s2 in _round_stage2s():
				_quiet()
				var out: Variant
				match fn:
					"stage_left":
						out = RoundR.stage_left(e, s2)
					"zone_t":
						out = RoundR.zone_t(e, s2)
					_:
						out = RoundR.zone_next(e, s2)
				rows.append([V(e), V(s2), V(out), _take()])
		s[fn] = rows
	var times := [-INF, -1.0, 0.0, 19.99, 20.0, 20.5, 41.0, 65.0, 109.99, 110.0, 140.0, INF, NAN]
	rows = []
	for e in times:
		for start in [-1.0, 0.0, 36.98, 47.0, INF, NAN]:
			for s2 in [0.0, 90.0, 120.0, NAN]:
				_quiet()
				var out: Variant = RoundR.zone_radius_at(e, start, s2)
				rows.append([V(e), V(start), V(s2), V(out), _take()])
	s["zone_radius_at"] = rows
	rows = []
	var ends := [[Vector3.ZERO, Vector3(14.0, 0, -9.0)], [Vector3.ZERO, Vector3(16.0, 0, 10.0)],
		[Vector3(1.5, 0.25, -3.75), Vector3(-12.3, 0, 7.1)], [Vector3(2, 0, -3), Vector3(2, 0, -3)],
		[Vector3(1e30, 0, -1e30), Vector3(-1e30, 0, 1e30)], [Vector3(3e38, -3e38, 0), Vector3(-3e38, 3e38, 1)],
		[Vector3(INF, 0, 0), Vector3.ZERO], [Vector3(NAN, 0, 0), Vector3(1, 2, 3)],
		[Vector3(_f64(I64_MIN), 0, _f64(I64_MIN)), Vector3(0.0, _f64(I64_MIN), 0.0)]]
	for e in [-INF, 0.0, 20.0, 20.5, 41.0, 65.0, 110.0, INF, NAN]:
		for fromto: Array in ends:
			for s2 in [0.0, 90.0, NAN]:
				_quiet()
				var out: Variant = RoundR.zone_center_at(e, fromto[0], fromto[1], s2)
				rows.append([V(e), V(fromto[0]), V(fromto[1]), V(s2), V(out), _take()])
	s["zone_center_at"] = rows
	rows = []
	var rects := [Rect2(), Rect2(-27.6, -15.6, 55.2, 31.2), Rect2(-21, -15, 42, 30), Rect2(0, 0, 3, 4),
		Rect2(0, 0, 0, 5), Rect2(0, 0, 5, 0), Rect2(0, 0, -5, 5), Rect2(0, 0, 5, -5), Rect2(0, 0, _f64(I64_MIN), 1),
		Rect2(10, 10, 3e19, 3e19), Rect2(0, 0, 1e-30, 1e-30), Rect2(0, 0, 1e-45, 1), Rect2(0, 0, INF, 1),
		Rect2(0, 0, NAN, 1), Rect2(0, 0, 1, NAN), Rect2(NAN, -INF, 3, 4)]
	for mr: Rect2 in rects:
		for fallback in [47.0, 0.0, -1.0, INF, NAN]:
			for online in [false, true]:
				_quiet()
				var out: Variant = RoundR.zone_start_for(mr, fallback, online)
				rows.append([V(mr), V(fallback), online, V(out), _take()])
	s["zone_start_for"] = rows
	rows = []
	for won in [true, false]:
		_quiet()
		var out: Variant = RoundR.results_at(won)
		rows.append([won, V(out), _take()])
	s["results_at"] = rows
	rows = []
	var ts := []
	for i in 121:
		ts.append(i * 0.1)        # (round_rules_unit.gd's steps)
	for b in [RoundR.MATCH_BAND_AT, RoundR.VICTORY_WORD_AT, RoundR.VICTORY_TOP_AT, RoundR.results_at(false),
			RoundR.RESULTS_WIN_AT]:
		ts += [_nudge(b, -1), b, _nudge(b, 1)]
	ts += [-INF, -1.0, _f64(I64_MIN), 100.0, INF, NAN]
	for t in ts:
		for won in [true, false]:
			_quiet()
			var out: Variant = RoundR.match_end_step(t, won)
			rows.append([V(t), won, T(out), _take()])
	s["match_end_step"] = rows
	rows = []
	ts = []
	var at := 0.0
	while at < 12.0:              # (round_rules_unit.gd's steps: 0.05 added up)
		ts.append(at)
		at += 0.05
	for b in [RoundR.BREAK_RESULT_AT, RoundR.BREAK_SCORE_AT, RoundR.BREAK_TICK_AT, RoundR.BREAK_BAND_AT, RoundR.BREAK_S]:
		ts += [_nudge(b, -1), b, _nudge(b, 1), b - 0.01]
	ts += [-INF, -1.0, _f64(I64_MIN), 100.0, INF, NAN]
	for t in ts:
		_quiet()
		var out: Variant = RoundR.break_step(t)
		rows.append([V(t), T(out), _take()])
	s["break_step"] = rows
	rows = []
	for t in [0.0, 5.0, RoundR.BREAK_SCORE_AT + 0.1, _nudge(6.0, -1), 6.0, _nudge(6.0, 1), 10.0, -INF, INF, NAN]:
		for p: Array in [[2, 3], [0, 0], [5, 4], [I64_MIN, I64_MAX], [-1, 1]]:
			_quiet()
			var out: Variant = RoundR.break_score(t, p[0], p[1])
			rows.append([V(t), V(p[0]), V(p[1]), V(out), _take()])
	s["break_score"] = rows
	rows = []
	for rl: Array in [[9, 9], [6, 9], [10, 9], [2, 1], [0, 0], [I64_MIN, I64_MIN], [I64_MAX, I64_MIN], [I64_MIN, I64_MAX]]:
		for mt: Array in [[0, 0], [4, 4], [4, 1], [1, 4], [5, 0], [I64_MAX, 0], [I64_MIN, I64_MIN], [0, I64_MAX]]:
			for goal in [-5, 0, 1, 2, 5, I64_MIN, I64_MAX]:
				_quiet()
				var out: Variant = RoundR.round_sub(rl[0], rl[1], mt[0], mt[1], goal)
				rows.append([V(rl[0]), V(rl[1]), V(mt[0]), V(mt[1]), V(goal), T(out), _take()])
	s["round_sub"] = rows
	var rounds := [I64_MIN, I64_MIN + 1, -9, -2, -1, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 99, 100, I64_MAX - 1, I64_MAX]
	rows = []
	for r in rounds:
		_quiet()
		var out: Variant = RoundR.pick_round_of(r)
		rows.append([V(r), V(out), _take()])
	s["pick_round_of"] = rows
	rows = []
	for r in rounds:
		for last in [I64_MIN, -1, 0, 1, 2, 3, 4, 8, 9, 10, I64_MAX - 1, I64_MAX]:
			_quiet()
			var out: Variant = RoundR.pick_span(r, last)
			rows.append([V(r), V(last), T(out), _take()])
	s["pick_span"] = rows
	rows = []
	for gun in ["ar", "smg", ""]:
		for r in [I64_MIN, -1, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, I64_MAX]:
			for picks: Dictionary in _picks_sets():
				_quiet()
				var out: Variant = RoundR.cooldown_left(gun, r, picks)
				rows.append([T(gun), V(r), V(picks), V(out), _take()])
	s["cooldown_left"] = rows
	var options_sets := [[], ["ar", "smg", "lever", "sg"], ["ar", "ar", "smg"], ["sg", "ar"], ["", "ar"]]
	for fn in ["cooldowns", "first_free"]:
		rows = []
		for options: Array in options_sets:
			for r in [1, 3, 5, 9, I64_MAX]:
				for picks: Dictionary in _picks_sets():
					_quiet()
					var out: Variant = RoundR.cooldowns(options, r, picks) if fn == "cooldowns" \
						else RoundR.first_free(options, r, picks)
					rows.append([V(options), V(r), V(picks), V(out), _take()])
		s[fn] = rows
	rows = []
	var few: Array = _picks_sets()
	few = [few[0], few[1], few[2], few[5], few[7], few[11]]
	for gun in ["ar", "sg", "nuke", ""]:
		for options: Array in options_sets:
			for r in [1, 5, 7]:
				for picks: Dictionary in few:
					_quiet()
					var out: Variant = RoundR.legal_pick(gun, options, r, picks)
					rows.append([T(gun), V(options), V(r), V(picks), T(out), _take()])
	s["legal_pick"] = rows
	rows = []
	for last in [I64_MIN, -5, -1, 0, 1, 2, 3, 4, 5, 8, 9, 13, 30, I64_MAX]:
		for first in [true, false]:
			_quiet()
			var out: Variant = RoundR.picker_rows(last, first)
			rows.append([V(last), first, V(out), _take()])
	s["picker_rows"] = rows
	rows = []
	var texts := []
	for picks: Dictionary in _picks_sets() + [{1: "a,b"}, {1: "x:y"}, {5: "sg", 1: "ar", 3: "smg"}, {-3: "ar", 10: "x"},
			{100: "ar", 2: "smg", 33: "sg"}]:
		_quiet()
		var out: Variant = RoundR.picks_text(picks)
		rows.append([V(picks), T(out), _take()])
		texts.append(out)
	s["picks_text"] = rows
	rows = []
	texts += ["", ",", ",,", "1:ar", "1:ar,3:smg", "3:smg,1:ar", "1:ar,x:smg,3:nuke,200:sg", "+1:ar", "-1:ar", "+3:smg",
		"01:ar", "001:ar", "1:ar:x", "1::ar", " 1:ar", "1 :ar", "1:ar ", "1: ar", "99:ar", "100:ar", "0:ar", "-0:ar",
		"99999999999999999999:ar", "-99999999999999999999:ar", "9223372036854775807:ar", "9223372036854775808:ar",
		"1:ar,1:smg", "3:smg,1:ar,3:sg", "1:,2:ar", ":ar", "1:", ":", "１:ar", "1.5:ar", "1e1:ar", "1:AR",
		",,1:ar,,3:smg,,", "5:ar,3:smg,1:sg", "1:ar;3:smg", "1:é", "\U01F600:ar", "1:ar,\U01F600", "+:ar", "-:ar",
		"+-1:ar", "1-:ar"]
	for text: String in texts:
		for options: Array in [["ar", "smg", "lever", "sg"], [], ["", "ar"], ["ar", "AR", "é"]]:
			_quiet()
			var out: Variant = RoundR.picks_from_text(text, options)
			rows.append([T(text), V(options), V(out), _take()])
	s["picks_from_text"] = rows
	s["facts"] = _round_facts()
	_write("round_rules.json", "scripts/round_rules.gd (RoundRules) at the pin. consts: [name, value] (every const " +
		"of the script). fight_time: [stage2, out, log]. stage_at: [elapsed, out, log]. stage_left, zone_t, " +
		"zone_next: [elapsed, stage2, out, log]. zone_radius_at: [elapsed, start, stage2, out, log]. " +
		"zone_center_at: [elapsed, from, to, stage2, out, log]. zone_start_for: [map_rect, fallback, online, out, " +
		"log]. results_at: [won, out, log]. match_end_step: [t, won, out, log]. break_step: [t, out, log]. " +
		"break_score: [t, before, after, out, log]. round_sub: [r, last, mine, theirs, goal, out, log]. " +
		"pick_round_of: [r, out, log]. pick_span: [r, last, out, log]. cooldown_left: [gun, r, picks, out, log]. " +
		"cooldowns, first_free: [options, r, picks, out, log]. legal_pick: [gun, options, r, picks, out, log]. " +
		"picker_rows: [last, i_pick_first, out, log]. picks_text: [picks, out, log]. picks_from_text: [text, " +
		"options, out, log]. facts: [name, input, value], what tests/round_rules_unit.gd reads of the game's other " +
		"scripts beside RoundRules (arena.gd's and map_builder.gd's constants, HudMinimap.view_m of its rect, " +
		"HudDraw.time_text of the stage clocks it checks).", s)


## What tests/round_rules_unit.gd's checks of RoundRules read of the game's other scripts (their C# ports belong to
## other lanes): arena.gd's and map_builder.gd's constants, HudMinimap.view_m(mr) of _zone_start's rect and
## HudDraw.time_text() of the stage clock values _stage_clock shows (keyed by the seconds stage_left gave).
func _round_facts() -> Array:
	_quiet()
	var arena_code: GDScript = load("res://scripts/arena.gd")
	var map_code: GDScript = load("res://scripts/map_builder.gd")
	var minimap_code: GDScript = load("res://scripts/hud_minimap.gd")
	var draw_code: GDScript = load("res://scripts/hud_draw.gd")
	var loaded := _take()
	if not loaded.is_empty():
		_fail("loading the scripts the facts come from reported %s" % str(loaded))
	var rows := []
	var arena_consts: Dictionary = arena_code.get_script_constant_map()
	for k in ["ROUND_TIME", "PREP_TIME", "PREP_SHORT", "BREAK_TIME", "ZONE_EDGE"]:
		rows.append(["arena." + k, ["nil"], V(arena_consts[k])])
	var map_consts: Dictionary = map_code.get_script_constant_map()
	for k in ["ZONE_START_R", "HX", "HZ"]:
		rows.append(["map_builder." + k, ["nil"], V(map_consts[k])])
	var mr := Rect2(-27.6, -15.6, 55.2, 31.2)
	rows.append(["hud_minimap.view_m", V(mr), V(minimap_code.view_m(mr))])
	for c: Array in [[0.0, RoundR.STAGE2_S], [19.99, RoundR.STAGE2_S], [20.0, RoundR.STAGE2_S], [109.99, RoundR.STAGE2_S],
			[115.0, RoundR.STAGE2_S], [20.0, RoundR.SQUAD_STAGE2_S]]:
		var left: float = RoundR.stage_left(c[0], c[1])
		rows.append(["hud_draw.time_text", V(left), V(draw_code.time_text(left))])
	var stray := _take()
	if not stray.is_empty():
		_fail("the facts reported %s" % str(stray))
	return rows


# --- secure_num.json ---------------------------------------------------------------------------------------------

## The Guard states the cases start from. guard.gd _ready draws _mask_state = randi() | 1 (odd, 32 bits) and _salt =
## randi() | (randi() << 31) (63 bits); next_mask's xorshift then walks through every 64-bit word, so the mask states
## also cover the int64 ends, negatives and 0 (where next_mask starts again at 0x2545F491), and the salts 0, the top
## of 63 bits and -1 (no _ready draws that one; checksum takes whatever salt it gets).
const SN_STATES := [0x6A09E667, 1, 0x2545F491, 0xFFFFFFFF, I64_MAX, I64_MIN, -1, 0, 0x5DEECE66D, -0x61C8864680B583EB]
const SN_SALTS := [0x3C6EF372FE94F82B, 0, 1, 0x7FFFFFFFFFFFFFFF, -1, 0x510E527FADE682D1]
## The bits a memory editor flips: low bits (checksum's mask >> 7 drops seven of the mask's), the 32-bit edges, high
## ones and the whole word.
const SN_BITS := [1, 0x40, 0x7F, 0x80, 0x5A5A, 1 << 31, 1 << 32, 1 << 47, 1 << 60, 1 << 61, -1]


## Numbers as the game hands them to SecureNum (HP, ammo, item counts) and the edges of set_value's
## int(roundf(clampf(v, -1.0e6, 1.0e6) * 1000.0)): the clamp's ends with their neighbours, halves that round away
## from zero, fractions a thousandth cannot hold, NaN of both signs, the infinities, -0.0, and ints (the typed float
## parameter converts them; 2^53 + 1 and the int64 ends have no float of their own).
func _sn_values() -> Array:
	return [0.0, _f64(I64_MIN), 1.0, -1.0, 0.1, 0.2, 0.3, 1.0 / 3.0, -2.0 / 3.0, 0.001, 0.0001, 0.0004, 0.0005,
		_nudge(0.0005, 1), _nudge(0.0005, -1), -0.0005, 0.0015, 0.0025, -0.0025, 0.0125, -0.0125, 1.0005, 2.0005,
		12.3456, 37.5, 162.5, 199.9995, 200.0, 999999.999, 999999.9994, 999999.9995, _nudge(1e6, -1), 1e6,
		_nudge(1e6, 1), 1e6 + 1.0, -1e6, -_nudge(1e6, -1), -_nudge(1e6, 1), -1e6 - 1.0, 1e15, -1e15, 1e300, -1e300,
		5e-324, -5e-324, 1e-300, INF, -INF, NAN, _f64(-0x8000000000000), 0, 30, 200, -5, 1000000, 1000001, -1000001,
		9007199254740993, I64_MAX, I64_MIN]


func _make_secure_num() -> void:
	var pin := _source_commit("scripts/secure_num.gd")
	if pin == "":
		return
	var saved := [guard._mask_state, guard._salt, guard.flags.duplicate()]
	var s := {}
	var rows := []
	var values := _sn_values()
	for i in values.size():
		var state: int = SN_STATES[i % SN_STATES.size()]
		var salt: int = SN_SALTS[i % SN_SALTS.size()]
		guard._mask_state = state
		guard._salt = salt
		guard.flags = PackedStringArray()
		_quiet()
		var n: Variant = SN.new(values[i])
		var made := [str(n._enc), str(n._mask), str(n._chk)]
		var back: Variant = n.value()
		rows.append([V(values[i]), str(state), str(salt)] + made + [V(back), str(guard._mask_state), _take()])
	s["new"] = rows
	rows = []
	var sc := 0
	# run_tests.gd _test_guard's SecureNum checks, one step at a time.
	_sn_op(rows, sc, "guard", [SN_STATES[0], SN_SALTS[0]])
	for step: Array in [["new", [200.0]], ["value", []], ["add", [-37.5]], ["value", []], ["xor", ["_enc", 0x5A5A]],
			["value", []], ["value", []]]:
		_sn_op(rows, sc, step[0], step[1])
	sc += 1
	# weapon_state.gd's ammo (SecureNum.new(0), an int count, one shot at a time) and fighter.gd's HP (hp -= damage).
	_sn_op(rows, sc, "guard", [SN_STATES[1], SN_SALTS[1]])
	_sn_op(rows, sc, "new", [0])
	_sn_op(rows, sc, "set_value", [30])
	for k in 31:
		_sn_op(rows, sc, "add", [-1])
		if k % 10 == 9:
			_sn_op(rows, sc, "value", [])
	_sn_op(rows, sc, "value", [])
	sc += 1
	_sn_op(rows, sc, "guard", [SN_STATES[8], SN_SALTS[5]])
	_sn_op(rows, sc, "new", [])
	_sn_op(rows, sc, "value", [])
	_sn_op(rows, sc, "set_value", [200.0])
	for k in 20:
		_sn_op(rows, sc, "add", [-12.345])
	_sn_op(rows, sc, "value", [])
	sc += 1
	# A memory editor flips bits of each word: a changed word reads 0 and flags "memory" (and the number starts over
	# at 0 with a new mask).
	var i := 0
	for field: String in ["_enc", "_mask", "_chk"]:
		for b: int in SN_BITS:
			_sn_op(rows, sc, "guard", [SN_STATES[i % SN_STATES.size()], SN_SALTS[i % SN_SALTS.size()]])
			for step: Array in [["new", [162.5]], ["xor", [field, b]], ["value", []], ["value", []]]:
				_sn_op(rows, sc, step[0], step[1])
			sc += 1
			i += 1
	# The same bits in the word and its mask leave the number as it was; seven of them also leave the checksum.
	for b: int in [0x5A, 0x7F, 0x80, 1 << 40, 1 << 61]:
		_sn_op(rows, sc, "guard", [SN_STATES[i % SN_STATES.size()], SN_SALTS[i % SN_SALTS.size()]])
		for step: Array in [["new", [77.25]], ["xor", ["_enc", b]], ["xor", ["_mask", b]], ["value", []], ["value", []]]:
			_sn_op(rows, sc, step[0], step[1])
		sc += 1
		i += 1
	# Words set outright: zeroed memory (checksum(0, 0) comes from the salt alone), and a word set to itself.
	for salt: int in [0, SN_SALTS[0], -1]:
		_sn_op(rows, sc, "guard", [SN_STATES[3], salt])
		for step: Array in [["new", [12.5]], ["set", ["_enc", 0]], ["set", ["_mask", 0]], ["set", ["_chk", 0]],
				["value", []], ["value", []]]:
			_sn_op(rows, sc, step[0], step[1])
		sc += 1
	_sn_op(rows, sc, "guard", [SN_STATES[4], SN_SALTS[2]])
	_sn_op(rows, sc, "new", [-3])
	_sn_op(rows, sc, "set", ["_chk", int(_sn._chk)])
	_sn_op(rows, sc, "value", [])
	sc += 1
	# Guard.flag keeps each reason once: a second detection, and one after another reason, warn no more than once.
	_sn_op(rows, sc, "guard", [SN_STATES[5], SN_SALTS[3]])
	for step: Array in [["flag", ["speed"]], ["new", [100]], ["xor", ["_chk", 1]], ["value", []], ["xor", ["_enc", 3]],
			["value", []], ["value", []], ["flag", ["memory"]]]:
		_sn_op(rows, sc, step[0], step[1])
	sc += 1
	# A Guard.tampered listener that reads the number again while it is flagged (flag comes before the reset).
	_sn_op(rows, sc, "guard", [SN_STATES[6], SN_SALTS[4]])
	for step: Array in [["new", [50.0]], ["listen", []], ["xor", ["_enc", 1]], ["value", []], ["unlisten", []],
			["value", []]]:
		_sn_op(rows, sc, step[0], step[1])
	sc += 1
	_sn_op(rows, sc, "guard", [SN_STATES[7], SN_SALTS[0]])
	for step: Array in [["flag", ["memory"]], ["new", [50.0]], ["listen", []], ["xor", ["_mask", 1]], ["value", []],
			["unlisten", []]]:
		_sn_op(rows, sc, step[0], step[1])
	sc += 1
	# Random walks over all of it.
	for seed in [21, 22, 23]:
		var rng := RandomNumberGenerator.new()
		rng.seed = seed
		_sn_op(rows, sc, "guard", [SN_STATES[seed % SN_STATES.size()], SN_SALTS[seed % SN_SALTS.size()]])
		_sn_op(rows, sc, "new", [rng.randf_range(0.0, 200.0)])
		for k in 60:
			var pick := rng.randi_range(0, 99)
			if pick < 30:
				_sn_op(rows, sc, "value", [])
			elif pick < 55:
				_sn_op(rows, sc, "add", [[-1, 1, -0.5, rng.randf_range(-50.0, 50.0), -12.345, 0.001][rng.randi_range(0, 5)]])
			elif pick < 75:
				_sn_op(rows, sc, "set_value", [values[rng.randi_range(0, values.size() - 1)]])
			elif pick < 92:
				_sn_op(rows, sc, "xor", [["_enc", "_mask", "_chk"][rng.randi_range(0, 2)], 1 << rng.randi_range(0, 61)])
			else:
				_sn_op(rows, sc, "new", [values[rng.randi_range(0, values.size() - 1)]])
		sc += 1
	s["ops"] = rows
	# secure_num.gd's range (RAW_MAX): the words set_value makes at and past its clamp's two ends read back unflagged,
	# and so does a NaN's, which set_value keeps as 0 (is_nan before the clamp, on every CPU). Then run_tests.gd
	# _test_guard's checks at the commit, over every bit: one bit of the stored word or of its mask changed, from each
	# of its starting values and from the range's two ends, reads 0 and is flagged. Last, NaNs of other payloads (a
	# signalling one, every bit set), kept as 0 as well.
	rows = []
	var r := 0
	for v: Variant in [1e6, -1e6, 999999.9995, -999999.9995, _nudge(1e6, 1), -_nudge(1e6, 1), 1e6 + 1.0, -1e6 - 1.0,
			1e9, -1e9, 1e300, -1e300, INF, -INF, NAN, _f64(-0x8000000000000)]:
		_sn_range(rows, r, v, "", 0)
		r += 1
	for word: String in ["_enc", "_mask"]:
		for start: float in [200.0, 0.0, -50.0, 1e6, -1e6]:
			for bit in 64:
				_sn_range(rows, r, start, word, 1 << bit)
				r += 1
	for v: Variant in [_f64(0x7FF0000000000001), _f64(-1)]:
		_sn_range(rows, r, v, "", 0)
		r += 1
	s["range"] = rows
	_sn = null
	guard._mask_state = saved[0]
	guard._salt = saved[1]
	guard.flags = saved[2]
	var at := "the pin"
	if pin != PIN:
		at = "%s (a commit after the game's pin %s, caught up; autoload/guard.gd is the same file at both)" % [pin, PIN]
	_write("secure_num.json", ("scripts/secure_num.gd (SecureNum) at %s, with the masks, checksum and flag of the " % at) +
		"Guard autoload (autoload/guard.gd). Ints (the number's words, Guard's _mask_state and _salt) are decimal " +
		"texts. new: [v, mask_state, salt, enc, mask, chk, value, mask_state after, log]: SecureNum.new(v) from that " +
		"Guard state (its flags cleared), the number's _enc, _mask and _chk, then its value(). ops: [scenario, step, " +
		"op, args, result, state, log]: guard [mask_state, salt] sets Guard's state, clears its flags and drops the " +
		"number; flag [reason] is Guard.flag; new [] or [v]; set_value [v]; add [d] is set_value(value() + d) " +
		"(fighter.gd's hp -= damage); value [] gives value(); xor [field, bits] and set [field, x] write the " +
		"number's _enc, _mask or _chk as a memory editor would; listen [] connects a Guard.tampered listener that " +
		"reads the number's value(), unlisten [] disconnects it and gives what it read. state after the op: [enc, " +
		"mask, chk, Guard's mask_state, Guard's flags] (the number's three null before its new). range: [v, " +
		"mask_state, salt, field, bits, raw, value, mask_state after, flags, log]: SecureNum.new(v) from that Guard " +
		"state (its flags cleared), its field (_enc or _mask; \"\" for none) XORed with bits, the raw word " +
		"(_enc ^ _mask) value() then reads, value(), and Guard's mask_state and flags after.", s, pin)


## One row of secure_num.json's range (see _make_secure_num's text).
func _sn_range(rows: Array, r: int, v: Variant, field: String, bits: int) -> void:
	var state: int = SN_STATES[r % SN_STATES.size()]
	var salt: int = SN_SALTS[r % SN_SALTS.size()]
	guard._mask_state = state
	guard._salt = salt
	guard.flags = PackedStringArray()
	_quiet()
	var n: Variant = SN.new(v)
	if field != "":
		n.set(field, int(n.get(field)) ^ bits)
	var raw: int = int(n._enc) ^ int(n._mask)
	var back: Variant = n.value()
	var flags := []
	for f: String in guard.flags:
		flags.append(T(f))
	rows.append([V(v), str(state), str(salt), field, str(bits), str(raw), V(back), str(guard._mask_state), flags,
		_take()])


## One op of secure_num.json's ops on _sn (see _make_secure_num's text).
func _sn_op(rows: Array, scenario: int, op: String, args: Array) -> void:
	_quiet()
	var res: Variant = null
	var shown := []
	match op:
		"guard":
			guard._mask_state = int(args[0])
			guard._salt = int(args[1])
			guard.flags = PackedStringArray()
			_sn = null
			shown = [str(args[0]), str(args[1])]
		"flag":
			guard.flag(args[0])
			shown = [T(args[0])]
		"new":
			_sn = SN.new() if args.is_empty() else SN.new(args[0])
			shown = [] if args.is_empty() else [V(args[0])]
		"set_value":
			_sn.set_value(args[0])
			shown = [V(args[0])]
		"add":
			_sn.set_value(_sn.value() + args[0])
			shown = [V(args[0])]
		"value":
			res = V(_sn.value())
		"xor":
			_sn.set(args[0], int(_sn.get(args[0])) ^ int(args[1]))
			shown = [args[0], str(args[1])]
		"set":
			_sn.set(args[0], int(args[1]))
			shown = [args[0], str(args[1])]
		"listen":
			guard.tampered.connect(_sn_listener)
		"unlisten":
			guard.tampered.disconnect(_sn_listener)
			res = _sn_heard.duplicate()
			_sn_heard.clear()
		_:
			_fail("secure_num: no op " + op)
	var log := _take()
	rows.append([scenario, rows.size(), op, shown, res, _sn_state(), log])


func _sn_listener(_reason: String) -> void:
	_sn_heard.append(V(_sn.value()))


func _sn_state() -> Array:
	var flags := []
	for f: String in guard.flags:
		flags.append(T(f))
	if _sn == null:
		return [null, null, null, str(guard._mask_state), flags]
	return [str(_sn._enc), str(_sn._mask), str(_sn._chk), str(guard._mask_state), flags]


# --- arena_rules.json --------------------------------------------------------------------------------------------

## The int64s match_over_after and last_round take: every side of the round cap (MAX_ROUNDS) and of the best-of
## (2 x goal - 1), negatives, and the int64 ends, where 2 x goal - 1 wraps around.
const AR_ROUNDS := [I64_MIN, -1, 0, 1, 2, 3, 5, 8, 9, 10, 13, I64_MAX]
const AR_GOALS := [I64_MIN, -1, 0, 1, 2, 3, 4, 5, 6, 7, 10, 1 << 62, I64_MAX]
const AR_SCORES := [[0, 0], [1, 0], [4, 4], [5, 1], [1, 5], [6, 3], [-1, -1], [I64_MAX, I64_MIN]]


func _make_arena_rules() -> void:
	var s := {}
	_quiet()
	var consts: Dictionary = ArenaCode.get_script_constant_map()
	var fighter_consts: Dictionary = FighterCode.get_script_constant_map()
	var rows := []
	for k: String in ["MAX_ROUNDS", "ZONE_EDGE", "DUMMY_DISTS", "DUMMY_SIDES"]:
		rows.append([k, V(consts[k])])
	for k: String in ["MAX_HP", "EYE_HEIGHT"]:
		rows.append(["fighter." + k, V(fighter_consts[k])])
	s["consts"] = rows
	var map_consts: Dictionary = MapCode.get_script_constant_map()
	var m: RefCounted = MapCode.new()
	rows = []
	for k: String in ["HX", "HZ"]:
		rows.append(["map_builder." + k, V(map_consts[k])])
	for k: String in ["spawn_a", "spawn_a_yaw", "spawn_b", "spawn_b_yaw", "zone_center"]:
		rows.append(["map_builder." + k, V(m.get(k))])
	s["facts"] = rows
	rows = []
	for r: int in AR_ROUNDS:
		for goal: int in AR_GOALS:
			for sc: Array in AR_SCORES:
				_quiet()
				var out: Variant = ArenaCode.match_over_after(r, sc[0], sc[1], goal)
				rows.append([V(r), V(sc[0]), V(sc[1]), V(goal), V(out), _take()])
	s["match_over_after"] = rows
	var a: Node = ArenaCode.new()
	rows = []
	for g: int in AR_GOALS + [8, 99]:
		a.rounds_to_win = g
		_quiet()
		var out: Variant = a.last_round()
		rows.append([V(g), V(out), _take()])
	s["last_round"] = rows
	rows = []
	for d: Array in _final_inputs():
		for from_host: bool in [true, false]:
			_quiet()
			var out: Variant = ArenaCode.final_from(d, from_host)
			rows.append([V(d), V(from_host), V(out), _take()])
	s["final_from"] = rows
	rows = []
	var victim: Object = FighterCode.new()
	var other: Object = FighterCode.new()
	for cause: String in ["", "gun", "frag", "zone", "fall", "self", "left", "bleed", "melee", "GUN", "Zone", " zone",
			"frag "]:
		for killer: String in ["other", "victim", "none"]:
			victim.last_hit_cause = cause
			var k: Variant = other if killer == "other" else (victim if killer == "victim" else null)
			_quiet()
			var out: Variant = ArenaCode.death_cause(victim, k)
			rows.append([T(cause), killer, V(out), _take()])
	victim.free()
	other.free()
	s["death_cause"] = rows
	s["dummy"] = _dummy_rows(m)
	rows = []
	for base: Vector3 in [Vector3(5, 0, -3), Vector3(1e6, 0, -1e6), Vector3(-0.75, 2, 0.7)]:
		for o: Vector3 in [Vector3(0.35, 9, 0), Vector3(0, 0, 0.35), Vector3(-0.35, 0, 0), Vector3(0.21, 0, 0.28),
				Vector3(0.28, 0, -0.21), Vector3(0.3500001, 0, 0), Vector3(0.3499999, 0, 0), Vector3(0.2474, 0, 0.2475),
				Vector3(0.2475, 0, 0.2475), Vector3(0.1, -4, 0.1), Vector3.ZERO, Vector3(0.5, 0, 0)]:
			var at := base + o
			# dummy_spot()'s "no room to stand there" test, as it is written
			rows.append([V(at), V(base), V(Vector2(at.x - base.x, at.z - base.z).length() > 0.35)])
	for at: Vector3 in [Vector3(NAN, 0, 0), Vector3(0, 0, INF), Vector3(-INF, 0, 0)]:
		rows.append([V(at), V(Vector3.ZERO), V(Vector2(at.x - 0.0, at.z - 0.0).length() > 0.35)])
	s["dummy_room"] = rows
	rows = []
	for fy: float in [0.0, 2.5, -1.25, 1e6]:
		for d: float in [0.0, 0.03, -0.03, 0.0299999, -0.0299999, 0.0300001, 0.02, -0.04, 1.0, NAN]:
			var from := Vector3(0, fy, 0)
			var hit := Vector3(0, fy + d, 0)
			# dummy_spot()'s "the spawn's own level only" test
			rows.append([V(hit.y), V(from.y), V(absf(float(hit.y) - from.y) > 0.03)])
	s["dummy_floor"] = rows
	s["zone_final_for"] = _zone_final_rows(a, m)
	rows = []
	for c: Vector3 in [Vector3.ZERO, Vector3(1, 5, 2), Vector3(-1e6, 0, 1e6)]:
		for rad: float in [3.0, 0.5, 0.0, -1.0, 999.0, INF, NAN, 2.0 / 3.0]:
			for o: Vector3 in [Vector3.ZERO, Vector3(rad, 9, 0), Vector3(0, -9, -rad), Vector3(rad * 0.6, 0, rad * 0.8),
					Vector3(rad, 0, rad), Vector3(rad + 0.001, 0, 0), Vector3(rad * 1.0000001, 0, 0), Vector3(NAN, 0, 0)]:
				a.zone_center = c
				a.zone_radius = rad
				var p := c + o
				_quiet()
				var out: Variant = a.in_zone(p)
				rows.append([V(p), V(c), V(rad), V(out), _take()])
	s["in_zone"] = rows
	rows = []
	var team: Node = TeamCode.new()
	for which: Array in [["arena", a], ["team", team]]:
		var on: Node = which[1]
		for e: float in [-INF, -5.0, _f64(I64_MIN), 0.0, 5e-324, 5.5, 9.999, _nudge(10.0, -1), 10.0, _nudge(10.0, 1), 10.5,
				12.0, 12.5, 15.3, 19.0, 19.99, _nudge(20.0, -1), NAN]:
			on.elapsed = e
			on.zone_warning = "?"
			_quiet()
			on._update_zone(0.0)          # (before the closing: it only sets the warning; no fighter to hurt)
			rows.append([which[0], V(e), T(on.zone_warning), _take()])
	team.free()
	a.free()
	s["zone_warning"] = rows
	_write("arena_rules.json", "scripts/arena.gd's pure functions at the pin, for ArenaRules: what the game's own " +
		"code answers (static functions on the script, the others on arena.gd and team_arena.gd instances made with " +
		"new(), outside the tree). consts: [name, value] (arena.gd's MAX_ROUNDS, ZONE_EDGE, DUMMY_DISTS and " +
		"DUMMY_SIDES, and fighter.gd's MAX_HP and EYE_HEIGHT, which final_from and dummy_spot read). facts: [name, " +
		"value] (map_builder.gd's HX and HZ, and a MapBuilder's spawns, " +
		"their yaws and zone_center). match_over_after: [r, mine, theirs, goal, out, log]. last_round: " +
		"[rounds_to_win, out, log]. final_from: [data, from_host, out, log]. death_cause: [the victim's " +
		"last_hit_cause, the killer (another Fighter, the victim itself or none), out, log]. dummy: [from, yaw, eye, " +
		"ahead, across, the wanted spots in dummy_spot()'s order (DUMMY_SIDES, then DUMMY_DISTS), the ray down " +
		"through the first one (from, to), feet (that spot on the spawn's floor), the sight points of a figure " +
		"standing there], dummy_room: [at, want, no room], " +
		"dummy_floor: [the floor's y, the spawn's y, off its level]: dummy_spot()'s own expressions (its rays and " +
		"navigation are the arena lane's), evaluated by Godot. zone_final_for: [the arena _rng's seed, the seed " +
		"zone_final_for draws from it offline, obstacles, the map's zone_center, out, log]. in_zone: [p, " +
		"zone_center, zone_radius, out, log]. zone_warning: [arena or team, elapsed, zone_warning after " +
		"_update_zone(0.0), log].", s)


## "fin" numbers as the other phone (or a tampered one) could send them: tests/match_unit_check.gd's, each field at
## its bounds and past them as an int and as a float (halves: roundi), every JSON-shaped kind, NaN and the
## infinities, -0.0, huge values and the int64 ends, the wrong sizes; on the host's numbers and on the guest's.
func _final_inputs() -> Array:
	var host := [9, 312.5, 140, 0, 4, 3, 4, 1210, 5, 96, 41]
	var guest := [9, -1, -1, -1, -1, -1, 3, 880, 2, 70, 30]
	var ins: Array = [host, guest, [], host.slice(0, 10), host + [0],
		[9, 312.5, 140, 0, 4, 3, 4, 1210, 5, 96, 97], [9, 312.5, 260, 0, 4, 3, 4, 1210, 5, 96, 41],
		[9, 312.5, 140, 0, 4, 3, 4, 1210, 50, 96, 41], [9, "x", 140, 0, 4, 3, 4, 1210, 5, 96, 41],
		[9, 312.5, 140, 0, 4, 3, -1, 1210, 5, 96, 41], [9, NAN, 140, 0, 4, 3, 4, 1210, 5, 96, 41],
		[9, 312.5, 140, 0, 40, 3, 4, 1210, 5, 96, 41]]
	var by_field := {
		0: [0, -5, 1e300, 9.5],
		1: [0.0, _f64(I64_MIN), -0.001, 3600.0, _nudge(3600.0, 1), 3600, 3601, 12, -1.0, 1e-300],
		2: [0, 200, 201, -1, 200.4, 200.5, -0.4, -0.5, 199.5, 0.49],
		3: [0, 200, 201, -1, 200.5, -0.5],
		4: [0, 9, 10, -1, 9.4, 9.5, -0.5],
		5: [0, 9, 10, -1, 9.5, -0.5],
		6: [0, 18, 19, -1, 18.4, 18.5, -0.5, 5],
		7: [0, 100000, 100001, -1, 100000.4, 100000.5, -0.5],
		8: [0, 41, 42, -1, 41.4, 41.5],
		9: [41, 40, 100000, 100001, 40.5, 41.4],
		10: [0, 5, 4, 96, 97, -1, 96.5, 4.5],
	}
	for i: int in by_field:
		for v: Variant in by_field[i]:
			for base: Array in [host, guest]:
				var d := base.duplicate()
				d[i] = v
				ins.append(d)
	for i: int in [1, 10]:
		for v: Variant in ["312.5", "", true, false, null, [], [1], {}, {"x": 1}, INF, -INF, NAN, 1e300, -1e300, I64_MAX,
				I64_MIN, 9007199254740993]:
			var d := host.duplicate()
			d[i] = v
			ins.append(d)
	return ins


## dummy_spot()'s own lines for spawns of the map and of no map (yaws at the turns' edges, -0.0, far off the
## origin), each spot as it computes it: the eye, straight ahead, across, every wanted spot in its order, the ray
## down through the first one (as if the navigation gave that spot itself) and the sight points of the figure
## standing on it at the spawn's height.
func _dummy_rows(m: RefCounted) -> Array:
	var rows := []
	var spawns: Array = [[m.spawn_a, m.spawn_a_yaw], [m.spawn_b, m.spawn_b_yaw], [Vector3.ZERO, 0.0],
		[Vector3(1.5, 0.25, -3.75), 0.3], [Vector3(-7.2, 2.5, 11.1), -2.9], [Vector3(3, 0, 4), PI], [Vector3(3, 0, 4), -PI],
		[Vector3(0, -0.5, 0), 1e-7], [Vector3(0, 0, 0), _f64(I64_MIN)], [Vector3(2, 0, -2), 4.0 * PI],
		[Vector3(1e6, 0.0, -1e6), 0.75], [Vector3(-12.345, 0.125, 6.789), -1.5707963267948966]]
	for sp: Array in spawns:
		var from: Vector3 = sp[0]
		var yaw: float = sp[1]
		var eye: Vector3 = from + Vector3.UP * FighterCode.EYE_HEIGHT
		var ahead := Vector3(0, 0, -1).rotated(Vector3.UP, yaw)
		var across := ahead.rotated(Vector3.UP, PI * 0.5)
		var wants := []
		for side: float in ArenaCode.DUMMY_SIDES:
			for dist: float in ArenaCode.DUMMY_DISTS:
				wants.append(from + ahead.rotated(Vector3.UP, deg_to_rad(side)) * dist)
		var at: Vector3 = wants[0]
		var feet := at
		feet.y = from.y
		var sight := []
		for h: float in [0.25, 0.9, FighterCode.EYE_HEIGHT, FighterCode.EYE_HEIGHT + 0.25]:
			for w: float in [-0.4, 0.0, 0.4]:
				sight.append(feet + Vector3.UP * h + across * w)
		rows.append([V(from), V(yaw), V(eye), V(ahead), V(across), V(wants), V(at + Vector3.UP * 1.2),
			V(at + Vector3.DOWN * 1.8), V(feet), V(sight)])
	return rows


## zone_final_for(r) offline (the arena's own _rng draws the seed) on obstacles none, everywhere, a few crates, and
## one whose grown edge lies on the first spot tried on each side (Rect2.has_point takes the start and leaves the
## end), for the map's centre at the origin, off it and at -0.0.
func _zone_final_rows(a: Node, m: RefCounted) -> Array:
	var rows := []
	a.online = false
	a.map = m
	var mx: float = MapCode.HX - ArenaCode.ZONE_EDGE - 1.0
	var mz: float = MapCode.HZ - ArenaCode.ZONE_EDGE - 1.0
	for rseed: int in [0, 1, 2, 42, 12345, 20261209, 0xFFFFFFFF, 1 << 32, I64_MAX, I64_MIN, -1, 0x5DEECE66D]:
		var probe := RandomNumberGenerator.new()
		probe.seed = rseed
		var drawn := probe.randi()
		# the first spot it tries (drawn again here only to lay obstacles along its edges)
		var p2 := RandomNumberGenerator.new()
		p2.seed = drawn
		var x0 := p2.randf_range(-mx, mx)
		var z0 := p2.randf_range(-mz, mz)
		var sets: Array = [[], [Rect2(-100, -100, 200, 200)],
			[Rect2(-6, -4, 3, 2), Rect2(4, 1, 2.5, 6), Rect2(-1, -1, 2, 2), Rect2(-15, 8, 6, 1.5), Rect2(10, -12, 1.2, 9)],
			[Rect2(x0 + 1.0, z0 - 3.0, 4.0, 6.0)], [Rect2(x0 - 5.0, z0 - 3.0, 4.0, 6.0)],
			[Rect2(x0 - 2.0, z0 + 1.0, 4.0, 3.0)], [Rect2(x0 - 2.0, z0 - 4.0, 4.0, 3.0)]]
		for obs: Array in sets:
			for c: Vector3 in [Vector3.ZERO, Vector3(2.5, 1.25, -3.75), Vector3(_f64(I64_MIN), 7.0, _f64(I64_MIN))]:
				a._rng.seed = rseed
				m.zone_center = c
				a.obstacles.assign(obs)
				_quiet()
				var out: Variant = a.zone_final_for(1)
				rows.append([V(rseed), V(drawn), V(obs), V(c), V(out), _take()])
	m.zone_center = Vector3.ZERO
	return rows


# --- bot_rules.json ----------------------------------------------------------------------------------------------

## A stand-in for the arena a Bot reads in _zone_pressure: the fight's phase and time, where the zone will be
## (zone_at: the tick's centre and radius, whatever time it is asked for) and the navigation's closest point (the
## point moved by nav_shift).
const BOT_ARENA := "extends Node\nvar phase := 1\nvar elapsed := 0.0\nvar ahead: Array = [Vector3.ZERO, 10.0]\n" + \
	"var nav_shift := Vector3.ZERO\n\n\nfunc zone_at(_t: float) -> Array:\n\treturn ahead\n\n\n" + \
	"func closest_nav_point(p: Vector3) -> Vector3:\n\treturn p + nav_shift\n"


func _make_bot_rules() -> void:
	var s := {}
	_quiet()
	var rows := []
	var cmap: Dictionary = BotCode.get_script_constant_map()
	for k in cmap:
		var v: Variant = cmap[k]
		if v is Dictionary:              # the enum S: its names as Strings
			var d := {}
			for n in v:
				d[String(n)] = v[n]
			v = d
		rows.append([String(k), V(v)])
	s["consts"] = rows
	var b: Node = BotCode.new()
	root.add_child(b)
	b.set_physics_process(false)
	b.set_process(false)
	var added := _take()
	if not added.is_empty():
		_fail("adding a Bot to the tree reported %s" % str(added))
	rows = []
	for d: int in [I64_MIN, -5, -1, 0, 1, 2, 3, 99, I64_MAX]:
		_quiet()
		b.configure(d, null)
		rows.append([V(d), V(b.difficulty), _take()])
	s["configure"] = rows
	rows = []
	b.set_loadout(WeaponsCode.DEFAULT_PICK)
	for cls: String in ["SG", "SMG", "PISTOL", "DMR", "SNIPER", "MELEE", "AR", "LMG", "", "sg", " SG", "SNIPER ", "Sniper",
			"MELEE\n", "É"]:
		b.weapon().def = {"class": cls}
		_quiet()
		var out: Variant = b._range_band()
		rows.append([T(cls), V(out), _take()])
	b.set_loadout(WeaponsCode.DEFAULT_PICK)
	s["range_band"] = rows
	s["face_point"] = _face_rows(b)
	var stub := GDScript.new()
	stub.source_code = BOT_ARENA
	if stub.reload() != OK:
		_fail("the stand-in arena does not compile")
		return
	var ar: Node = stub.new()
	b.arena = ar
	rows = []
	_bot_zone_run(rows, b, ar, "walk_in", 101, Vector3(30, 0.5, 8), 1.0 / 30.0, 240, 4.5,
		func(_i: int) -> Array: return [Vector3.ZERO, 20.0], Vector3.ZERO, 0)
	_bot_zone_run(rows, b, ar, "shrink", 202, Vector3(-25, 0.0, -10), 0.05, 220, 5.0,
		func(i: int) -> Array: return [Vector3.ZERO.lerp(Vector3(6, 0, -4), i / 219.0), lerpf(26.0, 0.5, i / 219.0)],
		Vector3.ZERO, 0)
	_bot_zone_run(rows, b, ar, "stuck", 303, Vector3(24, 0, -3), 0.125, 130, 0.0,
		func(_i: int) -> Array: return [Vector3.ZERO, 15.0], Vector3.ZERO, 37)
	_bot_zone_run(rows, b, ar, "hold", 404, Vector3(6, 1.0, 3), 1.0 / 30.0, 150, 3.0,
		func(i: int) -> Array: return [Vector3(2, 0, -1), lerpf(2.4, 1.0, i / 149.0)], Vector3(0.3, 0, -0.2), 0)
	_bot_zone_run(rows, b, ar, "turns", 505, Vector3(40, 0, 0), 0.5, 60, 0.0,
		func(_i: int) -> Array: return [Vector3.ZERO, 25.0], Vector3.ZERO, 0)
	_bot_zone_edges(rows, b, ar)
	s["zone_pressure"] = rows
	b.free()
	ar.free()
	_write("bot_rules.json", "scripts/bot.gd's pure maths at the pin, for BotRules: what a real Bot answers (in " +
		"the tree, its physics off, its arena a stand-in). consts: [name, value] (every const of the script; the " +
		"enum S as {name: value}). configure: [diff, difficulty, log]. range_band: [the gun's class, out, log]. " +
		"face_point: [eye_position(), point, p.turn, speed_mult, delta, aim_yaw, aim_pitch, out, aim_yaw after, " +
		"aim_pitch after, log]. zone_pressure: [scenario, its rng seed, step, op, position, delta, the zone's centre " +
		"and radius zone_at gives, the navigation's shift, out, then the bot's _zone_goal, _zone_hold, _zone_best, " +
		"_zone_progress_t, _zone_turn, _zone_goal_timer and rng.state after it, log]: op tick calls " +
		"_zone_pressure(delta) with the bot at position; op stuck zeroes _zone_goal_timer as _check_stuck does " +
		"(its inputs nil). Each scenario starts from a new bot's zone state (bot.gd's initial values) with rng.seed " +
		"set to its seed.", s)


## _face_point on the bot `b` from its eye: the point on the eye and just around 0.05 m from it, straight up, down
## and behind, across +-PI, the grenade's instant turn, no time, a negative time, an aim far past +-PI, NaN and
## the infinities; then 300 random turns at the levels' rates.
func _face_rows(b: Node) -> Array:
	var rows := []
	var p0 := Vector3(1, 0, 2)
	var e0 := p0 + Vector3.UP * 1.6
	var f := 1.0 / 60.0
	var t := e0 + Vector3(3, 1, -8)
	# [position, point, p.turn, speed_mult, delta, aim_yaw, aim_pitch]
	var cases: Array = [[p0, e0, 150.0, 1.0, f, 0.3, -0.1], [p0, e0 + Vector3(0.049, 0, 0), 150.0, 1.0, f, 0.3, -0.1],
		[p0, e0 + Vector3(0.05, 0, 0), 150.0, 1.0, f, 0.3, -0.1], [p0, e0 + Vector3(0, 10, 0), 185.0, 1.0, 0.1, 0.0, 0.0],
		[p0, e0 + Vector3(0, -10, 0), 185.0, 1.0, 0.1, 0.0, 0.0], [p0, e0 + Vector3(0, 0, 10), 380.0, 1.0, f, 0.0, 0.0],
		[p0, e0 + Vector3(-0.01, 0, 10), 380.0, 1.0, f, 3.1, 0.0], [p0, e0 + Vector3(0.01, 0, 10), 380.0, 1.0, f, -3.1, 0.0],
		[p0, t, 150.0, 100.0, 1.0, 0.0, 0.0], [p0, t, 150.0, 0.5, 0.0, 0.2, 0.1], [p0, t, 0.0, 1.0, f, 0.2, 0.1],
		[p0, t, 150.0, 1.0, -0.5, 0.2, 0.1], [p0, t, 150.0, 1.0, f, 20.0, -3.0], [p0, t, 150.0, 1.0, f, NAN, 0.0],
		[p0, Vector3(NAN, 0, 0), 150.0, 1.0, f, 0.2, 0.1], [p0, Vector3(INF, 0, 0), 150.0, 1.0, f, 0.2, 0.1],
		[Vector3(1e6, 0, -1e6), Vector3(1e6 + 5, 3, -1e6 - 5), 185.0, 0.8, f, 1.0, 0.0]]
	var g := RandomNumberGenerator.new()
	g.seed = 20261209
	for i in 300:
		var pos := Vector3(g.randf_range(-30, 30), g.randf_range(0, 5), g.randf_range(-30, 30))
		var to := pos + Vector3(g.randf_range(-40, 40), g.randf_range(-6, 8), g.randf_range(-40, 40))
		cases.append([pos, to, [150.0, 185.0, 380.0][i % 3], [0.5, 0.6, 0.8, 1.0, 100.0][i % 5],
			[1.0 / 60.0, 0.1, 1.0 / 30.0, 0.25][i % 4], g.randf_range(-7, 7), g.randf_range(-1.5, 1.5)])
	for c: Array in cases:
		b.global_position = c[0]
		b.p = {"turn": c[2]}
		b.aim_yaw = c[5]
		b.aim_pitch = c[6]
		var eye: Vector3 = b.eye_position()
		_quiet()
		var out: Variant = b._face_point(c[1], c[4], c[3])
		rows.append([V(eye), V(c[1]), V(c[2]), V(c[3]), V(c[4]), V(c[5]), V(c[6]), V(out), V(b.aim_yaw), V(b.aim_pitch),
			_take()])
	return rows


## A new bot's zone state (bot.gd's own initial values) and its rng seeded with `rseed`.
func _bot_zone_fresh(b: Node, rseed: int) -> void:
	b._zone_goal = Vector3.INF
	b._zone_hold = false
	b._zone_best = INF
	b._zone_progress_t = 0.0
	b._zone_turn = 0.0
	b._zone_goal_timer = 0.0
	b.rng.seed = rseed


func _bot_zone_state(b: Node) -> Array:
	return [V(b._zone_goal), V(b._zone_hold), V(b._zone_best), V(b._zone_progress_t), V(b._zone_turn),
		V(b._zone_goal_timer), V(b.rng.state)]


## One scenario of _zone_pressure: `steps` ticks of `delta` s from `start`, the zone `ahead.call(tick)` gives
## [centre, radius] at each one, the bot walking `speed` m/s straight toward its goal (0: it stays), its goal timer
## zeroed before every `stuck_every`-th tick as _check_stuck zeroes it (0: never).
func _bot_zone_run(rows: Array, b: Node, ar: Node, name: String, rseed: int, start: Vector3, delta: float,
		steps: int, speed: float, ahead: Callable, shift: Vector3, stuck_every: int) -> void:
	_bot_zone_fresh(b, rseed)
	ar.nav_shift = shift
	var pos := start
	var n := 0
	for i in steps:
		if stuck_every > 0 and i > 0 and i % stuck_every == 0:
			_quiet()
			b._zone_goal_timer = 0.0
			rows.append([name, V(rseed), n, "stuck", V(null), V(null), V(null), V(null), V(null), V(null)] +
				_bot_zone_state(b) + [_take()])
			n += 1
		var z: Array = ahead.call(i)
		ar.ahead = z
		b.global_position = pos
		_quiet()
		var ret: Variant = b._zone_pressure(delta)
		rows.append([name, V(rseed), n, "tick", V(pos), V(delta), V(z[0]), V(z[1]), V(shift), V(ret)] +
			_bot_zone_state(b) + [_take()])
		n += 1
		if speed > 0.0 and b._zone_goal != Vector3.INF:
			var to: Vector3 = b._zone_goal - pos
			to.y = 0.0
			var stepm := speed * delta
			pos = b._zone_goal if to.length() <= stepm else pos + to.normalized() * stepm
			pos.y = start.y


## Single ticks at the edges, one after the other on one state: the boundaries of `need` (r - min(ZONE_MARGIN,
## 0.3 r)) and of the hold (ZONE_HOLD_R, ZONE_STEP_M), a zone of radius 0 and below, INF and NaN, -0.0, far off the
## origin, no time and a negative time.
func _bot_zone_edges(rows: Array, b: Node, ar: Node) -> void:
	var rseed := 606
	_bot_zone_fresh(b, rseed)
	ar.nav_shift = Vector3(-0.125, 0, 0.5)
	var z0 := _f64(I64_MIN)
	var ticks: Array = [[Vector3(1, 0, 1), 0.1, Vector3.ZERO, 20.0], [Vector3(7.5, 0, 0), 0.1, Vector3.ZERO, 10.0],
		[Vector3(7.5000005, 0, 0), 0.1, Vector3.ZERO, 10.0], [Vector3(3.5, 0, 0), 0.1, Vector3.ZERO, 5.0],
		[Vector3(3.6, 0, 0), 0.1, Vector3.ZERO, 5.0], [Vector3(1.49, 0.5, 0), 0.1, Vector3.ZERO, 3.0],
		[Vector3(1.5, 0.5, 0), 0.1, Vector3.ZERO, 3.0], [Vector3(2.2, 0, 0), 0.1, Vector3.ZERO, 3.0],
		[Vector3(2.0, 0, 0), 0.1, Vector3.ZERO, 3.0], [Vector3(2.1, 0, 0), 0.1, Vector3.ZERO, _nudge(3.0, 1)],
		[Vector3(0.5, 0.25, 0), 0.1, Vector3.ZERO, 0.0], [Vector3(3, 0, 0), 0.1, Vector3.ZERO, -1.0],
		[Vector3(100, 0, 0), 0.1, Vector3.ZERO, INF], [Vector3(100, 0, 0), 0.1, Vector3.ZERO, NAN],
		[Vector3(z0, 0, 10), 0.1, Vector3(z0, 0, z0), 4.0], [Vector3(z0, 0, 10), 0.0, Vector3(z0, 0, z0), 4.0],
		[Vector3(z0, 0, 10), -3.0, Vector3(z0, 0, z0), 4.0], [Vector3(1e6, 0, 1e6), 0.1, Vector3.ZERO, 20.0],
		[Vector3(1e6, 0, 1e6), 2.5, Vector3.ZERO, 20.0], [Vector3(-30, 0, 0.001), 0.1, Vector3(-30, 0, 0), 4.0],
		[Vector3(9, 0, 9), 0.1, Vector3(1, 0, 1), 1e-300], [Vector3(9, 0, 9), 0.1, Vector3(1, 0, 1), 8.0]]
	var n := 0
	for t: Array in ticks:
		ar.ahead = [t[2], t[3]]
		b.global_position = t[0]
		_quiet()
		var ret: Variant = b._zone_pressure(t[1])
		rows.append(["edges", V(rseed), n, "tick", V(t[0]), V(t[1]), V(t[2]), V(t[3]), V(ar.nav_shift), V(ret)] +
			_bot_zone_state(b) + [_take()])
		n += 1
