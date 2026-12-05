extends SceneTree
## THE CLOUD FIELDS GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/cloud_fields.txt; read by the
## relay lane's CloudFieldsTests): every signal, const, var and static var scripts/cloud.gd declares, at the
## Godot pin the port reads (PIN), with its line, its Godot type and its value as Godot gives it (a const's
## value; a var's value in a new Cloud, before _ready). Cloud.cs (the relay lane's: PLAN 3.3) must declare
## every one of them, by the mirror naming rule, with the same type and the same value: the test finds what is
## missing, misspelt, of another type or of another value, and what Cloud.cs declares that cloud.gd does not.
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_cloud_fields.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere).
## --check writes nothing: it makes the file again and fails when it differs. Exit code: 0 ok; 1 a
## difference, or cloud.gd's declarations and Godot's own lists of them disagree; 2 usage.
## WHEN THE PIN MOVES past a change to scripts/cloud.gd: set PIN, run it, review the diff, and make Cloud.cs
## (and the partial file that uses a changed name) follow.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it
## cannot name Cloud.)
##
## The file: a header ("#" lines), then one line per declaration in cloud.gd's order, tab-separated:
##   signal  line=<n>  name=<name>  args=<arg>:<type>,...
##   const   line=<n>  name=<NAME>  type=<Godot type of the value>  value=<the value>
##   var     line=<n>  name=<name>  type=<declared type>  [class=<class>]  [elem=<array element type>]
##           [getter=1]  value=<the value in a new Cloud>
##   static  line=<n>  name=<name>  type=...  (as var; the value before any code ran)
## A value is JSON.stringify(value, "", false, true) (no key sorting: a Dictionary's own order; floats in full),
## except a PackedByteArray (bytes:<hex>) and an object (null, or object:<class>). A var with a getter
## (friend_requests: Game.profile.friend_in) is not read.

const PIN := "19eeff1"
const OUT := "cloud_fields.txt"
const SRC := "res://scripts/cloud.gd"

var _out := ""
var _check := false


