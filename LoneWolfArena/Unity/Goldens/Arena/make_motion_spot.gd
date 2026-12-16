extends "res://scripts/arena.gd"
## make_motion.gd's and make_zone.gd's arena: arena.gd without its match (no map of its own, HUD, fighters or
## phases), so only what they call runs: dummy_spot() and closest_nav_point() over the map and navigation
## make_motion.gd hands it, the zone's functions (zone_final_for, _reset_zone, _update_zone) over make_zone.gd's map.
## Both load it at run time, once the game's autoloads exist (arena.gd's code uses them).


func _ready() -> void:
	pass


func _physics_process(_delta: float) -> void:
	pass


func _exit_tree() -> void:
	pass
