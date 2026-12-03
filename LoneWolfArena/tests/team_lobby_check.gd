extends Node
## DUO / SQUAD / DUEL in the lobby (WP-B1; the mode page and the TEAM box of 1.12), one copy of the
## game, run by tools/qa/run_checks.sh with LW_FILL_S=3 and a relay that is never there
## (LW_MQTT_URL=ws://127.0.0.1:9: nothing leaves the machine). Real taps where a player taps:
## - a team match left over is cleared when the lobby opens;
## - the mode page (the mode card opens it): LONE WOLF's card first, then TRAINING GROUND's, no size
##   or level chips on them; a tap on a card picks that mode and goes back to the lobby; LONE WOLF's
##   DUEL tick picks DUEL and SOLO again and keeps the page open, and from TRAINING GROUND SQUAD it
##   picks LONE WOLF DUEL (START: INVITE A FRIEND TO DUEL), never TRAINING GROUND played 1 vs 1;
## - the mode card's TEAM box (the team-type icon at its right end): just above the card and as wide
##   as it; TRAINING GROUND's tiles SOLO / DUO / SQUAD and EASY / NORMAL / HARD, LONE WOLF's SOLO /
##   DUO / SQUAD / DUEL; a tile picks at once and the box stays open on the new choice; a tap outside
##   and Android back close it and change nothing; hidden in a search;
## - the mode card's lines in LONE WOLF and TRAINING GROUND (the GROUP bar that replaced the TEAM bar
##   in 1.5 has its own check: tests/group_lobby_check.gd);
## - DUEL with no friend in the group: START dimmed with INVITE A FRIEND TO DUEL, a tap on it opens
##   the social panel's friends;
## - a stand-in TEAM INVITE (Cloud._incoming with a team) shows TEAM INVITE; DECLINE closes it;
## - START in LONE WOLF SOLO clears a team match left over (the 1 vs 1 QUICK MATCH); the podium's
##   "+" plate hides during that search and during the DUO one;
## - LONE WOLF x DUO searches real players only (Cloud's search: the search tab PLAYERS 1/4, no bots, no
##   match against bots ever); CANCEL stops it;
## - TRAINING GROUND x SQUAD loads scenes/team_arena.tscn with eight fighters' roster;
## - the mode page's TRAINING button loads the target dummy at once; the lobby after it has the
##   dummy off and the mode card as it was;
## - every touch target on the way is at least 56 px.
## Screenshots when run through tools/qa/capture.sh (script:res://tests/team_lobby_check.gd).
## Prints "TEAM LOBBY CHECK DONE bad=N".

var bad := 0
var at: Node


func run(autotest: Node) -> int:
	at = autotest
	Game.settings.difficulty = 1
	Game.profile.name_set = true         # (no first-start name prompt over the lobby)
	Game.practice = false
	Game.mode = "training"
	Game.set_team_type("solo")
	if not await _until(func() -> bool: return get_tree().current_scene is Lobby, 30.0):
		return _done("the lobby never came up")
	# A team match left over from before is cleared when a lobby opens.
	Game.team_match = TeamArena.offline_match(2, "training", 1)
	var first := get_tree().current_scene
	Game.goto_lobby()
	var lobby := await _new_lobby(first)
	if lobby == null:
		return _done("the lobby did not open again")
	if not Game.team_match.is_empty():
		_fail("a lobby that opens keeps an old team match")
	await at.wait(0.5)
	await _select_mode(lobby)
	await _size_box(lobby)
	await _mode_lines(lobby)
	await _duel_gate(lobby)
	await _team_invite(lobby)
	await _quick_clears(lobby)
	await _team_search(lobby)
	lobby = await _training_squad(lobby)
	if lobby:
		await _training_dummy(lobby)
	Game.set_team_type("solo")
	Game.mode = "training"
	return _done("")