func _initialize() -> void:
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_cloud_fields.gd -- <out folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	var script: GDScript = load(SRC)
	var text := FileAccess.get_file_as_string(SRC)
	var decls := _declarations(text)       # [kind, name, line, the line's text], in the file's order
	var signals := {}
	for s: Dictionary in script.get_script_signal_list():
		signals[String(s.name)] = s
	var consts: Dictionary = script.get_script_constant_map()
	var props := {}
	for p: Dictionary in script.get_script_property_list():
		if int(p.usage) & PROPERTY_USAGE_SCRIPT_VARIABLE:
			props[String(p.name)] = p
	var bad := PackedStringArray()
	var seen := {}
	var lines := PackedStringArray()
	var counts := {"signal": 0, "const": 0, "var": 0, "static": 0}
	var cloud: Object = script.new()       # (a Node not in the tree: _ready never runs)
	for d: Array in decls:
		var kind: String = d[0]
		var name: String = d[1]
		var line: int = d[2]
		if seen.has(name):
			bad.append("%s declared twice (line %d)" % [name, line])
		seen[name] = true
		counts[kind] += 1
		var f := ["line=%d" % line, "name=" + name]
		if kind == "signal":
			if not signals.has(name):
				bad.append("signal %s (line %d): not in get_script_signal_list()" % [name, line])
				continue
			var args := PackedStringArray()
			for a: Dictionary in signals[name].args:
				args.append("%s:%s" % [a.name, _type_name(int(a.type), String(a.get("class_name", "")))])
			f.append("args=" + ",".join(args))
		elif kind == "const":
			if not consts.has(name):
				bad.append("const %s (line %d): not in get_script_constant_map()" % [name, line])
				continue
			var v: Variant = consts[name]
			f.append("type=" + type_string(typeof(v)))
			f.append("value=" + _value(v))
		else:
			var p: Dictionary = props.get(name, {})
			if kind == "var" and p.is_empty():
				bad.append("var %s (line %d): not in get_script_property_list()" % [name, line])
				continue
			if p.is_empty():                       # a static var Godot does not list: its type from the text
				f.append("type=" + _static_type(String(d[3])))
			else:
				f.append("type=" + _type_name(int(p.type), ""))
				if int(p.type) == TYPE_OBJECT:
					f.append("class=" + String(p.class_name))
				if int(p.type) == TYPE_ARRAY and int(p.hint) == PROPERTY_HINT_ARRAY_TYPE:
					f.append("elem=" + String(p.hint_string))
			if String(d[3]).strip_edges().ends_with(":"):     # a var with a getter (friend_requests)
				f.append("getter=1")
			else:
				f.append("value=" + _value(script.get(name) if kind == "static" else cloud.get(name)))
		lines.append(kind + "\t" + "\t".join(f))
	for n: String in signals:
		if not seen.has(n):
			bad.append("signal %s: Godot lists it, the text does not declare it" % n)
	for n: String in consts:
		if not seen.has(n):
			bad.append("const %s: Godot lists it, the text does not declare it" % n)
	for n: String in props:
		if not seen.has(n):
			bad.append("var %s: Godot lists it, the text does not declare it" % n)
	if cloud is Node:
		(cloud as Node).free()
	if not bad.is_empty():
		for b in bad:
			printerr("make_cloud_fields: " + b)
		return 1
	var head := PackedStringArray([
		"# The declarations of scripts/cloud.gd at the Godot pin %s (Godot %s), made by make_cloud_fields.gd:" \
			% [PIN, Engine.get_version_info().string],
		"# %d lines; %d signals, %d consts, %d vars, %d static vars. Fields: tab-separated (make_cloud_fields.gd's header)." \
			% [text.split("\n").size() - (1 if text.ends_with("\n") else 0), counts.signal, counts.const, counts.var, counts.static],
	])
	var body := "\n".join(head) + "\n" + "\n".join(lines) + "\n"
	var path := _out.path_join(OUT)
	if _check:
		var old := FileAccess.get_file_as_string(path)
		if old != body:
			printerr("make_cloud_fields: %s differs from what Godot gives now (run it without --check and review the diff)" % OUT)
			return 1
		print("make_cloud_fields: %s is what Godot gives (%d declarations)" % [OUT, lines.size()])
		return 0
	var file := FileAccess.open(path, FileAccess.WRITE)
	if file == null:
		printerr("make_cloud_fields: cannot write " + path)
		return 1
	file.store_string(body)
	file.close()
	print("make_cloud_fields: wrote %s (%d declarations)" % [OUT, lines.size()])
	return 0


## Every top-level signal, const, var and static var of the text, in order: [kind, name, line, text].
func _declarations(text: String) -> Array:
	var rx := RegEx.create_from_string("^(signal|const|var|static var)\\s+([A-Za-z_][A-Za-z0-9_]*)")
	var out: Array = []
	var n := 0
	for l in text.split("\n"):
		n += 1
		var m := rx.search(l)
		if m == null:
			continue
		var kind := m.get_string(1)
		out.append(["static" if kind == "static var" else kind, m.get_string(2), n, l])
	return out


func _type_name(t: int, cls: String) -> String:
	if t == TYPE_NIL:
		return "Variant"
	if t == TYPE_OBJECT and cls != "":
		return cls
	return type_string(t)


## A static var's declared type (`static var _x: RegEx = null`, `static var y := true`).
func _static_type(line: String) -> String:
	var m := RegEx.create_from_string("^static var\\s+\\w+\\s*:\\s*([A-Za-z0-9_\\[\\]]+)").search(line)
	if m != null:
		return m.get_string(1)
	var v := RegEx.create_from_string(":=\\s*(.+?)\\s*(#.*)?$").search(line)
	if v != null:
		return type_string(typeof(str_to_var(v.get_string(1))))
	return "Variant"


func _value(v: Variant) -> String:
	match typeof(v):
		TYPE_PACKED_BYTE_ARRAY:
			return "bytes:" + (v as PackedByteArray).hex_encode()
		TYPE_OBJECT:
			if v == null:
				return "null"
			var s: Script = (v as Object).get_script()
			return "object:" + (String(s.get_global_name()) if s != null else (v as Object).get_class())
	return JSON.stringify(v, "", false, true)
