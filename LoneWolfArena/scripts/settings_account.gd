class_name SettingsAccount
extends RefCounted
## SettingsPanel's ACCOUNT tab, in the reference's account-section style (our own words; there is
## no account: a guest profile lives on this phone only):
##  - ACCOUNT: the player ID (the short code friends add you by) and COPY (the whole ID to the
##    clipboard);
##  - TOOLS: CLEAR CACHE (SettingsPanel.cache_row);
##  - along the bottom, as links in the hint's place: DELETE MY DATA on the left (in a match a note
##    instead: it belongs to the lobby), the TERMS OF USE and the PRIVACY NOTICE on the right
##    (Login's own texts, as pages over the panel: SettingsPanel.open_doc).
## DELETE MY DATA asks twice (the first time, with coins or diamonds on the game's server, saying
## that they stay there and come back only with the recovery code, and offering SAVE RECOVERY CODE
## while that code is still kept on this phone), then shows a screen that waits (back and the X do
## nothing, the panel is `busy`): the restore stops (no save of this account goes out any more) and
## the game's server is asked to delete this phone's restore copy (DeviceRestore.forget, signed with
## the key before it goes and kept to be sent again later while the server does not confirm it), and
## a relay still connecting is waited for (RELAY_WAIT_S at most for both, with challenges and friend
## requests shut off meanwhile), forget_everything() asks the relay to delete what this phone left
## there and resets the game's memory, and FLUSH_S later erase_files() deletes the saves, the key,
## the chats and the caches. A notice says what was done; its OK goes to the guest login.
## Node names: PlayerIdValue, CopyId, ClearCache, AccountLinks, DeleteData, DeleteNote, TermsLink,
## PrivacyLink, DeleteMoney, SaveRecovery, DeleteRecoveryCode, Erasing (EraseText, EraseOk).

const RELAY_WAIT_S := 6.0
const FLUSH_S := 1.2
## What a save, its .bak / .tmp or a key is kept in at the top of user:// (erase_files).
const SAVE_EXTENSIONS := ["json", "key", "bak", "tmp", "bin"]     # (bin: the session file a match is rejoined from, Cloud.resume_path)
const DELETE_TEXT := ("Delete everything Wolf Arena keeps on this phone: your profile and player ID, level, stats and "
	+ "match history, friends, blocked players and chats, your settings and HUD layout? Online, the game also asks "
	+ "the relay to delete your player card and the friend requests and messages waiting there, and the game's "
	+ "server the copy that would bring your progress back after a reinstall.")
const SURE_TEXT := "%s and all your progress will be gone for good: this cannot be undone. The game then starts again at the guest login."
## What DELETE MY DATA says about the money (money_note), and SAVE RECOVERY CODE's text (show_code).
const MONEY_TEXT := "Coins and diamonds stay on the game's server. Only your recovery code brings them back (RESTORE COINS)."
const MONEY_HAVE := "Coins and diamonds stay on the game's server (you have %s). Only your recovery code brings them back (RESTORE COINS)."
const MONEY_SAVE := "Save the code first."
const MONEY_NO_CODE := "Make sure you have it written down."
const MONEY_WITHDRAW := "You can also withdraw your diamonds first (COINS, WITHDRAW)."
const CODE_TEXT := ("Write this code down. RESTORE COINS on a new phone or after a reinstall takes it and brings your "
	+ "coins and diamonds back. It is never sent anywhere.")