## The mode page: LONE WOLF's card left of TRAINING GROUND's, no chips on them, 56 px targets; a tap on
## a card picks its mode and closes the page; LONE WOLF's DUEL tick picks DUEL (and SOLO again) and
## keeps the page open; from TRAINING GROUND SQUAD the tick picks LONE WOLF DUEL.
func _select_mode(lobby: Lobby) -> void:
	var card := lobby.find_child("ModeCard", true, false) as Control
	await _tap(card)
	await at.wait(0.5)
	var popup := lobby.dialogs.modal
	if popup == null:
		_fail("the mode card does not open SELECT MODE")
		return
	var lw := popup.find_child("Mode_lonewolf", true, false) as Control
	var tg := popup.find_child("Mode_training", true, false) as Control
	if lw == null or tg == null or lw.get_global_rect().position.x >= tg.get_global_rect().position.x:
		_fail("the mode page does not show LONE WOLF's card first, then TRAINING GROUND's")
		return
	for b in popup.find_children("*", "BaseButton", true, false):
		var bn := String(b.name)
		if bn.begins_with("Size_") or bn.begins_with("Diff_"):
			_fail("the mode page still has a chip: %s" % bn)
	_touch_ok(popup)
	await at.shot("t01_mode_page")
	await _tap_card(lw)
	if Game.mode != "lonewolf" or lobby.dialogs.modal != null or _text(card, "ModeName") != "LONE WOLF":
		_fail("a tap on LONE WOLF's card does not pick it and go back to the lobby (%s)" % _text(card, "ModeName"))
	await _tap(card)
	await at.wait(0.5)
	popup = lobby.dialogs.modal
	var tick := popup.find_child("DuelTick", true, false) as Control if popup else null
	await _tap(tick)
	await at.wait(0.3)
	if Game.team_type() != "duel" or lobby.dialogs.modal != popup or not Game.duel:
		_fail("the DUEL tick does not pick DUEL (and keep the page open): %s" % Game.team_type())
	await at.shot("t02_mode_page_duel")
	await _tap(tick)
	await at.wait(0.3)
	if Game.team_type() != "solo":
		_fail("the DUEL tick does not go back to SOLO: %s" % Game.team_type())
	await _tap_card(popup.find_child("Mode_training", true, false) as Control if popup else null)
	if Game.mode != "training" or lobby.dialogs.modal != null or _text(card, "ModeName") != "TRAINING GROUND":
		_fail("a tap on TRAINING GROUND's card does not pick it")
	# From TRAINING GROUND SQUAD the DUEL tick picks LONE WOLF too (saved; the lobby's card follows):
	# never TRAINING GROUND played 1 vs 1 with a DUEL flag that START does not play.
	Game.set_team_type("squad")
	Game.save_settings()
	lobby._refresh_mode()
	await _tap(card)
	await at.wait(0.5)
	popup = lobby.dialogs.modal
	tick = popup.find_child("DuelTick", true, false) as Control if popup else null
	await _tap(tick)
	await at.wait(0.3)
	var why := lobby.start_btn.get_node_or_null(^"StartReason") as Label
	if Game.mode != "lonewolf" or Game.team_type() != "duel" or popup == null or lobby.dialogs.modal != popup \
			or _text(card, "ModeName") != "LONE WOLF" or why == null or not why.visible or why.text != "INVITE A FRIEND TO DUEL":
		_fail("the DUEL tick from TRAINING GROUND SQUAD does not pick LONE WOLF DUEL (and keep the page open): %s %s, the card %s" % [
			Game.mode, Game.team_type(), _text(card, "ModeName")])
	await _tap(tick)
	await at.wait(0.3)
	if Game.mode != "lonewolf" or Game.team_type() != "solo":
		_fail("the DUEL tick does not untick to LONE WOLF SOLO: %s %s" % [Game.mode, Game.team_type()])
	await _tap_card(popup.find_child("Mode_training", true, false) as Control if popup else null)
	if Game.mode != "training" or Game.team_type() != "solo" or lobby.dialogs.modal != null:
		_fail("a tap on TRAINING GROUND's card after the DUEL tick does not pick TRAINING GROUND SOLO: %s %s" % [Game.mode, Game.team_type()])


