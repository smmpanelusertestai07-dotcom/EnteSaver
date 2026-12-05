extends "res://scripts/arena.gd"
## make_motion.gd's arena: arena.gd without its match (no map of its own, HUD, fighters or phases), so only
## dummy_spot() and closest_nav_point() run, over the map and navigation make_motion.gd hands it.
## make_motion.gd loads it at run time, once the game's autoloads exist (arena.gd's code uses them).


func _ready() -> void:
	pass


func _physics_process(_delta: float) -> void:
	pass


func _exit_tree() -> void:
	pass
