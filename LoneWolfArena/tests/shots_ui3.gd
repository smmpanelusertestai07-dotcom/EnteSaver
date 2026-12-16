extends Node
## Screenshot tour of the coins and PAID CUSTOM pages - the two wallets, COINS (the DEPOSIT wallet:
## bought coins for entry fees) and DIAMONDS (the WINNING wallet: prizes, the only ones withdrawn) -
## with the game's server faked (ServerApi.transport answers from `_answer`; nothing leaves the
## machine) and the online service held still, free rooms put in the room list by hand:
##   tools/qa/capture.sh <out_dir> 1280x720 script:res://tests/shots_ui3.gd   (and 1560x720)
## The top bar's COINS and DIAMONDS at 0 with their "+", both rising (their bursts), the WELCOME
## BONUS once (one per player), the lobby's notice line, CUSTOM ROOM's free tab and a free room's VIEW DETAILS, PAID
## CUSTOM's cards (ENTRY in coins, PRIZE POOL UP TO in diamonds, JOIN over VIEW DETAILS) and VIEW DETAILS
## (who paid, every rule, the room filling and closing while it is open, a SQUAD room with typed
## rules, a room started short of players with the server's pot, a player short of coins), CREATE PAID ROOM, NOT ENOUGH COINS, the COINS page
## (both wallets, the total, ADD COINS cards; RESTORE COINS greyed in a paid room only the server
## knows of (nothing to leave on this phone: wait for the server), refused by the server for it,
## RESTORING... with a slow answer (RESTORE, CANCEL and the X greyed: CANCEL and back do nothing until
## it comes, no WELCOME BONUS meanwhile), COINS RESTORED with this phone's welcome bonus that went
## back, also over the bare lobby when the popup was gone before the answer, and after an answer
## that never came (the ledger says it), no WELCOME BONUS after any of them;
## opened from the diamonds' "+": WIN DIAMONDS IN PAID CUSTOM ROOMS), TRANSACTIONS (ALL with
## each row's wallet and a welcome bonus taken back, ADDED without it, WITHDRAWALS with REQUESTED / PAID /
## REJECTED and the notes, SERVER NOT REACHABLE), the UPI ID typed over a fake keyboard (KeyboardLift's
## bar), WITHDRAW short of diamonds (YOU NEED 100 DIAMONDS TO WITHDRAW), following the diamonds and
## the amounts offered while it is open (8 amounts: two rows inside the form) and with them, its request
## (REQUEST SENT), the PAY page's BACK / CANCEL, a payment found paid, parts switched off (NOT
## AVAILABLE RIGHT NOW), a maintenance, UPDATE NEEDED, the server full.
## Checks on the way: 56 px touch targets, the bar right on the fake keyboard, texts that fit, the
## top bar's parts clear of each other, VIEW DETAILS whole on the screen.

const OID := "WA00C0FFEE00C0FFEE00C0FFEE"
## SQUAD SUNDAY's rules as its host typed them: longer than a card's RULES line takes.
const T3_RULES := "Pistols only, no grenades, no camping in the cargo bay, first to five, best of three rounds, play fair and have fun"
## A withdrawal to a UPI ID so long that "Withdrawal to <it> (requested)" is past 64 characters.
const LONG_UPI := "wolf.player.prize.payouts.march.2026@okbank"
const KB := 330                       # the fake keyboard's height (canvas px)
const BONUS_FILE := "user://shots_ui3_bonus.json"
const OLD_ID := "0123456789abcdef0123456789abcdef"     # the old phone's account (RESTORE COINS)

var _fails := 0
var _at: Node
var _coins := 0                       # the whole balance the fake server says
var _win := 0                         # its WINNING part (the diamonds)
var _bonus_at := 0                    # the ledger's welcome bonus row (0: none)
var _active := ""                     # the paid challenge the fake server says this account is in
var _recover := ""                    # /v1/recover's answer: "mine" 409 busy (this account in a paid room), else moved:
                                      # "hold" its answer held back (_release), "lost" none at all (code 0: the time out)
var _held: Array = []                 # the answers held back: [done, code, body]
var _restored_at := 0                 # when the coins were restored (0: never): the ledger's take-back
var _cfg := {}                        # GET /v1/status's cfg ({}: an older server's none)
var _tx_route := false
var _hosts: Array = []                # [key, id] of the free and paid rooms' hosts
var _t1_paid := 2                     # FRIDAY BRAWL (t1): the players who paid,
var _t1_state := "open"               # its page's state, the pot fixed at its START (0 before),
var _t1_pot := 0
var _t1_listed := true                # whether GET /v1/t/open lists it,
var _t1_made := 0                     # and when it was made (server ms)
var _paths: Array = []                # the paths asked of the fake server (the newest 200)
var _asked_n := 0                     # how many it was asked in all (_since's marks)