## The mode card's TEAM box: the icon at the card's right end opens it just above the card and as
## wide as it; TRAINING GROUND's tiles (sizes and the bot's level) and LONE WOLF's (with DUEL); a tile
## picks at once and the box stays open on the new choice; a tap outside and Android back close it
## and change nothing. Tiles and the icon are at least 56 px.
func _size_box(lobby: Lobby) -> void:
	var card := lobby.mode_card
	var fig := card.find_child("SizeBoxButton", true, false) as Control
	if fig == null or not fig.is_visible_in_tree() or fig.size.x < UI.TOUCH_MIN or fig.size.y < UI.TOUCH_MIN:
		_fail("the mode card has no 56 px team-type icon")
		return
	await _tap(fig)
	await at.wait(0.4)
	var box := lobby.dialogs.size_box
	var panel := box.find_child("SizeBoxPanel", true, false) as Control if box else null
	if panel == null:
		_fail("the icon does not open the TEAM box")
		return
	var pr := panel.get_global_rect()
	var cr := card.get_global_rect()
	if pr.end.y > cr.position.y + 0.5 or absf(pr.end.x - cr.end.x) > 1.0 or pr.end.y < cr.position.y - 20.0 or absf(pr.size.x - cr.size.x) > 1.0:
		_fail("the TEAM box is not just above the mode card and as wide as it (%s over %s)" % [str(pr), str(cr)])
	if lobby.dialogs.modal != null:
		_fail("the icon opened SELECT MODE as well")
	for k: String in ["SizeTile_1", "SizeTile_2", "SizeTile_4", "LevelTile_EASY", "LevelTile_NORMAL", "LevelTile_HARD"]:
		var t := box.find_child(k, true, false) as Control
		if t == null or t.size.y < UI.TOUCH_MIN or t.size.x < UI.TOUCH_MIN:
			_fail("TRAINING GROUND's TEAM box has no 56 px %s" % k)
	if box.find_child("SizeTile_duel", true, false) != null:
		_fail("TRAINING GROUND's TEAM box offers DUEL")
	_touch_ok(box)
	await at.shot("t02b_size_box")
	await _tap(box.find_child("SizeTile_4", true, false) as Control)
	await at.wait(0.4)
	box = lobby.dialogs.size_box
	var lit := box.find_child("SizeTile_4", true, false) as Control if box else null
	if box == null or lit == null or not bool(lit.get_meta("on", false)) or Game.team_size != 4 or Game.mode != "training" or String(Game.settings.mode) != "training":
		_fail("SQUAD's tile does not pick TRAINING SQUAD and stay open on it")
	await _tap(box.find_child("LevelTile_HARD", true, false) as Control if box else null)
	await at.wait(0.4)
	if int(Game.settings.difficulty) != 2 or _text(card, "ModeFormat") != "Cargo Cage  ·  Bot: Hard" or lobby.dialogs.size_box == null:
		_fail("HARD's tile does not pick the bot's level (%s)" % _text(card, "ModeFormat"))
	await _tap(lobby.dialogs.size_box.find_child("LevelTile_NORMAL", true, false) as Control if lobby.dialogs.size_box else null)
	await at.wait(0.3)
	# A tap outside it closes it, changing nothing; so does Android back.
	var before := _state(lobby)
	var w: Vector2 = get_tree().root.get_final_transform() * Vector2(lobby.ui.get_viewport().get_visible_rect().size.x * 0.5, 60.0)
	at.touch(0, w, true)
	await at.wait(0.08)
	at.touch(0, w, false)
	await at.wait(0.3)
	if lobby.dialogs.size_box != null or lobby.dialogs.modal != null or _state(lobby) != before:
		_fail("a tap outside the TEAM box does not just close it")
	await _tap(fig)
	await at.wait(0.3)
	lobby.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	await at.wait(0.3)
	if lobby.dialogs.size_box != null or lobby.dialogs.modal != null or _state(lobby) != before:
		_fail("Android back does not just close the TEAM box")
	# LONE WOLF's tiles: SOLO / DUO / SQUAD / DUEL, each picking its type.
	await _pick(lobby, "lonewolf", "solo")
	await _tap(fig)
	await at.wait(0.3)
	box = lobby.dialogs.size_box
	for t: String in LobbyDialogs.box_types("lonewolf"):
		var tile := box.find_child(LobbyDialogs.tile_node(t), true, false) as Control if box else null
		if tile == null or tile.size.y < UI.TOUCH_MIN or tile.size.x < UI.TOUCH_MIN:
			_fail("LONE WOLF's TEAM box has no 56 px %s tile" % t)
	await _tap(box.find_child("SizeTile_duel", true, false) as Control if box else null)
	await at.wait(0.4)
	if Game.team_type() != "duel" or Game.mode != "lonewolf" or not bool(Game.settings.duel):
		_fail("DUEL's tile does not pick DUEL (%s)" % Game.team_type())
	await at.shot("t02c_size_box_lone_wolf")
	lobby.dialogs.close_size_box()
	await at.wait(0.2)
	await _pick(lobby, "training", "duo")


## What a pick leaves behind: mode, type, the bot's level, the mode card's lines and the saved mode.
func _state(lobby: Lobby) -> Array:
	return [Game.mode, Game.team_type(), int(Game.settings.difficulty), _text(lobby, "ModeName"), _text(lobby, "ModeFormat"), String(Game.settings.mode)]


