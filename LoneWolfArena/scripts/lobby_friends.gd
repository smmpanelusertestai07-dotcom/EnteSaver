class_name LobbyFriends
extends RefCounted
## ONLINE 1 VS 1 in the lobby (LONE WOLF, through Cloud) and the online service's signals while
## the lobby is open: the challenge popup, a declined or cancelled challenge, friend requests, the
## custom room's changes and the session that starts an online match. The lobby makes it
## (Lobby.friends) and calls on_lobby_ready() from its _ready, on_lobby_exit() from its _exit_tree
## and process() every frame; popups open through Lobby.dialogs.
## A friend's chat message that comes in while the lobby is up shows as a notice at the top
## (LobbyNet.toast: "NAME: first words", a soft sound; a tap opens that chat), unless that chat is
## open, a match is loading, FRIENDS CHAT is off or the friend is blocked; the ONLINE 1 VS 1 row
## carries the unread count (LobbyNet.set_badge). A friend request that comes in while a popup is
## open shows as a notice too (with no popup open it gets its own popup); with FRIEND REQUESTS off
## none come in (Cloud.requests_allowed) and none pop up.
## A tap on a player's name in a list (ONLINE, ALL PLAYERS, the FRIENDS tab's friends and search
## results) opens their player card (LobbyProfile.open_player); blocked players are left out of
## every list (Game.block).
## The tab PLAY WITHOUT INTERNET (Tab_local) is LobbyLan's (scripts/lobby_lan.gd): two phones on the
## same Wi-Fi or one phone's hotspot, no internet at all (scripts/lan.gd).
## A TEAM INVITE (a friend's invite into their DUO / SQUAD against bots: Cloud.invite_from().team)
## shows in the same popup as a duel, titled TEAM INVITE; while Game.TEAMS_ONLINE is off it is
## declined at once. A session a team invite started (Cloud.session_team) loads the team match
## (Game.team_match = TeamArena.link_match), any other one the 1 vs 1 (Game.team_match = {}).
## GROUPS (design/GROUPS.txt, through Cloud's group API): a GROUP INVITE
## (Cloud.group_invited) shows "<NAME> invites you to their group" with ACCEPT / DECLINE / BLOCK and
## waits behind a busy popup as a duel does; LONE WOLF DUO / SQUAD's search has no popup: the
## lobby's search tab shows PLAYERS n/N (Cloud.search_found / search_needed) and the time searched,
## its X is cancel_search (Cloud.group_search_stop): real players only, no bots. Cloud.group_changed redraws the lobby's group parts (Lobby.on_group_changed).
## Node names: Tab_<online|friends|room|local>, NetList, MyId, MyIdPart2, FriendSearch, FriendAccept,
## FriendDecline, RoomHead, RoomStart, RoomPin, RoomMode_<1|2|4>, Rule_<key>, RoomCreate, RoomPinAsk,
## RoomPinJoin, JoinState, AcceptButton, Player_<friend code> (a list row's name: opens the card), Add_<friend code>,
## GroupInvitePopup (GroupInviteText, GroupInviteBlock, DeclineButton, AcceptButton).

var lobby: Lobby
var _net_kind := "online"
var _net_list: VBoxContainer
var _net_scroll: ScrollContainer       # the list scrolls once it would push the window off the screen
var _net_status: Label
var _net_sig := ""
var _net_note := ""
var _net_refresh_t := 0.0
var _friend_query := ""                # FRIENDS tab search (an ID or a name)
## The next custom room as the create page (RoomCreate) edits it: its page (ROOM / GAME), name,
## password, mode (SOLO 1, DUO 2, SQUAD 4), rules (RoomRules) and whether it is PUBLIC (listed for
## every player online: YES unless the host switches it off); kept while the tab is redrawn.
var room_draft := {"page": "room", "name": "", "pin": "", "pin_auto": false, "size": 1, "rules": RoomRules.classic(1), "public": true, "fee": 0, "paid": false}
var _room_join_code := ""              # the room this phone asked to join (for its status line)
var _look_n := 0                       # the game server's look-ups of a room join_public sent: only the newest one's answer counts (_look_holds)
var rooms_size := 0                    # the room list's team-size tab (0 ALL TEAM SIZES, 1 SOLO, 2 DUO, 4 SQUAD)
var rooms_open_only := false           # ... and its OPEN ONLY field (RoomList)
var rooms_paid := false                # the CUSTOM ROOM page's tab: CUSTOM ROOM (free rooms) or PAID CUSTOM
var _rooms_on := false                 # this lobby asked the cloud for the live room list (Cloud.start_rooms)
const TAP_GUARD_MS := 350              # a tap on a room's row this soon after the rows moved is not trusted
var _dir_on := false                   # this window asked the cloud for the player cards
var _place := {}                       # the tab and scroll a player's card was opened from: {"kind", "scroll"}
var _scroll_back := -1                 # open(kind, true) scrolls the new list back there once it is laid out
var _scroll_wait := 0
var _badge_n := -1                     # the unread count the ONLINE 1 VS 1 row shows
var _badge_t := 0.0
const ADD_W := 150.0                   # the list rows' fixed columns (_player_row)
const DUEL_W := 170.0
const CHAT_W := 130.0
const MAX_ALL_PLAYERS := 60            # offline players listed under ALL PLAYERS


var lan: LobbyLan                      # the tab PLAY WITHOUT INTERNET
var _match_loading := false            # this lobby is loading an online match (_on_net_session)
var _creating := false                 # a PAID CUSTOM room's CREATE waits for the game's server (_create_paid)


func _init(owner_lobby: Lobby) -> void:
	lobby = owner_lobby
	lan = LobbyLan.new(self)


## The lobby is up: listen to the online service and go online; an online match that was called
## off (Game.match_notice) is explained once, and so is progress that came back from this phone's
## restore copy (_say_welcome_back).
func on_lobby_ready() -> void:
	_connect_net(Game.cloud_service())
	lobby.dialogs.modal_closed.connect(_on_modal_closed, CONNECT_DEFERRED)
	Server.open_changed.connect(_on_open_changed)      # (the room list marks its PAID rows)
	Server.config_changed.connect(_on_config_changed)  # (a paid room's create page takes new fees)
	# Online presence starts with the lobby, so friends and other players see this phone online
	# as soon as the game is open.
	Game.cloud_service().start_lobby()
	var resuming := Game.cloud_service().try_resume()
	if resuming:
		_show_rejoin()
	if Game.match_notice.size() == 2:
		lobby.dialogs.notice.call_deferred(String(Game.match_notice[0]), String(Game.match_notice[1]))
	Game.match_notice = []
	if Game.cloud_service().restore.notice:
		_say_welcome_back.call_deferred()
	# Back from a match that a custom room started: the same room again (its host opens it with the
	# same ID, a player asks to be let in again and waits for the host).
	var cloud := Game.cloud_service()
	if not resuming and not cloud.in_session and cloud.room_resume():
		_room_join_code = cloud.room_code if cloud.room_code != "" else cloud.joining_code()
		_back_to_room.call_deferred()


## WELCOME BACK, once and quietly (a toast): this phone's progress came back from its restore copy
## after the login was gone (DeviceRestore; the login says it itself when it was still open).
func _say_welcome_back() -> void:
	var back := Game.cloud_service().restore
	if back.notice and is_instance_valid(lobby) and lobby.is_inside_tree():
		back.notice = false
		Game.mark("welcome back")
		LobbyNet.toast(lobby, "WELCOME BACK", "YOUR PROGRESS WAS RESTORED", func() -> void: pass)


## The room this phone came back to after its match (on_lobby_ready): its page. Something in front
## of it (a notice about the match, the name editor of a first start): the page once that closes.
func _back_to_room() -> void:
	var m := lobby.dialogs.modal
	if m == null or not is_instance_valid(m):
		_back_to_room_now()
	elif not lobby.dialogs.modal_closed.is_connected(_back_to_room_now):
		lobby.dialogs.modal_closed.connect(_back_to_room_now, CONNECT_ONE_SHOT | CONNECT_DEFERRED)


func _back_to_room_now() -> void:
	var cloud := Game.cloud_service()
	var m := lobby.dialogs.modal
	if (m == null or not is_instance_valid(m)) and (cloud.room_code != "" or cloud.join_state != "") and not _match_loading:
		open("room")


## The app was closed in an online match (a 1 vs 1, or an all-human DUO / SQUAD) and opened again
## in time (Cloud.try_resume): REJOINING MATCH... until the relay is up and the arena loads
## (_on_net_session), with LEAVE MATCH (the match then counts as LEFT, as QUIT MATCH does; the other
## player wins). Lost meanwhile (the grace ran out), the popup says so.
func _show_rejoin() -> void:
	var cloud := Game.cloud_service()
	var v := lobby.dialogs.open_modal("REJOINING MATCH...", 680.0)
	lobby.dialogs.modal.name = "RejoinModal"
	var line := "Your team match is still on. Taking you back to it." if cloud.session_multi \
		else "Your match against %s is still on. Taking you back to it." % String(cloud.opponent.get("name", "PLAYER"))
	var t := UI.label(line, 21, UI.TEXT, "semi")
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(600, 0)
	v.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	v.add_child(row)
	var leave := UI.button("LEAVE MATCH", 22, "danger", Vector2(240, 56))
	leave.name = "LeaveMatch"
	row.add_child(leave)
	var quit := func() -> void:
		if cloud.in_session and not _match_loading:
			cloud.end_session("left")
		lobby.dialogs.close_modal()
	leave.pressed.connect(quit)
	lobby.dialogs.modal.set_meta("on_back", quit)


## The lobby is leaving the tree.
func on_lobby_exit() -> void:
	lan.on_lobby_exit()
	if Server.open_changed.is_connected(_on_open_changed):
		Server.open_changed.disconnect(_on_open_changed)
	if Server.config_changed.is_connected(_on_config_changed):
		Server.config_changed.disconnect(_on_config_changed)
	var cloud := Game.cloud
	if cloud == null:
		return
	_disconnect_net(cloud)
	NetRooms.hub().stop(cloud)          # a public room's card leaves the list with the lobby
	if _dir_on:
		_dir_on = false
		cloud.stop_directory("window")
	if _rooms_on:
		_rooms_on = false
		cloud.stop_rooms("lobby")
	cloud.cancel_invite()
	if not cloud.in_session:
		cloud.close_room()
		cloud.leave_join()
	# A DUO / SQUAD search this phone runs (a leader's or a solo's) ends with the lobby: a match
	# found later would have no lobby here to load it (CUSTOM HUD, a PLAY WITHOUT INTERNET match).
	if not cloud.in_session and not cloud.session_multi and cloud.search_needed > 0 and cloud.is_group_leader():
		cloud.group_search_stop()
	# presence stays on through a match: friends keep seeing this phone online


## Every frame: the open list follows the service (players, requests, invites); the unread badge;
## a PUBLIC room this phone hosts keeps its card on the relay (NetRooms).
func process(delta: float) -> void:
	NetRooms.hub().process(delta, Game.cloud)
	_follow_rooms()
	LobbyCoins.process(self)            # (a host's INVITE ALL ONLINE: its popup over a bare lobby)
	# a SELECT MODE page just built shows its room count on its first frame, not at the next tick
	var mp := lobby.dialogs.modal if lobby and lobby.dialogs else null
	if mp != null and is_instance_valid(mp) and mp.has_meta("mode_page") and not mp.has_meta("rooms_open"):
		_update_rooms_badge()
	_badge_t -= delta
	if _badge_t <= 0.0:
		_badge_t = 0.5
		_update_badge()
		_update_rooms_badge()
		if _net_kind == "rooms" and _net_list and is_instance_valid(_net_list):
			_refresh_friends()           # (LOOKING FOR ROOMS ends on its own: RoomList.fill, RoomList.looking)
	if _scroll_back >= 0 and _net_scroll and is_instance_valid(_net_scroll):
		_scroll_wait -= 1
		if _scroll_wait <= 0:                # two frames: the new list and the window are laid out
			_net_scroll.scroll_vertical = _scroll_back
			_scroll_back = -1
	if _dir_on and not (lobby.dialogs.modal and is_instance_valid(lobby.dialogs.modal)):
		_dir_on = false
		Game.cloud_service().stop_directory("window")
	if Game.lan and (Game.lan.role != "" or Game.lan.getting_ready()) and not (_net_kind == "local" and _net_list and is_instance_valid(_net_list)):
		lan.on_tab_closed()             # the tab PLAY WITHOUT INTERNET closed: HOST / JOIN stop
	if _net_list and is_instance_valid(_net_list):
		_net_refresh_t -= delta
		if _net_refresh_t <= 0.0:
			_net_refresh_t = 0.4
			_refresh_friends()


# ---------------------------------------------------------------- online 1 vs 1 (Cloud)