static func build(panel: SettingsPanel) -> void:
	var body: VBoxContainer = panel._body
	body.add_child(UI.section("ACCOUNT"))
	var id := String(Game.cloud.my_id) if Game.cloud else ""
	var box := HBoxContainer.new()
	box.add_theme_constant_override("separation", 14)
	box.alignment = BoxContainer.ALIGNMENT_END
	var value := UI.label(Cloud.friend_code(id) if id != "" else "--------", 26, UI.TEXT if id != "" else UI.TEXT_DIM, "number")
	value.name = "PlayerIdValue"
	value.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	box.add_child(value)
	var copy := UI.button("COPY", 18, "light", Vector2(130, UI.TOUCH_MIN))
	copy.name = "CopyId"
	copy.disabled = id == ""
	copy.pressed.connect(func() -> void:
		DisplayServer.clipboard_set(id)
		copy.text = "COPIED")
	box.add_child(copy)
	var kept := "A guest profile kept on this phone: a reinstall on it brings your progress back, under a new ID" \
		if Game.cloud and Game.cloud.restore.enabled() else "A guest profile: no account, kept only on this phone"
	body.add_child(panel._plate("Player ID", box, kept + ". Friends add you by this ID"))
	body.add_child(UI.spacer(4))
	body.add_child(UI.section("TOOLS"))
	body.add_child(panel.cache_row())
	var links := HBoxContainer.new()
	links.name = "AccountLinks"
	links.add_theme_constant_override("separation", 30)
	if panel.in_match:
		var note := UI.label("DELETE MY DATA: IN THE LOBBY", 16, UI.TEXT_DIM, "bold")
		note.name = "DeleteNote"
		note.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		note.size_flags_vertical = Control.SIZE_FILL
		links.add_child(note)
	else:
		links.add_child(link("Delete my data", "DeleteData", func() -> void: ask_delete(panel)))
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	links.add_child(gap)
	links.add_child(link("Terms of Use", "TermsLink", func() -> void: panel.open_doc("TERMS OF USE", Login.terms_sections())))
	links.add_child(link("Privacy Notice", "PrivacyLink", func() -> void: panel.open_doc("PRIVACY NOTICE", Login.privacy_sections())))
	panel.set_footer(links)


## A link along the bottom: light underlined text, a full touch target tall.
static func link(text: String, node_name: String, open: Callable) -> Button:
	var b := Button.new()
	b.name = node_name
	b.text = text
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)
	var font := UI.font("semi")
	b.add_theme_font_override("font", font)
	b.add_theme_font_size_override("font_size", 18)
	for st in ["font_color", "font_hover_color", "font_focus_color"]:
		b.add_theme_color_override(st, Color(UI.TEXT, 0.88))
	for st in ["font_pressed_color", "font_hover_pressed_color"]:
		b.add_theme_color_override(st, UI.ACCENT)
	var pad := StyleBoxEmpty.new()
	pad.content_margin_left = 6
	pad.content_margin_right = 6
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, pad)
	b.draw.connect(func() -> void:
		var w := font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, 18).x
		var y := (b.size.y + font.get_height(18)) * 0.5 - font.get_descent(18) + 3.0
		var x := (b.size.x - w) * 0.5
		b.draw_line(Vector2(x, y), Vector2(x + w, y), UI.ACCENT if b.is_pressed() else Color(UI.TEXT, 0.6), 1.5))
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open.call())
	return b


# ---------------------------------------------------------------- DELETE MY DATA

## DELETE MY DATA asks twice (the second time naming the player ID), then deletes (run_delete). The
## first question says what becomes of the money (DeleteMoney: money_now) and, while this account's
## recovery code is still kept on this phone, offers SAVE RECOVERY CODE (SaveRecovery: show_code)
## before DELETE.
static func ask_delete(panel: SettingsPanel) -> void:
	var me := String(Game.cloud.my_id) if Game.cloud else ""
	var code := ServerApi.kept_recovery(me, Server.recovery_path)
	var col := panel.ask("DELETE MY DATA", DELETE_TEXT, "DELETE", func() -> void:
		var id := String(Game.cloud.my_id) if Game.cloud else ""
		var who := ("Your player ID %s" % Cloud.friend_code(id)) if id != "" else "Your profile"
		panel._ask("ARE YOU SURE?", SURE_TEXT % who, "DELETE FOREVER", func() -> void: run_delete(panel), true), true)
	var note := money_now(code != "")
	if note == "" or col == null:
		return
	var row := col.get_child(col.get_child_count() - 1) as HBoxContainer     # the popup's buttons' row
	var l := UI.label(note, 17, UI.ACCENT, "bold")
	l.name = "DeleteMoney"
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size = Vector2(540, 0)
	col.add_child(l)
	if row:
		col.move_child(l, row.get_index())               # above the buttons' row
	if code != "" and row:
		var save := UI.button("SAVE RECOVERY CODE", 18, "primary", Vector2(250, 50))
		save.name = "SaveRecovery"
		save.pressed.connect(func() -> void: show_code(panel, code))
		row.add_child(save)
		row.move_child(save, 1)                          # CANCEL, SAVE RECOVERY CODE, DELETE