## The mode card's lines: LONE WOLF over the arena's name; TRAINING GROUND with the bot's level.
func _mode_lines(lobby: Lobby) -> void:
	await _pick(lobby, "lonewolf", "squad")
	if _text(lobby, "ModeName") != "LONE WOLF" or _text(lobby, "ModeFormat") != "Cargo Cage":
		_fail("the mode card in LONE WOLF SQUAD says %s / %s" % [_text(lobby, "ModeName"), _text(lobby, "ModeFormat")])
	# (moved on purpose, round 7: no GROUP column; a solo's group lives in the mode card's TEAM panel
	# and the social panel, and the TEAM bar shows only in a group)
	var team_bar := lobby.find_child("TeamBar", true, false) as Control
	if lobby.find_child("GroupBar", true, false) != null or team_bar == null or team_bar.is_visible_in_tree() \
			or not (lobby.find_child("SocialArrow", true, false) as Control).is_visible_in_tree():
		_fail("a solo in LONE WOLF shows the old GROUP column or the TEAM bar, or has no social panel arrow")
	if lobby.find_child("OnlineButton", true, false) != null:
		_fail("the bottom bar still has ONLINE 1 VS 1")
	await at.shot("t04_lobby_squad")
	await _pick(lobby, "training", "solo")
	if _text(lobby, "ModeName") != "TRAINING GROUND" or _text(lobby, "ModeFormat") != "Cargo Cage  ·  Bot: Normal":
		_fail("TRAINING SOLO's mode card says %s / %s" % [_text(lobby, "ModeName"), _text(lobby, "ModeFormat")])
	await _pick(lobby, "training", "duo")


## DUEL with no friend in the group: START dimmed with INVITE A FRIEND TO DUEL on it; a tap on it
## opens the social panel's friends (whose "+" makes the group of two); nothing searches.
func _duel_gate(lobby: Lobby) -> void:
	await _pick(lobby, "lonewolf", "duel")
	await at.wait(0.4)
	var why := lobby.start_btn.get_node_or_null(^"StartReason") as Label
	if why == null or not why.visible or why.text != "INVITE A FRIEND TO DUEL" or lobby.start_btn.self_modulate.v > 0.6:
		_fail("DUEL with no friend does not dim START with INVITE A FRIEND TO DUEL")
	await at.shot("t05_duel_no_friend")
	await _tap(lobby.start_btn)
	await at.wait(0.5)
	var popup := lobby.dialogs.modal
	if popup == null or popup.find_child("SocialPanel", true, false) == null or String(lobby.social.get("_tab")) != "friends" or lobby.search_kind() != "":
		_fail("a tap on the dimmed START does not open the social panel's friends")
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	await _pick(lobby, "lonewolf", "solo")
	if why and why.visible:
		_fail("SOLO alone keeps START dimmed")


## A stand-in TEAM INVITE (what Cloud keeps for a "tinv"): the popup TEAM INVITE; DECLINE closes it.
func _team_invite(lobby: Lobby) -> void:
	var cloud := Game.cloud_service()
	var from := "inviter".sha256_text().left(32)
	cloud.set("_incoming", {"id": from, "name": "VIPER", "bundle": "neon", "room": "00".repeat(16),
		"aes": Crypto.new().generate_random_bytes(32), "mac": Crypto.new().generate_random_bytes(32),
		"t": Time.get_ticks_msec(), "team": {"size": 2, "coop": true}})
	lobby.friends.call("_on_net_invited", "VIPER")
	await at.wait(0.5)
	var popup := lobby.dialogs.modal
	var text := popup.find_child("ChallengeText", true, false) as Label if popup else null
	if text == null or text.text != "VIPER wants you in their DUO team: YOU TWO VS BOTS" or _find_label(popup, "TEAM INVITE") == null:
		_fail("a TEAM INVITE does not show as one (%s)" % (text.text if text else "no popup"))
	if popup:
		_touch_ok(popup)
	await at.shot("t07_team_invite_popup")
	await _tap(popup.find_child("DeclineButton", true, false) as Control if popup else null)
	await at.wait(0.4)
	if lobby.dialogs.modal != null or cloud.has_invite():
		_fail("DECLINE does not close the TEAM INVITE")