func run(at: Node) -> int:
	_at = at
	if DisplayServer.get_name() == "headless":
		get_tree().root.size = Vector2i(1280, 720)
	DirAccess.remove_absolute(ProjectSettings.globalize_path(BONUS_FILE))
	var keep_bonus_path := Server.bonus_path
	Server.bonus_path = BONUS_FILE
	Server.transport = _fake
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	var cloud := Game.cloud_service()
	cloud.set_process(false)
	cloud.status = "online"
	Server.hello()
	Server.poll_lobby()
	Server.fetch_config()
	await at.wait(0.8)
	if lobby.dialogs.modal:
		lobby.dialogs.close_modal()       # (a new install's CHOOSE YOUR NAME: closed keeps the name)
		await at.wait(0.3)
	# the top bar: COINS and DIAMONDS side by side, each with its "+"
	var coin := lobby.find_child("CoinPill", true, false) as Control
	var gem := lobby.find_child("GemPill", true, false) as Control
	_check(coin != null and gem != null and coin.size.y >= 56.0 and gem.size.y >= 56.0 and Server.wallets_known()
		and Server.deposit_coins == 0 and Server.win_coins == 0, "a new account: COINS 0 and DIAMONDS 0, each a 56 px button with its +")
	_check(_top_bar_clear(lobby), "the top bar: the wallets clear of the player card, the tabs and the logo")
	await at.shot("u01_pill_zero")
	_coins = 1350
	_win = 120
	Server.poll_lobby()
	await at.wait(0.3)
	_check(Server.deposit_coins == 1230 and Server.win_coins == 120, "both wallets from the server's answer (1230 coins, 120 diamonds)")
	await at.shot("u01b_pill_burst")
	# the welcome bonus: the ledger's bonus row, shown once over the bare lobby
	await at.wait(1.2)
	_bonus_at = Cloud.unix_ms() - 60000
	Server.fetch_me()
	await at.wait(0.6)
	var m := lobby.dialogs.modal
	_check(m != null and m.find_child("WelcomeBonus", true, false) != null and _text(m, "BonusAmount") == "+10 COINS"
		and m.find_child("BonusOk", true, false) != null, "WELCOME BONUS +10 COINS (the row's amount) over the lobby")
	_check(_text(m, "BonusRule") == LobbyCoins.BONUS_RULE and _whole(m, "BonusRule") and _whole(m, "BonusOk") and _fits(m),
		"WELCOME BONUS: one per player (what RESTORE COINS does to it), the whole popup on the screen")
	await at.shot("u01c_welcome_bonus")
	if m:
		await _tap(m.find_child("BonusOk", true, false) as Control)
	Server.fetch_me()
	await at.wait(0.6)
	_check(lobby.dialogs.modal == null and Server.bonus_due.is_empty(), "the welcome bonus shows once")
	# the owner's notice: one quiet line under the wallets
	_cfg = {"notice": "NEW SEASON STARTS FRIDAY: DOUBLE XP ALL WEEKEND"}
	Server.fetch_config()
	await at.wait(0.5)
	var line := lobby.find_child("LobbyNotice", true, false) as Control
	_check(line != null and line.visible and line.size.y >= 56.0 and line.size.x == LobbyCoins.NOTICE_W and _top_bar_clear(lobby),
		"the notice: one line under the wallets, clear of the rest")
	await at.shot("u01d_notice")
	# CUSTOM ROOM: free rooms in the hub, paid challenges from the server
	lobby.friends.rooms_paid = false
	lobby.friends.open("rooms")
	cloud.status = "online"              # (opening the page asks the cloud to connect: the tour holds it online)
	await at.wait(0.8)
	_put_rooms()
	cloud.status = "online"
	cloud.rooms_changed.emit()
	await at.wait(1.0)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomsKind_free", true, false) != null and m.find_child("RoomsKind_paid", true, false) != null, "CUSTOM ROOM has its two tabs")
	_check(m.find_child("PublicRoom_111111", true, false) != null and m.find_child("PublicRoom_424242", true, false) == null,
		"the free tab lists free rooms only (the paid one is on PAID CUSTOM)")
	await at.shot("u02_free_tab")
	# a free room's VIEW DETAILS: a tap on its row's body (not its join mark): the same sheet, no money
	var free_row := m.find_child("PublicRoom_111111", true, false) as Button
	free_row.set_meta("tap_x", 120.0)
	await _tap(free_row)
	await at.wait(0.4)
	var fsheet := m.find_child("RoomDetails", true, false) as Control
	_check(fsheet != null and _text(fsheet, "DetailsName") == "FRIDAY FIGHTS" and _text(fsheet, "DetailsIdHost") == "ROOM ID 111111   ·   HOST HOSTY"
		and _text(fsheet, "DetailsFree") == "FREE" and fsheet.find_child("DetailsEntry", true, false) == null and fsheet.find_child("DetailsWallet", true, false) == null
		and _text(fsheet, "DetailsCount") == "1 / 4" and _slot(fsheet, 0) == "HOSTY" and _slot_host(fsheet, 0) and _slot(fsheet, 1) == "OPEN"
		and _text(fsheet, "DetailsState") == "OPEN" and _text(fsheet, "DetailsRulesText") == "FIRST TO 4 - HP 200" and _fits(fsheet) and _on_screen(fsheet),
		"a free room's VIEW DETAILS: FREE, its host in the first place, OPEN places, its rules, JOIN")
	await at.shot("u02b_free_details")
	await _tap(fsheet.find_child("DetailsClose", true, false) as Control)
	_check(m.find_child("RoomDetails", true, false) == null or (m.find_child("RoomDetails", true, false) as Node).is_queued_for_deletion(),
		"its X closes it")
	await _tap(m.find_child("RoomsKind_paid", true, false) as Control)
	await at.wait(1.2)
	m = lobby.dialogs.modal
	var card := m.find_child("PaidRoom_424242", true, false) as Control
	_check(card != null and card.size.y >= 100.0 and m.find_child("PublicRoom_111111", true, false) == null, "PAID CUSTOM lists the paid cards")
	_check((m.find_child("RoomsCreate", true, false) as Button).text == "CREATE PAID", "PAID CUSTOM's CREATE makes a paid room")
	var typed := m.find_child("PaidRoom_616161", true, false) as Control
	var typed_line := RoomList.rules_line(typed.get_meta("paid", {}) as Dictionary) if typed else ""
	_check(typed_line.ends_with("…") and T3_RULES.to_upper().begins_with(typed_line.trim_suffix("…"))
		and T3_RULES[typed_line.length() - 1] in [" ", ","] and not typed_line.ends_with(",…"),
		"a card's long typed rules end after a whole word, with … (%s)" % typed_line)
	await at.wait(0.4)
	await at.shot("u03_paid_tab")
	# each card: JOIN over VIEW DETAILS, both inside it; a full room's JOIN says FULL and is off
	var join_b := m.find_child("PaidJoin_424242", true, false) as Button
	var more_b := m.find_child("PaidDetails_424242", true, false) as Button
	var full_b := m.find_child("PaidJoin_616161", true, false) as Button
	_check(join_b != null and more_b != null and full_b != null and join_b.size.y >= 56.0 and more_b.size.y >= 56.0
		and join_b.text == "JOIN" and not join_b.disabled and more_b.text == "VIEW DETAILS" and full_b.text == "FULL" and full_b.disabled
		and more_b.get_global_rect().position.y >= join_b.get_global_rect().end.y and card.get_global_rect().encloses(join_b.get_global_rect())
		and card.get_global_rect().encloses(more_b.get_global_rect()) and _fits(card),
		"each paid card: JOIN over VIEW DETAILS inside it, 56 px each; a full room's JOIN says FULL and is off")
	# VIEW DETAILS: everything about the room from outside, without joining it
	await _tap(more_b)
	await at.wait(0.8)
	var sheet := m.find_child("RoomDetails", true, false) as Control
	_check(sheet != null and _text(sheet, "DetailsName") == "FRIDAY BRAWL" and _text(sheet, "DetailsIdHost") == "ROOM ID 424242   ·   HOST NIGHTFOX"
		and _text(sheet, "DetailsMapName") == RoomList.MAP_NAME and _text(sheet, "DetailsMode") == "LONE WOLF"
		and _text(sheet, "DetailsSize") == "DUO  ·  2 VS 2" and _text(sheet, "DetailsPassword") == "NO"
		and _text(sheet, "DetailsEntry/Text") == "20 COINS" and _text(sheet, "DetailsPool/Text") == "80 DIAMONDS" and _text(sheet, "DetailsPoolHead") == "PRIZE POOL UP TO"
		and _text(sheet, "DetailsShare").contains("40 diamonds each") and _text(sheet, "DetailsState").begins_with("CLOSES IN 1"),
		"VIEW DETAILS: name, room ID, host, map, mode, team size, password, entry fee, prize pool and its share, time left")
	_check(_asked("/v1/t/t1") and _text(sheet, "DetailsCount") == "2 / 4" and _slot(sheet, 0) == "NIGHTFOX" and _slot_host(sheet, 0)
		and _slot(sheet, 1) == "VIPER" and not _slot_host(sheet, 1) and _slot(sheet, 2) == "OPEN" and _slot(sheet, 3) == "OPEN",
		"VIEW DETAILS: who paid (GET /v1/t/<tid>: the host first, a refunded player not listed), then the open places")
	var hp := sheet.find_child("RuleValue_hp", true, false) as Label if sheet else null
	var rkeys := sheet.find_children("RuleKey_*", "Label", true, false) if sheet else []
	_check(sheet.find_child("DetailsRules", true, false) != null and rkeys.size() == RoomRules.table({}).size() and hp != null and hp.text == "100"
		and hp.get_theme_color("font_color") == UI.ACCENT and _text(sheet, "DetailsRulesHint") == "YELLOW: CHANGED FROM CLASSIC",
		"VIEW DETAILS: every rule the host set, in words (%d rows), the changed ones in yellow" % rkeys.size())
	var join_d := sheet.find_child("DetailsJoin", true, false) as Button if sheet else null
	_check(join_d != null and not join_d.disabled and join_d.size.y >= 56.0 and _text(sheet, "JoinWord") == "JOIN FOR" and _text(sheet, "JoinFee") == "20"
		and _text(sheet, "DetailsCoins/Text") == "1230 COINS" and _text(sheet, "DetailsGems/Text") == "120 DIAMONDS"
		and _text(sheet, "DetailsNote").contains("coins first, then your diamonds") and _fits(sheet) and _on_screen(sheet),
		"VIEW DETAILS: JOIN FOR 20 with this player's coins and diamonds; every text fits, all of it on the screen")
	await at.shot("u03b_paid_details")
	# while it is open the room fills: a third player pays (the server's page), then the last place (the list)
	_t1_paid = 3
	await _until(func() -> bool: return _slot(sheet, 2) == "BLAZE", RoomDetails.POLL_S + 3.0)
	_check(_text(sheet, "DetailsCount") == "3 / 4" and _slot(sheet, 2) == "BLAZE" and not join_d.disabled, "VIEW DETAILS follows the room: a third player paid (its name)")
	_t1_paid = 4
	Server.fetch_open(true)
	await _until(func() -> bool: return _text(sheet, "DetailsState") == "ROOM FULL", 3.0)
	await _until(func() -> bool: return _slot(sheet, 3) == "ORCA", 3.0)
	_check(_text(sheet, "DetailsState") == "ROOM FULL" and join_d.disabled and join_d.text == "ROOM FULL" and _slot(sheet, 3) == "ORCA"
		and _text(sheet, "DetailsNote") == RoomDetails.STATE_NOTES.full, "the room filled while VIEW DETAILS was open: ROOM FULL (the last name at once), JOIN off")
	await at.shot("u03c_details_full")
	# ... a place frees again: JOIN again
	_t1_paid = 3
	Server.fetch_open(true)
	await _until(func() -> bool: return not join_d.disabled, RoomDetails.POLL_S + 3.0)
	_check(not join_d.disabled and _text(sheet, "DetailsState").begins_with("CLOSES IN"), "a place freed again: JOIN again")
	# ... and the room closes (called off: refunded, gone from the list)
	_t1_state = "refunded"
	_t1_listed = false
	Server.fetch_open(true)
	await _until(func() -> bool: return _text(sheet, "DetailsState") == "ROOM CLOSED", 4.0)
	_check(_text(sheet, "DetailsState") == "ROOM CLOSED" and join_d.disabled and _text(sheet, "DetailsNote") == RoomDetails.STATE_NOTES.closed
		and _slot(sheet, 0) == "NIGHTFOX" and _slot(sheet, 3) == "-", "the room closed while VIEW DETAILS was open: ROOM CLOSED, JOIN off, no place OPEN")
	await at.shot("u03d_details_closed")
	_t1_state = "open"
	_t1_listed = true
	_t1_paid = 2
	Server.fetch_open(true)
	await at.wait(0.6)
	# Android back closes the sheet, not the page under it
	lobby.dialogs.back()
	await at.wait(0.2)
	_check(lobby.dialogs.modal == m and (m.find_child("RoomDetails", true, false) == null or (m.find_child("RoomDetails", true, false) as Node).is_queued_for_deletion()),
		"back closes VIEW DETAILS and keeps the PAID CUSTOM page")
	await at.wait(0.3)
	# a full SQUAD room whose host typed the rules: a tap on the rest of its card
	await _tap(m.find_child("PaidRoom_616161", true, false) as Control)
	await at.wait(0.8)
	sheet = m.find_child("RoomDetails", true, false) as Control
	_check(sheet != null and _text(sheet, "DetailsSize") == "SQUAD  ·  4 VS 4" and _text(sheet, "DetailsCount") == "8 / 8"
		and _slot(sheet, 0) == "MONSOON" and _slot_host(sheet, 0) and _slot(sheet, 7) == "STORM" and _text(sheet, "DetailsState") == "ROOM FULL"
		and _text(sheet, "DetailsRulesText") == T3_RULES and _text(sheet, "DetailsRulesHint") == "AS THE ROOM LISTS THEM"
		and _text(sheet, "DetailsShare").contains("20 diamonds each") and (sheet.find_child("DetailsJoin", true, false) as Button).disabled
		and _fits(sheet) and _on_screen(sheet), "a full SQUAD room's VIEW DETAILS: 8 names, ROOM FULL, its rules as the host typed them")
	await at.shot("u03e_details_squad")
	await _tap(sheet.find_child("DetailsClose", true, false) as Control)
	# FRIDAY BRAWL starts with three of its four places while VIEW DETAILS is open: MATCH STARTED and
	# the prize pool the server fixed (3 x 20), no longer UP TO the full room's
	_t1_paid = 3
	Server.fetch_open(true)
	await at.wait(0.4)
	await _tap(m.find_child("PaidDetails_424242", true, false) as Control)
	await at.wait(0.8)
	sheet = m.find_child("RoomDetails", true, false) as Control
	_t1_state = "started"
	_t1_pot = 60
	_t1_listed = false
	Server.fetch_open(true)
	await _until(func() -> bool: return _text(sheet, "DetailsPool/Text") == "60 DIAMONDS", RoomDetails.POLL_S + 3.0)
	_check(_text(sheet, "DetailsState") == "MATCH STARTED" and _text(sheet, "DetailsPoolHead") == "PRIZE POOL" and _text(sheet, "DetailsPool/Text") == "60 DIAMONDS"
		and _text(sheet, "DetailsShare") == "The winning team shares all 60 diamonds." and _fits(sheet) and _on_screen(sheet),
		"a room started with 3 of its 4 places: PRIZE POOL 60 DIAMONDS, the server's pot (%s %s)" % [_text(sheet, "DetailsPoolHead"), _text(sheet, "DetailsPool/Text")])
	await at.shot("u03f_details_started")
	await _tap(sheet.find_child("DetailsClose", true, false) as Control)
	_t1_state = "open"
	_t1_pot = 0
	_t1_listed = true
	_t1_paid = 2
	Server.fetch_open(true)
	await at.wait(0.6)
	# a room with a password, this player short of coins: what is missing, and JOIN asks first
	var keep_c := Server.coins
	var keep_w := Server.win_coins
	_coins = 5                           # (the fake server says the same at its next poll)
	_win = 3
	Server._set_coins(5, 3)
	await _tap(m.find_child("PaidDetails_515151", true, false) as Control)
	await at.wait(0.8)
	sheet = m.find_child("RoomDetails", true, false) as Control
	_check(sheet != null and _text(sheet, "DetailsPassword") == "YES" and _text(sheet, "DetailsShare") == "The winner gets all 100 diamonds."
		and _text(sheet, "DetailsNote") == "You need 45 more coins to join: add coins on the COINS page. The host's password is asked when you join."
		and _text(sheet, "DetailsCoins/Text") == "2 COINS" and _text(sheet, "DetailsGems/Text") == "3 DIAMONDS" and _fits(sheet) and _on_screen(sheet),
		"VIEW DETAILS short of coins: how many more, the password asked at JOIN")
	await at.shot("u03f_details_short")
	await _tap(sheet.find_child("DetailsJoin", true, false) as Control)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	_check(m != null and m.find_child("NoCoinsAdd", true, false) != null and m.find_child("RoomDetails", true, false) == null,
		"its JOIN: the sheet closes, NOT ENOUGH COINS asks first")
	_coins = keep_c
	_win = keep_w
	Server._set_coins(keep_c, keep_w)
	lobby.friends.rooms_paid = true
	lobby.friends.open("rooms")
	await at.wait(0.8)
	m = lobby.dialogs.modal
	await _tap(m.find_child("RoomsCreate", true, false) as Control)
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomFee_0", true, false) == null and m.find_child("RoomFee_10", true, false) != null, "CREATE PAID: 5 .. 50, no FREE")
	for n: int in Server.fees():
		var r := m.find_child("RoomFee_%d" % n, true, false) as Control
		_check(r != null and r.size.y >= 56.0, "fee %d: 56 px high" % n)
	await at.shot("u04_create_paid")
	# the owner changes the entry fees while CREATE PAID ROOM is open: the page takes the new ones,
	# the fee picked again, and says so
	var keep_cfg := _cfg.duplicate(true)
	_cfg = keep_cfg.merged({"fees": [25, 50]})
	Server.fetch_config()
	await at.wait(0.6)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomFee_25", true, false) != null and m.find_child("RoomFee_10", true, false) == null
		and int(lobby.friends.room_draft.fee) == 50 and lobby.friends._net_note == ServerApi.FEE_GONE_TEXT
		and _text(m, "RoomFeeLine").begins_with("EVERY PLAYER PAYS 50 COINS"), "new fees while CREATE PAID ROOM is open: the page follows (%s)"
		% lobby.friends._net_note)
	# CREATE PAID ROOM with a fee the server took away meanwhile (this phone has not asked yet): 400
	# "bad" says so in plain words, never SERVER NOT REACHABLE; the settings come again soon and the
	# page follows them
	_cfg = keep_cfg.merged({"fees": [30, 60]})
	var asked := _asked_n
	await _tap(m.find_child("RoomCreate", true, false) as Control)
	await at.wait(0.4)
	_check(_since(asked).has("/v1/t/create") and lobby.friends._net_note == ServerApi.FEE_GONE_TEXT and Server.paid.is_empty(),
		"a fee the server no longer takes: %s" % lobby.friends._net_note)
	await _until(func() -> bool: return lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("RoomFee_30", true, false) != null,
		ServerApi.CFG_NOW_S + 2.0)
	m = lobby.dialogs.modal
	_check(_since(asked).has(ServerApi.STATUS_PATH) and m.find_child("RoomFee_30", true, false) != null
		and m.find_child("RoomFee_50", true, false) == null and int(lobby.friends.room_draft.fee) == 60
		and lobby.friends._net_note == ServerApi.FEE_GONE_TEXT, "... the settings asked again at once, the page shows the fees of now (%s; fee %s; %s)"
		% [str(_since(asked)), str(lobby.friends.room_draft.get("fee")), str(Server.fees())])
	await at.shot("u04a_fees_changed")
	_cfg = keep_cfg
	Server.fetch_config()
	await at.wait(0.5)
	lobby.friends.create_page(false)
	await at.wait(0.6)
	_check(lobby.dialogs.modal.find_child("RoomFee_10", true, false) == null, "CREATE on the free tab: no fee row")
	await at.shot("u04b_create_free")
	# NOT ENOUGH COINS (5 in all: the fee takes the coins first, then the diamonds)
	var keep := Server.coins
	var keep_win := Server.win_coins
	_coins = 5
	_win = 3
	Server._set_coins(5, 3)
	lobby.friends.rooms_paid = true
	lobby.friends.open("rooms")
	await at.wait(0.6)
	await _tap(lobby.dialogs.modal.find_child("PaidJoin_424242", true, false) as Control)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	_check(m.find_child("NoCoinsAdd", true, false) != null and _text(m, "NoCoinsHaveCoins/Text") == "2 COINS"
		and _text(m, "NoCoinsHaveGems/Text") == "3 DIAMONDS" and _fits(m), "JOIN without the fee: NOT ENOUGH COINS, both wallets, ADD COINS")
	await at.shot("u05_not_enough")
	# the fee question when the coins do not cover the fee: what the diamonds pay is said
	_coins = 30
	_win = 25
	Server._set_coins(30, 25)
	lobby.friends.open("rooms")
	await at.wait(0.6)
	await _tap(lobby.dialogs.modal.find_child("PaidDetails_424242", true, false) as Control)
	await at.wait(0.4)
	var split_sheet := lobby.dialogs.modal.find_child("RoomDetails", true, false) as RoomDetails
	_check(split_sheet != null and _text(split_sheet, "DetailsNote") == "The fee takes your 5 coins and 15 diamonds.",
		"VIEW DETAILS: what the diamonds pay of the fee when the coins do not cover it")
	if split_sheet:
		split_sheet.close(true)
	await at.wait(0.3)
	await _tap(lobby.dialogs.modal.find_child("PaidJoin_424242", true, false) as Control)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	_check(m.find_child("ConfirmOk", true, false) != null and _text(m, "FeeText") == LobbyCoins.FEE_RULES + " The fee takes your 5 coins and 15 diamonds."
		and _text(m, "FeePool/Text") == "PRIZE POOL UP TO 80 DIAMONDS" and _fits(m),
		"the fee question: the fee once, the pool in diamonds, what the diamonds pay of it")
	await at.shot("u05b_fee_from_diamonds")
	# coins that come while the question is open (a refund, a payment): it follows them ...
	var fee_follows := _held_by(Server.coins_changed, "FeeFollow")
	_coins = 50
	Server.poll_lobby()
	await _until(func() -> bool: return _text(lobby.dialogs.modal, "FeeLine").contains("25 COINS"), 3.0)
	m = lobby.dialogs.modal
	_check(m.find_child("ConfirmOk", true, false) != null and _text(m, "FeeText") == LobbyCoins.FEE_RULES
		and _text(m, "FeeLine") == "FRIDAY BRAWL  ·  YOU HAVE 25 COINS AND 25 DIAMONDS", "the fee question follows the wallets (%s)" % _text(m, "FeeLine"))
	# ... and spent elsewhere below the fee: NOT ENOUGH COINS in its place, as when it opens
	_coins = 12
	_win = 4
	Server.poll_lobby()
	await _until(func() -> bool: return lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("NoCoinsAdd", true, false) != null, 3.0)
	m = lobby.dialogs.modal
	_check(m.find_child("ConfirmOk", true, false) == null and m.find_child("NoCoinsAdd", true, false) != null
		and _text(m, "NoCoinsHaveCoins/Text") == "8 COINS" and _text(m, "NoCoinsHaveGems/Text") == "4 DIAMONDS",
		"the wallets no longer cover the fee while the question is open: NOT ENOUGH COINS")
	lobby.dialogs.close_modal()
	await at.wait(0.2)
	_check(fee_follows == 1 and _held_by(Server.coins_changed, "FeeFollow") == 0, "the fee question's follow let go of Server with it")
	_coins = keep
	_win = keep_win
	Server._set_coins(keep, keep_win)
	# COINS: both wallets side by side, the total
	LobbyCoins.open_page(lobby)
	await at.wait(0.9)
	m = lobby.dialogs.modal
	var cw := m.find_child("CoinsWallet_coins", true, false) as Control
	var dw := m.find_child("CoinsWallet_diamonds", true, false) as Control
	_check(_text(m, "CoinsDepositCount") == "1230" and _text(m, "CoinsWinCount") == "120" and _text(m, "CoinsTotal") == "TOTAL  1350"
		and m.find_child("CoinsTx", true, false) != null and m.find_child("CoinsTeamBanner", true, false) == null,
		"COINS: COINS 1230 and DIAMONDS 120, TOTAL 1350, TRANSACTIONS (no team code)")
	_check(cw != null and dw != null and absf(cw.size.y - dw.size.y) < 1.0 and dw.position.x > cw.position.x + cw.size.x - 1.0
		and absf(cw.size.x - dw.size.x) < 2.0, "COINS: the two wallets side by side, the same size")
	for n in ["CoinsAddGo", "CoinsWithdraw", "CoinsTx"]:
		var b := m.find_child(n, true, false) as Control
		_check(b != null and b.size.y >= 56.0, "%s is 56 px high" % n)
	for id in ["p10", "p50", "p100", "p500"]:
		var b := m.find_child("CoinsBuy_" + id, true, false) as Control
		_check(b != null and b.size.y >= 200.0, "ADD COINS card %s is big" % id)
	_check(m.find_child("CoinsDaily", true, false) == null and m.find_child("CoinsWinHint", true, false) == null and _fits(m),
		"COINS: no daily coins note, no diamonds hint from the coins' +, every text fits")
	await at.shot("u06_coins_page")
	var sc := m.find_child("CoinsScroll", true, false) as ScrollContainer
	sc.scroll_vertical = 2000
	await at.wait(0.4)
	await at.shot("u07_coins_account")
	# this account in a paid room only the server knows of (its "active", nothing in Server.paid: the
	# app was started again since, or its /leave got no answer): RESTORE COINS greyed, and why under it,
	# with nothing to leave on this phone; the page follows the server while it is open
	_active = "t1"
	Server.poll_lobby()
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("CoinsRestoreWait", true, false) != null, 3.0)
	m = lobby.dialogs.modal
	sc = m.find_child("CoinsScroll", true, false) as ScrollContainer
	sc.scroll_vertical = 2000
	await at.wait(0.4)
	var restore := m.find_child("CoinsRestore", true, false) as Button
	var held_text := "A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (30 MINUTES AT MOST), THEN RESTORE"
	_check(Server.paid.is_empty() and restore != null and restore.disabled and restore.size.y >= 56.0 and _text(m, "CoinsRestoreWait") == held_text
		and _whole(m, "CoinsRestoreWait", sc) and _fits(m),
		"in a paid room this phone does not show: RESTORE COINS greyed, A PAID ROOM STILL HOLDS YOUR ENTRY FEE ... (no LEAVE IT: nothing to leave here)")
	await at.shot("u07b_restore_wait")
	_active = ""
	Server.poll_lobby()
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("CoinsRestoreWait", true, false) == null, 3.0)
	m = lobby.dialogs.modal
	restore = m.find_child("CoinsRestore", true, false) as Button
	_check(restore != null and not restore.disabled and m.find_child("CoinsRestoreWait", true, false) == null,
		"out of the paid room: RESTORE COINS usable again (the page open all along)")
	# RESTORE refused: the server holds this account's fee in a paid room (409 "busy" {mine: true}), one
	# this phone does not show: the same words
	_recover = "mine"
	await _tap(restore)
	m = lobby.dialogs.modal
	var code_box := m.find_child("RestoreCode", true, false) as LineEdit
	if code_box:
		code_box.text = "WXYZ-WXYZ-WXYZ"
	await _tap(m.find_child("RestoreGo", true, false) as Control)
	await _until(func() -> bool: return _text(lobby.dialogs.modal, "RestoreNote") != "RESTORING...", 3.0)
	m = lobby.dialogs.modal
	_check(_text(m, "RestoreNote") == held_text and _whole(m, "RestoreNote") and _whole(m, "RestoreGo") and _fits(m),
		"RESTORE refused (this account in a paid room this phone does not show): A PAID ROOM STILL HOLDS YOUR ENTRY FEE ...")
	var x_box := m.find_child("Close", true, false) as Button
	_check(not (m.find_child("RestoreGo", true, false) as Button).disabled and not (m.find_child("ConfirmCancel", true, false) as Button).disabled
		and x_box != null and not x_box.disabled and x_box.modulate.a == 1.0 and code_box != null and code_box.editable,
		"after a refusal the popup is usable again: RESTORE, CANCEL, the X and the code")
	await at.shot("u07c_restore_busy")
	# this phone's WELCOME BONUS not said yet (a popup over the lobby), then the coins of an old phone
	# that had its own: this one goes back (one per player). The answer is slow: RESTORING... stays as
	# it is (the server moves the coins whatever the phone does meanwhile): CANCEL, the X and back do
	# nothing, no WELCOME BONUS meanwhile. Then COINS RESTORED says it all; no WELCOME BONUS after it
	DirAccess.remove_absolute(ProjectSettings.globalize_path(BONUS_FILE))     # (a phone that has not said it)
	Server.fetch_me()
	await at.wait(0.5)
	_check(not Server.bonus_due.is_empty() and lobby.dialogs.modal.find_child("RestoreCode", true, false) != null,
		"a WELCOME BONUS due, not said over the RESTORE popup")
	var before := _coins
	_recover = "hold"
	var go := m.find_child("RestoreGo", true, false) as Button
	var cancel := m.find_child("ConfirmCancel", true, false) as Button
	var close_x := m.find_child("Close", true, false) as Button
	await _tap(go)
	_check(_held.size() == 1 and _text(m, "RestoreNote") == "RESTORING..." and go.disabled and cancel != null and cancel.disabled
		and close_x != null and close_x.disabled and close_x.modulate.a < 0.5 and not (m.find_child("RestoreCode", true, false) as LineEdit).editable
		and _whole(m, "RestoreNote") and _fits(m), "RESTORING...: RESTORE, CANCEL and the X greyed, the code as typed")
	await at.shot("u07d_restoring")
	await _tap(cancel)                    # (its press all the same: as if it were not greyed)
	lobby.dialogs.back()                  # (the X, Android's back)
	await at.wait(1.2)
	_check(lobby.dialogs.modal == m and _text(m, "RestoreNote") == "RESTORING..." and not Server.bonus_due.is_empty()
		and not _shows(lobby, "WelcomeBonus"), "RESTORING...: CANCEL and back do nothing until the answer comes; no WELCOME BONUS meanwhile")
	_release()
	await _until(func() -> bool: return _shows(lobby, "NoticeText"), 3.0)
	await at.wait(0.3)                    # (its fade in)
	m = lobby.dialogs.modal
	var said := _text(m, "NoticeText")
	_check(said == LobbyCoins.restored_text(before + 200, 10) and said.ends_with("This phone's welcome bonus (10 coins) went back: one welcome bonus per player.")
		and _whole(m, "NoticeText") and _whole(m, "NoticeOk") and Server.bonus_due.is_empty(),
		"COINS RESTORED: the coins in all, and this phone's welcome bonus that went back (%s)" % said.replace("\n", " / "))
	await at.shot("u07e_coins_restored")
	await _tap(m.find_child("NoticeOk", true, false) as Control)
	Server.fetch_me()
	await at.wait(1.2)
	_check(lobby.dialogs.modal == null and Server.bonus_due.is_empty(), "after it, over the bare lobby: no WELCOME BONUS for the coins that went back")
	# the RESTORE popup gone before the answer came (the game closed it: the player cannot): no WELCOME
	# BONUS over the bare lobby while the restore is out, then COINS RESTORED there, its bonus line too
	await _restore_again(lobby, before, "hold")
	lobby.dialogs.close_modal()
	await at.wait(1.5)
	_check(_held.size() == 1 and lobby.dialogs.modal == null and not Server.bonus_due.is_empty(),
		"the RESTORE popup gone while RESTORING...: no WELCOME BONUS over the bare lobby until the answer")
	_release()
	await _until(func() -> bool: return _shows(lobby, "NoticeText"), 3.0)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	said = _text(m, "NoticeText") if m else "?"
	_check(said == LobbyCoins.restored_text(before + 200, 10) and Server.bonus_due.is_empty() and _whole(m, "NoticeText") and _whole(m, "NoticeOk"),
		"... then COINS RESTORED over the bare lobby, the bonus that went back with it (%s)" % said.replace("\n", " / "))
	await at.shot("u07f_restored_lobby")
	if m:
		await _tap(m.find_child("NoticeOk", true, false) as Control)
	Server.fetch_me()
	await at.wait(1.2)
	_check(lobby.dialogs.modal == null and Server.bonus_due.is_empty(), "after it: no WELCOME BONUS for the coins that went back")
	# a restore whose answer never came (the server did it; the phone timed out): SERVER NOT REACHABLE,
	# then the ledger at once (/v1/me: its "recover_in" row since the call was sent) says it: COINS
	# RESTORED in the popup's place, and the WELCOME BONUS it took back never shows
	var mark := _asked_n
	await _restore_again(lobby, before, "lost")
	await _until(func() -> bool: return _shows(lobby, "NoticeText"), 3.0)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	said = _text(m, "NoticeText") if m else "?"
	_check(_since(mark).has("/v1/recover") and _since(mark).has("/v1/me") and said == LobbyCoins.restored_text(before + 200, 10)
		and Server.bonus_due.is_empty() and _whole(m, "NoticeText") and _whole(m, "NoticeOk"),
		"no answer to RESTORE (the server did it): the ledger says so, COINS RESTORED with the bonus that went back (%s)" % said.replace("\n", " / "))
	await at.shot("u07g_restored_lost")
	if m:
		await _tap(m.find_child("NoticeOk", true, false) as Control)
	Server.fetch_me()
	await at.wait(1.2)
	_check(lobby.dialogs.modal == null and Server.bonus_due.is_empty(), "after it: no WELCOME BONUS +10 COINS for the bonus the restore took back")
	_recover = ""
	_coins = before                       # (the tour's wallets as they were: 1230 coins, 120 diamonds)
	Server.poll_lobby()
	await at.wait(0.3)
	# the diamonds' "+": the COINS page on its DIAMONDS side
	lobby.dialogs.close_modal()
	await at.wait(0.2)
	await _tap(lobby.find_child("GemPill", true, false) as Control)
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m != null and _text(m, "CoinsWinHintText") == "WIN DIAMONDS IN PAID CUSTOM ROOMS" and m.find_child("CoinsPaidGo", true, false) != null
		and _fits(m), "the diamonds' +: COINS on its DIAMONDS side, WIN DIAMONDS IN PAID CUSTOM ROOMS")
	await at.shot("u06b_coins_win")
	# TRANSACTIONS
	await _tap(m.find_child("CoinsTx", true, false) as Control)
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m.find_child("TxRow_0", true, false) != null and m.find_child("TxFilter_withdrawals", true, false) != null
		and _text(m, "TxBalance/Text") == "1230" and _text(m, "TxGems/Text") == "120", "TRANSACTIONS lists the rows, both wallets at the top")
	var prize := _row(m, "prize")
	var fee2 := _row(m, "fee", -5)
	_check(prize != null and _text(prize, "TxGemAmount") == "+80" and prize.find_child("TxAmount", true, false) == null
		and fee2 != null and _text(fee2, "TxAmount") == "-15" and _text(fee2, "TxGemAmount") == "-5",
		"TRANSACTIONS: each row with its wallet (a prize in diamonds, a fee from both)")
	var took := _row_d(m, "bonus", -10)
	_check(took != null and _text(took, "TxReason") == "WELCOME BONUS TAKEN BACK (ONE PER PLAYER)" and _text(took, "TxAmount") == "-10"
		and _row_d(m, "bonus", 10) != null, "TRANSACTIONS ALL: the welcome bonus, and this phone's taken back in the server's words (-10)")
	await at.shot("u08_tx_all")
	var tx_sc := m.find_child("TxScroll", true, false) as ScrollContainer
	if took and tx_sc:
		tx_sc.ensure_control_visible(took)
		await at.wait(0.3)
		_check(_whole(m, took.name, tx_sc), "TRANSACTIONS ALL: the welcome bonus taken back, whole in the list")
		await at.shot("u08b_tx_bonus_back")
		tx_sc.scroll_vertical = 0
	await _tap(m.find_child("TxFilter_added", true, false) as Control)
	await at.wait(0.3)
	_check(_row_d(m, "bonus", 10) != null and _row_d(m, "bonus", -10) == null and _row(m, "buy") != null,
		"TRANSACTIONS ADDED: the welcome bonus and the coins bought, never a welcome bonus taken back")
	await at.shot("u09_tx_added")
	await _tap(m.find_child("TxFilter_withdrawals", true, false) as Control)
	await at.wait(0.3)
	var states: Array = []
	for n: Node in m.find_children("TxState", "", true, false):
		states.append(String(n.get_meta("text", "")))
	_check("REQUESTED" in states and "PAID" in states and "REJECTED" in states and m.find_child("TxNote", true, false) != null,
		"WITHDRAWALS: REQUESTED, PAID and REJECTED chips with the notes %s" % str(states))
	var long_row: Control = null
	for n: Node in m.find_children("TxRow_*", "", true, false):
		if String((n.get_meta("tx", {}) as Dictionary).get("ref", "")) == "W0000041":
			long_row = n as Control
	var long_l := long_row.find_child("TxReason", true, false) as Label if long_row else null
	_check(long_l != null and long_l.text == "WITHDRAWAL TO " + LONG_UPI.to_upper() and long_l.get_line_count() <= LobbyCoins.TX_REASON_LINES
		and long_l.get_visible_line_count() == long_l.get_line_count(),
		"WITHDRAWALS: a long UPI ID shown whole (on two lines at most), its state on the chip, not half in the words (%s)" % (long_l.text if long_l else "?"))
	_check(_fits(m), "TRANSACTIONS: every text fits")
	await at.shot("u09b_tx_withdrawals")
	await _tap(m.find_child("TxFilter_all", true, false) as Control)
	_tx_route = true
	LobbyCoins.open_tx(lobby)
	await at.wait(0.8)
	_check(lobby.dialogs.modal.find_child("TxError", true, false) != null, "TRANSACTIONS off the server: SERVER NOT REACHABLE")
	await at.shot("u10_tx_unreachable")
	_tx_route = false
	# the UPI ID typed over a fake keyboard
	LobbyCoins.open_withdraw(lobby)
	await at.wait(0.5)
	var field := lobby.dialogs.modal.find_child("WithdrawUpi", true, false) as LineEdit
	var keys := _fake_keyboard()
	field.grab_focus()
	field.text = "wolf.player@okbank"
	field.caret_column = field.text.length()
	KeyboardLift.fake_height = KB
	await at.wait(0.4)
	var kb := get_node(^"/root/Keyboard") as KeyboardLift
	var vs := get_viewport().get_visible_rect().size
	_check(kb.bar.visible and absf(kb.bar.position.y + kb.bar.size.y - (vs.y - KB)) < 1.0 and kb.ok.text == "OK" and kb.ok.size.y >= 56.0,
		"typing: the bar with OK sits right on the keyboard (%.0f)" % kb.bar.position.y)
	await at.shot("u11_keyboard_lift")
	KeyboardLift.fake_height = 0
	await at.wait(0.2)
	_check(not kb.bar.visible and not field.has_focus(), "the keyboard closed: the bar goes, the typing ends")
	KeyboardLift.fake_height = -1
	keys.queue_free()
	lobby.dialogs.close_modal()
	# the chat's bar (SEND) over a fake keyboard
	var fox := "f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0"
	Game.add_friend(fox, "NIGHTFOX21")      # (a chat is with a friend)
	LobbyNet.open(lobby, fox, "NIGHTFOX21", "friends")
	await at.wait(0.8)
	var cf := lobby.dialogs.modal.find_child("ChatField", true, false) as LineEdit if lobby.dialogs.modal else null
	_check(cf != null, "a friend's chat opens with its text box")
	if cf:
		keys = _fake_keyboard()
		cf.grab_focus()
		cf.text = "READY FOR THE PAID ROOM?"
		cf.caret_column = cf.text.length()
		KeyboardLift.fake_height = KB
		await at.wait(0.4)
		_check(kb.bar.visible and kb.ok.text == "SEND", "the chat's bar says SEND")
		await at.shot("u12b_chat_keyboard")
		KeyboardLift.fake_height = -1
		cf.release_focus()
		keys.queue_free()
	lobby.dialogs.close_modal()
	(Game.profile.friends as Dictionary).erase(fox)
	# WITHDRAW short of diamonds: 100 greyed, YOU NEED 100 DIAMONDS TO WITHDRAW
	_win = 60
	Server.poll_lobby()
	await at.wait(0.3)
	var follows := [Server.coins_changed.get_connections().size(), Server.config_changed.get_connections().size()]
	LobbyCoins.open_withdraw(lobby)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	var a100 := m.find_child("WithdrawAmount_100", true, false) as Button
	_check(a100 != null and a100.disabled and _text(m, "WithdrawNeed") == "YOU NEED 100 DIAMONDS TO WITHDRAW"
		and (m.find_child("WithdrawGo", true, false) as Button).disabled and _text(m, "WithdrawHave") == "60",
		"WITHDRAW with 60 diamonds: 100 greyed (NEED 40 MORE), YOU NEED 100 DIAMONDS TO WITHDRAW")
	_check(m.find_child("CoinsPaidGo", true, false) != null, "WITHDRAW short of diamonds: where they are won (PAID CUSTOM)")
	_check(_fits(m), "WITHDRAW: every text fits")
	await at.shot("u13a_withdraw_short")
	# diamonds that come while WITHDRAW is open (a prize, a refund): the page follows them
	_win = 120
	Server.poll_lobby()
	await _until(func() -> bool: return _text(lobby.dialogs.modal, "WithdrawHave") == "120", 4.0)
	await at.wait(0.2)
	m = lobby.dialogs.modal
	_check(not (m.find_child("WithdrawAmount_100", true, false) as Button).disabled and not (m.find_child("WithdrawNeed", true, false) as Control).visible
		and not (m.find_child("WithdrawGo", true, false) as Button).disabled and _text(m, "WithdrawHave") == "120"
		and not (m.find_child("WithdrawHint", true, false) as Control).visible, "WITHDRAW open while 60 diamonds become 120: the page follows")
	# the owner offers 8 amounts (the most the settings hold) while it is open: two rows inside the
	# form; the diamonds, the rate, WITHDRAW and every amount on the screen
	var keep_amounts := _cfg.duplicate(true)
	var eight := [100, 200, 300, 500, 1000, 2000, 5000, 100000]
	_cfg = keep_amounts.merged({"withdraw_amounts": eight})
	Server.fetch_config()
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("WithdrawAmount_100000", true, false) != null, 4.0)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	var vis := get_viewport().get_visible_rect().grow(0.5)
	var form := m.find_child("WithdrawForm", true, false) as Control
	var inside := form != null and form.size.x <= LobbyCoins.WITHDRAW_FORM_W + 0.5
	for n: int in eight:
		var c := m.find_child("WithdrawAmount_%d" % n, true, false) as Control
		inside = (inside and c != null and form.get_global_rect().grow(0.5).encloses(c.get_global_rect()) and vis.encloses(c.get_global_rect())
			and c.size.y >= 56.0 and c.size.x >= 120.0)
	for nm: String in ["WithdrawUpi", "WithdrawGo", "WithdrawCard", "WithdrawHave", "WithdrawRate", "WithdrawHow"]:
		var c2 := m.find_child(nm, true, false) as Control
		inside = inside and c2 != null and vis.encloses(c2.get_global_rect())
	_check(inside and (m.find_child("WithdrawAmounts", true, false) as GridContainer).columns == LobbyCoins.AMOUNT_COLS and _fits(m),
		"WITHDRAW with 8 amounts: two rows inside the form; the diamonds, the rate, WITHDRAW on the screen")
	await at.shot("u13c_withdraw_8_amounts")
	_cfg = keep_amounts
	Server.fetch_config()
	await at.wait(0.5)
	# WITHDRAW with them
	_win = 120
	Server.poll_lobby()
	await at.wait(0.3)
	LobbyCoins.open_withdraw(lobby)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	_check(m.find_child("WithdrawBanner", true, false) == null and m.find_child("CoinsPaidGo", true, false) == null
		and not (m.find_child("WithdrawAmount_100", true, false) as Button).disabled
		and _text(m, "WithdrawRate") == "100 DIAMONDS = ₹100" and not _text(m, "WithdrawNeed").contains("NEED")
		and (m.find_child("WithdrawAmount_100", true, false) as Control).size.y >= 56.0,
		"WITHDRAW: 100 DIAMONDS = ₹100, the server's amounts (100), no test banner")
	(m.find_child("WithdrawUpi", true, false) as LineEdit).text = "wolf"
	await _tap(m.find_child("WithdrawGo", true, false) as Control)
	_check(_text(m, "WithdrawNote") == "CHECK UPI ID", "a UPI ID that is not one: CHECK UPI ID")
	(m.find_child("WithdrawUpi", true, false) as LineEdit).text = "wolf.player@okbank"
	(m.find_child("WithdrawNote", true, false) as Label).text = ""
	await at.shot("u13_withdraw")
	await _tap(m.find_child("WithdrawGo", true, false) as Control)
	await at.wait(0.3)
	await at.shot("u13b_withdraw_confirm")
	await _tap(lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Control)
	await at.wait(0.6)
	m = lobby.dialogs.modal
	_check(m.find_child("WithdrawDone", true, false) != null and _text(m, "WithdrawSent") == "REQUEST SENT" and _text(m, "WithdrawId") == "W0000042"
		and Server.win_coins == 20 and _fits(m), "the request: REQUEST SENT with its ID; the diamonds follow (20 left)")
	await at.shot("u14_withdraw_done")
	# the PAY page: BACK and CANCEL only close it
	var order := ServerApi.clean_order({"oid": OID, "pack": "p100", "coins": 100, "inr": "100.00", "qr_svg": "", "ttl": 180}, Time.get_ticks_msec())
	LobbyBuy.open_pay(lobby, order)
	await at.wait(0.5)
	await at.shot("u15_pay_page")
	await _tap(lobby.dialogs.modal.find_child("PayCancel", true, false) as Control)
	await at.wait(0.3)
	await at.shot("u16_cancel_payment")
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	_check(follows == [Server.coins_changed.get_connections().size(), Server.config_changed.get_connections().size()],
		"WITHDRAW's follow let go of Server with its page (%s)" % str(follows))
	Server.coins_added.emit(100)
	await at.wait(0.35)
	var toast := lobby.find_child("LobbyToast", true, false) as Control
	var pill_fx := lobby.find_child("CoinPillFx", true, false) as LobbyCoins.PillFx
	var notice_l := lobby.find_child("LobbyNotice", true, false) as Control
	var t_rect := toast.get_global_rect() if toast else Rect2()
	_check(toast != null and pill_fx != null and notice_l != null and notice_l.is_visible_in_tree()
		and not t_rect.intersects((lobby.find_child("CoinPill", true, false) as Control).get_global_rect())
		and not t_rect.intersects((lobby.find_child("GemPill", true, false) as Control).get_global_rect())
		and t_rect.position.y >= notice_l.global_position.y + LobbyCoins.NOTICE_STRIP_Y + LobbyCoins.NOTICE_STRIP_H
		and t_rect.position.y >= pill_fx.plus_bottom()
		and pill_fx.global_position.y + pill_fx.plus_y(0.0) - LobbyCoins.PLUS_HALF >= notice_l.global_position.y + LobbyCoins.NOTICE_STRIP_Y + LobbyCoins.NOTICE_STRIP_H,
		"+100 COINS ADDED drops under the wallets, the notice line and the +100, covering none (%s)" % str(t_rect))
	await at.shot("u17_coins_added")
	if toast:
		toast.queue_free()                # (its tap is the player's: the tour goes on without it)
	# parts switched off by the owner: the buttons stay and say NOT AVAILABLE RIGHT NOW and why
	await at.wait(1.2)
	_cfg = {"features": {"buy": false, "withdraw": false, "paid": false}}
	Server.fetch_config()
	await at.wait(0.4)
	LobbyCoins.open_page(lobby)
	await at.wait(0.6)
	m = lobby.dialogs.modal
	_check(m.find_child("CoinsClosed", true, false) != null and _text(m.find_child("CoinsClosed", true, false), "ClosedWhy") == LobbyCoins.OFF_BOTH
		and _text(m, "CoinsDepositSub") == ServerApi.CLOSED_TEXT
		and _text(m, "CoinsWinSub") == ServerApi.CLOSED_TEXT and bool((m.find_child("CoinsBuy_p10", true, false) as Control).get_meta("closed", false))
		and not (m.find_child("CoinsWithdraw", true, false) as Button).disabled and not _has_code(m), "switched off: COINS says NOT AVAILABLE RIGHT NOW and why in one sentence, no error code")
	await at.shot("u19_feature_off")
	await _tap(m.find_child("CoinsWithdraw", true, false) as Control)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	_check(m.find_child("ClosedNotice", true, false) != null and _text(m, "NoticeText") == String(ServerApi.OFF_TEXT.withdraw),
		"WITHDRAW switched off: NOT AVAILABLE RIGHT NOW and why")
	await at.shot("u19b_closed_notice")
	lobby.dialogs.close_modal()
	lobby.friends.rooms_paid = true
	lobby.friends.open("rooms")
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m.find_child("PaidClosed", true, false) != null and m.find_child("PaidEmptyCreate", true, false) == null
		and (m.find_child("RoomsCreate", true, false) as Button).disabled and not _has_code(m),
		"PAID CUSTOM switched off: NOT AVAILABLE RIGHT NOW and why, nothing that looks usable (CREATE PAID greyed, no big CREATE PAID ROOM)")
	var all_tab := m.find_child("RoomsTab_0", true, false) as Button
	_check(_text(m, "RoomsCount") == "" and all_tab != null and not all_tab.text.right(1).is_valid_int(),
		"PAID CUSTOM switched off: no room counts (%s, '%s')" % [all_tab.text if all_tab else "?", _text(m, "RoomsCount")])
	await at.shot("u19c_paid_closed")
	# switched on again while PAID CUSTOM is open: CREATE PAID usable again, the list back
	var keep_off := _cfg.duplicate(true)
	_cfg = {}
	Server.fetch_config()
	await _until(func() -> bool: return not (lobby.dialogs.modal.find_child("RoomsCreate", true, false) as Button).disabled, 3.0)
	m = lobby.dialogs.modal
	_check(not (m.find_child("RoomsCreate", true, false) as Button).disabled and m.find_child("PaidClosed", true, false) == null,
		"PAID CUSTOM switched on again while open: CREATE PAID usable again")
	_cfg = keep_off
	Server.fetch_config()
	await _until(func() -> bool: return (lobby.dialogs.modal.find_child("RoomsCreate", true, false) as Button).disabled, 3.0)
	_check((lobby.dialogs.modal.find_child("RoomsCreate", true, false) as Button).disabled, "... and switched off again: greyed again")
	lobby.dialogs.close_modal()
	# a maintenance: the lobby's line says the server's text; every part says it
	_cfg = {"maintenance": "SERVER MAINTENANCE TILL 6 PM. PRACTICE STILL WORKS.", "notice": "NEW SEASON STARTS FRIDAY"}
	Server.fetch_config()
	await at.wait(0.5)
	_check(LobbyCoins.notice_now()[0] == "maintenance" and (lobby.find_child("LobbyNotice", true, false) as Control).visible,
		"a maintenance: the lobby's line says it (before the notice)")
	await at.shot("u20_maintenance")
	# UPDATE NEEDED: the online parts show the panel; PRACTICE goes on
	_cfg = {"min_version_code": ServerApi.VERSION_CODE + 1, "update_url": "https://wa-dl.wolfarena.workers.dev/wolf-arena.apk"}
	Server.fetch_config()
	await at.wait(0.5)
	_check(LobbyCoins.notice_now()[0] == "update", "update needed: the lobby's line says UPDATE NEEDED")
	await at.shot("u21_update_line")
	LobbyCoins.open_page(lobby)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	_check(m.find_child("UpdateNeeded", true, false) != null and m.find_child("UpdateGo", true, false) != null
		and m.find_child("CoinsPage", true, false) == null and _fits(m), "update needed: COINS shows UPDATE NEEDED with UPDATE")
	await at.shot("u21b_update_needed")
	lobby.dialogs.close_modal()
	lobby.friends.rooms_paid = true
	lobby.friends.open("rooms")
	await at.wait(0.4)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("UpdateNeeded", true, false) != null, "update needed: PAID CUSTOM too")
	lobby.dialogs.close_modal()
	# ... FRIENDS' (and a player card's) DUEL 1 VS 1 sends no challenge
	lobby.friends.challenge("f".repeat(32))
	await at.wait(0.3)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("UpdateNeeded", true, false) != null and cloud.waiting_for() == ""
		and cloud._outgoing.is_empty(), "update needed: DUEL 1 VS 1 challenges nobody, says UPDATE NEEDED")
	lobby.dialogs.close_modal()
	# ... ACCEPT on a DUEL CHALLENGE that comes in declines it (the challenger hears at once)
	cloud._incoming = {"id": "f".repeat(32), "name": "RIVAL", "room": "00".repeat(16), "aes": PackedByteArray(),
		"mac": Crypto.new().generate_random_bytes(32), "t": Time.get_ticks_msec()}
	lobby.friends._show_challenge("RIVAL")
	await at.wait(0.3)
	await _tap(lobby.dialogs.modal.find_child("AcceptButton", true, false) as Control)
	await at.wait(0.3)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("UpdateNeeded", true, false) != null and not cloud.has_invite()
		and not cloud.in_session and cloud.opponent.is_empty(), "update needed: ACCEPT on a DUEL CHALLENGE declines it, says UPDATE NEEDED")
	lobby.dialogs.close_modal()
	# ... and a GROUP INVITE neither joins by itself (JOIN ME ANYTIME) nor on ACCEPT
	cloud._ginv = {"id": "f".repeat(32), "name": "RIVAL", "bundle": "default", "gid": "00".repeat(16), "room": "00".repeat(16),
		"aes": PackedByteArray(), "mac": Crypto.new().generate_random_bytes(32), "size": 2, "t": Time.get_ticks_msec()}
	lobby.friends._show_group_invite("RIVAL")
	await at.wait(0.3)
	await _tap(lobby.dialogs.modal.find_child("AcceptButton", true, false) as Control)
	await at.wait(0.3)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("UpdateNeeded", true, false) != null
		and cloud.group_invite_from().is_empty() and not cloud.in_group(), "update needed: ACCEPT on a GROUP INVITE declines it, says UPDATE NEEDED")
	lobby.dialogs.close_modal()
	var keep_status: Variant = Game.settings.get("team_status", 1)
	Game.settings.team_status = 0                 # (JOIN ME ANYTIME)
	cloud._ginv = {"id": "f".repeat(32), "name": "RIVAL", "bundle": "default", "gid": "00".repeat(16), "room": "00".repeat(16),
		"aes": PackedByteArray(), "mac": Crypto.new().generate_random_bytes(32), "size": 2, "t": Time.get_ticks_msec()}
	lobby.friends._on_group_invited("RIVAL")
	await at.wait(0.3)
	_check(not cloud.group_invite_from().is_empty() and not cloud.in_group() and lobby.dialogs.modal != null
		and lobby.dialogs.modal.find_child("GroupInviteText", true, false) != null, "update needed: JOIN ME ANYTIME does not join by itself (it asks)")
	cloud.answer_group_invite(false)
	lobby.dialogs.close_modal()
	Game.settings.team_status = keep_status
	_check(not Lobby.start_route("training", 1) in LobbyCoins.ONLINE_ROUTES, "update needed: PRACTICE keeps working")
	_cfg = {}
	Server.fetch_config()
	await at.wait(0.4)
	# a new install the server has no room for (403 server_full): said once over the lobby, the pills
	# read FULL, the COINS page says why; nothing else changes
	Server.full = true
	Server._set_coins(-1)
	LobbyCoins.full_told = false
	Server.full_changed.emit()
	await at.wait(0.4)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("NoticeText", true, false) != null, "SERVER IS FULL said over the lobby")
	await at.shot("u18_server_full")
	lobby.dialogs.close_modal()
	LobbyCoins.open_page(lobby)
	await at.wait(0.6)
	_check(_text(lobby.dialogs.modal, "CoinsOffline") == Server.full_text()
		and (lobby.dialogs.modal.find_child("CoinsBuy_p10", true, false) as Button).disabled, "COINS: the server is full")
	await at.shot("u18b_coins_full")
	lobby.dialogs.close_modal()
	Server.full = false
	Server.transport = Callable()
	Server.bonus_path = keep_bonus_path
	DirAccess.remove_absolute(ProjectSettings.globalize_path(BONUS_FILE))
	return _fails