## The ONLINE window (LONE WOLF's START and the ONLINE 1 VS 1 menu row open it). The game's own
## relay carries end-to-end encrypted messages (see Cloud). Tabs: ONLINE (players
## online now, then every player with a card), FRIENDS (your ID, search, requests, friends) and
## CUSTOM ROOM. Players show up by name; DUEL 1 VS 1 sends a challenge, the other phone accepts
## or declines. This window listens to the player cards while it is open (PROFILE's BLOCKED does
## too: Cloud.start_directory(by)).
## back: it opens again under a player's card that closed (X, back, BLOCK, DUEL 1 VS 1): the list
## scrolls back to where that card was opened from, so a long ALL PLAYERS keeps the player's place.
## refresh false: the CUSTOM ROOM list does not read the PAID rooms from the game's server again
## (LEAVE GROUP's page: the server takes one call at a time, and the join's look-up of the room goes
## first; _ask_leave_group).
## The page's tabs: [kind, caption]. REQUESTS shows the count of requests waiting.
## CUSTOM ROOM ("rooms": the public room list; "room": create / the room this phone is in) and PLAY
## WITHOUT INTERNET ("local") are pages of their own (SELECT MODE's bottom row opens them), each with
## its title and X, no side tabs.
const PAGE_TABS := [["friends", "FRIENDS"], ["requests", "REQUESTS"], ["online", "PLAYERS"]]
const OWN_PAGES := {"rooms": "CUSTOM ROOM", "room": "CUSTOM ROOM", "local": "PLAY WITHOUT INTERNET"}
## Each tab's heading (the yellow-barred section title); its help is behind the "?" beside it.
const PAGE_HEADS := {"friends": "MY FRIENDS", "requests": "FRIEND REQUESTS", "online": "PLAYERS", "room": "CREATE A ROOM",
	"rooms": "PUBLIC ROOMS", "local": "PLAY WITHOUT INTERNET"}
const PAGE_HELP := {
	"online": "Players online now can be challenged: DUEL 1 VS 1. ADD FRIEND works for every player, online or not (an offline player gets the request when they come back).",
	"friends": "Search any player by ID or name. Friend requests reach players who are offline too. Friends who are online can be challenged to a 1 vs 1 duel.",
	"requests": "Players who asked to be your friend. ACCEPT adds them to your friends on both phones.",
	"room": "A new room is PUBLIC: listed for every player online, with a padlock when it has a password. Pick the ROOM TYPE PRIVATE for a room that is not listed, joined with its ID and password only. The host picks SOLO, DUO or SQUAD; players take the places they tap. Only the host starts, empty places stay empty.",
	"rooms": "The free rooms open right now, live: a new room shows at once, a closed one goes. Tap one to join it (a password is asked only when it has a padlock), type a room ID, or QUICK JOIN a room with a free place and no password. The tabs on the left show one team size. Rooms with an entry fee are on the PAID CUSTOM tab.",
}


## The REQUESTS side tab's caption: "REQUESTS  n" while n requests wait (kept current by
## _refresh_friends: ACCEPT, DECLINE and a new request change it).
static func requests_caption(n: int) -> String:
	return "REQUESTS  %d" % n if n > 0 else "REQUESTS"


func open(kind := "online", back := false, refresh := true) -> void:
	var cloud := Game.cloud_service()
	if kind == "rooms" and Server.update_needed() and cloud.room_code == "" and cloud.join_state == "":
		LobbyCoins.update_panel(lobby)   # (a version the server no longer takes: no online rooms until the update)
		return
	if kind == "rooms" and (cloud.room_code != "" or cloud.join_state in ["asking", "in"]):
		kind = "room"                    # in a room (or on the way into one): CUSTOM ROOM is that room
	elif kind == "rooms" and cloud.join_state != "":
		cloud.leave_join()               # (a join that ended: WRONG PASSWORD, FULL, NOT FOUND; the list starts clean)
	_net_kind = kind
	_scroll_back = int(_place.scroll) if back and String(_place.get("kind", "")) == kind else -1
	_scroll_wait = 2
	cloud.start_lobby()
	var rooms_page := kind in ["rooms", "room"]
	if not rooms_page:
		cloud.start_directory("window")  # every registered player, online or not
		_dir_on = true
	var own := OWN_PAGES.has(kind)
	var create_form := kind == "room" and cloud.room_code == "" and cloud.join_state == ""
	var inside := kind == "room" and room_inside(cloud)
	var page := lobby.dialogs.open_page(("CREATE PAID ROOM" if bool(room_draft.get("paid", false)) else "CREATE ROOM") if create_form
		else String(OWN_PAGES.get(kind, "FRIENDS")),
		(not own or kind == "rooms" or create_form) and not inside)
	if rooms_page:
		lobby.dialogs.modal.set_meta("rooms_live", true)     # the live room list while this page is open (_follow_rooms)
		_follow_rooms()
		if refresh and (kind == "rooms" or (inside and cloud.room_code == "")):
			Server.fetch_open()          # the PAID rooms (their rows marked; a player's room page: its ENTRY)
		if not inside:
			# this phone's banner strip at the top left, as on the room's page (RoomPage builds its own)
			var inner := (page.body as Control).get_parent() as Control
			inner.move_child(RoomPage.own_strip(inner, "PageHead", "PageMe"), (page.body as Control).get_index() + 1)
	if create_form:
		lobby.dialogs.modal.set_meta("on_back", open.bind("rooms"))     # the create form's X: back to the list
	if inside:
		# the room's own page (RoomPage): its X asks first; the page keeps its note, chat lines and scroll here
		lobby.dialogs.modal.set_meta("on_back", RoomPage.ask_leave.bind(self))
		var built := RoomPage.build(self, page, cloud)
		_net_status = built.note
		_net_list = built.lines
		_net_scroll = built.scroll
		_net_sig = "-"
		_net_note = ""
		_refresh_friends()
		return
	var tabs: VBoxContainer = page.tabs
	if kind == "rooms":
		RoomList.build_tabs(self, tabs)  # ALL TEAM SIZES / SOLO / DUO / SQUAD
	elif create_form:
		RoomCreate.build_tabs(self, tabs)   # ROOM / GAME
	for t: Array in ([] if own else PAGE_TABS):
		var tk := String(t[0])
		var cap := requests_caption(cloud.friend_requests.size()) if tk == "requests" else String(t[1])
		var b := UI.side_tab(cap, tk == kind, 19 if tk != "local" else 16, Vector2(0, 64))
		b.name = "Tab_" + tk
		b.pressed.connect(func() -> void:
			if tk != _net_kind:
				open(tk))
		tabs.add_child(b)
	# BLOCKED (bottom left, as the reference's list of blocked players): PROFILE's BLOCKED tab.
	if not own:
		var blk := UI.button("BLOCKED", 17, "light", Vector2(0, 56))
		blk.name = "FriendsBlocked"
		blk.icon = UI.icon_texture("v_guest")
		blk.add_theme_constant_override("icon_max_width", 24)
		blk.pressed.connect(func() -> void: lobby.profile_ui.open("blocked"))
		(page.foot as VBoxContainer).add_child(blk)
	var v: VBoxContainer = page.body
	if kind == "friends":
		_build_friends_tab(v)
	elif kind == "rooms":
		RoomList.build_head(self, v, String(PAGE_HELP.rooms))
	else:
		# the section title and its "?" (the guide behind it, no paragraph on the page)
		var title := String(PAGE_HEADS.get(kind, ""))
		if create_form:
			title = "GAME SETTINGS" if String(room_draft.page) == "game" else "ROOM SETTINGS"
		elif kind == "room":
			title = "YOUR ROOM"           # (a room open or being joined: not the create form)
		var head := UI.section(title, 21)
		head.add_child(UI.help_button(LobbyLan.GUIDE if kind == "local" else String(PAGE_HELP.get(kind, ""))))
		head.mouse_filter = Control.MOUSE_FILTER_PASS
		v.add_child(head)
	_net_status = UI.label("", 20, UI.ACCENT, "bold")
	_net_status.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART      # (a room option's help is a sentence)
	v.add_child(_net_status)
	if kind == "local":
		lan.build(v)
	_net_scroll = ScrollContainer.new()
	_net_scroll.name = "NetScroll"
	_net_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_net_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	UI.style_scroll(_net_scroll)
	v.add_child(_net_scroll)
	_net_list = VBoxContainer.new()
	_net_list.name = "NetList"
	_net_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_net_list.add_theme_constant_override("separation", 6)
	_net_scroll.add_child(_net_list)
	if kind == "room":
		_build_room_tab(_net_list)       # (in the list's scroll: the GAME options can be taller than the screen)
		UI.drag_scroll(_net_scroll, _net_list)
		if create_form:
			RoomCreate.build_foot(self, v)   # (CREATE ROOM under them)
	elif kind == "rooms":
		RoomList.build_bar(self, v)      # (REFRESH, the ID field, QUICK JOIN, CREATE under the list)
	_net_sig = "-"
	_net_note = ""
	_refresh_friends()


## FRIENDS tab head (one row, as the reference's list head): the MY FRIENDS title, this phone's
## ID with COPY, and the search box (an ID or a name) with its magnifier button.
func _build_friends_tab(v: VBoxContainer) -> void:
	var cloud := Game.cloud_service()
	var me := HBoxContainer.new()
	me.add_theme_constant_override("separation", 10)
	var fh := UI.section(String(PAGE_HEADS.friends), 21)
	fh.add_child(UI.help_button(String(PAGE_HELP.friends)))
	fh.mouse_filter = Control.MOUSE_FILTER_PASS
	me.add_child(fh)
	var code := Cloud.friend_code(cloud.my_id) if cloud.my_id != "" else "--------"
	var ids := VBoxContainer.new()
	ids.add_theme_constant_override("separation", -2)
	ids.alignment = BoxContainer.ALIGNMENT_CENTER
	ids.size_flags_vertical = Control.SIZE_FILL
	var my_id := UI.label("YOUR ID:  %s" % code, 20, UI.TEXT, "heavy")
	my_id.name = "MyId"
	ids.add_child(my_id)
	# (under it the ID's 2ND PART: what a friend who found this player by the code compares before
	# their ADD FRIEND goes, LobbySocial.id_check_text)
	var part2 := UI.label(part2_text(cloud.my_id), 14, UI.TEXT_DIM, "bold")
	part2.name = "MyIdPart2"
	ids.add_child(part2)
	me.add_child(UI.spacer(0))
	me.add_child(ids)
	var copy := UI.button("COPY", 16, "light", Vector2(96, 56))
	copy.pressed.connect(func() -> void:
		# (the whole ID: the search box takes it, and only the whole ID names exactly one player)
		DisplayServer.clipboard_set(Game.cloud_service().my_id.to_upper())
		_net_note = "ID COPIED"
		_net_sig = "-")
	me.add_child(copy)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	me.add_child(gap)
	var le := _text_field("FRIEND'S ID OR NAME", 32, false)
	le.name = "FriendSearch"
	le.text = _friend_query
	le.size_flags_horizontal = Control.SIZE_FILL
	le.custom_minimum_size = Vector2(250, 56)
	me.add_child(le)
	var go := UI.search_button(56.0)
	go.name = "FriendSearchGo"
	go.tooltip_text = "SEARCH"
	var search := func() -> void:
		_friend_query = LobbySocial.friend_query(le.text)
		_net_sig = "-"
		_refresh_friends()
	go.pressed.connect(search)
	le.text_submitted.connect(func(_t: String) -> void: search.call())
	me.add_child(go)
	v.add_child(me)


