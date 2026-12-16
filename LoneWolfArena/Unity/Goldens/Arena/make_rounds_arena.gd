extends "res://scripts/arena.gd"
## make_rounds.gd's arena: arena.gd as it is but for four functions. _ready and _exit_tree do nothing (make_rounds.gd
## puts the map, the zone, the fighters and the recording HUD in place as _ready and _spawn_fighters would, and calls
## _physics_process by hand); _show_results only notes the tick it came at (the results are unity/arena's next part);
## _on_weapon_picked applies the pick without Game.save_settings (the golden writes nothing into the user folder).
## make_rounds.gd loads it at run time, once the game's autoloads exist (arena.gd's code uses them).

var ticks := 0              # _physics_process calls so far (make_rounds.gd counts them)
var results_tick := -1      # the tick _show_results came at (-1: not yet)


func _ready() -> void:
	pass


func _exit_tree() -> void:
	pass


func _show_results() -> void:
	if results_tick < 0:
		results_tick = ticks
	_results_open = true


func _on_weapon_picked(id: String) -> void:
	if not Weapons.DEFS.has(id):
		id = Weapons.DEFAULT_PICK
	_apply_pick(legal_pick(id))