## Whether the lobby's top bar parts keep clear of each other: the player card, the wallets, the
## notice line (when shown), the search and room tabs (when shown) and the logo (when shown).
func _top_bar_clear(lobby: Lobby) -> bool:
	var parts := {}
	for n in ["WalletBar", "LobbyNotice", "SearchTab", "RoomTab", "Logo"]:
		var c := lobby.find_child(n, true, false) as Control
		if c and c.is_visible_in_tree():
			parts[n] = c.get_global_rect()
	var ok := parts.has("WalletBar")
	var names := parts.keys()
	for i in names.size():
		for j in range(i + 1, names.size()):
			var a: Rect2 = parts[names[i]]
			var b: Rect2 = parts[names[j]]
			if a.grow(-1.0).intersects(b.grow(-1.0)):
				print("[shots_ui3] overlap: %s %s / %s %s" % [names[i], str(a), names[j], str(b)])
				ok = false
	var card := lobby.find_child("EditName", true, false) as Control
	if card and parts.has("WalletBar") and card.get_global_rect().end.x > (parts.WalletBar as Rect2).position.x:
		print("[shots_ui3] the wallets cover the player card")
		ok = false
	return ok


## The name VIEW DETAILS shows in its place `i` ("OPEN" for a free place), "?" when there is none.
func _slot(sheet: Control, i: int) -> String:
	var slot := sheet.find_child("DetailsSlot_%d" % i, true, false) if sheet else null
	var l := slot.find_child("Name", true, false) as Label if slot else null
	return l.text if l else "?"