## The "room" page: the create form (RoomCreate: ROOM TYPE, name, password, the mode: SOLO 1 VS 1
## with its rules, DUO 2 VS 2, SQUAD 4 VS 4) or the way into a room (JoinState: JOINING, WRONG
## PASSWORD with TRY ANOTHER PASSWORD, FULL, NOT FOUND, each with the way back to the list). The
## room itself (room_inside: hosting it, or in its group) is RoomPage's page (open builds it): the
## BLUE / ORANGE places, the host's START (Cloud.room_start, only the host's works: uneven teams
## are fine, empty places stay empty, never a bot). A player out of the room (KICK, the room
## closed, its host gone) gets a notice (Cloud.room_notice) and is back on the list of rooms.
func _build_room_tab(v: VBoxContainer) -> void:
	var cloud := Game.cloud_service()
	if cloud.join_state != "":
		var msg := {"asking": "JOINING ROOM %s...", "in": "JOINING ROOM %s...",
			"wrong": "WRONG PASSWORD FOR ROOM %s", "full": "ROOM %s IS FULL", "none": "NO ROOM %s FOUND (OR ITS HOST LEFT)",
			"closed": "ROOM %s WAS CLOSED BY ITS HOST", "version": "ROOM %s: ITS HOST PLAYS ANOTHER VERSION"}
		if cloud.room_waiting_host():
			msg.asking = "BACK TO ROOM %s: WAITING FOR ITS HOST..."      # (after the room's match: Cloud.room_resume)
		if cloud.room_held():
			# (its host plays the room's match or is on its results: the join waits for as long as that lasts)
			msg.asking = "BACK TO ROOM %s: ITS HOST IS FINISHING THE MATCH..." if cloud.room_waiting_host() \
				else "ROOM %s IS PLAYING A MATCH: WAITING FOR IT TO END..."
		var st := UI.label(String(msg.get(cloud.join_state, "%s")) % String(_room_join_code), 24, UI.TEXT, "heavy")
		st.name = "JoinState"
		v.add_child(st)
		var row := HBoxContainer.new()
		row.add_theme_constant_override("separation", 12)
		v.add_child(row)
		var back := UI.button("CANCEL" if cloud.join_state in ["asking", "in"] else "BACK TO THE ROOMS", 19, "light", Vector2(240, 56))
		back.name = "JoinBack"
		back.pressed.connect(func() -> void:
			Game.cloud_service().leave_join()
			open("rooms"))
		row.add_child(back)
		if cloud.join_state == "wrong":
			var again := UI.button("TRY ANOTHER PASSWORD", 19, "primary", Vector2(300, 56))
			again.name = "JoinRetry"
			var code := String(_room_join_code)
			var card := cloud.join_card()        # (the same host again: the room picked from the list)
			again.pressed.connect(func() -> void:
				Game.cloud_service().leave_join()
				_ask_room_pin(code, "", false, card))
			row.add_child(again)
		return
	# Create (RoomCreate: the ROOM and GAME tabs). A PUBLIC room has no password unless the player
	# types one; a PRIVATE one gets a made-up password to start from (pin_auto: made up here, not
	# typed, so switching back to PUBLIC clears it): six digits, the most the field takes, from the
	# secure random source (a sniffed join ask is a hundred times harder to guess than four digits).
	if String(room_draft.pin) == "" and not bool(room_draft.get("public", true)):
		room_draft.pin = "%06d" % (Crypto.new().generate_random_bytes(4).decode_u32(0) % 1000000)
		room_draft.pin_auto = true
	v.add_child(RoomCreate.build(self))


## In a room: this phone hosts one, or it joined one and is in its group.
static func room_inside(cloud: Cloud) -> bool:
	return cloud.room_code != "" or (cloud.join_state == "in" and cloud.in_room())


## What COPY and INVITE give of the room: its ID, and the host's password when it has one.
static func room_share_text(cloud: Cloud) -> String:
	var code := cloud.room_code if cloud.room_code != "" else String(cloud.group.get("room", ""))
	var t := "JOIN MY CUSTOM ROOM! ROOM ID: %s" % code
	if cloud.room_code != "" and cloud.room_pin != "":
		t += " PASSWORD: %s" % cloud.room_pin
	return t


## INVITE inside a room: the friends online now, each with INVITE (RoomInvite_<code>): the room's
## ID (and the host's password) goes to them as a friends chat message, which only their phone can
## read. No friend online: the line to send says so, with COPY.
func room_invite() -> void:
	var cloud := Game.cloud_service()
	var text := room_share_text(cloud)
	var v := lobby.dialogs.open_modal("INVITE TO THE ROOM", 720.0)
	lobby.dialogs.modal.set_meta("on_back", open.bind("room"))
	lobby.dialogs.modal.set_meta("rooms_live", true)
	var line := HBoxContainer.new()
	line.add_theme_constant_override("separation", 12)
	var what := UI.label(text.trim_prefix("JOIN MY CUSTOM ROOM! "), 22, UI.TEXT, "heavy")
	what.name = "RoomShare"
	what.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	line.add_child(what)
	var copy := UI.button("COPY", 17, "light", Vector2(110, UI.TOUCH_MIN))
	copy.name = "RoomShareCopy"
	copy.pressed.connect(func() -> void:
		DisplayServer.clipboard_set(text)
		UI.set_caption(copy, "COPIED"))
	line.add_child(copy)
	v.add_child(line)
	var online: Array = []
	for fid: String in (Game.profile.friends as Dictionary).keys():
		if cloud.peers.has(fid) and not Game.is_blocked(fid) and not _in_this_room(cloud, fid):
			online.append(fid)
	if online.is_empty():
		var none := UI.label("No friend is online right now. Send them the room ID yourself: they type it in CUSTOM ROOM.", 18, UI.TEXT_DIM, "semi")
		none.name = "RoomInviteNone"
		none.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		none.custom_minimum_size = Vector2(640, 0)
		v.add_child(none)
		return
	v.add_child(UI.label("FRIENDS ONLINE", 16, UI.TEXT_DIM, "bold"))
	for fid: String in online.slice(0, 6):
		var row := HBoxContainer.new()
		row.add_theme_constant_override("separation", 12)
		var who := UI.label(String((cloud.peers[fid] as Dictionary).get("name", "PLAYER")), 20, UI.TEXT, "bold")
		who.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		UI.ellipsis(who)
		row.add_child(who)
		var b := UI.button("INVITE", 17, "primary", Vector2(150, UI.TOUCH_MIN))
		b.name = "RoomInvite_" + Cloud.friend_code(fid)
		b.pressed.connect(func() -> void:
			var why := Game.cloud_service().send_friend_chat(fid, text)
			b.disabled = why == ""
			UI.set_caption(b, "SENT" if why == "" else ("WAIT" if why == "WAIT" else "CANNOT")))
		row.add_child(b)
		v.add_child(row)


static func _in_this_room(cloud: Cloud, id: String) -> bool:
	for m: Dictionary in cloud.group_members():
		if String(m.get("id", "")) == id:
			return true
	return false


## Whether the live room list is wanted now: a page that shows it is open (the CUSTOM ROOM pages,
## SELECT MODE with its count: the page's meta "rooms_live"). Listened to only then (Cloud.start_rooms).
func _follow_rooms() -> void:
	var m := lobby.dialogs.modal if lobby and lobby.dialogs else null
	var want := m != null and is_instance_valid(m) and m.has_meta("rooms_live")
	if want == _rooms_on:
		return
	_rooms_on = want
	if want:
		Game.cloud_service().start_rooms("lobby")
	elif Game.cloud:
		Game.cloud.stop_rooms("lobby")


## SELECT MODE's CUSTOM ROOM button (ModeWay_rooms): the number of rooms with a free place, live
## (LobbyDialogs.set_rooms_count), while that page is open. The number a page shows is kept on that
## page (its meta "rooms_open"), not here: a page opened again or built again while the list stayed
## live (from a room page, say) gets its tag even when the number is the same, and on its first
## frame (process: a mode page without "rooms_open"); the 0.5 s tick follows changes after that.
func _update_rooms_badge() -> void:
	var m := lobby.dialogs.modal if lobby and lobby.dialogs else null
	if m == null or not is_instance_valid(m) or not m.has_meta("mode_page"):
		return
	var n := int(NetRooms.hub().count().open) if Game.cloud_service().status == "online" else 0
	if int(m.get_meta("rooms_open", -1)) != n:
		m.set_meta("rooms_open", n)
		LobbyDialogs.set_rooms_count(m, n)


## Joins a room by its ID (and password, "" for none) and shows how it goes ("room"). card: the
## listed card of the room the player picked (a row's, QUICK JOIN's): the room is joined at the
## host THAT card names (Cloud.join_room: only that host's signed answers count), never at another
## card that carries the same ID (anyone can publish one). No card (a typed ID that is not listed):
## the host that proves the password. A player in a group is asked first (_ask_leave_group): going
## into a room ends the group they lead, or takes them out of the one they are in. Their LEAVE GROUP
## (`left`) holds for this join to its end: the group is left only when the room lets them in
## (Cloud._room_enter), so the server's answer about the room, which comes later, finds them still
## in it and must not ask again (it did, and its LEAVE GROUP asked the server again: no way in).
## A PAID CUSTOM room (its challenge on the game's server: `pc`, else the one the server has for
## this ID and host: ServerApi.fetch_code asks it while the server answers, ServerApi.card_for is the
## list's) asks its ENTRY FEE first and joins only once the fee is paid (_pay_entry); a fee the
## server did not take says why, and the room is not joined. checked: the server was asked already.
## While the server is asked (LOOKING AT ROOM...) the player may move on: its answer goes on only
## while the page that asked is still the one open and no other room was asked about since
## (_look_holds). After X, Android back, another page or popup, or another room tapped, the answer is
## dropped: nothing is joined, no page comes back, a group stays as it was (as on CANCEL).
func join_public(code: String, pin: String, card := {}, pc := {}, checked := false, left := false) -> void:
	Audio.play("ui_click", -4.0)
	var cloud := Game.cloud_service()
	if cloud.in_group() and not cloud.in_room() and not left:
		_ask_leave_group(join_public.bind(code, pin, card, pc, checked, true), "rooms")
		return
	if pc.is_empty() and not checked and Server.reachable():
		note("LOOKING AT ROOM %s..." % code)
		_look_n += 1
		var n := _look_n
		var page := _page_id()
		Server.fetch_code(code, func(ok: bool, list: Array) -> void:
			if not _look_holds(page, n):
				return               # (the player went somewhere else meanwhile)
			var found := ServerApi.paid_card(list, code, String(card.get("id", ""))) if ok else {}
			join_public(code, pin, card, found, true, left))
		return
	if pc.is_empty():
		pc = Server.card_for(code, String(card.get("id", "")))
	if not pc.is_empty() and String(Server.paid.get("tid", "")) != String(pc.get("tid", "")):
		_pay_entry(pc, _join_now.bind(code, pin, card, true), "rooms")
		return
	_join_now(code, pin, card)


## Whether the game server's answer about a room (join_public's look-up number `n`, asked from the
## page or popup whose instance id is `page`) goes on: the lobby is up, that page is still the one
## open (not closed with X or back, not replaced by another page or popup) and no other room was
## asked about since. Any page counts, not only the list: TRY ANOTHER PASSWORD's popup comes from a
## join's page. (By id: a page closed meanwhile is a freed node.)
func _look_holds(page: int, n: int) -> bool:
	return n == _look_n and page != 0 and is_instance_valid(lobby) and lobby.is_inside_tree() and _page_id() == page


## The page or popup open now, by its instance id (0: none).
func _page_id() -> int:
	var m: Control = lobby.dialogs.modal if is_instance_valid(lobby) and lobby.dialogs != null else null
	return m.get_instance_id() if m != null and is_instance_valid(m) else 0


## The room joined (join_public, after its fee when it has one: `paid`; a room this phone went into
## meanwhile keeps it, and the fee comes back by itself, ServerApi.follow_paid).
func _join_now(code: String, pin: String, card: Dictionary, paid := false) -> void:
	var cloud := Game.cloud_service()
	if paid and (cloud.room_code != "" or cloud.join_state in ["asking", "in"]):
		return
	_room_join_code = code
	cloud.join_room(code, pin, card if int(card.get("sv", 1)) >= NetRooms.SIGNS and String(card.get("code", "")) == code else {})
	open("room")


## A paid room's ENTRY FEE: asked (LobbyCoins.confirm_fee; CANCEL and back open the page `back_to`),
## then paid (ServerApi.join_challenge: /v1/t/<tid>/join), then `then`. While the server answers the
## page says PAYING THE ENTRY FEE...; an answer that is not ok says why there (_paid_error).
func _pay_entry(pc: Dictionary, then: Callable, back_to: String) -> void:
	LobbyCoins.confirm_fee(lobby, pc, func() -> void:
		open(back_to)
		note("PAYING THE ENTRY FEE...")
		Server.join_challenge(pc, func(ok: bool, _data: Dictionary, err: String) -> void:
			if not is_instance_valid(lobby) or not lobby.is_inside_tree():
				return               # (the lobby went: a fee paid comes back by itself, ServerApi.follow_paid)
			if not ok:
				_paid_error(err, back_to)
				return
			then.call()), open.bind(back_to))


## What the game's server said no with (ServerApi.err_text), on the page `kind` when it is the one
## open (its status line), else in a notice.
func _paid_error(err: String, kind: String) -> void:
	if err == "coins":
		LobbyCoins.not_enough(lobby, 0, open.bind(kind))      # (with ADD COINS)
		return
	if err in ["maintenance", "off"]:
		LobbyCoins.closed_notice(lobby, "paid", open.bind(kind))   # (NOT AVAILABLE RIGHT NOW and why)
		return
	var text := ServerApi.err_text(err if err != "" else "net")
	var m := lobby.dialogs.modal
	if _net_kind == kind and m != null and is_instance_valid(m) and _net_list and is_instance_valid(_net_list) and not RoomPage.asking(self):
		note(text)
	else:
		lobby.dialogs.notice("PAID CHALLENGE", text)