## START in LONE WOLF SOLO (the 1 vs 1 QUICK MATCH) clears a team match left over.
func _quick_clears(lobby: Lobby) -> void:
	await _pick(lobby, "lonewolf", "solo")
	Game.team_match = TeamArena.offline_match(2, "training", 1)
	await _tap(lobby.start_btn)
	await at.wait(0.6)
	var nm := lobby.get_node_or_null("NetMatch") as NetMatch
	if nm == null or not nm.searching or not Game.team_match.is_empty():
		_fail("START in LONE WOLF SOLO did not start the 1 vs 1 search with no team match")
	if lobby.find_child("PodiumInvite", true, false) != null:
		_fail("the podium still has a + plate (none by the hero any more)")
	if nm:
		nm.cancel()
	await at.wait(0.3)


## LONE WOLF x DUO: the search for real players (Cloud.group_start: a solo is a unit of one),
## the search tab (no popup) with PLAYERS 1/4 and no word of bots, START a greyed MATCHING... plate,
## the mode card saying CANCEL THE SEARCH FIRST; the tab's X stops it. Never a match against bots.
func _team_search(lobby: Lobby) -> void:
	await _pick(lobby, "lonewolf", "duo")
	var cloud := Game.cloud_service()
	await _tap(lobby.start_btn)
	await at.wait(1.2)
	var tab := lobby.search_tab
	if lobby.dialogs.modal != null or not tab.is_visible_in_tree() or tab.find_child("SearchCancel", true, false) == null \
			or _text(tab, "SearchPlayers") != "PLAYERS 1/4" or cloud.search_needed != 4:
		_fail("START in LONE WOLF DUO does not show the search tab for real players (%s)" % _text(tab, "SearchPlayers"))
		return
	var plate := lobby.find_child("MatchingPlate", true, false) as Control
	if plate == null or not plate.is_visible_in_tree() or lobby.start_btn.is_visible_in_tree():
		_fail("START does not turn into the MATCHING... plate while searching")
	for l in tab.find_children("*", "Label", true, false):
		if (l as Label).text.contains("BOT"):
			_fail("the search mentions bots: %s" % (l as Label).text)
	if _text(tab, "SearchLine") != ("ESTIMATED 0:10" if cloud.status == "online" else "CONNECTING..."):     # (no relay here)
		_fail("the search tab's first line is not the estimate (%s)" % _text(tab, "SearchLine"))
	_touch_ok(tab)
	var fig := lobby.mode_card.find_child("SizeBoxButton", true, false) as Control
	if fig == null or fig.is_visible_in_tree():
		_fail("the mode card's team-size figure shows during a search")
	await at.shot("t08_team_search")
	# The lobby stays usable: the mode card answers CANCEL THE SEARCH FIRST, WARDROBE opens.
	await _tap(lobby.mode_card)
	await at.wait(0.3)
	if _text(lobby.dialogs.modal, "NoticeText") != "CANCEL THE SEARCH FIRST":
		_fail("a tap on the mode card during a search does not say CANCEL THE SEARCH FIRST")
	lobby.dialogs.close_modal()
	await at.wait(3.5)                   # (longer than the old LW_FILL_S: no match against bots comes)
	if get_tree().current_scene != lobby or not Game.team_match.is_empty():
		_fail("the search loaded a match on its own")
	await _tap(tab.find_child("SearchCancel", true, false) as Control)
	await at.wait(0.4)
	if cloud.search_needed != 0 or tab.is_visible_in_tree() or not lobby.start_btn.is_visible_in_tree():
		_fail("the search tab's X does not stop the search")


## TRAINING GROUND x SQUAD loads the team arena on this phone; gives the lobby that opens after it.
func _training_squad(lobby: Lobby) -> Lobby:
	await _pick(lobby, "training", "squad")
	await _tap(lobby.start_btn)
	if not await _until(func() -> bool: return get_tree().current_scene is TeamArena, 20.0):
		_fail("TRAINING SQUAD did not load the team arena")
		return null
	var tm := Game.team_match
	if String(get_tree().current_scene.scene_file_path) != "res://scenes/team_arena.tscn" or int(tm.get("size", 0)) != 4 \
			or (tm.get("roster", []) as Array).size() != 8 or String(tm.get("mode_id", "")) != "training" or Game.online:
		_fail("TRAINING SQUAD is not the 4 vs 4 team match on this phone (%s)" % str(tm.get("size")))
	await at.wait(1.0)
	var arena := get_tree().current_scene
	Game.goto_lobby()
	return await _new_lobby(arena)


