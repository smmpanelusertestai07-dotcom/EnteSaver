extends Node
## The download site's screenshots (server/dl/tools/make_site.py makes the site's pictures from
## them): the lobby tour (tests/shots_lobby.gd), then the HUD tour (tests/shots_hud.gd), played as
## they are, with two things a player never sees in those frames held away on every frame:
## - the FPS counter: the game has none (Game.FIXED_SETTINGS); the HUD tour turns it on for itself;
## - the lobby's wallet bar (COINS and DIAMONDS): the download site never shows money.
## The tours' own checks run and are logged as usual; the ones about the FPS counter or the wallet
## bar can fail here, by design, so this tour fails only when a tour cannot be played at all.
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_site.gd

const TOURS := ["res://tests/shots_lobby.gd", "res://tests/shots_hud.gd"]


## Runs last on every frame (after the HUD's and the lobby's own _process), so what it holds away
## is away when the frame is drawn.
class PlayerView extends Node:
	func _init() -> void:
		name = "SiteShotsPlayerView"
		process_mode = Node.PROCESS_MODE_ALWAYS
		process_priority = 4096

	func _process(_delta: float) -> void:
		if bool(Game.settings.get("show_fps", false)):
			Game.settings.show_fps = false
		for bar in get_tree().root.find_children("WalletBar", "Control", true, false):
			(bar as Control).visible = false


func run(at: Node) -> int:
	var view := PlayerView.new()
	get_tree().root.add_child.call_deferred(view)
	await at.wait(0.2)
	for i in TOURS.size():
		var scr: Script = load(TOURS[i])
		if scr == null:
			at.log_line("SITE SHOTS: cannot load " + TOURS[i])
			return 2
		if i > 0:
			Game.goto_lobby()            # each tour starts from the lobby, as when it runs alone
			await at.wait(2.0)
		var tour: Node = scr.new()
		add_child(tour)
		var code: Variant = await tour.call("run", at)
		at.log_line("SITE SHOTS: %s returned %s" % [TOURS[i], str(code)])
		tour.queue_free()
	view.queue_free()
	at.log_line("SITE SHOTS DONE")
	return 0