## CREATE on the CUSTOM ROOM page: the create form of a free room (no fee) or, from PAID CUSTOM, of a
## paid one (its fee row: the server's fees, no FREE; the last fee picked while the server still
## takes it, else Server.pick_fee's: 10 at first). Paid rooms closed (switched off, a maintenance):
## NOT AVAILABLE RIGHT NOW and why instead.
func create_page(paid: bool) -> void:
	if paid and Server.closed_why("paid") != "":
		LobbyCoins.closed_notice(lobby, "paid", open.bind("rooms"))   # (switched off, or a maintenance)
		return
	room_draft.paid = paid
	if not paid:
		room_draft.fee = 0
	else:
		room_draft.fee = Server.pick_fee(int(room_draft.get("fee", 0)))
	if paid:
		room_draft.public = true
	open("room")


## JOIN on a PAID CUSTOM card: paid rooms closed say NOT AVAILABLE RIGHT NOW and why, a full one says
## so, NOT ENOUGH COINS asks for coins first; else as an invite's JOIN: the password asked when it
## has one, the fee asked and paid, the room joined (at the host's listed card when this phone has
## it, else by the room's ID).
func join_paid(pc: Dictionary) -> void:
	if Server.closed_why("paid") != "":
		LobbyCoins.closed_notice(lobby, "paid", open.bind("rooms"))   # (switched off, or a maintenance)
		return
	if int(pc.get("paid", 0)) >= int(pc.get("total", 2)):
		note("ROOM %s IS FULL" % String(pc.get("code", "")))
		return
	if LobbyCoins.short_of(int(pc.get("fee", 0))) and String(Server.paid.get("tid", "")) != String(pc.get("tid", "")):
		LobbyCoins.not_enough(lobby, int(pc.get("fee", 0)), open.bind("rooms"))
		return
	var code := String(pc.get("code", ""))
	var e := NetRooms.hub().card_of(String(pc.get("host", "")))
	var card := e if String(e.get("code", "")) == code else {}
	if not card.is_empty() and int(card.get("sv", 1)) < NetRooms.SIGNS:
		# (an older version's host: its match would never start with this build's gun numbers; no
		# fee is taken for it. A room whose card is not here is asked first: its host's answer says it,
		# and the fee comes back, ServerApi.follow_paid)
		note("ROOM %s: ITS HOST MUST UPDATE THE GAME FIRST (AN OLDER VERSION)" % code)
		return
	if bool(pc.get("pw", false)) or bool(card.get("pw", false)):
		_ask_room_pin(code, String(pc.get("name", "")), card.is_empty(), card, pc)
	else:
		join_public(code, "", card, pc)


## An invite's JOIN (LobbyCoins.show_invite: a host's INVITE ALL ONLINE): the list of rooms, then
## that host's room as its row's JOIN goes: its password asked when it has one, the fee asked and
## paid, the room joined (at the host's listed card when this phone has it, else by the room's ID).
func join_invite(pc: Dictionary) -> void:
	rooms_paid = true
	open("rooms")
	join_paid(pc)


## A paid room this phone sits in without its fee paid (joined before the room was known to be paid):
## the fee asked and paid from the room's page (RoomPage: its ENTRY chip), then the page again.
func pay_in_room(pc: Dictionary) -> void:
	_pay_entry(pc, open.bind("room"), "room")


## "LEAVE YOUR GROUP?" before a room is joined or created by a player in a group (one tap on a row
## must not end a group without a word): CANCEL and back return to the page `back_to` ("rooms": the
## list, "room": the create form, its draft kept); LEAVE GROUP too, and goes on there (`then`, which
## carries the answer: join_public's and create_room's `left`), so a join or a paid room that waits
## for the game's server says so on that page (LOOKING AT ROOM..., CREATING THE PAID ROOM...) and
## the lobby is never left bare meanwhile. LEAVE GROUP's page does not read the PAID rooms again
## (open's `refresh`): the server takes one call at a time, and that refresh, sent in front of the
## join's look-up of the room, made LOOKING AT ROOM... wait for both (up to twice
## ServerApi.HTTP_TIMEOUT_S on a slow network).
func _ask_leave_group(then: Callable, back_to: String) -> void:
	var leads := Game.cloud_service().is_group_leader()
	lobby.dialogs.confirm("LEAVE YOUR GROUP?", "A custom room is a group of its own. %s" % (
		"Your group ends when you go into a room: its players are back in their own lobbies." if leads
		else "You leave your group when you go into a room."), "LEAVE GROUP", func() -> void:
			open(back_to, false, false)
			then.call(), open.bind(back_to))
	lobby.dialogs.modal.set_meta("rooms_live", true)


## A tap on a room's row: a full room says so, a room with a password asks for it, any other is
## joined at once. The newest card decides (the row may be a moment old). A tap that comes
## TAP_GUARD_MS or less after the rows changed places is not trusted (the finger aimed at the room
## that was there a moment ago): it only says so. typed: the room's ID was typed, no row was aimed at.
## A room whose host has a version that does not sign its room's messages (1.10.x) is not joined
## from the list: in such a room any player could act as the host.
## The row is the room of ITS HOST (the card of the row's "id"), never another card that carries
## the same ID: a made-up card with a listed room's ID would otherwise take the join. A typed ID
## that two listed cards carry picks neither: the player taps the one they mean.
## sheet: the JOIN of the room's VIEW DETAILS (RoomDetails): no row moved under that finger.
func room_tapped(row: Dictionary, typed := false, sheet := false) -> void:
	var hub := NetRooms.hub()
	var code := String(row.get("code", ""))
	var e := hub.by_code(code) if typed else hub.card_of(String(row.get("id", "")))
	if e.is_empty() or String(e.get("code", "")) != code:
		note("ROOM %s JUST CLOSED" % code)
		return
	if typed and hub.with_code(code) > 1:
		note("MORE THAN ONE ROOM SAYS ID %s: TAP THE ONE YOU MEAN IN THE LIST" % code)
		return
	if not typed and not sheet and Time.get_ticks_msec() - hub.moved_ms < TAP_GUARD_MS:
		note("THE LIST JUST MOVED: TAP THE ROOM AGAIN")
		return
	if NetRooms.is_full(e):
		note("ROOM %s IS FULL" % String(e.code))
	elif bool(e.get("playing", false)):
		note("ROOM %s IS PLAYING A MATCH: JOIN IT WHEN THE MATCH ENDS" % String(e.code))
	elif int(e.get("sv", 1)) < NetRooms.SIGNS:
		note("ROOM %s: ITS HOST MUST UPDATE THE GAME FIRST (AN OLDER VERSION)" % String(e.code))
	elif bool(e.pw):
		_ask_room_pin(String(e.code), String(e.name), false, e)
	else:
		join_public(String(e.code), "", e)


## The bottom bar's search square (and ENTER in its field): the room of the typed ID. A listed room
## is joined as a tap on its row would; an ID that is not listed is a private room (or none): its
## password is asked.
func join_by_id(code: String) -> void:
	if code.length() != 6:
		note("ENTER THE 6-DIGIT ROOM ID")
		return
	var e := NetRooms.hub().by_code(code)
	if not e.is_empty():
		room_tapped(e, true)
	else:
		_ask_room_pin(code, "", true)


## QUICK JOIN: a room with a free place and no password (of the tab's team size), one by chance
## among the rooms of the hosts this phone knows best (NetRooms.quick_pick), joined at its host.
func quick_join() -> void:
	var e := NetRooms.hub().quick_pick(Time.get_ticks_msec(), rooms_size)
	if e.is_empty():
		note("NO OPEN ROOM WITHOUT A PASSWORD RIGHT NOW: CREATE ONE")
		return
	join_public(String(e.code), "", e)


## A room's password asked in a popup, then JOIN. maybe: the ID was typed and is not listed (a
## private room has a password; one this phone has not heard of yet may have none): JOIN goes with
## what was typed, empty too. card: the listed card of the room picked (its host takes the join).
func _ask_room_pin(code: String, room_name: String, maybe := false, card := {}, pc := {}) -> void:
	var v := lobby.dialogs.open_modal("ROOM PASSWORD", 620.0, true)
	lobby.dialogs.modal.set_meta("on_back", open.bind("rooms"))
	lobby.dialogs.modal.set_meta("rooms_live", true)     # (the list behind it stays live)
	v.add_child(UI.label("%s  ·  ID %s" % [room_name, code] if room_name != "" else "ROOM ID %s" % code, 20, UI.TEXT, "heavy"))
	if maybe:
		var why := UI.label("This room is not on the list: a private room needs its password.", 16, UI.TEXT_DIM, "semi")
		why.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(why)
	var pin := _text_field("PASSWORD", 6, true)
	pin.name = "RoomPinAsk"
	v.add_child(pin)
	var go := UI.button("JOIN", 22, "primary", Vector2(200, 56))
	go.name = "RoomPinJoin"
	go.size_flags_horizontal = Control.SIZE_SHRINK_END
	go.pressed.connect(func() -> void:
		if pin.text.length() >= 4 or (maybe and pin.text == ""):
			join_public(code, pin.text, card, pc))
	v.add_child(go)


## The create page changed (a tab, a mode, a rule): the tab again, the draft kept.
func redraw_room() -> void:
	var at := _net_scroll.scroll_vertical if _net_scroll and is_instance_valid(_net_scroll) else 0
	open("room")
	_scroll_back = at


## CREATE ROOM: the draft's password (4 to 6 digits), mode and rules (the name with them); with an
## ENTRY FEE the challenge on the game's server first (_create_paid). A player in a group is asked
## first (_ask_leave_group); left: they said LEAVE GROUP.
func create_room(left := false) -> void:
	if _creating:
		return
	var p := String(room_draft.pin)
	var public := bool(room_draft.get("public", true))
	if p.length() < 4 and not (public and p == ""):
		_net_note = "THE PASSWORD NEEDS 4 TO 6 DIGITS" if not public else "THE PASSWORD NEEDS 4 TO 6 DIGITS (OR NONE)"
		_net_sig = "-"
		_refresh_friends()
		return
	var cloud := Game.cloud_service()
	if cloud.in_group() and not cloud.in_room() and not left:
		_ask_leave_group(create_room.bind(true), "room")
		return
	var rules: Dictionary = (room_draft.rules as Dictionary).duplicate()
	rules.name = RoomRules.clean_name(String(room_draft.name)) if RoomRules.clean_name(String(room_draft.name)) != "" \
		else RoomRules.default_name(String(Game.profile.name))
	var fee := int(room_draft.get("fee", 0)) if bool(room_draft.get("paid", false)) else 0
	if fee > 0 and not fee in Server.fees():
		room_draft.fee = Server.pick_fee(fee)      # (the owner changed the fees: the page shows the new ones)
		redraw_room()
		note(ServerApi.FEE_GONE_TEXT)
		return
	if fee > 0:
		if LobbyCoins.short_of(fee):
			LobbyCoins.not_enough(lobby, fee, open.bind("room"))
			return
		_create_paid(p, rules, fee)
		return
	# (PUBLIC: its card on the relay while it is open and the lobby is up: NetRooms.process)
	cloud.open_room(p, rules, "", int(room_draft.size), public)
	room_draft.pin = ""
	room_draft.pin_auto = false
	open("room")


## CREATE ROOM with an ENTRY FEE (a PAID CUSTOM room, always PUBLIC): the room's ID drawn first
## (Cloud.reserve_room_code), the challenge made on the game's server with the host's own fee
## (ServerApi.create_challenge: /v1/t/create), and only then the room opens with that ID, carrying
## the challenge's tid (Cloud.room_tid). An answer that is not ok says why on the create page and
## no room opens; a room this phone went into meanwhile keeps it (the fee comes back by itself).
func _create_paid(p: String, rules: Dictionary, fee: int) -> void:
	var cloud := Game.cloud_service()
	var size := int(room_draft.size)
	var code := cloud.reserve_room_code()
	_creating = true
	note("CREATING THE PAID ROOM...")
	Server.create_challenge({"code": code, "name": String(rules.get("name", "")), "size": size, "fee": fee,
			"rules": RoomRules.text(rules), "public": true, "pw": p != ""}, func(ok: bool, _data: Dictionary, err: String) -> void:
		_creating = false
		if not is_instance_valid(lobby) or not lobby.is_inside_tree():
			return
		if not ok and err == "bad":
			_fee_gone()                  # (a fee the server no longer takes: the settings come again soon)
			return
		if not ok:
			_paid_error(err, "room")
			return
		var c := Game.cloud_service()
		if c.room_code != "" or c.join_state in ["asking", "in"]:
			return
		c.open_room(p, rules, code, size, true)
		c.room_tid = String(Server.paid.get("tid", ""))
		room_draft.pin = ""
		room_draft.pin_auto = false
		open("room"))