## SAVE RECOVERY CODE (DELETE MY DATA's first question): the recovery code kept on this phone, big
## (DeleteRecoveryCode), to write down; I SAVED IT asks DELETE MY DATA again, CANCEL closes it. The
## code stays kept (the COINS page shows it until its own I SAVED IT; DELETE drops it).
static func show_code(panel: SettingsPanel, code: String) -> void:
	var col := panel.ask("RECOVERY CODE", CODE_TEXT, "I SAVED IT", ask_delete.bind(panel))
	if col == null:
		return
	var row := col.get_child(col.get_child_count() - 1) as HBoxContainer
	var l := UI.label(code, 34, UI.TEXT, "number")
	l.name = "DeleteRecoveryCode"
	l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	col.add_child(l)
	if row:
		col.move_child(l, row.get_index())               # above the buttons' row


## DELETE MY DATA's word on the money now (money_note over the game's server's wallets): none when
## this phone has no player ID or the server holds no account for it (Server.full), or a restore
## moved its coins to another phone (Server.closed, not blocked); with the wallets not known, coins
## and diamonds in general. WITHDRAW first only while it is open and the account is not blocked.
static func money_now(code_kept: bool) -> String:
	if Game.cloud == null or Game.cloud.my_id == "" or Server.full or (Server.closed and not Server.account_blocked):
		return ""
	return money_note(Server.wallets_known(), Server.deposit_coins, Server.win_coins, code_kept,
		Server.closed_why("withdraw") == "" and not Server.closed)


## What DELETE MY DATA says about coins (the DEPOSIT wallet) and diamonds (WINNING), "" when the
## wallets are known and both empty: they stay on the game's server and only the recovery code
## (RESTORE COINS) brings them back; then save the code first (`code_kept`: still on this phone) or
## make sure it is written down; and, with diamonds while WITHDRAW is open, that they can be
## withdrawn first. `known`: the wallets are known (else no numbers).
static func money_note(known: bool, coins: int, diamonds: int, code_kept: bool, can_withdraw := false) -> String:
	if known and coins <= 0 and diamonds <= 0:
		return ""
	var out := MONEY_TEXT
	if known:
		var have := PackedStringArray()
		if coins > 0:
			have.append("%d %s" % [coins, "coin" if coins == 1 else "coins"])
		if diamonds > 0:
			have.append("%d %s" % [diamonds, "diamond" if diamonds == 1 else "diamonds"])
		out = MONEY_HAVE % " and ".join(have)
	out += " " + (MONEY_SAVE if code_kept else MONEY_NO_CODE)
	if known and diamonds > 0 and can_withdraw:
		out += " " + MONEY_WITHDRAW
	return out


## The deletion behind its waiting screen, then the notice whose OK opens the guest login.
static func run_delete(panel: SettingsPanel) -> void:
	panel.busy = true
	var layer := _erasing_screen(panel)
	var text := layer.find_child("EraseText", true, false) as Label
	var tree := panel.get_tree()
	var cloud: Cloud = Game.cloud
	# First the restore stops (no save of this account may follow) and the game's server deletes this
	# phone's restore copy, so the progress does not come back after a reinstall: signed now, while
	# the key is still here (kept and sent again later while not confirmed: DeviceRestore.forget).
	var copy := [cloud == null, true]            # [the server answered (or nothing to ask), it confirmed]
	if cloud:
		cloud.restore.forget(cloud, func(told_copy: bool) -> void:
			copy[0] = true
			copy[1] = told_copy)
	var relay_wait := cloud != null and cloud.my_id != "" and cloud.status != "online"
	if relay_wait:
		# The relay is still connecting (or there is no internet): wait a little for it, with
		# nobody able to reach this player meanwhile (a challenge or request is turned away).
		Game.settings.challenges_from = Game.CHALLENGES_NOBODY
		Game.settings.friend_requests = false
		text.text = "Reaching the relay to delete your player card..."
	var waited := 0.0
	while waited < RELAY_WAIT_S and ((relay_wait and cloud.status != "online") or not copy[0]):
		await tree.create_timer(0.25).timeout
		waited += 0.25
	if not is_instance_valid(panel):
		return
	text.text = "Deleting your data..."
	var told := forget_everything()
	await tree.create_timer(FLUSH_S).timeout     # the relay's deletes go out meanwhile
	if Game.autotest == "":
		erase_files()
	if not is_instance_valid(panel):
		return
	text.text = done_text(told, bool(copy[0]) and bool(copy[1]))
	var ok := layer.find_child("EraseOk", true, false) as Button
	ok.visible = true
	ok.pressed.connect(func() -> void:
		panel.busy = false
		tree.paused = false
		Engine.time_scale = 1.0
		tree.change_scene_to_file("res://scenes/login.tscn"))