## Whether VIEW DETAILS marks its place `i` as the host's.
func _slot_host(sheet: Control, i: int) -> bool:
	var slot := sheet.find_child("DetailsSlot_%d" % i, true, false) if sheet else null
	var tag := slot.find_child("Host", true, false) as Label if slot else null
	return tag != null and tag.visible


## Whether VIEW DETAILS' panel is whole on the screen.
func _on_screen(sheet: Control) -> bool:
	var p := sheet.find_child("DetailsPanel", true, false) as Control if sheet else null
	return p != null and get_viewport().get_visible_rect().grow(0.5).encloses(p.get_global_rect())


## Whether the popup open over the lobby (none: false) has a node named `node_name`.
func _shows(lobby: Lobby, node_name: String) -> bool:
	var m := lobby.dialogs.modal
	return m != null and is_instance_valid(m) and m.find_child(node_name, true, false) != null


## Whether the fake server was asked `path` (lately).
func _asked(path: String) -> bool:
	return path in _paths


## How many of `sig`'s connections are held by a node named `node_name` (a page's follow).
func _held_by(sig: Signal, node_name: String) -> int:
	var n := 0
	for c: Dictionary in sig.get_connections():
		var o: Object = (c.callable as Callable).get_object()
		if is_instance_valid(o) and o is Node and String((o as Node).name) == node_name:
			n += 1
	return n