## A "?" on the create page: its help on the status line.
func room_help(title: String, text: String) -> void:
	_net_note = "%s: %s" % [title, text]
	_net_sig = "-"
	_refresh_friends()


## The room's players as SlotPanel entries: each in their team's place (Cloud's slot is the roster
## slot, team * per_team + place), the host tagged.
static func room_entries(list: Array, size: int) -> Array:
	var base := NetGroup.per_team(size)
	var out := []
	for m: Dictionary in list:
		var t := clampi(int(m.get("team", 0)), 0, 1)
		out.append({"id": String(m.get("id", "")), "name": String(m.get("name", "PLAYER")), "team": t,
			"slot": int(m.get("slot", 0)) - t * base, "host": bool(m.get("leader", false)), "me": bool(m.get("me", false)),
			"lk": m.get("lk", [])})
	return out


## Whether the host's START can go: SOLO once the other player is in, DUO / SQUAD once both teams
## have a player (uneven is fine). RoomPage.status decides it, with the line the room's page says.
static func room_ready(cloud: Cloud) -> bool:
	return bool(RoomPage.status(cloud).ok)


## A text box in the lobby's style; digits_only keeps only 0-9 and opens the number keyboard.
func _text_field(placeholder: String, max_len: int, digits_only: bool) -> LineEdit:
	var le := LineEdit.new()
	le.placeholder_text = placeholder
	le.max_length = max_len
	le.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	le.custom_minimum_size = Vector2(150, 56)
	le.virtual_keyboard_enabled = true
	le.virtual_keyboard_show_on_focus = true
	le.virtual_keyboard_type = LineEdit.KEYBOARD_TYPE_NUMBER if digits_only else LineEdit.KEYBOARD_TYPE_DEFAULT
	le.add_theme_font_override("font", UI.font("bold"))
	le.add_theme_font_size_override("font_size", 24)
	le.add_theme_stylebox_override("normal", UI.chamfer(Color(0, 0, 0, 0.5), 8, 1, Color(1, 1, 1, 0.25), 14.0, ["br"]))
	le.add_theme_stylebox_override("focus", UI.chamfer(Color(0, 0, 0, 0.5), 8, 2, UI.ACCENT, 14.0, ["br"]))
	le.add_theme_color_override("font_color", UI.TEXT)
	le.add_theme_color_override("caret_color", UI.ACCENT)
	if digits_only:
		le.text_changed.connect(func(t: String) -> void:
			var d := ""
			for ch in t:
				if ch >= "0" and ch <= "9":
					d += ch
			if d != t:
				le.text = d
				le.caret_column = d.length())
	return le


func _refresh_friends() -> void:
	if _net_list == null or not is_instance_valid(_net_list):
		return
	var page: Control = lobby.dialogs.modal if lobby and lobby.dialogs else null      # (no lobby in the unit tests)
	var req_tab := page.find_child("Tab_requests", true, false) as Button if page else null
	if req_tab:                       # the REQUESTS count follows ACCEPT, DECLINE and new requests
		req_tab.text = requests_caption(Game.cloud_service().friend_requests.size())
	if _net_kind == "local":
		_net_status.text = lan.status_text()
		var lsig := lan.signature()
		if lsig != _net_sig:
			_net_sig = lsig
			for c in _net_list.get_children():
				_net_list.remove_child(c)
				c.queue_free()
			lan.fill(_net_list)
			UI.drag_scroll(_net_scroll, _net_list)
		return
	var cloud := Game.cloud_service()
	var waiting := cloud.waiting_for()
	var peers: Dictionary = cloud.peers
	var blocked := Game.blocked_ids()
	var listed := peers.keys().filter(func(i: String) -> bool: return not blocked.has(i))     # blocked players are left out
	if cloud.status != "online":
		_net_status.text = cloud.offline_line()       # (getting ready, connecting, no internet, or why the relay said no)
	elif waiting != "":
		_net_status.text = "WAITING FOR %s TO ACCEPT..." % waiting
	elif _net_note != "":
		_net_status.text = _net_note
	elif _net_kind in ["friends", "requests"]:
		_net_status.text = ""
	elif _net_kind == "room":
		_net_status.text = ""
		if cloud.room_code != "" and not room_ready(cloud) and not room_inside(cloud):
			_net_status.text = "LISTED IN CUSTOM ROOM: WAITING FOR PLAYERS" if cloud.room_public else "PRIVATE ROOM: SEND ITS ID AND PASSWORD TO YOUR FRIENDS"
		if cloud.room_code != "" and cloud.room_public and NetRooms.hub().skew != 0:
			# (the other rooms' cards say this phone's clock is off: its own card then falls out of their lists)
			_net_status.text = "THIS PHONE'S DATE AND TIME LOOK WRONG: OTHER PLAYERS MAY NOT SEE THIS ROOM. SET THEM TO AUTOMATIC"
	elif _net_kind == "rooms":
		_net_status.text = ""
	elif listed.is_empty():
		_net_status.text = "LOOKING FOR PLAYERS ONLINE..."
	else:
		_net_status.text = "PLAYERS ONLINE"
	# ONLINE: the players-online heading is the list's first row, so it scrolls away with its
	# section (ALL PLAYERS below has its own); the line above the list keeps the passing states.
	var heading := _net_kind == "online" and _net_status.text in ["PLAYERS ONLINE", "LOOKING FOR PLAYERS ONLINE..."]
	_net_status.visible = not heading and _net_status.text != ""
	if _net_kind == "room":
		return
	if _net_kind == "rooms":
		RoomList.fill(self, cloud, _net_list, page)
		UI.drag_scroll(_net_scroll, _net_list)
		return
	if _net_kind == "friends" and lobby.dialogs.modal and cloud.my_id != "":
		var my := lobby.dialogs.modal.find_child("MyId", true, false) as Label
		if my:
			my.text = "YOUR ID:  %s" % Cloud.friend_code(cloud.my_id)     # the key may be made after the tab opened
		var my2 := lobby.dialogs.modal.find_child("MyIdPart2", true, false) as Label
		if my2:
			my2.text = part2_text(cloud.my_id)
	var sig := waiting + "|" + _net_kind + "|" + _friend_query + "|" + cloud.status + "|" + cloud.relay_refused
	for id in peers:
		sig += "|%s:%s%s" % [id, peers[id].name, ":m" if cloud.peer_in_match(String(id)) else ""]
	sig += "|f%d|r%s|o%d|d%d|b%s" % [(Game.profile.friends as Dictionary).size(), ",".join(PackedStringArray(cloud.friend_requests.keys())),
		(Game.profile.friend_out as Dictionary).size(), cloud.directory.size(), ",".join(PackedStringArray(blocked.keys()))]
	for id in peers:
		sig += ",a" if cloud.friend_asked(String(id)) else ""
	sig += "|u" + NetChat.unread_key()          # a friend's CHAT button shows the unread messages
	sig += "|h" + (_net_status.text if heading else "")
	if sig == _net_sig:
		return
	_net_sig = sig
	for c in _net_list.get_children():
		_net_list.remove_child(c)
		c.queue_free()
	if _net_kind == "friends":
		_fill_friends(cloud, waiting)
	elif _net_kind == "requests":
		_fill_requests(cloud)
	else:
		if heading:
			var online_head := UI.label(_net_status.text, 20, UI.ACCENT, "bold")
			online_head.name = "OnlineHead"
			_net_list.add_child(online_head)
		for id: String in listed:
			_net_list.add_child(_player_row(cloud, id, String(peers[id].name), waiting, "  ·  ONLINE"))
		if _net_kind == "online":
			var offline := _offline_players(cloud, "")
			if not offline.is_empty():
				var head := UI.label("ALL PLAYERS  ·  %d" % offline.size(), 19, UI.TEXT_DIM, "bold")
				head.name = "AllPlayersHead"
				_net_list.add_child(head)
			for id: String in offline:
				_net_list.add_child(_player_row(cloud, id, String(cloud.directory[id].name), waiting, "  ·  " + _ago(int(cloud.directory[id].ts))))
	UI.drag_scroll(_net_scroll, _net_list)          # a finger drag on a row scrolls the list


## The list's height: all of it while the window fits the screen, else as much as fits, scrolling
## (ALL PLAYERS can list dozens of players).
func _fit_list() -> void:
	if _net_scroll == null or not is_instance_valid(_net_scroll) or not _net_scroll.is_inside_tree():
		return
	if _net_scroll.size_flags_vertical & Control.SIZE_EXPAND:
		return                    # a page's list fills its column
	var frame := _net_scroll.get_parent().get_parent().get_parent() as Control     # the popup's column (open_modal)
	if frame == null:
		return
	var rest := frame.get_combined_minimum_size().y - _net_scroll.custom_minimum_size.y
	var room := maxf(lobby.get_viewport().get_visible_rect().size.y - 32.0 - rest, 140.0)
	_net_scroll.custom_minimum_size.y = minf(_net_list.get_combined_minimum_size().y, room)


## Players with a card who are not online right now (search: an ID start or part of the name),
## most recently seen first; blocked players are left out.
func _offline_players(cloud: Cloud, query: String) -> Array:
	var out := []
	var blocked := Game.blocked_ids()
	for id: String in cloud.directory:
		if cloud.peers.has(id) or blocked.has(id):
			continue
		if query != "" and not (_id_matches(id, query) or String(cloud.directory[id].name).contains(query)):
			continue
		out.append(id)
	if LobbySocial.is_id_query(query):
		out.sort()                       # (found by ID: no order a card's own time could choose)
	else:
		out.sort_custom(func(a: String, b: String) -> bool: return int(cloud.directory[a].ts) > int(cloud.directory[b].ts))
	return out.slice(0, MAX_ALL_PLAYERS)


## A search matches an ID by its start: the 8-character code, or the whole ID that COPY puts on
## the clipboard (the search box takes all 32 characters; LobbySocial.friend_query).
static func _id_matches(id: String, query: String) -> bool:
	return id.to_upper().begins_with(query)


## "LAST SEEN 5 MIN AGO" from a card's unix time.
static func _ago(ts: int) -> String:
	var s := maxi(int(Time.get_unix_time_from_system()) - ts, 0)
	if s < 120:
		return "SEEN JUST NOW"
	if s < 3600:
		return "LAST SEEN %d MIN AGO" % (s / 60)
	if s < 86400:
		return "LAST SEEN %d H AGO" % (s / 3600)
	return "LAST SEEN %d DAY%s AGO" % [s / 86400, "" if s / 86400 == 1 else "S"]


## One player in a list: the name and code (a tap opens the player card), ADD FRIEND (not a friend
## yet) and DUEL 1 VS 1 (online now). Only the row of the player the challenge waits for reads
## CANCEL; the others keep DUEL 1 VS 1, which calls that challenge off and challenges this player.
## A player whose lobby announce says it plays a match (Cloud.peer_in_match) reads IN A MATCH, its
## DUEL 1 VS 1 greyed until it is back in the lobby.
func _player_row(cloud: Cloud, id: String, who: String, waiting: String, online_tag := "", friends_tab := false) -> HBoxContainer:
	var row := plain_row(id, cloud)
	var playing := cloud.peer_in_match(id)
	row.add_child(_who_button(id, "%s  #%s" % [who, Cloud.friend_code(id)]))
	row.add_child(status_label(cloud, id, presence_tag(online_tag, playing)))
	# Fixed-width columns (the phone test: a row with DUEL 1 VS 1 had a shorter name and its status
	# moved left): every row keeps its ADD FRIEND and DUEL places, empty ones held by a spacer. On
	# MY FRIENDS a friend's row ends in CHAT (_fill_friends; REMOVE FRIEND is on the player card); a
	# found player who is not a friend has ADD FRIEND in that place instead.
	var add: Control = null
	if not Game.is_friend(id) and (cloud.peers.has(id) or cloud.directory.has(id)):
		var asked := cloud.friend_asked(id)
		var ab := UI.button("ASKED" if asked else "ADD FRIEND", 16, "dark" if asked else "light", Vector2(ADD_W, 56))
		ab.name = "Add_" + Cloud.friend_code(id)
		ab.disabled = asked
		ab.pressed.connect(add_friend.bind(id))
		add = ab
	var duel: Control = null
	if cloud.peers.has(id):
		# (while a challenge waits, the room it set up names its player: Cloud.opponent)
		var theirs := waiting != "" and String(cloud.opponent.get("id", "")) == id
		var b := UI.button("CANCEL" if theirs else "DUEL 1 VS 1", 17, "light" if theirs else "primary", Vector2(DUEL_W, 56))
		b.name = "Cancel_" + Cloud.friend_code(id) if theirs else "Duel_" + Cloud.friend_code(id)
		b.disabled = playing and not theirs
		b.pressed.connect(func() -> void:
			var sv := Game.cloud_service()
			if sv.waiting_for() != "" and String(sv.opponent.get("id", "")) != id:
				sv.cancel_invite()           # one challenge at a time: this one replaces the one waiting
			challenge(id))
		duel = b
	if friends_tab:
		row.add_child(column(duel, DUEL_W))
		if not Game.is_friend(id):
			row.add_child(column(add, CHAT_W))
	else:
		row.add_child(column(add, ADD_W))
		row.add_child(column(duel, DUEL_W))
	return row


