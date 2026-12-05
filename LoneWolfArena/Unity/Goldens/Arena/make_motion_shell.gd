extends "res://scripts/map_builder.gd"
## make_motion.gd's map builder: map_builder.gd as it is, recording every box collider it makes (_collider)
## with the part of the build it came from: "floor" (_floor), "wall" (_wall_run), "shell" (the rest of
## _shell_half: the alcoves' ceilings, the lintels, columns, doors, cabinets) or "" (the layout's pieces).
## make_motion.gd loads it at run time, once the game's autoloads exist (map_builder.gd's code uses them).

var rows: Array = []                    # [part, size, transform], in the order the build makes them
var _parts: Array[String] = []


func _floor() -> void:
	_parts.push_back("floor")
	super()
	_parts.pop_back()


func _shell_half() -> void:
	_parts.push_back("shell")
	super()
	_parts.pop_back()


func _wall_run(a: Vector3, b: Vector3, n: Vector3) -> void:
	_parts.push_back("wall")
	super(a, b, n)
	_parts.pop_back()


func _collider(size: Vector3, xf: Transform3D, footprint := true) -> void:
	super(size, xf, footprint)
	rows.append(["" if _parts.is_empty() else _parts.back(), size, xf])