## What the notice after the deletion says: everything on the phone is gone, whether the relay
## was asked to delete its copies (else when the relay deletes them by itself: Cloud.RELAY_KEEP_DAYS),
## and, when the game's server did not say it deleted the restore copy, that it is asked again.
static func done_text(told: bool, copy_told := true) -> String:
	var later := "" if copy_told else (" The game's server did not confirm that it deleted the copy that would bring "
		+ "your progress back after a reinstall: the game asks again the next time it is online, and never takes that "
		+ "copy back on this phone.")
	if told:
		return ("Everything Wolf Arena kept on this phone is deleted, and the relay was asked to delete your player card, "
			+ "friend requests and messages.") + later
	return ("Everything Wolf Arena kept on this phone is deleted. The relay could not be reached: if this phone was ever "
		+ "online, the relay deletes your old player card and messages by itself once they are %d days old (your card "
		+ "is renewed only while you are online).") % Cloud.RELAY_KEEP_DAYS + later


## The waiting screen over the panel (node "Erasing"): a dark box with the title, a line that
## says what happens (EraseText) and an OK (EraseOk) hidden until the end.
static func _erasing_screen(panel: SettingsPanel) -> Control:
	var layer := Control.new()
	layer.name = "Erasing"
	UI.full_rect(layer)
	layer.mouse_filter = Control.MOUSE_FILTER_STOP
	var shade := ColorRect.new()
	shade.color = Color(0, 0, 0, 0.74)
	UI.full_rect(shade)
	layer.add_child(shade)
	var center := CenterContainer.new()
	UI.full_rect(center)
	layer.add_child(center)
	var box := UI.panel(Color(0.085, 0.08, 0.075, 0.98), 12, 1)
	center.add_child(box)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 16)
	box.add_child(v)
	v.add_child(UI.section("DELETE MY DATA", 24))
	var t := UI.label("", 19, UI.TEXT, "semi")
	t.name = "EraseText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(560, 0)
	v.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	var ok := UI.button("OK", 20, "primary", Vector2(200, UI.TOUCH_MIN))
	ok.name = "EraseOk"
	ok.visible = false
	row.add_child(ok)
	v.add_child(row)
	panel.add_child(layer)
	return layer


## Forgets this player everywhere the game can (DELETE MY DATA): the relay's copies and the
## identity (Cloud.forget_me; PLAY WITHOUT INTERNET's copy of it too), then the game's memory as
## on a new install: settings, profile (the guest login comes back), HUD layout, the chats and the
## session's choices. The files are erase_files'. Returns whether the relay was told.
## The game's server: a PAID CUSTOM room not started yet is called off first (its fees back), then
## all this phone knew of it goes (ServerApi.forget: the coins shown, the recovery code kept here).
static func forget_everything() -> bool:
	var told := false
	Server.drop_paid()
	Server.forget()
	if Game.cloud:
		told = Game.cloud.forget_me()
	if Game.lan:
		Game.lan.stop()
		Game.lan.forget_me()
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	Game.hud_layout = {}
	Game.last_result = {}
	Game.practice = false
	Game.online = false
	Game.session = null
	Game.room_rules = {}
	Game.match_notice = []
	Game.reset_settings()
	# The chats: an empty store that is not read from the file again (erase_files deletes it).
	NetChat._store = {}
	NetChat._loaded = true
	return told


## Deletes the game's files under `root` (user:// in the game): every file at its top level that a
## save, its .bak / .tmp or the identity key is kept in (profile, settings, HUD layout, chats), and
## what CLEAR CACHE deletes (shader caches, old logs). Returns how many files went.
static func erase_files(root := "user://") -> int:
	var n := 0
	if DirAccess.dir_exists_absolute(root):
		for f in DirAccess.get_files_at(root):
			if f.get_extension() in SAVE_EXTENSIONS and DirAccess.remove_absolute(root.path_join(f)) == OK:
				n += 1
	n += CacheCleaner.scan(root).files.size()
	CacheCleaner.clear(root)
	return n