## A player found by the search on MY FRIENDS: the friends' columns (a friend's CHAT).
func _search_row(cloud: Cloud, id: String, who: String, waiting: String, tag: String) -> HBoxContainer:
	var row := _player_row(cloud, id, who, waiting, tag, true)
	if Game.is_friend(id):
		row.add_child(LobbyNet.chat_button(lobby, id, who, "friends", CHAT_W))
	return row


## A row's fixed-width column: the control at that width, or an empty spacer of it.
static func column(c: Control, w: float) -> Control:
	if c == null:
		c = Control.new()
		c.name = "ColumnGap"
		c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.custom_minimum_size.x = w
	c.size_flags_horizontal = Control.SIZE_SHRINK_END
	return c


## A list row in the reference look: a dark translucent plate with a cut corner, the player's
## profile picture (from their card) in a white-edged square at its left; the caller adds the rest.
static func plain_row(id: String, cloud: Cloud) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 12)
	row.custom_minimum_size = Vector2(0, 64)
	row.draw.connect(func() -> void:
		var s := row.size
		row.draw_colored_polygon(UI.chamfer_points(Rect2(Vector2.ZERO, s), 10.0, ["br"]), UI.ROW)
		row.draw_rect(Rect2(0, s.y - 1, s.x - 10, 1), Color(1, 1, 1, 0.06)))
	var card: Dictionary = cloud.directory.get(id, {}) if cloud else {}
	var avatar := String(card.get("avatar", Game.DEFAULT_PROFILE.avatar))
	var av := Control.new()
	av.name = "RowAvatar"
	av.custom_minimum_size = Vector2(60, 64)
	av.mouse_filter = Control.MOUSE_FILTER_IGNORE
	av.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	av.draw.connect(func() -> void:
		var r := Rect2(6, 5, 54, 54)
		av.draw_rect(r, Color(0.1, 0.09, 0.11))
		LobbyProfile.draw_avatar(av, avatar, r.grow(-2))
		av.draw_rect(r, Color(1, 1, 1, 0.85), false, 2.0))
	row.add_child(av)
	return row


## A row's status column: ONLINE / IN A MATCH (yellow) or when the player was last seen (grey); the
## level is on the name's banner (banner_cell). `tag` is the row's presence tag ("  ·  ONLINE"...).
static func status_label(_cloud: Cloud, _id: String, tag: String) -> Label:
	var text := tag.trim_prefix("  ·  ")
	var on := text in ["ONLINE", "IN A MATCH"]
	var l := UI.label(text, 16, UI.STATUS_ON if on else UI.TEXT_DIM, "bold")
	l.name = "RowStatus"
	l.custom_minimum_size = Vector2(170, 0)
	l.clip_text = true                       # (a fixed column: a long "last seen" never widens it)
	l.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.size_flags_vertical = Control.SIZE_FILL
	return l


## A list row's name cell in the reference look: the player's banner from their card (the first of
## our banners when they have none) behind the name, darkened for the text, and "LV n" in its
## bottom-right corner, as on the NAME CARD. `b` is the row's name button (LobbyProfile.player_button).
static func banner_cell(b: Button, card: Dictionary) -> void:
	var art := LobbyProfile.banner_texture(String(card.get("banner", "")))
	if art:
		var crop := Rect2(0.0, art.get_height() * 0.25, art.get_width(), art.get_height() * 0.5)   # the band of a 3:1 banner
		for st: Array in [["normal", 0.55], ["hover", 0.7], ["pressed", 0.4], ["hover_pressed", 0.4]]:
			var sb := StyleBoxTexture.new()
			sb.texture = art
			sb.region_rect = crop
			sb.modulate_color = Color(st[1], st[1], st[1])
			sb.content_margin_left = 14
			sb.content_margin_right = 40
			b.add_theme_stylebox_override(String(st[0]), sb)
	var lv := int(card.get("level", 0))
	if lv <= 0:
		return
	b.draw.connect(func() -> void:
		var t := "LV %d" % lv
		var w := HudDraw.text_width(t, 14, "heavy")
		var r := Rect2(b.size.x - 40.0 - w - 10.0, b.size.y - 20.0, w + 10.0, 18.0)
		b.draw_rect(r, Color(0, 0, 0, 0.6))
		HudDraw.text(b, t, r.get_center(), 14, UI.ACCENT, 1, 0, "heavy"))


## A list row's tag after the name: "  ·  ONLINE" reads "  ·  IN A MATCH" while the player plays.
static func presence_tag(online_tag: String, playing: bool) -> String:
	return "  ·  IN A MATCH" if playing and online_tag == "  ·  ONLINE" else online_tag


## A list row's name (LobbyProfile.player_button): a tap opens the player's card, which goes back
## to this tab when it closes.
func _who_button(id: String, text: String) -> Button:
	var b := LobbyProfile.player_button(id, text)
	var cloud := Game.cloud_service()
	banner_cell(b, cloud.directory.get(id, {}) if cloud else {})
	b.pressed.connect(func() -> void:
		_place = {"kind": _net_kind, "scroll": _net_scroll.scroll_vertical if _net_scroll and is_instance_valid(_net_scroll) else 0}
		lobby.profile_ui.open_player(id, _net_kind))
	return b


## DUEL 1 VS 1 (a list row or a player card): challenges the player, or cancels the challenge
## that is waiting for an answer. A version the server no longer takes challenges nobody: UPDATE
## NEEDED instead (as START's online modes).
func challenge(id: String) -> void:
	var sv := Game.cloud_service()
	_net_note = ""
	if sv.waiting_for() != "":
		sv.cancel_invite()
	elif Server.update_needed():
		LobbyCoins.update_panel(lobby)
		return
	elif not sv.invite(id):
		_net_note = "COULD NOT SEND THE REQUEST, TRY AGAIN"
	_net_sig = "-"
	_refresh_friends()


## A line in the window's status (after a BLOCK on a card: who was blocked); it shows while the
## service is online and nothing more pressing is said there, until the window opens again.
func note(text: String) -> void:
	_net_note = text
	_net_sig = "-"
	_refresh_friends()


## ADD FRIEND (a list row or a player card): sends the request, online or not. A player the
## FRIENDS tab's search found by the start of an ID only (LobbySocial.id_needs_check: the
## 8-character code can be copied by a look-alike identity wearing the friend's name and picture)
## is asked about first: IS IT YOUR FRIEND? shows the 2ND PART of their ID, which the friend reads
## under YOUR ID on their own FRIENDS tab; ADD FRIEND there sends the request, CANCEL sends
## nothing. Either answer opens `back` (this window again when none is given). False when it asked.
func add_friend(id: String, back := Callable()) -> bool:
	if lobby != null and LobbySocial.id_needs_check(_friend_query, id):
		var kind := _net_kind
		var reopen := back if back.is_valid() else open.bind(kind, true)
		lobby.dialogs.confirm("IS IT YOUR FRIEND?", LobbySocial.id_check_text(_known_name(id), id), "ADD FRIEND", func() -> void:
			var sent := Game.cloud_service().request_friend(id)
			reopen.call()
			if not sent:
				note("COULD NOT SEND THE REQUEST, TRY AGAIN"), reopen)
		return false
	if not Game.cloud_service().request_friend(id):
		_net_note = "COULD NOT SEND THE REQUEST, TRY AGAIN"
	_net_sig = "-"
	_refresh_friends()
	return true


## The FRIENDS tab's line under YOUR ID: the ID's 2ND PART (LobbySocial.id_part2).
static func part2_text(my_id: String) -> String:
	return "2ND PART:  %s" % (LobbySocial.id_part2(my_id) if my_id != "" else "--------")


## A player's name as this phone knows it: online now, else their card, else PLAYER.
static func _known_name(id: String) -> String:
	var cloud := Game.cloud_service()
	if cloud.peers.has(id):
		return String(cloud.peers[id].get("name", "PLAYER"))
	if cloud.directory.has(id):
		return String(cloud.directory[id].get("name", "PLAYER"))
	return "PLAYER"


## FRIENDS tab body: requests to answer, the search's matches among players online, the friends.
func _fill_requests(cloud: Cloud) -> void:
	if cloud.friend_requests.is_empty():
		_net_list.add_child(UI.empty_state("NO FRIEND REQUESTS RIGHT NOW"))
	for id: String in cloud.friend_requests:
		var row := plain_row(id, cloud)
		var t := UI.ellipsis(UI.label("%s  #%s" % [String(cloud.friend_requests[id].name), Cloud.friend_code(id)], 22, UI.TEXT, "heavy"))
		t.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		t.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		t.size_flags_vertical = Control.SIZE_FILL
		row.add_child(t)
		var ask := UI.label("WANTS TO BE FRIENDS", 16, UI.STATUS_ON, "bold")
		ask.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		ask.size_flags_vertical = Control.SIZE_FILL
		row.add_child(ask)
		for a: Array in [["DECLINE", false, "light"], ["ACCEPT", true, "primary"]]:
			var yes := bool(a[1])
			var b := UI.button(String(a[0]), 17, String(a[2]), Vector2(140, 56))
			b.name = "Friend" + String(a[0]).capitalize()
			b.disabled = cloud.status != "online"     # an answer goes through the relay (offline it would come back)
			b.pressed.connect(func() -> void:
				Game.cloud_service().answer_friend(id, yes)
				_net_sig = "-"
				_refresh_friends())
			row.add_child(b)
		_net_list.add_child(row)


## FRIENDS tab body: a link to the requests waiting, the search's matches, the friends.
func _fill_friends(cloud: Cloud, waiting: String) -> void:
	if not cloud.friend_requests.is_empty():
		var n := cloud.friend_requests.size()
		var link := UI.link_button("%d FRIEND REQUEST%s WAITING" % [n, "" if n == 1 else "S"], 19)
		link.name = "RequestsLink"
		link.size_flags_horizontal = Control.SIZE_SHRINK_BEGIN
		link.pressed.connect(open.bind("requests"))
		_net_list.add_child(link)
	if _friend_query != "":
		var found := 0
		var by_id := 0                   # (players the search names by their ID's start)
		for id: String in cloud.peers:
			var who := String(cloud.peers[id].name)
			if not Game.is_blocked(id) and (_id_matches(id, _friend_query) or who.contains(_friend_query)):
				_net_list.add_child(_search_row(cloud, id, who, waiting, "  ·  ONLINE"))
				found += 1
				by_id += 1 if _id_matches(id, _friend_query) else 0
		for id: String in _offline_players(cloud, _friend_query):
			_net_list.add_child(_search_row(cloud, id, String(cloud.directory[id].name), waiting, "  ·  " + _ago(int(cloud.directory[id].ts))))
			found += 1
			by_id += 1 if _id_matches(id, _friend_query) else 0
		if found == 0:
			_net_list.add_child(UI.label("NO PLAYER MATCHES \"%s\"" % _friend_query, 18, UI.TEXT_DIM, "semi"))
		var hint := LobbySocial.id_search_hint(_friend_query, by_id)
		if hint != "":
			var hl := UI.label(hint, 16, UI.TEXT_DIM, "semi")
			hl.name = "IdSearchHint"
			hl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
			hl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			_net_list.add_child(hl)
	var friends: Dictionary = Game.profile.friends
	if friends.is_empty():
		var empty := UI.empty_state("YOU HAVE NO FRIENDS YET", "FIND PLAYERS")
		(empty.get_meta("link") as Button).pressed.connect(open.bind("online"))
		_net_list.add_child(empty)
	for id: String in friends:
		if Game.is_blocked(id):
			continue
		var on := cloud.peers.has(id)
		var who := String(friends[id].name) if String(friends[id].name) != "" else "PLAYER"
		var seen := "  ·  " + _ago(int(cloud.directory[id].ts)) if cloud.directory.has(id) else "  ·  OFFLINE"
		var row := _player_row(cloud, id, String(cloud.peers[id].name) if on else who, waiting, "  ·  ONLINE" if on else seen, true)
		row.add_child(LobbyNet.chat_button(lobby, id, who, "friends", CHAT_W))       # (scripts/lobby_net.gd)
		# (no REMOVE here: the player card has REMOVE FRIEND, asked first)
		_net_list.add_child(row)


# ---------------------------------------------------------------- net signals