## The mode page's TRAINING button: the target dummy at once (whatever the mode card holds: here
## LONE WOLF DUO), the 1 vs 1 arena with practice on; back in the lobby the dummy is off again and
## the mode card still shows LONE WOLF DUO (START never plays the dummy).
func _training_dummy(lobby: Lobby) -> void:
	await _pick(lobby, "lonewolf", "duo")
	await _tap(lobby.mode_card)
	await at.wait(0.5)
	var popup := lobby.dialogs.modal
	await _tap(popup.find_child("ModeWay_training", true, false) as Control if popup else null)
	if not await _until(func() -> bool:
			var sc := get_tree().current_scene
			return sc != null and sc != lobby and not sc is Lobby and not sc is TeamArena and sc.get("practice") != null, 20.0):
		_fail("TRAINING on the mode page did not load the arena")
		return
	var arena := get_tree().current_scene
	await at.wait(1.0)
	if not bool(arena.get("practice")) or Game.online or not Game.team_match.is_empty():
		_fail("TRAINING's match is not the target dummy on this phone")
	Game.goto_lobby()
	var back := await _new_lobby(arena)
	if back == null:
		_fail("no lobby after TRAINING")
		return
	if Game.practice or Game.mode != "lonewolf" or Game.team_type() != "duo" or _text(back, "ModeName") != "LONE WOLF":
		_fail("after TRAINING the lobby does not keep LONE WOLF DUO without the dummy (%s %s, practice %s)" % [Game.mode, Game.team_type(), str(Game.practice)])


# ---------------------------------------------------------------- helpers

## Picks a mode and a team type the way a player does: the mode card, that mode's card on the mode
## page, then the type's tile in the TEAM box (the icon at the card's right end), then a tap outside.
func _pick(lobby: Lobby, m: String, t: String) -> void:
	await _tap(lobby.find_child("ModeCard", true, false) as Control)
	await at.wait(0.5)
	var popup := lobby.dialogs.modal
	await _tap_card(popup.find_child("Mode_" + m, true, false) as Control if popup else null)
	await _tap(lobby.mode_card.find_child("SizeBoxButton", true, false) as Control)
	await at.wait(0.4)
	var box := lobby.dialogs.size_box
	await _tap(box.find_child(LobbyDialogs.tile_node(t), true, false) as Control if box else null)
	await at.wait(0.3)
	lobby.dialogs.close_size_box()
	await at.wait(0.2)
	if Game.mode != m or Game.team_type() != t:
		_fail("could not pick %s %s (%s %s)" % [m, t, Game.mode, Game.team_type()])


## A tap on a mode page card's art (its middle: clear of the DUEL tick and the "?").
func _tap_card(c: Control) -> void:
	await _tap(c)
	await at.wait(0.4)


func _new_lobby(old: Node) -> Lobby:
	var old_id := old.get_instance_id() if old else 0
	var ok := await _until(func() -> bool:
		var s := get_tree().current_scene
		return s is Lobby and s.get_instance_id() != old_id and s.is_node_ready(), 30.0)
	await at.wait(0.6)
	return get_tree().current_scene as Lobby if ok else null


## Every visible button under `root` is a 56 px touch target.
func _touch_ok(root: Node) -> void:
	for b in root.find_children("*", "BaseButton", true, false):
		var c := b as Control
		if c.is_visible_in_tree() and (c.size.y < UI.TOUCH_MIN - 0.5 or c.size.x < UI.TOUCH_MIN - 0.5):
			_fail("%s is smaller than 56 px (%s)" % [c.name, str(c.size)])


## A real tap in the middle of a control (window pixels, as the engine gets a touch).
func _tap(c: Control) -> void:
	if c == null or not is_instance_valid(c):
		_fail("tap target exists")
		return
	var w: Vector2 = get_tree().root.get_final_transform() * c.get_global_rect().get_center()
	at.touch(0, w, true)
	await at.wait(0.08)
	at.touch(0, w, false)
	await at.wait(0.12)


func _text(root: Node, node_name: String) -> String:
	var l := root.find_child(node_name, true, false) as Label if root else null
	return l.text if l else ""


func _find_label(root: Node, text: String) -> Label:
	if root == null:
		return null
	for l in root.find_children("*", "Label", true, false):
		if (l as Label).text == text:
			return l as Label
	return null


func _until(cond: Callable, seconds: float) -> bool:
	var t := 0.0
	while not cond.call() and t < seconds:
		await at.wait(0.25)
		t += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL " + what)


func _done(error: String) -> int:
	if error != "":
		_fail(error)
	at.log_line("TEAM LOBBY CHECK DONE bad=%d" % bad)
	return bad