## The paths asked since `mark` (an earlier _asked_n), oldest first (the newest 200 at most).
func _since(mark: int) -> Array:
	return _paths.slice(maxi(0, _paths.size() - (_asked_n - mark)))


## Waits until `cond` holds, `limit` s at most: the game's seconds, as its timers count them (a busy
## machine's slow frames each count a capped step, so they run behind the clock on the wall).
func _until(cond: Callable, limit: float) -> void:
	var waited := 0.0
	while not bool(cond.call()) and waited < limit:
		await _at.wait(0.2)
		waited += 0.2


## A TRANSACTIONS row of the kind `kind` (and that diamonds' part, when given).
func _row(m: Control, kind: String, w := 0) -> Control:
	for n: Node in m.find_children("TxRow_*", "", true, false):
		var e: Dictionary = n.get_meta("tx", {})
		if String(e.get("kind", "")) == kind and (w == 0 or int(e.get("w", 0)) == w):
			return n as Control
	return null


## A TRANSACTIONS row of the kind `kind` that moved `d` coins in all.
func _row_d(m: Control, kind: String, d: int) -> Control:
	for n: Node in m.find_children("TxRow_*", "", true, false):
		var e: Dictionary = n.get_meta("tx", {})
		if String(e.get("kind", "")) == kind and int(e.get("d", 0)) == d:
			return n as Control
	return null