## A challenge came in: the popup at once, unless the open one is busy (a question waiting for its
## answer, a text being typed): then it shows as soon as that one closes (the challenge waits 25 s
## for an answer, Cloud.INVITE_TIMEOUT_MS).
func _on_net_invited(who: String) -> void:
	if not invite_team(Game.cloud_service()).is_empty() and not Game.TEAMS_ONLINE:
		Game.cloud_service().answer(false)      # online teams are off in this build
		return
	Audio.play("ui_select", 0.0)
	if bool(Game.settings.get("vibration", true)):
		Input.vibrate_handheld(250)
	if _popup_busy():
		return
	_show_challenge(who)


## The open popup must not be replaced: a confirmation (BLOCK, REMOVE...) or a text field in use.
func _popup_busy() -> bool:
	var m := lobby.dialogs.modal
	if m == null or not is_instance_valid(m):
		return false
	if m.find_child("ConfirmOk", true, false):
		return true
	for le in m.find_children("*", "LineEdit", true, false):
		if (le as LineEdit).has_focus() or String(le.name) in ["NameEdit", "SignatureEdit"]:
			return true
	return false


## A popup closed: a challenge (or a GROUP INVITE) that waited behind it shows now.
func _on_modal_closed() -> void:
	var cloud := Game.cloud_service()
	var free := not lobby.start_btn.disabled and (lobby.dialogs.modal == null or not is_instance_valid(lobby.dialogs.modal))
	if cloud.has_invite() and free:
		_show_challenge(String(cloud.invite_from().get("name", "PLAYER")))
		return
	var gi := cloud.group_invite_from()
	if free and not gi.is_empty():
		_show_group_invite(String(gi.get("name", "PLAYER")))


# ---------------------------------------------------------------- groups

## What GROUP INVITE says.
static func group_invite_text(who: String) -> String:
	return "%s invites you to their group" % who


## A GROUP INVITE came in (Cloud.group_invited): the popup at once, unless the open one is busy or a
## match loads; then it shows when that popup closes (_on_modal_closed), as a duel challenge does.
## A version the server no longer takes never joins by itself (its ACCEPT says UPDATE NEEDED).
func _on_group_invited(who: String) -> void:
	# The social panel's status (LobbySocial): JOIN ME ANYTIME joins at once, BUSY declines.
	var said := LobbySocial.invite_answer(LobbySocial.status()) if not lobby.start_btn.disabled else "ask"
	if said == "accept" and Server.update_needed():
		said = "ask"
	match said:
		"accept":
			Game.cloud_service().answer_group_invite(true)
			LobbyNet.toast(lobby, "YOU JOINED %s'S TEAM" % who, "JOIN ME ANYTIME", func() -> void: pass)
			return
		"decline":
			Game.cloud_service().answer_group_invite(false)
			return
	Audio.play("ui_select", 0.0)
	if bool(Game.settings.get("vibration", true)):
		Input.vibrate_handheld(250)
	if _popup_busy() or lobby.start_btn.disabled:
		return
	_show_group_invite(who)


## GROUP INVITE: "<NAME> invites you to their group", BLOCK (asked first), DECLINE (also X and
## back) and ACCEPT (Cloud.answer_group_invite(true): this player joins the group; no match starts).
## A version the server no longer takes: ACCEPT declines it (the leader hears at once) and shows
## UPDATE NEEDED, as START's online modes do.
func _show_group_invite(who: String) -> void:
	_net_list = null
	var v := lobby.dialogs.open_modal("GROUP INVITE", 680.0)
	v.name = "GroupInvitePopup"
	var decline := func() -> void:
		Game.cloud_service().answer_group_invite(false)
		lobby.dialogs.close_modal()
	lobby.dialogs.modal.set_meta("on_back", decline)
	var t := UI.label(group_invite_text(who), 26, UI.TEXT, "heavy")
	t.name = "GroupInviteText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(600, 0)
	v.add_child(t)
	var sub := UI.label("Up to 4 players. The leader picks the mode and starts: real players only, no bots.", 17, UI.TEXT_DIM, "semi")
	sub.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	sub.custom_minimum_size = Vector2(600, 0)
	v.add_child(sub)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	var block := UI.button("BLOCK", 18, "dark", Vector2(140, 56))
	block.name = "GroupInviteBlock"
	block.pressed.connect(_ask_block_group_inviter.bind(who))
	var no := UI.button("DECLINE", 20, "light", Vector2(190, 56))
	no.name = "DeclineButton"
	no.pressed.connect(decline)
	var yes := UI.button("ACCEPT", 22, "primary", Vector2(190, 56))
	yes.name = "AcceptButton"
	yes.pressed.connect(func() -> void:
		if Server.update_needed():
			Game.cloud_service().answer_group_invite(false)
			LobbyCoins.update_panel(lobby)
			return
		Game.cloud_service().answer_group_invite(true)
		lobby.dialogs.close_modal())
	row.add_child(block)
	row.add_child(no)
	row.add_child(yes)
	v.add_child(row)


## BLOCK on a GROUP INVITE, asked first: declined and the player blocked; CANCEL goes back to it.
func _ask_block_group_inviter(who: String) -> void:
	var id := String(Game.cloud_service().group_invite_from().get("id", ""))
	var back := func() -> void:
		if not Game.cloud_service().group_invite_from().is_empty():
			_show_group_invite(who)
		else:
			lobby.dialogs.close_modal()
	lobby.dialogs.confirm("BLOCK PLAYER", LobbyProfile.block_question(who), "BLOCK", func() -> void:
		Game.cloud_service().answer_group_invite(false)
		if id != "":
			Game.block(id, who), back, true)


## LONE WOLF DUO / SQUAD searching for real players (after Cloud.group_start said ""): no popup,
## the lobby's search tab (Lobby.search_tab) shows PLAYERS n/N and the time searched while
## Cloud.search_needed > 0; its X (and Android back with no window open) is this. No bots: it waits
## until every place is taken; the session that starts loads the match (_on_net_session).
func cancel_search() -> void:
	Game.cloud_service().group_search_stop()


## The team of the challenge waiting here ({"size", "coop"}: a TEAM INVITE), {} for a duel.
static func invite_team(cloud: Cloud) -> Dictionary:
	var t: Variant = cloud.invite_from().get("team")
	return t as Dictionary if t is Dictionary else {}


## What the challenge popup says: [title, text]; a TEAM INVITE names the team and who plays whom.
static func challenge_text(who: String, team: Dictionary) -> Array:
	if team.is_empty():
		return ["DUEL CHALLENGE", "%s challenges you to a 1 vs 1 duel" % who]
	var size := int(team.get("size", 2))
	var word := "DUO team" if size <= 2 else "SQUAD"
	if not bool(team.get("coop", true)):
		return ["TEAM INVITE", "%s wants a %s match: each of you with bot teammates" % [who, "DUO" if size <= 2 else "SQUAD"]]
	return ["TEAM INVITE", "%s wants you in their %s: YOU TWO %sVS BOTS" % [who, word, "" if size <= 2 else "AND %d BOTS " % (size - 2)]]


## DUEL CHALLENGE (or TEAM INVITE): DECLINE, ACCEPT, and BLOCK for someone who keeps challenging
## (asked first). X and Android back decline too, so the challenger hears at once. A version the
## server no longer takes: ACCEPT declines it (the challenger hears at once) and shows UPDATE
## NEEDED, as START's online modes do.
func _show_challenge(who: String) -> void:
	_net_list = null
	var words := challenge_text(who, invite_team(Game.cloud_service()))
	var v := lobby.dialogs.open_modal(String(words[0]), 680.0)
	var decline := func() -> void:
		Game.cloud_service().answer(false)
		lobby.dialogs.close_modal()
	lobby.dialogs.modal.set_meta("on_back", decline)
	var t := UI.label(String(words[1]), 26, UI.TEXT, "heavy")
	t.name = "ChallengeText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	var block := UI.button("BLOCK", 18, "dark", Vector2(140, 56))
	block.name = "ChallengeBlock"
	block.pressed.connect(_ask_block_challenger.bind(who))
	var no := UI.button("DECLINE", 20, "light", Vector2(190, 56))
	no.name = "DeclineButton"
	no.pressed.connect(decline)
	var yes := UI.button("ACCEPT", 22, "primary", Vector2(190, 56))
	yes.name = "AcceptButton"
	yes.pressed.connect(func() -> void:
		if Server.update_needed():
			Game.cloud_service().answer(false)
			LobbyCoins.update_panel(lobby)
			return
		yes.disabled = true
		UI.set_caption(yes, "CONNECTING")
		Game.cloud_service().answer(true))
	row.add_child(block)
	row.add_child(no)
	row.add_child(yes)
	v.add_child(row)


## BLOCK on a challenge, asked first: the challenge is dropped unanswered and the player blocked
## (Cloud.drop_player, Game.block); CANCEL goes back to the challenge while it still waits.
func _ask_block_challenger(who: String) -> void:
	var cloud := Game.cloud_service()
	var id := String(cloud.invite_from().get("id", ""))
	if id == "":
		lobby.dialogs.close_modal()
		return
	var back := func() -> void:
		if Game.cloud_service().has_invite():
			_show_challenge(who)
		else:
			lobby.dialogs.close_modal()
	lobby.dialogs.confirm("BLOCK PLAYER", LobbyProfile.block_question(who), "BLOCK", func() -> void:
		Game.cloud_service().drop_player(id)
		Game.block(id, who), back, true)


var _seen_requests := {}


func _on_directory_changed() -> void:
	_net_sig = "-"


## The unread count on the lobby's FRIENDS button (top-right), redrawn when it changes.
func _update_badge() -> void:
	var n := NetChat.unread_total()
	if n == _badge_n:
		return
	if lobby.ui == null:
		return
	var row := lobby.ui.find_child("FriendsButton", true, false) as Control
	if row:
		_badge_n = n
		LobbyNet.set_badge(row, n)


## A friend's chat message came in (Cloud.friend_chat_changed, after its checks: friends only,
## FRIENDS CHAT on, never a blocked player): a notice with a soft sound, unless the chat panel is
## open (their chat shows the message; another friend's only sounds, the panel's friends column
## counts it) or a match is loading.
func _on_friend_message(from: String) -> void:
	_badge_t = 0.0
	if lobby.start_btn.disabled or not Game.is_friend(from) or Game.is_blocked(from) or not bool(Game.settings.get("friend_chat", true)):
		return
	var m := lobby.dialogs.modal
	if m and is_instance_valid(m):
		var chat := m.find_child("ChatWindow", true, false) as LobbyNet
		if chat:
			if chat.id != from:
				Audio.play("ui_select", -12.0, 1.3)    # (its friends column counts it; no notice over the panel's X)
			return
	var msgs := NetChat.messages(from)
	if msgs.is_empty() or bool(msgs.back()[1]):
		return
	var who := String(((Game.profile.friends as Dictionary)[from] as Dictionary).get("name", "PLAYER"))
	Audio.play("ui_select", -12.0, 1.3)
	LobbyNet.toast(lobby, "%s: %s" % [who, NetChat.first_words(String(msgs.back()[2]))], "TAP TO OPEN",
		func() -> void: LobbyNet.open(lobby, from, who, ""))


## A new friend request shows up at once: a popup with ACCEPT / DECLINE when no window is open,
## a notice at the top (its tap opens the FRIENDS tab) over another popup; with the FRIENDS tab
## open it simply appears in its list. With FRIEND REQUESTS off nothing pops up.
func _on_friends_changed() -> void:
	_net_sig = "-"
	if not Cloud.requests_allowed():
		return
	var cloud := Game.cloud_service()
	for id: String in cloud.friend_requests:
		if _seen_requests.has(id):
			continue
		_seen_requests[id] = true
		Audio.play("ui_select", 0.0)
		if bool(Game.settings.get("vibration", true)):
			Input.vibrate_handheld(120)
		var who := String(cloud.friend_requests[id].name)
		if lobby.dialogs.modal and is_instance_valid(lobby.dialogs.modal):
			var listed := _net_kind in ["friends", "requests"] and _net_list != null and is_instance_valid(_net_list)
			if not lobby.start_btn.disabled and not listed:     # another popup: a notice, its tap opens REQUESTS
				LobbyNet.toast(lobby, "FRIEND REQUEST: %s  #%s" % [who, Cloud.friend_code(id)], "TAP TO SEE",
					func() -> void: open("requests"), "v_friend_add")
			return
		_net_list = null
		var v := lobby.dialogs.open_modal("FRIEND REQUEST", 640.0)
		var t := UI.label("%s  #%s wants to be your friend" % [who, Cloud.friend_code(id)], 26, UI.TEXT, "heavy")
		t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(t)
		var row := HBoxContainer.new()
		row.alignment = BoxContainer.ALIGNMENT_END
		row.add_theme_constant_override("separation", 12)
		var no := UI.button("DECLINE", 20, "light", Vector2(190, 56))
		no.pressed.connect(func() -> void:
			Game.cloud_service().answer_friend(id, false)
			lobby.dialogs.close_modal())
		var yes := UI.button("ACCEPT", 22, "primary", Vector2(190, 56))
		yes.name = "AcceptFriendButton"
		yes.pressed.connect(func() -> void:
			Game.cloud_service().answer_friend(id, true)
			lobby.dialogs.close_modal())
		row.add_child(no)
		row.add_child(yes)
		v.add_child(row)
		return


func _on_net_invite_cancelled() -> void:
	if lobby.dialogs.modal and is_instance_valid(lobby.dialogs.modal) and lobby.dialogs.modal.find_child("AcceptButton", true, false):
		lobby.dialogs.close_modal()


## A challenge this phone accepted never got going (the challenger went away or called it off as
## it was accepted, or plays a build with other gun numbers): the popup that said CONNECTING gives
## way to why.
func _on_net_invite_failed(who: String) -> void:
	_on_net_invite_cancelled()
	if _other_version(who):
		return
	_net_note = "%s COULD NOT BE REACHED" % who
	_net_sig = "-"
	if lobby.start_btn.disabled:
		return
	if lobby.dialogs.modal == null or not is_instance_valid(lobby.dialogs.modal):
		lobby.dialogs.notice("DUEL CANCELLED", "%s could not be reached: the duel did not start." % who)


func _on_net_answered(accepted: bool, who: String) -> void:
	lobby.team.on_answered(accepted, who)
	if not accepted and not _other_version(who):
		_net_note = "%s DECLINED (OR DID NOT ANSWER)" % who
		_net_sig = "-"


## The match did not start because `who` plays another version of the game (Cloud.numbers_clash:
## its guns' numbers are not this build's): said once, then forgotten. False for any other reason.
## Over a custom room's page too (a room's START that did not go): OK and back lead to that page again.
func _other_version(who: String) -> bool:
	var cloud := Game.cloud_service()
	if cloud.numbers_clash == "" or cloud.numbers_clash != who:
		return false
	cloud.numbers_clash = ""
	_net_note = "%s PLAYS ANOTHER VERSION" % who
	_net_sig = "-"
	var m := lobby.dialogs.modal
	var on_rooms := _net_kind in ["room", "rooms"] and m != null and is_instance_valid(m) and m.has_meta("rooms_live")
	if m == null or not is_instance_valid(m) or on_rooms:
		lobby.dialogs.notice("ANOTHER VERSION", "%s plays another version of the game: the match did not start. Both players need the latest update." % who)
		if on_rooms:
			var back := open.bind(_net_kind)
			lobby.dialogs.modal.set_meta("on_back", back)
			lobby.dialogs.modal.set_meta("rooms_live", true)
			var ok := lobby.dialogs.modal.find_child("NoticeOk", true, false) as Button
			if ok:
				ok.pressed.connect(back)
	return true


## The custom room changed (a player joined, a join attempt ended): redraw the room tab. Out of a
## room (KICK, closed, its host gone: Cloud.room_notice) the lobby says why.
func _on_room_changed() -> void:
	var cloud := Game.cloud_service()
	if cloud.room_notice != "" and not _match_loading:
		var why := cloud.room_notice
		cloud.room_notice = ""
		var on_rooms := _net_kind in ["room", "rooms"] and lobby.dialogs.modal != null and is_instance_valid(lobby.dialogs.modal) \
			and lobby.dialogs.modal.has_meta("rooms_live")
		lobby.dialogs.notice("CUSTOM ROOM", why)
		if on_rooms:
			# (out of the room while its page was open: OK and back lead to the list of rooms)
			lobby.dialogs.modal.set_meta("on_back", open.bind("rooms"))
			lobby.dialogs.modal.set_meta("rooms_live", true)
			var ok := lobby.dialogs.modal.find_child("NoticeOk", true, false) as Button
			if ok:
				ok.pressed.connect(open.bind("rooms"))
		return
	if _net_kind == "room" and lobby.dialogs.modal and is_instance_valid(lobby.dialogs.modal) and _net_list and is_instance_valid(_net_list):
		if (cloud.room_code != "" or cloud.join_state != "") and not RoomPage.asking(self):
			open("room")                 # (this phone's own room or join changed; the create form is never redrawn here;
			                             #  a question over the room's page keeps it: the page is built when it closes)
	elif _net_kind == "rooms" and _net_list and is_instance_valid(_net_list):
		_refresh_friends()


## The LIVE list of public rooms changed (Cloud.rooms_changed: a card came, changed or went): the
## list page's rows and SELECT MODE's count follow at once. The page of a room this phone sits in is
## NOT built again for it (a tap on START, KICK or a place in progress would be lost, a notice gone).
func _on_rooms_changed() -> void:
	_badge_t = 0.0
	if _net_kind == "rooms" and _net_list and is_instance_valid(_net_list):
		_refresh_friends()


## The game's server listed its open PAID CUSTOM rooms (ServerApi.fetch_open): the list's rows mark them.
func _on_open_changed() -> void:
	if _net_kind == "rooms" and _net_list and is_instance_valid(_net_list):
		_refresh_friends()


## The server's settings changed (Server.config_changed): a paid room's create page that shows other
## fees than the server's now, or a fee it no longer takes, is drawn again with the fees of now (the
## fee picked kept when the server still takes it, else Server.pick_fee's), saying so.
func _on_config_changed() -> void:
	if not _paid_form_open():
		return
	var fee := int(room_draft.get("fee", 0))
	var shown: Array = []
	for r in lobby.dialogs.modal.find_children("RoomFee_*", "", true, false):
		shown.append(int(String(r.name).get_slice("_", 1)))
	shown.sort()
	if shown == Server.create_fees(true) and fee in shown:
		return
	var note_was := _net_note
	room_draft.fee = Server.pick_fee(fee)
	redraw_room()
	if room_draft.fee != fee:
		note(ServerApi.FEE_GONE_TEXT)
	elif note_was != "":
		note(note_was)


## A paid room's create page is the page on screen (not a room, not a question over it).
func _paid_form_open() -> bool:
	var m := lobby.dialogs.modal if lobby and lobby.dialogs else null
	var cloud := Game.cloud_service()
	return m != null and is_instance_valid(m) and m.has_meta("rooms_live") and _net_kind == "room" and bool(room_draft.get("paid", false)) \
		and cloud.room_code == "" and cloud.join_state == "" and not RoomPage.asking(self)


## CREATE PAID ROOM answered 400 "bad" (the server no longer takes this fee; the settings come again
## soon and the page follows them, _on_config_changed): said on the create page, else in a notice.
func _fee_gone() -> void:
	if _paid_form_open():
		note(ServerApi.FEE_GONE_TEXT)
	else:
		lobby.dialogs.notice("PAID CHALLENGE", ServerApi.FEE_GONE_TEXT)


## A room's players or places changed (its group): the room tab follows.
func _on_room_group_changed() -> void:
	var cloud := Game.cloud_service()
	if cloud.room_code != "" or cloud.join_state != "":
		_on_room_changed()


## Both phones agreed (a challenge accepted, the host started a custom room): load the match. It
## is LONE WOLF whatever mode the lobby shows; the arena ignores TRAINING GROUND's dummy choice
## (Game.practice) online, so that choice stays for later. A session a TEAM INVITE started
## (Cloud.session_team) is a team match (session_team_match), any other one the 1 vs 1.
## An all-human match (a GROUP's, Cloud.session_multi) loads the same way, its Game.team_match from
## Cloud.session_roster (TeamArena.link_roster); a member's START may be disabled meanwhile (only the
## leader starts), so only a match this lobby is already loading turns it down.
func _on_net_session(_host: bool) -> void:
	var cloud := Game.cloud_service()
	var busy := _match_loading or (lobby.start_btn.disabled and not cloud.session_multi)
	if busy or (not cloud.session_team.is_empty() and not Game.TEAMS_ONLINE):
		cloud.end_session("left")       # a match is loading already (or online teams are off): tell the other phone
		return
	Game.team_match = session_team_match(cloud)
	if cloud.session_multi and Game.team_match.is_empty():
		cloud.end_session("left")       # (a roster this phone cannot play: not in it, a team empty)
		return
	_match_loading = true
	Game.online = true
	Game.session = cloud
	Game.room_rules = cloud.session_rules.duplicate()
	Server.match_starting(cloud)        # (a PAID CUSTOM room's own match: its challenge is bound to it, before the room closes: G1)
	cloud.room_keep()                   # (a room's match: the same room again after it, on_lobby_ready)
	cloud.close_room()
	cloud.leave_join()
	lobby.close_layers()                # (a window open meanwhile closes: the match loads)
	lobby.start_btn.disabled = true
	UI.set_caption(lobby.start_btn, "LOADING")
	Loading.start_match(lobby)


## The team match of the session that just started, as Game.team_match ({} for a 1 vs 1): both
## phones build the same roster from the same inputs (the host / guest from this profile and
## Cloud.opponent, the seed from the two ids; TeamArena.link_match).
static func session_team_match(cloud: Cloud) -> Dictionary:
	var st: Dictionary = cloud.session_team
	if st.is_empty() or not Game.TEAMS_ONLINE:
		return {}
	if cloud.session_multi:
		return TeamArena.link_roster(4 if int(st.get("size", 2)) == 4 else 2, cloud.session_roster, cloud.my_id, cloud.session_host_id,
			cloud.session_host_id.hash())
	var me := {"id": cloud.my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle)}
	var other := {"id": String(cloud.opponent.get("id", "")), "name": String(cloud.opponent.get("name", "PLAYER")),
		"bundle": String(cloud.opponent.get("bundle", "default"))}
	var host := me if cloud.is_host else other
	var guest := other if cloud.is_host else me
	var size := 4 if int(st.get("size", 2)) == 4 else 2
	return TeamArena.link_match(size, bool(st.get("coop", true)), host, guest, cloud.is_host,
		(String(host.id) + String(guest.id)).hash())


## The session ended while the lobby is up, that is while its match loads: Game.online stays set
## then, so the arena finds the session gone and comes back here with the reason (it would
## otherwise start a match against the bot under the LONE WOLF loading card).
func _on_net_ended(reason: String) -> void:
	_net_note = "THE OTHER PLAYER LEFT" if reason == "left" else "CONNECTION LOST"
	_net_sig = "-"
	var m: Variant = lobby.dialogs.modal
	if m is Node and is_instance_valid(m) and (m as Node).name == "RejoinModal" and not _match_loading:
		lobby.dialogs.close_modal()
		var n := Game.cloud_service().rejoin_notice
		if n.size() == 2:                # (what ended the rejoin and what it counted; none after LEAVE MATCH)
			lobby.dialogs.notice.call_deferred(String(n[0]), String(n[1]))
	if not (Game.online and lobby.start_btn.disabled):
		Game.online = false


func _connect_net(cloud: Cloud) -> void:
	cloud.room_changed.connect(_on_room_changed)
	cloud.rooms_changed.connect(_on_rooms_changed)
	cloud.friends_changed.connect(_on_friends_changed)
	cloud.directory_changed.connect(_on_directory_changed)
	cloud.invited.connect(_on_net_invited)
	cloud.invite_cancelled.connect(_on_net_invite_cancelled)
	cloud.invite_failed.connect(_on_net_invite_failed)
	cloud.invite_answered.connect(_on_net_answered)
	cloud.session_started.connect(_on_net_session)
	cloud.session_ended.connect(_on_net_ended)
	cloud.friend_chat_changed.connect(_on_friend_message)
	cloud.group_changed.connect(lobby.on_group_changed)
	cloud.group_changed.connect(_on_room_group_changed)
	cloud.group_invited.connect(_on_group_invited)
	lobby.on_group_changed.call_deferred()      # a group from before this lobby (back from a match)


## Drops this object's connections (the handlers above) from the service, which outlives the lobby.
func _disconnect_net(cloud: Cloud) -> void:
	for sig in ["invited", "invite_cancelled", "invite_failed", "invite_answered", "session_started", "session_ended", "room_changed", "rooms_changed",
			"friends_changed", "directory_changed", "friend_chat_changed", "group_changed", "group_invited"]:
		for c: Dictionary in cloud.get_signal_connection_list(sig):
			var o := (c.callable as Callable).get_object()
			if o == self or o == lobby:
				cloud.disconnect(sig, c.callable)


## The tab PLAY WITHOUT INTERNET changed what it shows (LobbyLan): built again while it is open.
func redraw_local() -> void:
	if _net_kind == "local" and lobby.dialogs.modal and is_instance_valid(lobby.dialogs.modal) and _net_list and is_instance_valid(_net_list):
		open("local")