## Whether the control `node_name` under `c` shows whole: on the screen, inside its popup's frame (and
## `clip`, a scroll's window, when given), every line of a label shown.
func _whole(c: Node, node_name: String, clip: Control = null) -> bool:
	var n := c.find_child(node_name, true, false) as Control if c else null
	if n == null or not n.is_visible_in_tree():
		print("[shots_ui3] not shown: %s" % node_name)
		return false
	var r := n.get_global_rect()
	var frame := c.find_child("Frame", true, false) as Control
	var ok := get_viewport().get_visible_rect().grow(0.5).encloses(r) and (frame == null or frame.get_global_rect().grow(0.5).encloses(r)) \
		and (clip == null or clip.get_global_rect().grow(0.5).encloses(r))
	if n is Label and (n as Label).get_visible_line_count() < (n as Label).get_line_count():
		ok = false
	if not ok:
		print("[shots_ui3] not whole: %s %s (screen %s)" % [node_name, str(r), str(get_viewport().get_visible_rect())])
	return ok


## The text of the Label at `path` under `c` (a name, or name/child), "?" when there is none.
func _text(c: Node, path: String) -> String:
	if c == null:
		return "?"
	var parts := path.split("/")
	var n := c.find_child(parts[0], true, false)
	if n and parts.size() > 1:
		n = n.get_node_or_null(NodePath(parts[1]))
	return (n as Label).text if n is Label else "?"


## Whether a label of `c` shows an error code (a word of the server's: "off", "maintenance", 403 / 503).
func _has_code(c: Control) -> bool:
	for n: Node in c.find_children("*", "Label", true, false):
		var t := (n as Label).text
		if t in ["off", "maintenance", "OFF", "MAINTENANCE"] or t.contains("403") or t.contains("503"):
			return true
	return false


## Every Label in `c` that does not wrap shows its whole text (no cut text).
func _fits(c: Control) -> bool:
	var ok := true
	for n: Node in c.find_children("*", "Label", true, false):
		var l := n as Label
		if l.is_visible_in_tree() and l.autowrap_mode == TextServer.AUTOWRAP_OFF and l.text_overrun_behavior == TextServer.OVERRUN_NO_TRIMMING:
			var w := l.get_theme_font("font").get_string_size(l.text, HORIZONTAL_ALIGNMENT_LEFT, -1, l.get_theme_font_size("font_size")).x
			if w > l.size.x + 2.0:
				print("[shots_ui3] cut: '%s' %.0f > %.0f" % [l.text, w, l.size.x])
				ok = false
	return ok


## RESTORE COINS once more (the COINS page, its RESTORE COINS, a code, RESTORE) with the fake server
## as before any restore (`coins` in all, no take-back in its ledger) and this phone's WELCOME BONUS
## due again (not said yet: not over the popup); `mode` its answer (_recover).
func _restore_again(lobby: Lobby, coins: int, mode: String) -> void:
	_coins = coins
	_restored_at = 0
	_recover = ""
	Server.poll_lobby()
	LobbyCoins.open_page(lobby)
	await _at.wait(0.9)
	var m := lobby.dialogs.modal
	await _tap(m.find_child("CoinsRestore", true, false) as Control if m else null)
	m = lobby.dialogs.modal
	DirAccess.remove_absolute(ProjectSettings.globalize_path(BONUS_FILE))
	Server.fetch_me()
	await _at.wait(0.5)
	var box := m.find_child("RestoreCode", true, false) as LineEdit if m else null
	_check(box != null and not Server.bonus_due.is_empty() and not _shows(lobby, "WelcomeBonus"),
		"RESTORE COINS again: a WELCOME BONUS due, not said over its popup")
	if box:
		box.text = "WXYZ-WXYZ-WXYZ"
	_recover = mode
	await _tap(m.find_child("RestoreGo", true, false) as Control if m else null)


## Two free rooms and one with the paid challenge's ID and host in the hub (as the relay's cards
## are listed), then the paid cards again for those hosts.
func _put_rooms() -> void:
	var hub := NetRooms.hub()
	var now := int(Time.get_unix_time_from_system())
	var rooms := [{"host": "HOSTY", "name": "FRIDAY FIGHTS", "size": 2, "filled": 1, "total": 4, "rules": "FIRST TO 4 - HP 200", "pw": false, "code": "111111"},
		{"host": "RAVEN", "name": "SNIPERS ONLY", "size": 1, "filled": 1, "total": 2, "rules": "FIRST TO 5 - ONE GUN", "pw": true, "code": "222222"},
		{"host": "NIGHTFOX", "name": "FRIDAY BRAWL", "size": 2, "filled": 2, "total": 4, "rules": "FIRST TO 4 - HP 200", "pw": false, "code": "424242"}]
	for f: Dictionary in rooms:
		var id := ("%s-host" % String(f.code)).sha256_text().left(32)
		_hosts.append(id)
		var e := f.duplicate()
		e.merge({"id": id, "ts": now, "seen": Time.get_ticks_msec() + 600000, "first": hub.cards.size() + 1, "sv": NetRooms.SIGNS, "rank": 2})
		hub.cards[id] = e
	Server.fetch_open(true)


## A grey block where a phone's keyboard would be (the capture shows where the bar sits).
func _fake_keyboard() -> CanvasLayer:
	var l := CanvasLayer.new()
	l.layer = KeyboardLift.LAYER - 1
	var r := ColorRect.new()
	r.color = Color(0.17, 0.17, 0.19)
	var vs := get_viewport().get_visible_rect().size
	r.position = Vector2(0, vs.y - KB)
	r.size = Vector2(vs.x, KB)
	l.add_child(r)
	for row in 4:
		for k in 10:
			var key := ColorRect.new()
			key.color = Color(0.3, 0.3, 0.33)
			key.position = Vector2(20 + k * (vs.x - 40) / 10.0, vs.y - KB + 14 + row * 78)
			key.size = Vector2((vs.x - 40) / 10.0 - 10, 64)
			l.add_child(key)
	get_tree().root.add_child(l)
	return l


func _fake(req: Dictionary, done: Callable) -> void:
	_paths.append(String(req.path).trim_prefix(ServerApi.base_path()))
	_asked_n += 1
	if _paths.size() > 200:
		_paths.pop_front()
	var path := String(req.path).trim_prefix(ServerApi.base_path())
	var a := _answer(String(req.method), path, String(req.body))
	if path == "/v1/recover" and _recover == "hold":
		_held.append([done, int(a[0]), JSON.stringify(a[1])])
		return
	if path == "/v1/recover" and _recover == "lost":
		done.call_deferred(0, "")         # (moved on the server; the phone hears nothing)
		return
	done.call_deferred(int(a[0]), JSON.stringify(a[1]))


## The answers held back (_recover "hold") come now.
func _release() -> void:
	for h: Array in _held:
		(h[0] as Callable).call_deferred(int(h[1]), String(h[2]))
	_held = []


func _answer(method: String, path: String, body: String) -> Array:
	var me := Game.cloud_service().my_id
	var now := Cloud.unix_ms()
	if path == ServerApi.HELLO_PATH:
		return [200, {"ok": true, "id": me, "coins": _coins, "win_coins": _win, "fresh": false, "recovery": "", "daily": 0}]
	if path.begins_with("/v1/lobby"):
		return [200, {"ok": true, "coins": _coins, "win_coins": _win, "active": _active, "invites": []}]
	if path == "/v1/me":
		var ledger: Array = []
		if _restored_at > 0:             # (the server's batch: the coins moved in, this phone's bonus back)
			ledger.append({"d": -10, "kind": "bonus", "ref": OLD_ID, "at": _restored_at, "bal": _coins})
			ledger.append({"d": 210, "kind": "recover_in", "ref": OLD_ID, "at": _restored_at, "bal": _coins + 10})
		if _bonus_at > 0:
			ledger.append({"d": 10, "kind": "bonus", "ref": "", "at": _bonus_at, "bal": 10})
		return [200, {"ok": true, "coins": _coins, "win_coins": _win, "active": _active, "ledger": ledger}]
	if path == "/v1/recover":
		if _recover == "mine":
			return [409, {"ok": false, "err": "busy", "mine": true}]
		_coins += 200                    # (the old phone's 210, less this phone's welcome bonus: one per player)
		_restored_at = now
		return [200, {"ok": true, "coins": _coins, "win_coins": _win, "bonus_back": 10}]
	if path.begins_with("/v1/t/open"):
		var cards := _cards(now)
		if not _t1_listed:
			cards.remove_at(0)
		return [200, {"ok": true, "list": cards}]
	if method == "GET" and path in ["/v1/t/t1", "/v1/t/t2", "/v1/t/t3"]:
		return [200, _page(path.trim_prefix("/v1/t/"), now)]
	if path == "/v1/tx":
		if _tx_route:
			return [404, {"ok": false, "err": "route"}]
		return [200, {"ok": true, "rows": [
			{"at": now - 600000, "kind": "prize", "d": 80, "w": 80, "ref": "t9", "reason": "Prize won: Friday Brawl", "order": null},
			{"at": now - 1800000, "kind": "fee", "d": -20, "w": 0, "ref": "t9", "reason": "Entry fee: Friday Brawl", "order": null},
			{"at": now - 2400000, "kind": "withdraw", "d": -100, "w": -100, "ref": "W0000041", "reason": "Withdrawal to %s (requested)" % LONG_UPI,
				"withdrawal": {"upi": LONG_UPI, "state": "requested", "note": ""}},
			{"at": now - 3600000, "kind": "buy", "d": 100, "w": 0, "ref": OID, "reason": "Coins bought (UPI ₹100.00)",
				"order": {"oid": OID, "inr": "100.00", "utr": "412345678901", "state": "paid", "pack": "p100"}},
			{"at": now - 5000000, "kind": "withdraw", "d": -100, "w": -100, "ref": "W0000040", "reason": "Withdrawal to wolf.player@okbank (paid)",
				"withdrawal": {"upi": "wolf.player@okbank", "state": "paid", "note": "Paid by UPI, UTR 412345678902"}},
			{"at": now - 6000000, "kind": "withdraw_back", "d": 100, "w": 100, "ref": "W0000039", "reason": "Withdrawal rejected: the name does not match",
				"withdrawal": {"upi": "wolf@okbank", "state": "rejected", "note": "The name on this UPI ID does not match. Your diamonds are back."}},
			{"at": now - 6100000, "kind": "withdraw", "d": -100, "w": -100, "ref": "W0000039", "reason": "Withdrawal to wolf@okbank (rejected)",
				"withdrawal": {"upi": "wolf@okbank", "state": "rejected", "note": "The name on this UPI ID does not match."}},
			{"at": now - 7000000, "kind": "refund", "d": 20, "w": 0, "ref": "t8", "reason": "Refund: Night Duel (host closed the room)", "order": null},
			{"at": now - 7100000, "kind": "fee", "d": -20, "w": -5, "ref": "t8", "reason": "Entry fee: Night Duel", "order": null},
			{"at": now - 8000000, "kind": "bonus", "d": -10, "w": 0, "ref": OLD_ID, "reason": "Welcome bonus taken back (one per player)", "order": null},
			{"at": now - 8000000, "kind": "recover_in", "d": 210, "w": 0, "ref": OLD_ID, "reason": "Coins moved from your old phone", "order": null},
			{"at": now - 9000000, "kind": "bonus", "d": 10, "w": 0, "ref": "", "reason": "Welcome bonus", "order": null}],
			"orders": [{"oid": "WA00BEEF00BEEF00BEEF00BEEF", "inr": "500.00", "coins": 500, "pack": "p500", "state": "pending", "utr": "", "created": now - 120000},
				{"oid": "WA00DEAD00DEAD00DEAD00DEAD", "inr": "10.00", "coins": 10, "pack": "p10", "state": "expired", "utr": "", "created": now - 8000000}]}]
	if path == "/v1/withdraw":
		var ask: Variant = JSON.parse_string(body)
		var amount := int((ask as Dictionary).get("amount", 0)) if ask is Dictionary else 0
		if amount > _win:
			return [402, {"ok": false, "err": "win"}]
		_coins -= amount
		_win -= amount
		return [200, {"ok": true, "wid": "W0000042", "amount": amount, "state": "requested", "note": "", "coins": _coins, "win_coins": _win}]
	if path == "/v1/t/create":
		var made: Variant = JSON.parse_string(body)
		var fee := int((made as Dictionary).get("fee", 0)) if made is Dictionary else 0
		if not fee in (_cfg.get("fees", ServerApi.FEES) as Array):
			return [400, {"ok": false, "err": "bad"}]     # (as the server: a fee its settings do not offer)
		return [200, {"ok": true}]
	if path.begins_with("/v1/buy/"):
		return [200, {"ok": true, "state": "pending", "balance": _coins, "win_coins": _win}]
	if path == ServerApi.STATUS_PATH:
		return [200, {"ok": true, "v": 2, "test_mode": false, "fees": ServerApi.FEES, "cfg": _cfg}]
	return [200, {"ok": true}] if method == "GET" else [200, {"ok": true}]


## The open challenges the fake server lists (FRIDAY BRAWL first: its players and state follow the tour).
func _cards(now: int) -> Array:
	var host: String = _hosts[2] if _hosts.size() > 2 else "c".repeat(32)
	var r1 := RoomRules.classic(2, "FRIDAY BRAWL")
	r1.hp = 100
	r1.speed = 125
	r1.rounds = 7
	if _t1_made == 0:
		_t1_made = now - 60000
	return [
		{"tid": "t1", "host": host, "host_name": "NIGHTFOX", "name": "FRIDAY BRAWL", "code": "424242", "fee": 20, "size": 2, "paid": _t1_paid, "total": 4, "pw": false, "created": _t1_made, "rules": RoomRules.text(r1)},
		{"tid": "t2", "host": "d".repeat(32), "host_name": "KESTREL", "name": "HIGH STAKES DUEL", "code": "515151", "fee": 50, "size": 1, "paid": 1, "total": 2, "pw": true, "created": now - 30000, "rules": RoomRules.text(RoomRules.classic(1, "HIGH STAKES DUEL"))},
		{"tid": "t3", "host": "e".repeat(32), "host_name": "MONSOON", "name": "SQUAD SUNDAY", "code": "616161", "fee": 10, "size": 4, "paid": 8, "total": 8, "pw": false, "created": now - 90000, "rules": T3_RULES}]


## A challenge's page (GET /v1/t/<tid>) as the server sends it: its card, state and deadline, and
## every entry (a refunded one too: the game lists the players holding a place only).
func _page(tid: String, now: int) -> Dictionary:
	var card: Dictionary = {}
	for c: Dictionary in _cards(now):
		if String(c.tid) == tid:
			card = c.duplicate()
	var players: Array = []
	match tid:
		"t1":
			players = [{"id": "v".repeat(32), "name": "viper", "team": 0, "st": "paid", "prize": 0},
				{"id": String(card.host), "name": "NIGHTFOX", "team": 0, "st": "paid", "prize": 0},
				{"id": "q".repeat(32), "name": "QUITTER", "team": 0, "st": "refunded", "prize": 0}]
			for n: String in ["BLAZE", "ORCA"].slice(0, maxi(_t1_paid - 2, 0)):
				players.append({"id": n.sha256_text().left(32), "name": n, "team": 0, "st": "paid", "prize": 0})
			card.state = _t1_state
			card.pot = _t1_pot
		"t2":
			players = [{"id": String(card.host), "name": "KESTREL", "team": 0, "st": "paid", "prize": 0}]
		"t3":
			players = [{"id": String(card.host), "name": "MONSOON", "team": 0, "st": "paid", "prize": 0}]
			for n: String in ["TIDE", "SQUALL", "DRIZZLE", "GALE", "HAIL", "MIST", "STORM"]:
				players.append({"id": n.sha256_text().left(32), "name": n, "team": 0, "st": "paid", "prize": 0})
	card.merge({"state": "open", "started": 0, "ended": 0, "pot": 0, "outcome": null, "deadline": int(card.get("created", now)) + ServerApi.OPEN_MAX_MS})
	return {"ok": true, "t": card, "players": players, "me": null}


func _tap(c: Control) -> void:
	if c == null:
		_check(false, "a control to tap is missing")
		return
	(c as BaseButton).pressed.emit()
	await _at.wait(0.4)


func _check(cond: bool, what: String) -> void:
	if not cond:
		_fails += 1
		print("[shots_ui3] FAIL " + what)
	else:
		print("[shots_ui3] ok   " + what)
