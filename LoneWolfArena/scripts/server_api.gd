class_name ServerApi
extends Node
## The game's own server (design/SERVER.txt), the autoload "Server": guest accounts by the phone's
## own key (Cloud's identity: the account's id is Cloud.my_id, every request is signed with
## Cloud.sign_text), the COINS and the PAID CUSTOM challenges. Matches stay phone to phone; the
## server only keeps what must not live on a phone (the coin balance, the entry fees it holds, the
## prize). Off the server (down, over its limit, no internet) the game plays as before: the coins
## read "--" (coins == -1), a paid room says SERVER NOT REACHABLE, free rooms never ask it anything.
## ONE QUEUE (request): one call at a time, HTTP_TIMEOUT_S each, JSON in and out. Every call but GET
## /v1/status carries X-WA-Id, X-WA-Ts and X-WA-Sig, the RSA signature of signed_text: "WA1", the
## method, the path with its query exactly as sent, the time and the SHA-256 (hex) of the body's
## bytes, one per line. The time is next_ts: the clock in ms, always above the last one sent. An
## unknown id (401 "hello"): hello, then the call once more; a time that is not newer (409 "ts" with
## the server's "last"): max(now, last + 1) and the call once more. An account whose coins a RESTORE
## COINS moved to another phone (403 "closed") is never called again (`closed`; DELETE MY DATA's new
## key starts a new one). One the admin panel BLOCKed (403 "blocked") is `closed` too, and
## `account_blocked`: nothing is called but one hello every BLOCKED_RETRY_S while the lobby is on
## screen (UNBLOCK opens it again: that hello's answer lets the phone back in). A first hello the server refuses because it holds all the accounts it
## takes (403 "server_full": a private test) marks `full` (full_changed): nothing signed is sent for
## the rest of the run (no retries), the lobby says SERVER_FULL_TEXT; PRACTICE and PLAY WITHOUT
## INTERNET go on as ever. An account made before is never refused.
## WHEN IT TALKS: hello once per app run when the lobby is up and Cloud has its key (the account is
## made then; its one-time recovery code is kept in RECOVERY_PATH until the player taps I SAVED IT on
## the COINS page, and never sent anywhere), then GET /v1/lobby every POLL_S while the lobby (or a
## page over it) is on screen and the app has the focus (should_poll): the coins, the challenge the
## account is in, the invites (other hosts' INVITE ALL ONLINE). In a match only the paid challenge's
## /beat (BEAT_S) and, at its end, /result; nothing in the background but that /result, which is sent
## again until the server has it (result_out: RESULT_RESEND_S, then each return to the foreground).
## THE PAID CHALLENGE (`paid`) this phone hosts or joined, from /t/create or /t/join until its match
## starts: a room that closes, or a join that ends, before START is told to the server
## (follow_paid: /cancel by the host, /leave by a player), and so is the lobby's QUIT (leave_then)
## and a window closed. The lobby marks the match's start (match_starting); the results screen
## reports its end (report_result) and shows the outcome line (outcome_line).
## THE PAID GUARD (G1): a paid challenge's /beat, its /result and its prize banner belong to the
## match of its own room alone. The lobby binds that match as it starts (match_starting ->
## bind_match: room_match_of), also when the host's START already went to the server and its room's
## start was refused (START again: the server answers the same roster again and takes nothing
## twice). paid_match_now() says whether the match on now is that bound one, played over the
## internet relay (never a PLAY WITHOUT INTERNET or bot match): _beat, report_result, the results'
## _build_paid and the prize banner ask it. While this phone is in a paid room before its START, or
## its START went and its result is due, no match against bots and no PLAY WITHOUT INTERNET match
## starts (local_match_why says why). A START that went and whose match never started here is
## forgotten once this phone is out of its room (_forget_unplayed): nobody can play it then, and the
## server gives every entry fee back by itself when no roster player entered its match.
## THE TWO WALLETS (the brief's contract A and F): `coins` is the whole balance on the server,
## `win_coins` the part won as paid match prizes (the WINNING wallet, which the game calls DIAMONDS:
## the only part WITHDRAW takes), `deposit_coins` the rest (the DEPOSIT wallet, which the game calls
## COINS: bought coins and bonuses, for entry fees). An entry fee takes deposit coins first, then
## winning ones; a refund gives each part back to its wallet; a prize goes to WINNING. Every answer
## that carries them is taken (_take_coins). The account's own answers (/v1/me, /v1/lobby) with no
## win_coins (a server from before the two wallets) mean winning 0; any other answer with only the
## balance keeps the winning part (never above the balance: an entry fee takes deposit first) and
## brings the lobby's poll soon, which says both. Until one of those came this run the wallets read
## "--" (wallets_known), never a wrong number.
## RUNTIME SETTINGS (`cfg`, config_changed): what the owner changes on the server with no game
## update, from GET /v1/status's "cfg", cleaned (clean_cfg: a wrong type, a number out of range or a
## list too long never reaches a page; anything missing is the built-in default): the entry fees
## (fees), the coin packs (packs), the amounts WITHDRAW offers (withdraw_amounts), the parts switched
## on (feature: "buy", "paid", "withdraw", "gift"; and direct_strangers: a free match's direct path
## with players who are not friends), the lobby's one-line notice, the maintenance
## text (the paid parts closed: closed_why), the lowest version code that may play online
## (update_needed, against VERSION_CODE, with update_url), the server's account limit (full_text),
## the welcome bonus, the gift amounts and the gifts' daily cap. Asked when the lobby first shows,
## again every CFG_REFRESH_S while it shows (CFG_MAINT_S during a maintenance), when the lobby shows
## again after that long, and soon after a call answered 503 "maintenance" or 403 "off" (taken at
## once: the page that asked says NOT AVAILABLE RIGHT NOW with the reason), or 400 "bad" for an entry
## fee, a pack or a withdraw amount (one the owner may have taken away). Kept in memory only: a new
## run starts from the built-in defaults (FEES, PACKS, WITHDRAW_AMOUNTS, ...) until the server answers.
## THE WELCOME BONUS: a new account's first hello gives it cfg.signup_bonus DEPOSIT coins with a
## ledger row of kind "bonus". After a fresh hello the ledger is read (/v1/me); a bonus row this phone
## has not shown yet (BONUS_PATH: the account and the row, kept once shown) sets bonus_due
## (bonus_ready): the lobby says WELCOME BONUS +n COINS once, then bonus_shown. ONE WELCOME BONUS PER
## PLAYER (the owner's rule, 5 Dec 2026): RESTORE COINS from an old phone that had its own bonus
## gives this account's back (recover's bonus_back; a "bonus" row with d < 0 in the ledger). From
## then on it is never said: one still waiting is dropped and kept as shown (_bonus_gone). Nor is
## it said while a restore's outcome is not known (restore_pending: its /v1/recover out, or one
## that got no answer until the ledger says what the server did: _settle_restore).
## COINS RESTORED (`restored`, restored_ready): what a restore did, kept until the lobby said it (the
## RESTORE popup at once; the bare lobby when that popup was gone by the answer), also for a restore
## whose answer never came but whose "recover_in" row the ledger shows (restore_row).
## TESTS (tests/server_unit.gd): `transport` replaces HTTP: it gets {method, url, path, headers,
## body} and a Callable(code: int, text: String) to call with the answer (code 0: no answer);
## `identity` is the Cloud that signs (Game's own otherwise), `recovery_path` the recovery code's file.

signal coins_changed(coins: int)   # the whole balance or its WINNING part changed
signal invites_changed
signal open_changed            # /v1/t/open came: the room list marks its PAID rows
signal account_changed         # /v1/me came (the ledger), or the recovery code changed
signal paid_changed            # the paid challenge this phone is in came, started or went (or the server's: active_tid)
signal full_changed            # a first hello was refused: the server holds all the accounts it takes
signal coins_added(n: int)     # a kept UPI order turned out paid (check_orders): the coin burst
signal config_changed          # the runtime settings changed (cfg: GET /v1/status, a 503 / 403 "off" answer)
signal bonus_ready             # a welcome bonus not shown yet came in the ledger (bonus_due)
signal restored_ready          # a RESTORE COINS went through: COINS RESTORED to say (restored)

## The live server: an exported build talks to it, and only to it (base_url_for).
const BASE_URL := "https://wa-api.wolfarena.workers.dev"
## The server of any other run (the editor, a check, a screenshot tour) whose LW_SERVER_URL names none:
## a closed local port (nothing listens on port 9), so every call fails at once and the coins read
## "--". Local runs never contact the live server by accident (a run against it makes a live account).
const DEAD_BASE_URL := "http://127.0.0.1:9"
const HTTP_TIMEOUT_S := 8.0
const POLL_S := 20.0
const HELLO_RETRY_S := 20.0
const BLOCKED_RETRY_S := 600.0     # a blocked account (403 "blocked"): one hello this often, while the lobby shows
const BEAT_S := 30.0
const MATCH_MAX_MS := 30 * 60 * 1000          # a started challenge's deadline (no beat after it)
const OPEN_MAX_MS := 20 * 60 * 1000           # an open challenge closes (refunded) this long after it was made
const OPEN_FRESH_MS := 10000                  # /v1/t/open again on a page shown this soon: not asked
const INVITE_TTL_MS := 10 * 60 * 1000
const RESULT_TRIES := 6                       # GET /v1/t/<tid> after /result, while it is not decided ..
const RESULT_GAP_S := 5.0                     # .. this far apart
## A /result the server did not answer (no network, a time out, a 5xx, ...) goes again this long after
## each try, about two minutes in all (result_out); then once more each time the app comes back to the
## foreground, until the server has it.
const RESULT_RESEND_S := [5.0, 15.0, 30.0, 60.0]
## The /result answers a re-send cannot change, which end its sending as a 200 does (the server's first
## vote counts, and a re-send of a vote it has is answered 200 again: server/src/challenges.js result's
## `vote IS NULL`): 400 "bad", 403 "player" (not of its roster), 404 "none" (no such challenge), 409
## "state" (not started) and "referee" (the match server's room votes), an account closed or blocked,
## and none for this phone (server_full).
const RESULT_FINAL := ["bad", "player", "none", "state", "referee", "closed", "blocked", "server_full"]
const QUIT_WAIT_S := 1.5                      # the lobby's QUIT waits this long for /cancel or /leave
## The entry fees of a paid room: the built-in default (fees() is what the server says now).
const FEES := [5, 10, 20, 30, 40, 50]
## BUY COINS' packs (POST /v1/buy {pack}): id, coins, the price in rupees: the built-in default
## (packs() is what the server sells now), the server's own default (server/src/config.js PACKS:
## tests/server_unit.gd keeps the two the same). Bought coins are the DEPOSIT wallet: they pay entry
## fees. A coin costs what a diamond pays out (DIAMOND_INR: 1 coin = 1 diamond = Rs 1, the owner's
## rule of 5 Dec 2026, the brief's contract F): a prize turns fees into diamonds one for one, so a
## cheaper coin would pay out more than it brought in (withdraw_priced). The ids are new with that
## rule: the server never sells 1.12.0 and 1.13.0's c10, c100, c500 and c1000 again (400 "bad").
const PACKS := [{"id": "p10", "coins": 10, "inr": 10}, {"id": "p50", "coins": 50, "inr": 50},
	{"id": "p100", "coins": 100, "inr": 100}, {"id": "p500", "coins": 500, "inr": 500}]
const BUY_POLL_S := 3.0                       # GET /v1/buy/<oid> this often while the PAY page is open ..
const BUY_LATE_S := 60.0                      # .. and this long after its QR expired (a late payment counts)
const ORDER_PATH := "user://server_last_order.json"
const ORDERS_MAX := 10                        # orders kept here (check_orders) ..
const ORDERS_AGE_MS := 24 * 3600 * 1000       # .. none older than a day
const ORDER_DONE := ["paid", "failed", "expired"]
const CHECK_GAP_S := 1.0                      # check_orders: one GET this far apart
## What BUY COINS says for the server's codes (else err_text). 400 "bad": a pack the server does not
## sell (any more: the settings are asked again soon, and the COINS page follows them).
const BUY_ERR_TEXT := {"slow": "TOO MANY ORDERS TODAY", "pay": "PAYMENT SERVICE BUSY, TRY AGAIN", "soon": "PAYMENT COMING SOON",
	"bad": "THIS PACK IS NOT SOLD RIGHT NOW: PICK ANOTHER ONE"}
## What CREATE PAID ROOM says when the server does not take the room's entry fee (400 "bad" from
## /v1/t/create: the owner changed the fees; the create page then shows the new ones).
const FEE_GONE_TEXT := "THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN"
const STATUS_PATH := "/v1/status"
## RUNTIME SETTINGS (cfg): asked again this often while the lobby shows (CFG_MAINT_S while the
## server says it is in maintenance, so the paid parts open again soon after it ends), this soon
## after a call that got no answer, and soon after an answer that says they changed: a 503
## "maintenance", a 403 "off", or a 400 "bad" from a call that sends a fee, a pack or an amount the
## settings offer (CFG_BAD_PATHS: the owner may have taken it away). Such a refresh comes CFG_NOW_S
## later, at most once every CFG_SOON_S.
const CFG_REFRESH_S := 300.0
const CFG_MAINT_S := 60.0
const CFG_RETRY_S := 60.0
const CFG_SOON_S := 30.0
const CFG_NOW_S := 2.0
const CFG_BAD_PATHS := ["/v1/t/create", "/v1/buy", "/v1/withdraw"]
## This build's Android version code (export_presets.cfg's version/code: tests/server_unit.gd keeps
## the two the same), which cfg.min_version_code is compared with (update_needed). A new one for
## every build that leaves the machine (tools/build_apk.sh's version rule).
const VERSION_CODE := 32
## What a setting may be (clean_cfg; at least what the server lets the owner set, server/src/
## settings.js): anything else is dropped, and a list left empty is the default.
const FEE_MAX := 100000                       # an entry fee, in coins (also a CARD's: clean_card)
const FEES_MAX := 8                           # entry fees offered (the create page's row)
const PACKS_MAX := 8                          # packs sold (the COINS page's cards)
const PACK_COINS_MAX := 1000000
const PACK_INR_MAX := 100000.0
const PACK_ID_MAX := 16
const AMOUNTS_MAX := 8                        # amounts WITHDRAW offers (and the gift amounts)
const AMOUNT_MAX := 100000
const CFG_TEXT_MAX := 160                     # the notice's and the maintenance text's length
const URL_MAX := 300
## The hosts the update link may point at (clean_url): the game's own download site only, so a
## setting changed on the server can never send players to another site for "the new version".
const UPDATE_HOSTS := ["wa-dl.wolfarena.workers.dev"]
const VERSION_MAX := 1000000
## The switches of cfg.features (each true or false; one not said is on): the parts of the server
## ("buy", "paid", "withdraw", "gift") and the game's own "direct_strangers" (a free match's direct
## path, Cloud.direct_peer_ok, also with players who are not friends; direct_strangers).
const FEATURES := ["buy", "paid", "withdraw", "gift", "direct_strangers"]
const CHAT_KEEP_H := 24                       # cfg.chat_keep_h's default (1 .. CHAT_KEEP_H_MAX)
const CHAT_KEEP_H_MAX := 720
const MAX_ACCOUNTS := 100                     # cfg.max_accounts' default (the server's limit of accounts)
const ACCOUNTS_MAX := 1000000
const SIGNUP_BONUS := 10                      # cfg.signup_bonus' default: DEPOSIT coins a new account gets once
const GIFT_AMOUNTS := [1, 5, 10]              # cfg.gift_amounts' default (a spectator's SEND COINS)
const GIFT_DAILY_MAX := 50                    # cfg.gift_daily_max's default (coins one player may send a day)
const GIFT_MAX := 100000
## A paid part of the server that is closed (maintenance, or switched off): the words every page
## says, and each part's own sentence when it is switched off (maintenance has the server's text).
const CLOSED_TEXT := "NOT AVAILABLE RIGHT NOW"
const OFF_TEXT := {"buy": "ADDING COINS IS SWITCHED OFF FOR NOW. THE COINS YOU HAVE ARE SAFE.",
	"paid": "PAID ROOMS ARE SWITCHED OFF FOR NOW. FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB.",
	"withdraw": "WITHDRAWALS ARE SWITCHED OFF FOR NOW. YOUR DIAMONDS ARE SAFE.",
	"gift": "SENDING COINS IS SWITCHED OFF FOR NOW."}
const MAINTENANCE_TEXT := "THE GAME'S SERVER IS BEING WORKED ON. TRY AGAIN IN A WHILE."
## A version too old for the server (update_needed): what the online parts say instead.
const UPDATE_TITLE := "UPDATE NEEDED"
const UPDATE_TEXT := "A NEW VERSION OF THE GAME IS OUT. UPDATE IT TO PLAY ONLINE AND USE YOUR COINS AND DIAMONDS: THEY ARE SAFE ON THE SERVER."
const UPDATE_OFFLINE := "PRACTICE AND PLAY WITHOUT INTERNET STILL WORK."
## The welcome bonus once shown (the account and its row), and how old a row may be to be shown.
const BONUS_PATH := "user://server_bonus.json"
const BONUS_SHOW_MS := 3 * 24 * 3600 * 1000
## A RESTORE COINS whose /v1/recover got no answer (code 0: no network, the time out) may have been
## done on the server all the same: the server has done it, or never will, this long after it was
## sent (the call's HTTP_TIMEOUT_S and the server's own work, with room to spare). A ledger read
## after that without its "recover_in" row says it was not done (_settle_restore).
const RESTORE_SETTLE_MS := 20000
const HELLO_PATH := "/v1/hello"
const RECOVERY_PATH := "user://server_recovery.json"
const CODE_LETTERS := "ABCDEFGHJKLMNPQRSTUVWXYZ"     # a recovery code's letters (the server's)
const NAME_MAX := 16
const VER_MAX := 24
const RULES_MAX := 300
## A challenge page's states (GET /v1/t/<tid>: t.state) and the entry states that hold a place in
## it (the server's PAID: a player who paid and was not refunded): VIEW DETAILS lists those players.
const PAGE_STATES := ["open", "started", "done", "refunded"]
const PLACE_STATES := ["paid", "in", "won", "lost"]
const MAX_PLACES := 8                         # a SQUAD room's places (2 x 4)
const POT_MAX := FEE_MAX * MAX_PLACES          # a prize pool (details_page's pot: a fee from every place at most)
## The server's error codes as the game says them; anything else, and no answer: NO_ANSWER.
const ERR_TEXT := {
	"coins": "NOT ENOUGH COINS", "busy": "YOU ARE ALREADY IN A PAID CHALLENGE", "full": "ROOM FULL",
	"unpaid": "SOME PLAYERS HAVE NOT PAID", "state": "THIS CHALLENGE IS CLOSED", "slow": "TOO MANY REQUESTS, TRY LATER",
	"accounts": "TOO MANY REQUESTS, TRY LATER", "invited": "ALREADY INVITED", "soon": "PAYMENT COMING SOON",
	"code": "CODE NOT FOUND", "self": "THIS IS YOUR OWN CODE", "closed": "COINS MOVED TO ANOTHER PHONE",
	"server_full": "SERVER IS FULL", "maintenance": CLOSED_TEXT, "off": CLOSED_TEXT, "blocked": "ACCOUNT BLOCKED",
}
## A new account refused (403 "server_full"): what the lobby, the COINS page and PAID CUSTOM say
## (full_text: with the server's own limit, cfg.max_accounts; SERVER_FULL_TEXT is it at the default).
const SERVER_FULL_FMT := "SERVER IS FULL: THIS IS A PRIVATE TEST (%d PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS."
const SERVER_FULL_TEXT := "SERVER IS FULL: THIS IS A PRIVATE TEST (100 PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS."
const NO_ANSWER := "SERVER NOT REACHABLE"
## The results screen's outcome line while the server has not decided, and after the last read.
const WAITING_LINE := "WAITING FOR THE RESULT..."
const LATER_LINE := "THE RESULT WILL SHOW ON THE COINS PAGE"
## The outcome line's words: a prize (it goes to the WINNING wallet: diamonds), an entry fee back
## (each part to the wallet it came from).
const WON_FMT := "+%d DIAMONDS WON"
const REFUND_FMT := "ENTRY FEE %d REFUNDED"
## G1 (the paid guard): why a match against bots or PLAY WITHOUT INTERNET does not start now
## (local_match_why), under PAID_MATCH_TITLE: this phone is in a paid room before its START (its
## match would start without this player), or the room's START went to the server and its match
## has not started (only the room's START plays it; when nobody plays it the server voids it and
## gives every entry fee back by itself: server/src/settle.js 'nostart').
const PAID_MATCH_TITLE := "PAID MATCH"
const PAID_ROOM_TEXT := "YOU ARE IN A PAID ROOM: LEAVE IT FIRST."
const PAID_WAIT_TEXT := "YOUR PAID MATCH HAS NOT STARTED: TAP START IN THE ROOM AGAIN, OR LEAVE THE ROOM. IF NOBODY PLAYS IT, EVERY ENTRY FEE COMES BACK BY ITSELF."
## START tapped again (room_paid_again) and the server said "state": the room's players are not the
## ones its first START sent, or the challenge is over (nobody played it in time: every fee back).
const PAID_AGAIN_TEXT := "ONLY THE PLAYERS OF THE FIRST START CAN PLAY THIS PAID MATCH, AND ITS TIME MAY BE OVER: LEAVE THE ROOM. IF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF."
## A coin change's kind (the ledger) in words.
const GameCode := preload("res://autoload/game.gd")      # (its static save helpers)
const LEDGER_WORDS := {"start": "WELCOME COINS", "daily": "DAILY COINS", "fee": "ENTRY FEE", "refund": "REFUND",
	"prize": "PRIZE", "recover_out": "MOVED TO A NEW PHONE", "recover_in": "RESTORED WITH A CODE", "admin": "CORRECTION",
	"buy": "BOUGHT COINS", "withdraw": "WITHDRAWAL", "withdraw_back": "WITHDRAWAL RETURNED", "test": "TEST COINS",
	"bonus": "WELCOME BONUS", "admin_bonus": "BONUS", "gift": "GIFT", "writeoff": "REMOVED"}

## TRANSACTIONS (GET /v1/tx): the kinds each filter chip shows ("all": every row; "withdrawals"
## also every row that carries a withdrawal, whatever its kind: tx_filter). ADDED lists a bonus row
## only when it added coins (TX_ADDED_ONLY, d > 0): a welcome bonus taken back (one per player) shows
## under ALL with the server's words, never under ADDED.
const TX_FILTERS := {"all": [], "added": ["buy", "test", "bonus", "admin_bonus"], "matches": ["fee", "prize", "refund"],
	"withdrawals": ["withdraw", "withdraw_back"]}
const TX_ADDED_ONLY := ["bonus", "admin_bonus"]
## WITHDRAW: the amounts a request may ask, in diamonds (the WINNING wallet: only these are
## withdrawn, 1 diamond = Rs 1): the built-in default (withdraw_amounts() is what the server takes now).
const WITHDRAW_AMOUNTS := [100]
## What a diamond is paid out at, in rupees (and what a coin must cost at least: withdraw_priced).
const DIAMOND_INR := 1
## What WITHDRAW says for the server's codes: "win" (the coins are there, but too few of them are
## diamonds), "coins" (too few at all), "amount" (an amount the server does not take now), "bad"
## (the UPI ID or the amount was not taken), "slow", "buy" (the server's rule: only an account that
## bought coins, for at least the answer's `need` rupees in all, can withdraw; withdraw_err says how
## much with WITHDRAW_BUY_FMT / WITHDRAW_BUY_MORE_FMT).
const WITHDRAW_ERR_TEXT := {"win": "NOT ENOUGH DIAMONDS: ONLY DIAMONDS CAN BE WITHDRAWN, NOT COINS",
	"coins": "NOT ENOUGH DIAMONDS FOR THIS AMOUNT", "amount": "THIS AMOUNT IS NOT TAKEN RIGHT NOW: PICK ONE SHOWN HERE",
	"bad": "REQUEST NOT TAKEN: CHECK THE UPI ID AND THE AMOUNT", "slow": "MAX 3 REQUESTS A DAY: TRY AGAIN TOMORROW",
	"buy": "BUY COINS FIRST, THEN WITHDRAW"}
const WITHDRAW_BUY_FMT := "BUY COINS FOR AT LEAST ₹%d FIRST, THEN WITHDRAW"        # (nothing bought yet)
const WITHDRAW_BUY_MORE_FMT := "BUY COINS FOR ₹%d MORE FIRST, THEN WITHDRAW"       # (some bought, not enough)
const UPI_ERR_TEXT := "CHECK UPI ID"            # (a UPI ID that is not one: said before anything is sent)
## A withdrawal's states (GET /v1/tx: a row's withdrawal.state) as TRANSACTIONS' chip says them.
const WD_STATES := {"requested": "REQUESTED", "paid": "PAID", "rejected": "REJECTED"}
const TX_REASON_MAX := 64                     # a short server text: a row's kind or ref, an order's ID, a UPI ID
const TX_WORDS_MAX := 160                     # a row's words (its reason): cut at a word, with "…", past this
const CUT_TRIM := " ,;:·-"                    # what a cut text does not end with before its "…"
const TX_NOTE_MAX := 160                      # a withdrawal's note (the reason of a rejection)
const IST_S := 19800                          # India's clock: UTC + 5:30 (the server's day too)
const MONTHS := ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"]

## The account's coins, the whole balance: -1 while not known (no answer yet, or the server cannot
## be reached).
var coins := -1
## The WINNING wallet: the part of `coins` won as paid match prizes (0 until the server says it; a
## server from before the two wallets never does: 0). Only these can be withdrawn.
var win_coins := 0
## The DEPOSIT wallet: the coins that were not won (bought coins: they pay entry fees first). Never
## negative; 0 while the coins are not known.
var deposit_coins: int:
	get:
		return maxi(total_coins() - win_coins, 0)
var paid_coins := 0             # an older server's apart-kept bought coins (now always 0; counted in total_coins)
## The server's test mode (GET /v1/status), and the daily coins this run's hello brought (0: none
## today, or not asked yet).
var test_mode := false
var daily := 0
## The RUNTIME SETTINGS as the pages use them (clean_cfg's Dictionary: every key always there):
## {fees, packs, withdraw_amounts, features {buy, paid, withdraw, gift, direct_strangers}, notice, maintenance,
## min_version_code, update_url, chat_keep_h, max_accounts, signup_bonus, gift_amounts,
## gift_daily_max}. The built-in defaults until GET /v1/status answers (cfg_ms: when it last did,
## ticks; -1 never this run).
var cfg := default_cfg()
var cfg_ms := -1
## A welcome bonus to show once ({} none): {d: its coins, at: its time (unix ms)} (bonus_ready).
var bonus_due := {}
var bonus_path := BONUS_PATH           # (tests: a file of their own)
## COINS RESTORED not said yet ({} none): {coins: the coins and diamonds in all now, bonus_back: this
## phone's welcome bonus that went back with it (0: none)}; take_restored hands it over once.
var restored := {}
## The challenge the server says this account is in ("" none: /v1/lobby, /v1/me; _set_active).
var active_tid := ""
## Invite CARDs not shown yet, newest first (the lobby shows one at a time: next_invite).
var invites: Array = []
## The newest coin changes (/v1/me), newest first: [{d, kind, ref, at, bal}]; ledger_ms when they
## came (ticks, -1 never).
var ledger: Array = []
var ledger_ms := -1
## TRANSACTIONS (GET /v1/tx, tx_items): the rows to show, newest first; tx_ms when they came (ticks,
## -1 never), tx_err the last answer's error ("" ok; "route" while the server has no /v1/tx yet).
var tx: Array = []
var tx_ms := -1
var tx_err := ""
## The open public challenges (/v1/t/open) and when they came (ticks, -1 never).
var open_list: Array = []
var open_ms := -1
## The paid challenge this phone is in: {} none, else {"tid", "fee", "code", "host" (the host's id),
## "role" ("host" | "player"), "size", "name", "public", "team" (this player's side in the room:
## 0 BLUE, 1 ORANGE), "started" (its START went to the server, or its match began here),
## "started_ms", "lobby" (the instance of the lobby it started from), "bound" (G1: the match of its
## own room started here and is this challenge's: bind_match), "invited" (INVITE ALL ONLINE went),
## "reported" (its results screen reported it: report_result; result_out sends its /result until the
## server has it)}.
var paid := {}
## The paid results the server has not answered yet ({} none; in memory only, like `paid`): tid ->
## {"body": the /result's {win_team, cheat}, "me": the account that voted, "tries": the tries since
## report_result or the app's last return to the foreground, "at": when the next one goes (ticks ms; -1
## none until the app comes back to the foreground), "out": one is out now (never two at once)}.
## report_result puts its vote here; a 200 or a RESULT_FINAL answer takes it out (_send_result);
## _process sends it again when its time comes.
var result_out := {}
var hello_ok := false
var closed := false             # 403 "closed": this account's coins went to another phone (no more calls)
var account_blocked := false    # 403 "blocked": the admin panel blocked it (closed too; asked again now and then)
var full := false               # 403 "server_full": no account made for this phone (nothing signed sent this run)
var fresh := false              # this run's hello made the account (its welcome coins)
## The server's clock minus this phone's (ms), from the "now" of every answer.
var server_offset := 0
var transport := Callable()
var identity: Cloud = null
var recovery_path := RECOVERY_PATH     # where hello keeps the recovery code (tests: a file of their own)
var order_path := ORDER_PATH           # the last BUY COINS order (tests: a file of their own)
var _queue: Array = []
var _busy := false
var _pumping := false
var _last_ts := 0
var _since := 0
var _seen := {}                 # invite tid -> true: an invite shows once
var _focused := true
var _was_on := false
var _poll_t := 0.0
var _hello_t := 0.0
var _hello_wait := false
var _blocked_t := 0.0           # (a blocked account: the time to its next hello)
var _beat_t := 0.0
var _win_known := false         # an answer said the WINNING part (or the whole account without one: 0)
var _cfg_t := 0.0               # the next GET /v1/status (counts down while the lobby shows)
var _cfg_wait := false
var _cfg_soon_ms := -1          # the last refresh an answer asked for (_cfg_soon: ticks)
var _cfg_shown := false         # the lobby was on screen (with the focus) last frame
var _checking := false
var _orders_checked := false
var _restoring := 0             # /v1/recover calls out (restore_pending)
var _unsure := {}               # restores with no answer: {from: the server's clock when the first was sent, ms: ticks when the latest was}
var _settle_ask := false        # /v1/me soon: the ledger says what that restore did (_process)


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS


func _notification(what: int) -> void:
	if what == NOTIFICATION_APPLICATION_FOCUS_OUT or what == NOTIFICATION_APPLICATION_PAUSED:
		_focused = false
	elif what == NOTIFICATION_APPLICATION_FOCUS_IN or what == NOTIFICATION_APPLICATION_RESUMED:
		_focused = true
		_results_again()
	elif what == NOTIFICATION_WM_CLOSE_REQUEST:
		drop_paid()                  # (best effort: the window closes)


func _process(delta: float) -> void:
	follow_paid()
	var cloud := _cloud()
	var shown := _lobby_shown()
	if shown and _focused:
		if not _cfg_shown and cfg_ms != -1 and Time.get_ticks_msec() - cfg_ms > int(CFG_REFRESH_S * 1000.0):
			_cfg_t = minf(_cfg_t, 1.0)        # (the lobby again after a long while: the settings soon)
		_cfg_t -= delta                       # (the runtime settings: unsigned, so before any key exists too)
		if _cfg_t <= 0.0:
			fetch_config()
	_cfg_shown = shown and _focused
	var on := should_poll(shown, _focused, cloud != null and cloud.has_identity() and not closed)
	if on and not _was_on:
		_poll_t = minf(_poll_t, 1.0)          # (back to the lobby or to the app: soon, not a whole wait later)
		_hello_t = minf(_hello_t, 1.0)
	_was_on = on
	if account_blocked and should_poll(_lobby_shown(), _focused, cloud != null and cloud.has_identity()):
		_blocked_t -= delta
		if _blocked_t <= 0.0 and not _hello_wait:
			_blocked_t = BLOCKED_RETRY_S
			_hello_wait = true
			var job := _hello_job()
			job.reopen = true                # (sent although the account is closed: is it unblocked?)
			_queue.append(job)
			_pump()
	if on and not hello_ok and not full:
		_hello_t -= delta
		if _hello_t <= 0.0 and not _hello_wait:
			_hello_t = HELLO_RETRY_S
			hello()
	elif on:
		_poll_t -= delta
		if _poll_t <= 0.0:
			_poll_t = POLL_S
			poll_lobby()
			_settle_ask = _settle_ask or not _unsure.is_empty()     # (a restore with no answer: with every poll until the ledger says)
	if _settle_ask and _restoring == 0:
		_settle_ask = false
		if not _unsure.is_empty():
			fetch_me()
	_beat(delta)
	_resend_results(Time.get_ticks_msec())


## Whether the lobby's poll runs: the lobby (or a page over it) on screen, the app in the foreground
## with the focus, and this phone's key made (nothing to sign with before).
static func should_poll(lobby_shown: bool, focused: bool, has_identity: bool) -> bool:
	return lobby_shown and focused and has_identity


func _lobby_shown() -> bool:
	return is_inside_tree() and get_tree().current_scene is Lobby


## The Cloud whose key signs (never made here: the lobby makes Game's).
func _cloud() -> Cloud:
	return identity if identity != null else Game.cloud


# ---------------------------------------------------------------- the queue

## The server's base URL for this run, without a trailing "/" (base_url_for; an exported build does
## not even read LW_SERVER_URL).
static func base_url() -> String:
	var exported := OS.has_feature("template")
	return base_url_for(exported, "" if exported else OS.get_environment("LW_SERVER_URL"))


## The base URL for a run, without a trailing "/": an exported build (every APK: the OS feature
## "template") BASE_URL, whatever `env` says; any other run `env` (LW_SERVER_URL: tests, a local
## server) or, when that names none, DEAD_BASE_URL. So a local run never contacts the live server by
## accident: one meant for it sets LW_SERVER_URL to it on purpose.
static func base_url_for(exported: bool, env: String) -> String:
	return (BASE_URL if exported else (env if env != "" else DEAD_BASE_URL)).trim_suffix("/")


## The path part of the base URL ("" for a bare host): it starts every signed path.
static func base_path() -> String:
	var rest := base_url().get_slice("://", 1)
	var at := rest.find("/")
	return rest.substr(at) if at >= 0 else ""


## The text a request's signature covers (LF line ends, no LF at the end).
static func signed_text(method: String, path: String, ts: int, body: String) -> String:
	return "WA1\n%s\n%s\n%d\n%s" % [method, path, ts, body.sha256_text()]


## A request's time: the clock in ms, and always above the last one sent.
static func next_ts(now_ms: int, last: int) -> int:
	return maxi(now_ms, last + 1)


## What the game says for an error code of the server ("" for none).
static func err_text(err: String) -> String:
	if err == "":
		return ""
	return String(ERR_TEXT.get(err, NO_ANSWER))


## The signed headers of a request (X-WA-Id, X-WA-Ts, X-WA-Sig; a POST's Content-Type), its time
## taken now (next_ts).
func headers_for(cloud: Cloud, method: String, path: String, body: String) -> PackedStringArray:
	var ts := next_ts(Cloud.unix_ms(), _last_ts)
	_last_ts = ts
	return signed_headers(cloud, method, path, body, ts)


## The signed headers of a request for the time `ts` (a call signed now to be sent later:
## DeviceRestore's forget).
static func signed_headers(cloud: Cloud, method: String, path: String, body: String, ts: int) -> PackedStringArray:
	var h := PackedStringArray(["X-WA-Id: " + cloud.my_id, "X-WA-Ts: %d" % ts,
		"X-WA-Sig: " + cloud.sign_text(signed_text(method, base_path() + path, ts, body))])
	if method == "POST":
		h.append("Content-Type: application/json")
	return h


## The time of the newest call signed here (ms): one signed later for a time above it is newer
## than any of them, for the server.
func last_ts() -> int:
	return _last_ts


## Queues a call: method "GET" | "POST", path from /v1 on with its query, body a Dictionary (a POST;
## null for a GET); done(ok: bool, data: Dictionary, err: String) once the answer is in (err: the
## server's code, "net" for no answer: err_text says it). front: ahead of the calls waiting (a
## challenge called off). One call at a time. Signed, but for the status and the restore look-up
## (a phone with no key yet asks it: DeviceRestore).
func request(method: String, path: String, body: Variant, done := Callable(), front := false) -> void:
	var job := {"method": method, "path": path, "body": body, "done": done,
		"auth": path != STATUS_PATH and path != DeviceRestore.FIND_PATH}
	if closed and bool(job.auth):
		_answer(job, false, {}, shut_err())   # (the account is closed: nothing is sent)
		return
	if full and bool(job.auth) and path != HELLO_PATH:
		_answer(job, false, {}, "server_full")     # (no account for this phone: nothing is sent)
		return
	if front:
		_queue.push_front(job)
	else:
		_queue.append(job)
	_pump()


## Queues a POST with an empty body signed beforehand (signed_headers): DeviceRestore's forget,
## whose key is deleted right after, or long before a later run sends it again. It goes ahead of the
## calls waiting, as it was signed: never signed again (no hello first, no newer time) and its answer
## changes nothing here (a "closed" is the deleted account's, not this phone's). done as request's.
func request_signed(path: String, headers: PackedStringArray, done: Callable) -> void:
	_queue.push_front({"method": "POST", "path": path, "body": {}, "done": done, "auth": true, "pre": headers})
	_pump()


## Takes the calls on these paths that wait in the queue out of it (answered "net": never sent).
## DELETE MY DATA: no restore save or look-up of the account being deleted may follow its forget,
## which goes ahead of the calls waiting (a call already out is answered before it).
func drop_queued(paths: Array) -> void:
	var kept: Array = []
	var dropped: Array = []
	for job: Dictionary in _queue:
		if String(job.path) in paths and not job.has("pre"):
			dropped.append(job)
		else:
			kept.append(job)
	_queue = kept
	for job: Dictionary in dropped:
		_answer(job, false, {}, "net")


func _pump() -> void:
	if _pumping:
		return
	_pumping = true
	while not _busy and not _queue.is_empty():
		_send(_queue.pop_front() as Dictionary)
	_pumping = false


func _send(job: Dictionary) -> void:
	if job.has("pre"):
		_send_signed(job)
		return
	var body_text := "" if job.body == null else JSON.stringify(job.body)
	var headers := PackedStringArray()
	if bool(job.auth):
		if closed and not bool(job.get("reopen", false)):
			_answer(job, false, {}, shut_err())
			return
		var cloud := _cloud()
		if cloud == null or not cloud.has_identity():
			_answer(job, false, {}, "net")       # (no key yet: nothing to sign with)
			return
		headers = headers_for(cloud, String(job.method), String(job.path), body_text)
	elif String(job.method) == "POST":
		headers.append("Content-Type: application/json")
	_busy = true
	var req := {"method": String(job.method), "url": base_url() + String(job.path), "path": base_path() + String(job.path),
		"headers": headers, "body": body_text}
	if transport.is_valid():
		transport.call(req, _on_reply.bind(job))
	else:
		_http(req, _on_reply.bind(job))


func _send_signed(job: Dictionary) -> void:
	_busy = true
	var req := {"method": "POST", "url": base_url() + String(job.path), "path": base_path() + String(job.path),
		"headers": job.pre as PackedStringArray, "body": JSON.stringify(job.body)}
	var answered := func(code: int, text: String) -> void:
		_busy = false
		var json := JSON.new()
		var data: Dictionary = json.data if text != "" and json.parse(text) == OK and json.data is Dictionary else {}
		var ok: bool = code == 200 and data.get("ok") == true
		var err := String(data.err) if data.get("err") is String else ""
		_answer(job, ok, data, "" if ok else (err if err != "" else "net"))
		_pump()
	if transport.is_valid():
		transport.call(req, answered)
	else:
		_http(req, answered)


## The real transport: an HTTPRequest per call (HTTP_TIMEOUT_S), done(code, text) once; code 0
## when nothing answered (no network, the name not found, the time out).
func _http(req: Dictionary, done: Callable) -> void:
	var h := HTTPRequest.new()
	h.timeout = HTTP_TIMEOUT_S
	add_child(h)
	h.request_completed.connect(func(result: int, code: int, _headers: PackedStringArray, data: PackedByteArray) -> void:
		h.queue_free()
		done.call(code if result == HTTPRequest.RESULT_SUCCESS else 0, data.get_string_from_utf8()), CONNECT_ONE_SHOT)
	var method := HTTPClient.METHOD_POST if String(req.method) == "POST" else HTTPClient.METHOD_GET
	if h.request(String(req.url), req.headers as PackedStringArray, method, String(req.body)) != OK:
		h.queue_free()
		done.call_deferred(0, "")


func _on_reply(code: int, text: String, job: Dictionary) -> void:
	_busy = false
	var data := {}
	var parsed: Variant = JSON.parse_string(text) if text != "" else null
	if parsed is Dictionary:
		data = parsed as Dictionary
	if data.get("now") is float or data.get("now") is int:
		server_offset = int(data.now) - Cloud.unix_ms()
	var err := String(data.err) if data.get("err") is String else ""
	var ok: bool = code == 200 and data.get("ok") == true
	if not ok and code == 401 and err == "hello" and not full and not bool(job.get("hello_again", false)) and String(job.path) != HELLO_PATH:
		job.hello_again = true               # an unknown id: hello first, then this call once more
		_queue.push_front(job)
		_queue.push_front(_hello_job())
	elif not ok and code == 409 and err == "ts" and not bool(job.get("ts_again", false)):
		job.ts_again = true                  # a time not newer: max(now, last + 1), once more (next_ts)
		_last_ts = maxi(_last_ts, int(data.get("last", 0)) if data.get("last") is float or data.get("last") is int else 0)
		_queue.push_front(job)
	else:
		if not ok and code == 403 and (err == "closed" or err == "blocked"):
			_close(err == "blocked")
		elif not ok and code == 503 and err == "maintenance":
			_closed_now(true, clean_text(data.get("msg"), CFG_TEXT_MAX), "")
		elif not ok and code == 403 and err == "off":
			_closed_now(false, "", String(data.what) if data.get("what") is String else "")
		elif not ok and code == 400 and err == "bad" and String(job.path) in CFG_BAD_PATHS:
			_cfg_soon()                      # (a fee, pack or amount the owner may have taken away)
		_answer(job, ok, data, "" if ok else (err if err != "" else "net"))
	_pump()


## 403 "closed": the coins of this account were moved to another phone (RESTORE COINS there). Nothing
## is called any more (the COINS page says so); the calls waiting are answered "closed". by_admin:
## 403 "blocked", the admin panel's BLOCK (account_blocked: asked again every BLOCKED_RETRY_S).
func _close(by_admin := false) -> void:
	if closed:
		account_blocked = account_blocked and by_admin     # (blocked, then closed by a recovery: for good)
		return
	closed = true
	account_blocked = by_admin
	_blocked_t = BLOCKED_RETRY_S
	paid = {}
	invites = []
	var waiting := _queue
	_queue = []
	for job: Dictionary in waiting:
		_answer(job, false, {}, shut_err())
	_set_coins(-1)
	paid_changed.emit()
	invites_changed.emit()
	account_changed.emit()


## The error a closed account's calls get: "blocked" (the admin panel's BLOCK) or "closed".
func shut_err() -> String:
	return "blocked" if account_blocked else "closed"


func _answer(job: Dictionary, ok: bool, data: Dictionary, err: String) -> void:
	var done: Callable = job.done
	if done.is_valid():
		done.call(ok, data, err)


# ---------------------------------------------------------------- the account

## hello's body: the public key exactly as Cloud keeps it (the PEM text whose SHA-256 makes the id:
## the server checks both), the name (1 to NAME_MAX printable characters) and the version name.
static func hello_body(cloud: Cloud) -> Dictionary:
	var who := Game.clean_name(String(Game.profile.get("name", ""))).left(NAME_MAX)
	return {"pk": cloud.public_key_pem() if cloud else "", "name": who if who != "" else "PLAYER",
		"ver": String(ProjectSettings.get_setting("application/config/version", "")).left(VER_MAX)}


func _hello_job() -> Dictionary:
	var cloud := _cloud()
	var id := cloud.my_id if cloud else ""
	return {"method": "POST", "path": HELLO_PATH, "body": hello_body(cloud), "auth": true, "done": _on_hello.bind(id)}


## POST /v1/hello: the account (made on its first one: its welcome coins and its recovery code, kept
## until I SAVED IT), the name and version, the coins.
func hello() -> void:
	var cloud := _cloud()
	if _hello_wait or closed or full or cloud == null or not cloud.has_identity():
		return
	_hello_wait = true
	_queue.append(_hello_job())
	_pump()


func _on_hello(ok: bool, data: Dictionary, err: String, id: String) -> void:
	_hello_wait = false
	if not ok:
		if err == "server_full" and not full:
			full = true                  # (no retry this run: the next start asks once more)
			_set_coins(-1)
			full_changed.emit()
		return
	if closed:
		closed = false                   # (a blocked account's hello answered: UNBLOCK opened it again)
		account_blocked = false
	hello_ok = true
	fresh = bool(data.get("fresh", false))
	if not _orders_checked:
		_orders_checked = true           # (the app's start: a payment left unfinished is looked at once)
		check_orders.call_deferred()
	daily = maxi(int(data.get("daily", 0)), 0)
	_take_coins(data)
	var code := String(data.get("recovery", "")) if data.get("recovery") is String else ""
	if code != "" and id != "":
		keep_recovery(code, id, recovery_path)
		account_changed.emit()
	_poll_t = minf(_poll_t, 1.0)             # (the invites: soon)
	if fresh:
		fetch_me()                           # (a new account: its ledger, with the welcome bonus)


## GET /v1/lobby: the coins, the challenge this account is in and the invites since the last poll.
## No answer: the coins read "--" until the server answers again.
func poll_lobby() -> void:
	request("GET", "/v1/lobby?since=%d" % _since, null, func(ok: bool, data: Dictionary, _err: String) -> void:
		if not ok:
			_set_coins(-1)
			return
		_since = maxi(_since, int(data.get("now", 0)))
		_take_coins(data, "coins", true)
		_set_active(data.get("active"))
		take_invites(data.get("invites", [])))


## GET /v1/me: the coins and the newest coin changes (the COINS page); what a restore with no answer
## did (_settle_restore), then the welcome bonus (_check_bonus).
func fetch_me(done := Callable()) -> void:
	var asked := Time.get_ticks_msec()
	request("GET", "/v1/me", null, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_take_coins(data, "coins", true)
			_set_active(data.get("active"))
			ledger = clean_ledger(data.get("ledger", []))
			ledger_ms = Time.get_ticks_msec()
			_settle_restore(asked)
			_check_bonus()
			account_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## The challenge the server says this account is in (an answer's "active": "" none): paid_changed
## when it changed (the COINS page greys RESTORE COINS meanwhile: in_paid_room).
func _set_active(v: Variant) -> void:
	var tid := String(v) if v is String else ""
	if tid != active_tid:
		active_tid = tid
		paid_changed.emit()


## Whether this account is in a paid room: one this phone made or joined (paid: until its match is
## over), or the one the server last said it is in (active_tid: also a room joined before the app
## was started again). RESTORE COINS waits for its end: the server refuses it meanwhile (409 "busy"
## {mine: true}), as the fee held there is out of reach of the welcome bonus' take-back.
func in_paid_room() -> bool:
	return active_tid != "" or not paid.is_empty()


## POST /v1/recover: the coins of the account `code` belongs to move onto this one (RESTORE COINS),
## both wallets: its answer says the balance, /v1/me then both. When the server gave this account's
## own welcome bonus back (bonus_back: one welcome bonus per player), a WELCOME BONUS still waiting
## is never shown (_bonus_gone). The answer is kept for COINS RESTORED (restored, restored_ready),
## whoever asked: the popup that sent it may be gone by then. While it is out no WELCOME BONUS shows
## (restore_pending); no answer at all (err "net": the server may have done it all the same) keeps
## that until the ledger says what happened (_unsure, _settle_restore: /v1/me at once, then with
## every poll). Any other refusal is the server's word that nothing moved.
func recover(code: String, done := Callable()) -> void:
	_restoring += 1
	var from := Cloud.unix_ms() + server_offset      # (the server's clock: a "recover_in" row of this call is at or after it)
	var asked := Time.get_ticks_msec()
	request("POST", "/v1/recover", {"code": code}, func(ok: bool, data: Dictionary, err: String) -> void:
		_restoring = maxi(_restoring - 1, 0)
		if ok:
			_unsure = {}                       # (this answer says what this phone has now)
			_take_coins(data)
			var back := bonus_back_of(data)
			if back > 0:
				_bonus_gone()
			ledger_ms = -1                     # (the ledger is read again)
			account_changed.emit()
			fetch_me()
			_set_restored(back)
		else:
			if err == "net":                   # (since the first such restore; the server has until RESTORE_SETTLE_MS after the latest)
				_unsure = {"from": int(_unsure.get("from", from)), "ms": asked}
			_settle_ask = true                 # (the ledger soon, when a restore's outcome is not known: _process)
		if done.is_valid():
			done.call(ok, data, err))


## Whether a RESTORE COINS is out, or one got no answer and the ledger has not said yet what the
## server did: the lobby shows no WELCOME BONUS meanwhile (that restore may give it back).
func restore_pending() -> bool:
	return _restoring > 0 or not _unsure.is_empty()


## COINS RESTORED's numbers, once ({} when there is nothing, or nothing more, to say): the RESTORE
## popup takes them when it is still open, else the bare lobby (LobbyCoins.show_restored).
func take_restored() -> Dictionary:
	var r := restored
	restored = {}
	return r


func _set_restored(bonus_back: int) -> void:
	restored = {"coins": maxi(total_coins(), 0), "bonus_back": maxi(bonus_back, 0)}
	restored_ready.emit()


## The newest restore of a ledger (newest first) at or after `from` (the server's ms): its
## "recover_in" row, with the welcome bonus that went back with it (the "bonus" row of d < 0 that
## the same server batch wrote: the same old account, the same time): {at, ref, bonus_back}; {} for
## none.
static func restore_row(rows: Array, from: int) -> Dictionary:
	for r: Variant in rows:
		if not r is Dictionary:
			continue
		var e := r as Dictionary
		if String(e.get("kind", "")) != "recover_in" or int(e.get("at", 0)) < from:
			continue
		var back := 0
		for b: Variant in rows:
			if b is Dictionary and String((b as Dictionary).get("kind", "")) == "bonus" and int((b as Dictionary).get("d", 0)) < 0 \
					and String((b as Dictionary).get("ref", "")) == String(e.get("ref", "")) and int((b as Dictionary).get("at", 0)) == int(e.get("at", 0)):
				back = -int((b as Dictionary).get("d", 0))
		return {"at": int(e.get("at", 0)), "ref": String(e.get("ref", "")), "bonus_back": back}
	return {}


## A ledger came (fetch_me, `asked`: the ticks it was asked at) while a restore's outcome is not
## known (_unsure: its answer never came): its "recover_in" row says the server did it (the bonus it
## gave back dropped first, as recover's answer does: _bonus_gone; then COINS RESTORED:
## _set_restored); none in a ledger asked RESTORE_SETTLE_MS after it was sent says it was never
## done. A ledger asked sooner says nothing yet: the next one will.
func _settle_restore(asked: int) -> void:
	if _unsure.is_empty():
		return
	var row := restore_row(ledger, int(_unsure.from))
	if not row.is_empty():
		_unsure = {}
		if int(row.bonus_back) > 0:
			_bonus_gone()
		_set_restored(int(row.bonus_back))
	elif asked - int(_unsure.ms) >= RESTORE_SETTLE_MS:
		_unsure = {}


## The coins of this account's own welcome bonus that a recovery gave back (recover's answer:
## "bonus_back"); 0 for none, and for an answer without it (a server from before the rule).
static func bonus_back_of(data: Dictionary) -> int:
	return clean_int(data.get("bonus_back"), 0, AMOUNT_MAX, 0)


## A recovery code as the server writes it ("ABCD-EFGH-JKLM": 12 of CODE_LETTERS, no I or O), from
## what the player typed (any case, spaces and dashes anywhere); "" when it is not one.
static func clean_code(typed: String) -> String:
	var only := ""
	for ch in typed.to_upper():
		if ch in CODE_LETTERS:
			only += ch
		elif ch != " " and ch != "-":
			return ""
	if only.length() != 12:
		return ""
	return "%s-%s-%s" % [only.substr(0, 4), only.substr(4, 4), only.substr(8, 4)]


## The whole balance (-1: not known) and, when `win` is given (0 or more), its WINNING part; the
## WINNING part is never above the balance (0 while the balance is not known). coins_changed when
## either changed.
func _set_coins(n: int, win := -1) -> void:
	n = maxi(n, -1)
	var w := clampi(win_coins if win < 0 else win, 0, maxi(n, 0))
	if n < 0:
		_win_known = false                    # (off the server: both wallets read "--" until it answers again)
	if n == coins and w == win_coins:
		return
	coins = n
	win_coins = w
	coins_changed.emit(n)


## Whether a JSON value is a number.
static func is_num(v: Variant) -> bool:
	return v is float or v is int


## The coins of an answer: the whole balance (`key`: "coins"; /v1/buy/<oid>'s "balance") and its
## WINNING part ("win_coins"), an older server's "paid_coins" too. whole: the account's own answer
## (/v1/me, /v1/lobby), where no win_coins means a server from before the two wallets: winning 0.
## Any other answer without it (a paid challenge's carries the balance only) keeps the WINNING part
## as the contract moves it: coins that went (an entry fee) took the deposit first, so the WINNING
## part only drops to the balance; coins that came are diamonds for a prize (`prize`) and else
## deposit coins (a refund: mostly so; the lobby's poll then comes soon and says both exactly).
## An answer without the balance changes nothing.
func _take_coins(data: Dictionary, key := "coins", whole := false, prize := false) -> void:
	_take_paid(data)
	if not is_num(data.get(key)):
		return
	var n := maxi(int(data[key]), 0)
	if is_num(data.get("win_coins")):
		_set_coins(n, maxi(int(data.win_coins), 0))
		_set_win_known()
	elif whole:
		_set_coins(n, 0)
		_set_win_known()
	else:
		if n != coins:
			_poll_t = minf(_poll_t, 1.0)
		_set_coins(n, win_coins + n - coins if prize and coins >= 0 and n > coins else -1)


func _set_win_known() -> void:
	if not _win_known:
		_win_known = true
		coins_changed.emit(coins)             # (the wallets' "--" turn into their counts)


## BOUGHT COINS from an answer that carries "paid_coins" (the coin pill follows: coins_changed).
func _take_paid(data: Dictionary) -> void:
	if not is_num(data.get("paid_coins")):
		return
	var n := maxi(int(data.paid_coins), 0)
	if n != paid_coins:
		paid_coins = n
		coins_changed.emit(coins)


## Every coin the player owns: the coins and the bought ones (the coin pill, the COINS page's
## total); -1 while not known.
func total_coins() -> int:
	return -1 if coins < 0 else coins + paid_coins


## Whether both wallets can be shown: the coins are known and the server said their WINNING part.
func wallets_known() -> bool:
	return coins >= 0 and _win_known


## A wallet's count as the pages write it (win_coins, deposit_coins): "--" until both are known.
func wallet_text(n: int) -> String:
	return coins_text(n if wallets_known() else -1)


## The coin pill's text: the count, "--" while it is not known.
static func coins_text(n: int) -> String:
	return "--" if n < 0 else str(n)


## The ledger as the server sent it, kept to well-formed rows: [{d, kind, ref, at, bal}].
static func clean_ledger(rows: Variant) -> Array:
	var out: Array = []
	if not rows is Array:
		return out
	for r: Variant in rows:
		if r is Dictionary and (r as Dictionary).has("d") and (r as Dictionary).has("kind"):
			var e := r as Dictionary
			out.append({"d": int(e.get("d", 0)), "kind": String(e.get("kind", "")), "ref": String(e.get("ref", "")),
				"at": int(e.get("at", 0)), "bal": int(e.get("bal", 0))})
	return out


## A coin change in words (its kind).
static func ledger_word(kind: String) -> String:
	return String(LEDGER_WORDS.get(kind, kind.to_upper()))


# ---------------------------------------------------------------- the welcome bonus

## The newest welcome bonus of a ledger (clean_ledger's rows, newest first): {d, at}; {} for none,
## and {} once it went back (bonus_went_back).
static func bonus_row(rows: Array) -> Dictionary:
	if bonus_went_back(rows):
		return {}
	for r: Variant in rows:
		if r is Dictionary and String((r as Dictionary).get("kind", "")) == "bonus" and int((r as Dictionary).get("d", 0)) > 0:
			return {"d": int(r.d), "at": int((r as Dictionary).get("at", 0))}
	return {}


## Whether a ledger (newest first) says the account's welcome bonus went back: ONE WELCOME BONUS PER
## PLAYER, RESTORE COINS from an old phone that had its own takes this one back with a "bonus" row of
## d < 0 ("Welcome bonus taken back (one per player)"). The newest "bonus" row says so (an admin
## DELETE leaves the old account's rows under the same id: an older take-back is not a newer
## account's), and so do "bonus" rows that add up to 0 or less.
static func bonus_went_back(rows: Array) -> bool:
	var newest := 0
	var sum := 0
	for r: Variant in rows:
		if r is Dictionary and String((r as Dictionary).get("kind", "")) == "bonus":
			var d := int((r as Dictionary).get("d", 0))
			if newest == 0:
				newest = d
			sum += d
	return newest < 0 or (newest != 0 and sum <= 0)


## Whether the bonus row at `at` of the account `id` was shown on this phone (kept in `path`).
static func bonus_seen(id: String, at: int, path := BONUS_PATH) -> bool:
	var d := GameCode.read_json(path)
	return String(d.get("id", "")) == id and int(d.get("at", -1)) == at


## The ledger came: a welcome bonus row of this account that this phone has not shown yet, and not
## older than BONUS_SHOW_MS (an account of before this version, or this phone installed again
## later, says nothing), is due (bonus_ready) until the lobby has shown it (bonus_shown). A bonus
## that went back (bonus_went_back) is never due, and one waiting is dropped (_bonus_gone).
func _check_bonus() -> void:
	if bonus_went_back(ledger):
		_bonus_gone()
		return
	var cloud := _cloud()
	var id := cloud.my_id if cloud else ""
	var row := bonus_row(ledger)
	if id == "" or row.is_empty() or bonus_seen(id, int(row.at), bonus_path):
		return
	if Cloud.unix_ms() + server_offset - int(row.at) > BONUS_SHOW_MS:
		return
	if not bonus_due.is_empty() and int(bonus_due.at) == int(row.at):
		return
	bonus_due = row
	bonus_ready.emit()


## The lobby showed the welcome bonus: kept, never shown again for this account.
func bonus_shown() -> void:
	if bonus_due.is_empty():
		return
	var cloud := _cloud()
	if cloud and cloud.my_id != "":
		GameCode.write_json(bonus_path, {"id": cloud.my_id, "at": int(bonus_due.at)})
	bonus_due = {}


## This account's welcome bonus went back (RESTORE COINS: one welcome bonus per player): the WELCOME
## BONUS waiting (bonus_due) is never shown, and the bonus row known (that one, else the ledger's) is
## kept as shown on this phone, as if the lobby had said it.
func _bonus_gone() -> void:
	var row := bonus_due if not bonus_due.is_empty() else bonus_row(ledger)
	bonus_due = {}
	var cloud := _cloud()
	var id := cloud.my_id if cloud else ""
	if not row.is_empty() and id != "" and not bonus_seen(id, int(row.at), bonus_path):
		GameCode.write_json(bonus_path, {"id": id, "at": int(row.at)})


# ---------------------------------------------------------------- RUNTIME SETTINGS

## The settings when the server has said nothing (or has no `cfg`): the game's own defaults.
static func default_cfg() -> Dictionary:
	return {"fees": FEES.duplicate(), "packs": PACKS.duplicate(true), "withdraw_amounts": WITHDRAW_AMOUNTS.duplicate(),
		"features": {"buy": true, "paid": true, "withdraw": true, "gift": true, "direct_strangers": true},
		"notice": "", "maintenance": "", "min_version_code": 0, "update_url": "", "chat_keep_h": CHAT_KEEP_H, "max_accounts": MAX_ACCOUNTS,
		"signup_bonus": SIGNUP_BONUS, "gift_amounts": GIFT_AMOUNTS.duplicate(), "gift_daily_max": GIFT_DAILY_MAX}


## GET /v1/status's `cfg` as the pages may use it: every key there, each value checked (its type,
## its range, a list's size; a list keeps its numbers once each, in rising order) and else the
## default: nothing the server sends can break a page. Anything but a Dictionary: the defaults.
static func clean_cfg(raw: Variant) -> Dictionary:
	var out := default_cfg()
	if not raw is Dictionary:
		return out
	var c := raw as Dictionary
	var n := clean_amounts(c.get("fees"), FEE_MAX, FEES_MAX)
	if not n.is_empty():
		out.fees = n
	var p := clean_packs(c.get("packs"))
	if not p.is_empty():
		out.packs = p
	n = clean_amounts(c.get("withdraw_amounts"), AMOUNT_MAX, AMOUNTS_MAX)
	if not n.is_empty():
		out.withdraw_amounts = n
	if c.get("features") is Dictionary:
		for k: String in FEATURES:
			var v: Variant = (c.features as Dictionary).get(k)
			if v is bool:
				out.features[k] = v
	out.notice = clean_text(c.get("notice"), CFG_TEXT_MAX)
	out.maintenance = clean_text(c.get("maintenance"), CFG_TEXT_MAX)
	out.min_version_code = clean_int(c.get("min_version_code"), 0, VERSION_MAX, 0)
	out.update_url = clean_url(c.get("update_url"))
	out.chat_keep_h = clean_int(c.get("chat_keep_h"), 1, CHAT_KEEP_H_MAX, CHAT_KEEP_H)
	out.max_accounts = clean_int(c.get("max_accounts"), 0, ACCOUNTS_MAX, MAX_ACCOUNTS)
	out.signup_bonus = clean_int(c.get("signup_bonus"), 0, AMOUNT_MAX, SIGNUP_BONUS)
	n = clean_amounts(c.get("gift_amounts"), GIFT_MAX, AMOUNTS_MAX)
	if not n.is_empty():
		out.gift_amounts = n
	out.gift_daily_max = clean_int(c.get("gift_daily_max"), 0, GIFT_MAX, GIFT_DAILY_MAX)
	return out


## A whole number of JSON (a float with no fraction too) from lo to hi, else `def`.
static func clean_int(v: Variant, lo: int, hi: int, def: int) -> int:
	if not is_num(v) or float(v) != floorf(float(v)) or float(v) < lo or float(v) > hi:
		return def
	return int(v)


## A list of whole numbers from 1 to hi, each once, in rising order; [] when it is not one, empty,
## or longer than `most`.
static func clean_amounts(v: Variant, hi: int, most: int) -> Array:
	if not v is Array or (v as Array).is_empty() or (v as Array).size() > most:
		return []
	var out: Array = []
	for x: Variant in v:
		var k := clean_int(x, 1, hi, -1)
		if k < 0:
			return []
		if not k in out:
			out.append(k)
	out.sort()
	return out


## The packs BUY COINS sells: [{id, coins, inr (rupees, a number)}], at most PACKS_MAX, each id once
## (a-z, 0-9, _ and -); [] when any pack is not one (the defaults are kept then).
static func clean_packs(v: Variant) -> Array:
	if not v is Array or (v as Array).is_empty() or (v as Array).size() > PACKS_MAX:
		return []
	var out: Array = []
	var ids := {}
	for x: Variant in v:
		if not x is Dictionary:
			return []
		var d := x as Dictionary
		var id: Variant = d.get("id")
		if not id is String or (id as String).is_empty() or (id as String).length() > PACK_ID_MAX or ids.has(id):
			return []
		for ch in (id as String):
			if not ((ch >= "a" and ch <= "z") or (ch >= "0" and ch <= "9") or ch == "_" or ch == "-"):
				return []
		var coins_n := clean_int(d.get("coins"), 1, PACK_COINS_MAX, -1)
		var inr: Variant = d.get("inr")
		var rupees := float(inr) if is_num(inr) else ((inr as String).to_float() if inr is String and (inr as String).is_valid_float() else -1.0)
		if coins_n < 0 or rupees < 1.0 or rupees > PACK_INR_MAX:
			return []
		ids[id] = true
		out.append({"id": String(id), "coins": coins_n, "inr": snappedf(rupees, 0.01)})
	return out


## A server text as a page shows it: printable, one line, trimmed, at most `most` characters.
static func clean_text(v: Variant, most: int) -> String:
	if not v is String:
		return ""
	var out := ""
	for ch in (v as String):
		var u := ch.unicode_at(0)
		out += " " if u < 32 or u == 127 or (u >= 0x80 and u < 0xA0) or u == 0x2028 or u == 0x2029 else ch
	return out.strip_edges().left(most).strip_edges()


## The update link: an https:// address on the game's download site (its host exactly one of
## UPDATE_HOSTS: no other host, port or user name) with nothing odd in it (no spaces, quotes or
## angle brackets), at most URL_MAX; "" when it is not one (the UPDATE NEEDED panel then has no
## link: GET THE NEW VERSION WHERE YOU GOT THE GAME).
static func clean_url(v: Variant) -> String:
	if not v is String:
		return ""
	var s := v as String
	if s.length() > URL_MAX or not s.begins_with("https://") or s.length() <= "https://".length():
		return ""
	for ch in s:
		var u := ch.unicode_at(0)
		if u <= 32 or u >= 127 or ch in ["\"", "'", "<", ">", "\\", "^", "`", "{", "|", "}"]:
			return ""
	var rest := s.substr(8)
	var end := rest.length()
	for sep: String in ["/", "?", "#"]:
		var i := rest.find(sep)
		if i >= 0:
			end = mini(end, i)
	if not rest.left(end) in UPDATE_HOSTS:
		return ""
	return s


## GET /v1/status (unsigned: before an account exists too): the runtime settings (cfg; a server
## with no `cfg`: the defaults) and the test mode. Again CFG_REFRESH_S later (CFG_MAINT_S in a
## maintenance; CFG_RETRY_S when it did not answer). done(ok) once it is in.
func fetch_config(done := Callable()) -> void:
	if _cfg_wait:
		return
	_cfg_wait = true
	_cfg_t = CFG_REFRESH_S
	request("GET", STATUS_PATH, null, func(ok: bool, data: Dictionary, _err: String) -> void:
		_cfg_wait = false
		if ok:
			test_mode = data.get("test_mode") == true
			cfg_ms = Time.get_ticks_msec()
			set_cfg(clean_cfg(data.get("cfg")))
			_cfg_t = CFG_MAINT_S if maintenance() != "" else CFG_REFRESH_S
		else:
			_cfg_t = CFG_RETRY_S
		if done.is_valid():
			done.call(ok))


## Takes cleaned settings (clean_cfg's); config_changed when anything in them changed.
func set_cfg(c: Dictionary) -> void:
	if c == cfg:
		return
	cfg = c
	config_changed.emit()


## A call answered 503 "maintenance" (`maint`, the server's text `msg`) or 403 "off" (the part
## `what` switched off; one this build does not know: nothing to switch): taken at once (the pages
## say NOT AVAILABLE RIGHT NOW), the settings asked again CFG_NOW_S later (at most once every
## CFG_SOON_S for this reason).
func _closed_now(maint: bool, msg: String, what: String) -> void:
	var c := cfg.duplicate(true)
	if maint:
		c.maintenance = msg if msg != "" else MAINTENANCE_TEXT
	elif what in FEATURES:
		(c.features as Dictionary)[what] = false
	set_cfg(c)
	_cfg_soon()


## The settings asked again CFG_NOW_S from now, because of an answer (at most once every CFG_SOON_S).
func _cfg_soon() -> void:
	var now := Time.get_ticks_msec()
	if _cfg_soon_ms < 0 or now - _cfg_soon_ms >= int(CFG_SOON_S * 1000.0):
		_cfg_soon_ms = now
		_cfg_t = minf(_cfg_t, CFG_NOW_S)


## The entry fees a paid room may ask now (the create page's row).
func fees() -> Array:
	return cfg.fees as Array


## The packs BUY COINS sells now: [{id, coins, inr}].
func packs() -> Array:
	return cfg.packs as Array


## The amounts WITHDRAW offers now, in diamonds.
func withdraw_amounts() -> Array:
	return cfg.withdraw_amounts as Array


## Whether a part of the server is switched on ("buy", "paid", "withdraw", "gift"; any other: on).
func feature(what: String) -> bool:
	return bool((cfg.features as Dictionary).get(what, true))


## Whether a free match's direct path may go to a player who is not a friend (Cloud.direct_peer_ok):
## cfg.features' "direct_strangers", on unless the owner switched it off (a server that does not say
## it: on, as before 1.14.1). Off, only friends play over the direct path; everyone else over the relay.
func direct_strangers() -> bool:
	return feature("direct_strangers")


## The lobby's one-line notice ("" none).
func notice() -> String:
	return String(cfg.notice)


## The maintenance text ("" none: the server is open).
func maintenance() -> String:
	return String(cfg.maintenance)


## Whether this build is too old for the server: the online parts say UPDATE NEEDED.
func update_needed() -> bool:
	return int(cfg.min_version_code) > VERSION_CODE


## Where the update is ("" no link).
func update_url() -> String:
	return String(cfg.update_url)


## Why the part `what` cannot be used now ("" when it can): the maintenance text, else its
## OFF_TEXT when the owner switched it off. Withdrawals are off too while a pack sells a coin for
## less than a diamond pays out (withdraw_priced): no rupee rate is shown for diamonds then.
func closed_why(what := "") -> String:
	if maintenance() != "":
		return maintenance()
	if what != "" and not feature(what):
		return String(OFF_TEXT.get(what, CLOSED_TEXT))
	if what == "withdraw" and not withdraw_priced():
		return String(OFF_TEXT.withdraw)
	return ""


## Why a call about the part `what` ("paid", "buy", "withdraw", "gift"; "" none of them) was refused
## with `err` when that is a maintenance or the part switched off (503 "maintenance", 403 "off": the
## settings took it already, _closed_now): the server's text or the part's OFF_TEXT; "" for any
## other answer.
func refused_why(err: String, what := "") -> String:
	if not err in ["maintenance", "off"]:
		return ""
	var why := closed_why(what)
	if why == "":
		why = MAINTENANCE_TEXT if err == "maintenance" else String(OFF_TEXT.get(what, ""))
	return why


## What a page says for the answer `err` to a call about the part `what`: NOT AVAILABLE RIGHT NOW
## and why (refused_why) for a maintenance or the part switched off, else err_text's.
func err_why(err: String, what := "") -> String:
	if not err in ["maintenance", "off"]:
		return err_text(err)
	var why := refused_why(err, what)
	return CLOSED_TEXT + (": " + why if why != "" else "")


## Whether every pack sold now costs at least DIAMOND_INR a coin (priced_right): only then may
## diamonds be withdrawn at DIAMOND_INR each.
func withdraw_priced() -> bool:
	return priced_right(packs())


## Whether no pack in `list` ({coins, inr}) sells a coin for less than DIAMOND_INR rupees (a pack
## without a number of coins or a price: not priced right).
static func priced_right(list: Array) -> bool:
	for p: Variant in list:
		if not p is Dictionary or not is_num((p as Dictionary).get("coins")) or not is_num((p as Dictionary).get("inr")):
			return false
		var c := float((p as Dictionary).coins)
		if c <= 0.0 or float((p as Dictionary).inr) < c * DIAMOND_INR - 0.001:
			return false
	return true


## What the lobby and the COINS page say when a first hello was refused (403 "server_full"), with
## the server's own limit.
func full_text() -> String:
	return SERVER_FULL_FMT % int(cfg.max_accounts)


## The create page's draft fee kept when the server still takes it, else the middle-low one
## offered (10 with the defaults).
func pick_fee(fee: int) -> int:
	var f := fees()
	if fee in f:
		return fee
	return int(f[mini(1, f.size() - 1)]) if not f.is_empty() else 0


# ---------------------------------------------------------------- WITHDRAW

## A UPI ID as WITHDRAW takes it ("name@bank": letters, digits, . - _ before the @, letters after
## it), lower case and trimmed; "" when it is not one.
static func clean_upi(typed: String) -> String:
	var t := typed.strip_edges().to_lower()
	var at := t.find("@")
	if at < 2 or at != t.rfind("@") or t.length() > 60:
		return ""
	var user := t.substr(0, at)
	var bank := t.substr(at + 1)
	if bank.length() < 2:
		return ""
	for ch in user:
		if not ((ch >= "a" and ch <= "z") or (ch >= "0" and ch <= "9") or ch in [".", "-", "_"]):
			return ""
	for ch in bank:
		if not (ch >= "a" and ch <= "z"):
			return ""
	return t


## POST /v1/withdraw {upi, amount}: a request for `amount` diamonds (WINNING coins) to the UPI ID,
## which the game's operator checks and pays by hand (state "requested", then "paid" or "rejected"
## with a note: TRANSACTIONS). done(ok, data {wid, amount, state, note, coins, win_coins}, err);
## both wallets follow the answer. 402 "win": not enough diamonds (the coins would cover it, but
## coins are never withdrawn); 402 "coins": not enough at all; 402 "buy" {need, bought}: no coins
## bought yet, or not for `need` rupees in all (the server's rule; withdraw_err(err, data)).
func withdraw(upi: String, amount: int, done := Callable()) -> void:
	request("POST", "/v1/withdraw", {"upi": upi, "amount": amount}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_take_coins(data)
			tx_ms = -1
			account_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## What WITHDRAW says for an error code; data: the answer, for 402 "buy" {need, bought} (whole
## rupees: what the rule needs bought in all, and what this account has bought so far) how much
## more to buy. A code it does not know says what err_text says.
static func withdraw_err(err: String, data := {}) -> String:
	if err == "buy":
		var need := int(data.get("need", 0)) if is_num(data.get("need")) else 0
		var bought := int(data.get("bought", 0)) if is_num(data.get("bought")) else 0
		if need > 0:
			return WITHDRAW_BUY_MORE_FMT % (need - bought) if bought > 0 and bought < need else WITHDRAW_BUY_FMT % need
	return String(WITHDRAW_ERR_TEXT.get(err, err_text(err)))


# ---------------------------------------------------------------- TRANSACTIONS

## GET /v1/tx: every coin change of the account with the server's short reason, and the newest UPI
## orders in any state (TRANSACTIONS page). done(ok, err) once it is in; `tx` (tx_items) follows.
func fetch_tx(done := Callable()) -> void:
	request("GET", "/v1/tx", null, func(ok: bool, data: Dictionary, err: String) -> void:
		tx_err = "" if ok else (err if err != "" else "net")
		if ok:
			tx = tx_items(data.get("rows", []), data.get("orders", []), kept_orders())
			tx_ms = Time.get_ticks_msec()
		else:
			tx = tx_items([], [], kept_orders())   # (this phone's own orders still show)
		account_changed.emit()
		if done.is_valid():
			done.call(ok, tx_err))


## A short server text (a row's kind or ref, an order's ID, state or UTR, a UPI ID) kept to what
## the page shows: printable, one line, at most TX_REASON_MAX. (A row's words: tx_words.)
static func clean_reason(v: Variant) -> String:
	if not v is String:
		return ""
	var out := ""
	for ch in (v as String).strip_edges():
		out += " " if ch.unicode_at(0) < 32 or ch.unicode_at(0) == 127 else ch
	return out.strip_edges().left(TX_REASON_MAX)


## A row's words (its reason) as TRANSACTIONS keeps them: clean_text's, a withdrawal's "(state)"
## taken off first (its chip says it; a long UPI ID must not leave "(REQUE" behind), then at most
## TX_WORDS_MAX, cut at a word with "…" (cut_words).
static func tx_words(v: Variant, withdrawal: bool) -> String:
	var r := clean_text(v, TX_WORDS_MAX * 2)
	return cut_words(no_wd_state(r) if withdrawal else r, TX_WORDS_MAX)


## A withdrawal's reason without the "(requested)", "(paid)" or "(rejected)" the server ends it
## with; `r` as it is when it has none.
static func no_wd_state(r: String) -> String:
	var low := r.to_lower()
	for st: String in WD_STATES:
		if low.ends_with(" (%s)" % st):
			return r.left(r.length() - st.length() - 3).strip_edges()
	return r


## `t` in at most `most` characters: whole when it fits, else cut after the last whole word that
## fits, with "…" (inside a word only when no word ends in the second half; no comma or colon left
## before the "…").
static func cut_words(t: String, most: int) -> String:
	if t.length() <= most:
		return t
	var cut := t.left(maxi(most - 1, 0))
	if t[cut.length()] != " ":
		var sp := cut.rfind(" ")
		if sp >= cut.length() / 2:
			cut = cut.left(sp)
	return cut.rstrip(CUT_TRIM) + "…"


## An order as /v1/tx sends it (a row's "order", or one of "orders"), kept to well-formed fields:
## {oid, inr (text), coins, state, utr, pack, created}; {} when it is not one.
static func clean_tx_order(v: Variant) -> Dictionary:
	if not v is Dictionary:
		return {}
	var d := v as Dictionary
	var oid := clean_reason(d.get("oid"))
	if oid == "":
		return {}
	var inr: Variant = d.get("inr")
	var st := clean_reason(d.get("state")).to_lower()
	return {"oid": oid, "inr": inr_text(inr), "coins": int(d.get("coins", 0)) if (d.get("coins") is float or d.get("coins") is int) else 0,
		"state": st if st != "" else "pending", "utr": clean_reason(d.get("utr")), "pack": clean_reason(d.get("pack")),
		"created": int(d.get("created", 0)) if (d.get("created") is float or d.get("created") is int) else 0,
		"rules": String(d.rules).left(RULES_MAX) if d.get("rules") is String else ""}


## Rupees as the page writes them: "₹10", "₹10.50" ("" for none).
static func inr_text(v: Variant) -> String:
	if v is float or v is int:
		var f := float(v)
		return "₹%d" % int(f) if is_equal_approx(f, roundf(f)) else "₹%.2f" % f
	if v is String and (v as String).is_valid_float():
		return inr_text((v as String).to_float())
	return ""


## A withdrawal as /v1/tx sends it (a row's "withdrawal"): {upi, state (requested | paid |
## rejected), note (the operator's note, the reason of a rejection; "" none)}; {} when it is not one.
static func clean_withdrawal(v: Variant) -> Dictionary:
	if not v is Dictionary:
		return {}
	var d := v as Dictionary
	var st := clean_reason(d.get("state")).to_lower()
	return {"upi": clean_reason(d.get("upi")), "state": st if WD_STATES.has(st) else "requested",
		"note": clean_text(d.get("note"), TX_NOTE_MAX)}


## A withdrawal's state as its chip says it (REQUESTED, PAID, REJECTED).
static func wd_state_text(state: String) -> String:
	return String(WD_STATES.get(state, "REQUESTED"))


## What TRANSACTIONS lists, newest first: each ledger row {at, d, w, kind, reason, ref, order, state,
## withdrawal} (d: the change of the whole balance, w: of its WINNING part, the diamonds, so d - w
## is the coins'; state "" for a coin change that is no order, a buy's order state; withdrawal {}
## or clean_withdrawal's), then the orders with no ledger row (a payment PENDING or FAILED: no
## coins came; d = the pack's coins, not added).
static func tx_items(rows: Variant, orders: Variant, local: Array = []) -> Array:
	var out: Array = []
	var seen := {}
	if rows is Array:
		for r: Variant in rows:
			if not r is Dictionary or not ((r as Dictionary).get("d") is float or (r as Dictionary).get("d") is int
					or (r as Dictionary).get("pd") is float or (r as Dictionary).get("pd") is int):
				continue
			var e := r as Dictionary
			var kind := clean_reason(e.get("kind")).to_lower()
			var o := clean_tx_order(e.get("order"))
			var d := int(e.get("d", 0)) if (e.get("d") is float or e.get("d") is int) else 0
			if d == 0 and (e.get("pd") is float or e.get("pd") is int):
				d = int(e.pd)              # (an older row of bought coins kept apart)
			if not o.is_empty():
				seen[String(o.oid)] = true
			var ref := clean_reason(e.get("ref"))
			if kind == "buy" and ref != "":
				seen[ref] = true
			var w := clampi(int(e.w), -absi(d), absi(d)) if is_num(e.get("w")) else 0     # (a row of before the wallets: none)
			var wd := clean_withdrawal(e.get("withdrawal"))
			out.append({"at": int(e.get("at", 0)) if is_num(e.get("at")) else 0, "d": d, "w": w, "kind": kind,
				"reason": tx_words(e.get("reason"), not wd.is_empty()), "ref": ref, "order": o,
				"state": "paid" if kind == "buy" else "",       # (a ledger row: the coins came)
				"withdrawal": wd})
	if orders is Array:
		for v: Variant in orders:
			var o := clean_tx_order(v)
			if o.is_empty() or seen.has(String(o.oid)):
				continue
			seen[String(o.oid)] = true
			out.append({"at": int(o.created), "d": int(o.coins), "w": 0, "kind": "buy", "reason": "", "ref": String(o.oid), "order": o,
				"state": String(o.state), "pending": true, "withdrawal": {}})
	for o: Dictionary in local:              # (orders made here the server did not list: kept_orders)
		if seen.has(String(o.get("oid", ""))):
			continue
		seen[String(o.oid)] = true
		out.append({"at": int(o.get("at", 0)), "d": int(o.get("coins", 0)), "w": 0, "kind": "buy", "reason": "", "ref": String(o.oid),
			"order": {"oid": String(o.oid), "inr": inr_text(o.get("inr", "")), "coins": int(o.get("coins", 0)), "state": String(o.get("state", "pending")),
			"utr": "", "pack": String(o.get("pack", "")), "created": int(o.get("at", 0))}, "state": String(o.get("state", "pending")),
			"pending": String(o.get("state", "pending")) != "paid", "withdrawal": {}})
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.at) > int(b.at))
	return out


## The items a filter chip shows ("all", "added": buys and the bonuses that added coins, "matches":
## fees, prizes and refunds, "withdrawals": every row of a withdrawal).
static func tx_filter(items: Array, filter: String) -> Array:
	var kinds: Array = TX_FILTERS.get(filter, [])
	if kinds.is_empty():
		return items.duplicate()
	var all_wd := filter == "withdrawals"
	var added := filter == "added"
	return items.filter(func(e: Dictionary) -> bool:
		if added and String(e.kind) in TX_ADDED_ONLY and int(e.get("d", 0)) <= 0:
			return false                     # (a bonus taken back: under ALL only)
		return String(e.kind) in kinds or (all_wd and e.get("withdrawal") is Dictionary and not (e.withdrawal as Dictionary).is_empty()))


## A row's two parts: [coins (the DEPOSIT wallet's change), diamonds (the WINNING wallet's)].
static func tx_parts(e: Dictionary) -> Array:
	var d := int(e.get("d", 0))
	var w := int(e.get("w", 0))
	return [d - w, w]


## A buy's status pill: PAID, PENDING, FAILED (a payment refused) or EXPIRED (its QR ran out unpaid).
static func tx_status(state: String) -> String:
	match state:
		"paid":
			return "PAID"
		"expired":
			return "EXPIRED"
		"failed", "cancelled", "refused":
			return "FAILED"
	return "PENDING"


## A row's words: the server's reason in caps (a withdrawal's without its "(state)": the row's chip
## says it), else the kind's (LEDGER_WORDS).
static func tx_reason(e: Dictionary) -> String:
	var r := String(e.get("reason", ""))
	if e.get("withdrawal") is Dictionary and not (e.withdrawal as Dictionary).is_empty():
		r = no_wd_state(r)
	if r != "":
		return r.to_upper()
	if String(e.get("kind", "")) == "buy":
		return "ADD COINS (UPI)"
	return ledger_word(String(e.get("kind", "")))


## A time in India's clock (unix ms): "04 DEC 2026  ·  18:42 IST".
static func ist_text(ms: int) -> String:
	if ms <= 0:
		return ""
	var d := Time.get_datetime_dict_from_unix_time(ms / 1000 + IST_S)
	return "%02d %s %d  ·  %02d:%02d IST" % [int(d.day), MONTHS[clampi(int(d.month) - 1, 0, 11)], int(d.year), int(d.hour), int(d.minute)]


## The one-time recovery code is kept on this phone, for this account only, until the player taps
## I SAVED IT (drop_recovery); the game never sends it anywhere.
static func keep_recovery(code: String, id: String, path := RECOVERY_PATH) -> bool:
	return GameCode.write_json(path, {"code": code, "id": id})


## The kept recovery code of the account `id`, "" when none (or another account's).
static func kept_recovery(id: String, path := RECOVERY_PATH) -> String:
	var d := GameCode.read_json(path)
	if id == "" or String(d.get("id", "")) != id or not d.get("code") is String:
		return ""
	return String(d.code)


static func drop_recovery(path := RECOVERY_PATH) -> void:
	for p: String in [path, path + ".bak", path + ".tmp"]:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)


## DELETE MY DATA: everything kept here about the account goes (the server is not told: the paid
## challenge, if any, refunds itself there). The account's calls still waiting are answered "net"
## first, never sent (their callers let go: hello, CHECK LAST PAYMENT and the pages waiting); the
## settings' (unsigned, no account's) stay in the queue.
func forget() -> void:
	var waiting := _queue
	_queue = []
	for job: Dictionary in waiting:
		if bool(job.auth):
			_answer(job, false, {}, "net")
		else:
			_queue.append(job)
	paid = {}
	result_out = {}                      # (its key is gone: nothing can be signed for those votes any more)
	invites = []
	ledger = []
	ledger_ms = -1
	tx = []
	tx_ms = -1
	tx_err = ""
	open_list = []
	open_ms = -1
	active_tid = ""
	hello_ok = false
	closed = false
	account_blocked = false
	full = false
	fresh = false
	daily = 0
	_since = 0
	_seen = {}
	bonus_due = {}
	restored = {}                        # (a RESTORE COINS answered "net" just above: nothing to settle)
	_unsure = {}
	_settle_ask = false
	_set_coins(-1)                       # (and the wallets "--" until the new account's answer)
	drop_recovery(recovery_path)
	drop_order()
	paid_coins = 0
	paid_changed.emit()
	coins_changed.emit(coins)
	invites_changed.emit()
	account_changed.emit()


# ---------------------------------------------------------------- BUY COINS

## The pack `id` the server sells now (packs(); {} for none).
func pack_of(id: String) -> Dictionary:
	for p: Dictionary in packs():
		if String(p.id) == id:
			return p
	return {}


## A pack card's text: "100 COINS ₹100" ("₹10.50" for a price with paise).
static func pack_text(p: Dictionary) -> String:
	return ("%d COINS %s" % [int(p.get("coins", 0)), inr_text(p.get("inr", 0))]).strip_edges()


## What BUY COINS says for an error code.
static func buy_err_text(err: String) -> String:
	return String(BUY_ERR_TEXT.get(err, err_text(err)))


## POST /v1/buy {pack}: a UPI order. done(ok, order, err): order {oid, pack, coins, inr, qr_svg,
## pay_url, ttl, until_ms: when its QR expires on this phone's clock (Time.get_ticks_msec)}. The
## order is kept as the last one (CHECK LAST PAYMENT) for the day.
func buy(pack_id: String, done: Callable) -> void:
	request("POST", "/v1/buy", {"pack": pack_id}, func(ok: bool, data: Dictionary, err: String) -> void:
		var order := clean_order(data, Time.get_ticks_msec()) if ok else {}
		if ok and order.is_empty():
			ok = false
			err = "pay"
		if ok:
			keep_order(order)
		done.call(ok, order, err))


## An order as /v1/buy answers it, kept to well-formed fields ({} when it is not one).
static func clean_order(d: Dictionary, now_ticks: int) -> Dictionary:
	var oid: Variant = d.get("oid")
	if not oid is String or not (oid as String).begins_with("WA") or (oid as String).length() != 26:
		return {}
	var ttl := clampi(int(d.get("ttl", 180)), 0, 900)
	return {"oid": String(oid), "pack": String(d.get("pack", "")), "coins": int(d.get("coins", 0)), "inr": String(d.get("inr", "")),
		"qr_svg": String(d.get("qr_svg", "")) if d.get("qr_svg") is String else "",
		"pay_url": String(d.get("pay_url", "")) if d.get("pay_url") is String else "", "ttl": ttl, "until_ms": now_ticks + ttl * 1000}


## GET /v1/buy/<oid>: done(ok, state, err), state "pending" | "paid" | "failed" | "expired". The
## coins follow its answer ("balance"; paid_coins too, which stays 0).
func buy_state(oid: String, done: Callable) -> void:
	request("GET", "/v1/buy/%s" % oid.uri_encode(), null, func(ok: bool, data: Dictionary, err: String) -> void:
		var state := String(data.get("state", "")) if ok and data.get("state") is String else ""
		if ok:
			var before := paid_coins
			_take_coins(data, "balance")         # (the balance and, from a server with the two wallets, win_coins)
			if state in ORDER_DONE:
				mark_order(oid, state)       # (finished: not asked again by check_orders)
			if state == "paid":
				ledger_ms = -1               # (the COINS page reads its rows again)
				fetch_me()
			if before != paid_coins or state == "paid":
				account_changed.emit()
		done.call(ok and state != "", state, err))


## Every UPI order made on this phone is kept (ORDER_PATH, a list: the newest ORDERS_MAX, none older
## than ORDERS_AGE_MS) until it is finished: paid, failed or expired. The COINS page and the app's
## start ask the server about each one not finished (check_orders), so a payment made and then left
## (BACK, CANCEL, the app closed) still shows: the server credits it by itself either way.
func keep_order(order: Dictionary) -> void:
	var list := kept_orders()
	list = list.filter(func(o: Dictionary) -> bool: return String(o.oid) != String(order.oid))
	list.push_front({"oid": String(order.oid), "coins": int(order.get("coins", 0)), "inr": String(order.get("inr", "")),
		"pack": String(order.get("pack", "")), "at": Cloud.unix_ms(), "state": "pending"})
	_write_orders(list)


## The orders kept here, newest first: [{oid, coins, inr, pack, at (unix ms), state}] (an old
## single-order file of 1.12 counts when it is today's).
func kept_orders(now_ms := Cloud.unix_ms()) -> Array:
	var d := GameCode.read_json(order_path)
	var raw: Array = []
	if d.get("orders") is Array:
		raw = d.orders
	elif d.get("oid") is String and String(d.get("day", "")) == Time.get_date_string_from_system():
		raw = [{"oid": d.oid, "coins": d.get("coins", 0), "inr": d.get("inr", ""), "pack": d.get("pack", ""), "at": now_ms, "state": "pending"}]
	return clean_orders(raw, now_ms)


## Kept orders as they may be: well-formed, not older than ORDERS_AGE_MS, the newest ORDERS_MAX.
static func clean_orders(raw: Array, now_ms: int) -> Array:
	var out: Array = []
	for v: Variant in raw:
		if not v is Dictionary or not (v as Dictionary).get("oid") is String:
			continue
		var o := v as Dictionary
		var at := int(o.get("at", 0)) if (o.get("at") is float or o.get("at") is int) else 0
		if now_ms - at > ORDERS_AGE_MS or at > now_ms + 600000:
			continue
		out.append({"oid": String(o.oid), "coins": int(o.get("coins", 0)), "inr": str(o.get("inr", "")), "pack": str(o.get("pack", "")),
			"at": at, "state": String(o.get("state", "pending")) if o.get("state") is String else "pending"})
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.at) > int(b.at))
	return out.slice(0, ORDERS_MAX)


func _write_orders(list: Array) -> void:
	GameCode.write_json(order_path, {"v": 2, "orders": list.slice(0, ORDERS_MAX)})


## The newest order kept ({} none): {oid, coins, inr, pack, at, state}.
func last_order() -> Dictionary:
	var list := kept_orders()
	return list[0] if not list.is_empty() else {}


## The kept orders not finished yet (no paid / failed / expired from the server).
func open_orders() -> Array:
	return kept_orders().filter(func(o: Dictionary) -> bool: return not String(o.state) in ORDER_DONE)


## An order's state as the server said it, kept.
func mark_order(oid: String, state: String) -> void:
	var list := kept_orders()
	for o: Dictionary in list:
		if String(o.oid) == oid and String(o.state) != state:
			o.state = state
			_write_orders(list)
			return


func drop_order() -> void:
	drop_recovery(order_path)


## Asks the server about every kept order not finished (one GET /v1/buy/<oid> each, CHECK_GAP_S
## apart; once at a time): a finished one is kept so (mark_order); a paid one emits coins_added(its
## coins) (the coin burst and "+N COINS ADDED"). done(paid_n) after the last.
func check_orders(done := Callable()) -> void:
	if _checking or closed:
		return
	var todo := open_orders()
	if todo.is_empty():
		if done.is_valid():
			done.call(0)
		return
	_checking = true
	_check_next(todo, 0, done)


func _check_next(todo: Array, paid_n: int, done: Callable) -> void:
	if todo.is_empty():
		_checking = false
		if done.is_valid():
			done.call(paid_n)
		return
	var o: Dictionary = todo.pop_front()
	buy_state(String(o.oid), func(ok: bool, state: String, _err: String) -> void:
		var n := paid_n
		if ok and state in ORDER_DONE:
			mark_order(String(o.oid), state)
			if state == "paid":
				n += 1
				coins_added.emit(int(o.coins))
		if todo.is_empty() or not is_inside_tree():
			_check_next(todo, n, done)       # (the last one; tests: no tree, no wait)
		else:
			get_tree().create_timer(CHECK_GAP_S).timeout.connect(_check_next.bind(todo, n, done)))


# ---------------------------------------------------------------- paid challenges

## The fees the create page offers: 0 (FREE), then the server's (fees()).
func fee_choices() -> Array:
	return [0] + fees()


## The fees a CREATE in each CUSTOM ROOM tab offers: PAID CUSTOM's (fees(), no FREE), the free
## tab's none (its rooms never ask a fee).
func create_fees(paid_tab: bool) -> Array:
	return fees().duplicate() if paid_tab else []


## An open challenge's time left before it closes (ms, server clock `now_ms`; -1 when not known).
static func time_left(card: Dictionary, now_ms: int) -> int:
	var made := int(card.get("created", 0))
	return -1 if made <= 0 else maxi(made + OPEN_MAX_MS - now_ms, 0)


## "CLOSES IN 12:34" ("" when not known).
static func left_text(ms: int) -> String:
	if ms < 0:
		return ""
	var s := ms / 1000
	return "CLOSES IN %d:%02d" % [s / 60, s % 60]


## A challenge's rules for the PAID CUSTOM cards: the create page's encoded settings read back
## (RoomRules.parse) into the room's rule table, else {} (the card then shows its text as it came).
static func card_rules(card: Dictionary) -> Dictionary:
	return RoomRules.parse(String(card.get("rules", "")))


## PAID CUSTOM's list: the open challenges of `list` (/v1/t/open's CARDs) of a team size (0: all),
## the ones with a free place first, the newest first among them.
static func paid_rooms(list: Array, size := 0) -> Array:
	var out: Array = list.filter(func(c: Dictionary) -> bool: return size == 0 or int(c.get("size", 1)) == size)
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		var af := int(a.get("paid", 0)) >= int(a.get("total", 2))
		var bf := int(b.get("paid", 0)) >= int(b.get("total", 2))
		if af != bf:
			return bf
		return int(a.get("created", 0)) > int(b.get("created", 0)))
	return out


## A challenge's prize pool: the fee of every place (2 x size).
static func pool(fee: int, size: int) -> int:
	return fee * 2 * size


## The open challenge of the room `code` hosted by `host_id` in `list` (/v1/t/open's): its CARD,
## or {} for a free room. host_id "": the one challenge with that code (a typed room ID; two with it:
## neither).
static func paid_card(list: Array, code: String, host_id: String) -> Dictionary:
	var found := {}
	for c: Variant in list:
		if not c is Dictionary or String((c as Dictionary).get("code", "")) != code:
			continue
		if host_id != "":
			if String((c as Dictionary).get("host", "")) == host_id:
				return c as Dictionary
		elif not found.is_empty():
			return {}
		else:
			found = c as Dictionary
	return found


## The open challenge `tid` in `list` (/v1/t/open's CARDs): its CARD, or {} when it is not there.
static func card_by_tid(list: Array, tid: String) -> Dictionary:
	for c: Variant in list:
		if c is Dictionary and tid != "" and String((c as Dictionary).get("tid", "")) == tid:
			return c as Dictionary
	return {}


## Whether the server answered lately (its hello and last poll, not closed): a join then asks it
## about the room first (fetch_code); off the server a join goes on without waiting for it.
func reachable() -> bool:
	return hello_ok and not closed and coins >= 0


## paid_card in the list this phone has.
func card_for(code: String, host_id: String) -> Dictionary:
	return paid_card(open_list, code, host_id)


## A CARD as the room list and the invites use it: well-formed, or {}.
static func clean_card(c: Variant) -> Dictionary:
	if not c is Dictionary:
		return {}
	var d := c as Dictionary
	for k in ["tid", "host", "code"]:
		if not d.get(k) is String or String(d.get(k)) == "":
			return {}
	var fee := clean_int(d.get("fee"), 1, FEE_MAX, -1)     # (any fee the server took: a room made before
	var size := int(d.get("size", 1))                     # the owner changed the fees still shows)
	if fee < 0 or not size in [1, 2, 4]:
		return {}
	return {"tid": String(d.tid), "host": String(d.host), "host_name": Game.clean_name(String(d.get("host_name", ""))),
		"name": RoomRules.clean_name(String(d.get("name", ""))), "code": String(d.code), "fee": fee, "size": size,
		"paid": int(d.get("paid", 0)), "total": 2 * size, "pw": d.get("pw") == true, "invited": int(d.get("invited", 0)),
		"created": int(d.get("created", 0)) if (d.get("created") is float or d.get("created") is int) else 0,
		"rules": String(d.rules).left(RULES_MAX) if d.get("rules") is String else ""}


## GET /v1/t/open: the open public challenges (the room list marks their rows). force: REFRESH;
## otherwise a list younger than OPEN_FRESH_MS is not asked for again.
func fetch_open(force := false) -> void:
	if not force and open_ms >= 0 and Time.get_ticks_msec() - open_ms < OPEN_FRESH_MS:
		return
	open_ms = Time.get_ticks_msec()
	request("GET", "/v1/t/open", null, func(ok: bool, data: Dictionary, _err: String) -> void:
		if not ok:
			return
		var list: Array = []
		var raw: Variant = data.get("list")
		if raw is Array:
			for c: Variant in raw:
				var card := clean_card(c)
				if not card.is_empty():
					list.append(card)
		open_list = list
		open_ms = Time.get_ticks_msec()
		open_changed.emit())


## GET /v1/t/open?code=<code>: the open challenges of one room ID, public or not (a room joined by its
## ID, or one the list has not marked: its fee is asked before the join). done(ok, list of CARDs);
## the cards also join `open_list` (the room list marks their rows).
func fetch_code(code: String, done: Callable) -> void:
	request("GET", "/v1/t/open?code=%s" % code.uri_encode(), null, func(ok: bool, data: Dictionary, _err: String) -> void:
		var list: Array = []
		var raw: Variant = data.get("list")
		if ok and raw is Array:
			for c: Variant in raw:
				var card := clean_card(c)
				if not card.is_empty() and String(card.code) == code:
					list.append(card)
		if ok:
			var kept: Array = open_list.filter(func(c: Dictionary) -> bool: return String(c.code) != code)
			open_list = kept + list
			open_changed.emit()
		done.call(ok, list))


## VIEW DETAILS (RoomDetails): GET /v1/t/<tid>, a paid room as the server has it now (an open
## challenge's page is any account's to read): done(true, details_page(answer)); a challenge the
## server does not know (404 "none") is done(true, {"state": "gone", ...}); no answer, or any other
## error: done(false, {}).
func fetch_challenge(tid: String, done: Callable) -> void:
	request("GET", "/v1/t/%s" % tid.uri_encode(), null, func(ok: bool, data: Dictionary, err: String) -> void:
		if not done.is_valid():
			return                       # (the sheet that asked is closed)
		if ok:
			done.call(true, details_page(data))
		elif err == "none":
			done.call(true, {"state": "gone", "deadline": 0, "paid": -1, "names": [], "host_in": false, "pot": -1})
		else:
			done.call(false, {}))


## A challenge page (GET /v1/t/<tid>: {t, players, me}) as VIEW DETAILS shows it: `state` (one of
## PAGE_STATES; "" when it says none of them), `deadline` (the server's ms when an open room closes;
## 0 when not said), `paid` (the players holding a place: an entry in PLACE_STATES; -1 when the page
## lists no players) and their `names` in the order they came, the host's first when it is one of
## them (`host_in`), each cleaned as a player's name ("PLAYER" for one without), at most MAX_PLACES;
## `pot` the prize pool the server fixed at START (fee x the players who started: 0 before; -1 when
## the page does not say it, an older server's).
static func details_page(data: Dictionary) -> Dictionary:
	var t: Dictionary = data.t if data.get("t") is Dictionary else {}
	var state := String(t.state) if t.get("state") is String else ""
	var host := String(t.host) if t.get("host") is String else ""
	var out := {"state": state if state in PAGE_STATES else "", "deadline": maxi(int(t.deadline), 0) if is_num(t.get("deadline")) else 0,
		"paid": -1, "names": [], "host_in": false, "pot": clampi(int(t.pot), 0, POT_MAX) if is_num(t.get("pot")) else -1}
	if not data.get("players") is Array:
		return out
	var names: Array = []
	for p: Variant in data.players:
		if not p is Dictionary or not (p as Dictionary).get("st") is String or not String((p as Dictionary).st) in PLACE_STATES:
			continue
		var pd := p as Dictionary
		var who := Game.clean_name(String(pd.name)) if pd.get("name") is String else ""
		if who == "":
			who = "PLAYER"
		if host != "" and not bool(out.host_in) and pd.get("id") is String and String(pd.id) == host:
			out.host_in = true
			names.push_front(who)
		else:
			names.append(who)
	out.paid = names.size()
	out.names = names.slice(0, MAX_PLACES)
	return out


## What a room row draws of its challenge, as one text (the row is drawn again when it changes).
func paid_tag(code: String, host_id: String) -> String:
	var c := card_for(code, host_id)
	return "" if c.is_empty() else "|P%d" % int(c.fee)


## POST /v1/t/create (the host's CREATE ROOM with a fee): {code, name, size, fee, rules, public, pw}.
## On ok the challenge is this phone's (`paid`, role host; its fee is paid), then done(ok, data, err).
func create_challenge(info: Dictionary, done := Callable()) -> void:
	var room_name := RoomRules.clean_name(String(info.get("name", ""))).strip_edges().left(RoomRules.NAME_MAX)
	var rules := String(info.get("rules", ""))
	var body := {"code": String(info.get("code", "")), "name": room_name if room_name != "" else "ROOM",
		"size": int(info.get("size", 1)), "fee": int(info.get("fee", 0)), "rules": rules if rules.length() <= RULES_MAX else "",
		"public": info.get("public", true) == true, "pw": info.get("pw", false) == true}
	request("POST", "/v1/t/create", body, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok and data.get("tid") is String and String(data.tid) != "":
			var cloud := _cloud()
			paid = {"tid": String(data.tid), "fee": int(body.fee), "code": String(body.code), "host": cloud.my_id if cloud else "",
				"role": "host", "size": int(body.size), "name": String(body.name), "public": bool(body.public), "started": false}
			_take_coins(data)
			paid_changed.emit()
		elif ok:
			ok = false
			err = "net"
		if done.is_valid():
			done.call(ok, data, err))


## POST /v1/t/<tid>/join (a player's JOIN on a paid room, after the fee was confirmed): on ok the
## challenge is this phone's (`paid`, role player), then done; the Cloud join comes after it.
func join_challenge(card: Dictionary, done := Callable()) -> void:
	var tid := String(card.get("tid", ""))
	request("POST", "/v1/t/%s/join" % tid, {}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			paid = {"tid": tid, "fee": int(card.get("fee", 0)), "code": String(card.get("code", "")), "host": String(card.get("host", "")),
				"role": "player", "size": int(card.get("size", 1)), "name": String(card.get("name", "")), "public": true, "started": false}
			_take_coins(data)
			paid_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## Whether the paid challenge `p` still belongs to the room this phone is in (before its START):
## the host's room carries its tid (Cloud.room_tid); a player's join of its room ID goes on
## (JOINING or IN).
static func paid_alive(p: Dictionary, room_tid: String, join_code: String, join_state: String) -> bool:
	if p.is_empty():
		return false
	if String(p.get("role", "")) == "host":
		return room_tid != "" and room_tid == String(p.get("tid", ""))
	return join_code != "" and join_code == String(p.get("code", "")) and join_state in ["asking", "in"]


## Every frame: before its match starts, the paid challenge follows its room. A room this phone no
## longer hosts (closed, the lobby left, another one opened) is called off; a join that ended (left,
## refused, the room gone) gets its fee back (drop_paid). A match starting is the lobby's to mark.
func follow_paid() -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		_forget_played()
		_forget_unplayed()
		return
	var cloud := _cloud()
	if cloud == null or cloud.in_session or cloud.session_multi or _start_came(cloud):
		return
	if not paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state):
		drop_paid()
		return
	var members: Array = cloud.group.get("members", []) as Array
	var team := team_of(members, cloud.my_id)
	if team >= 0:
		paid.team = team                     # (the side /result names: this player's at the room's START)
	var seated := roster_from(members, int(paid.get("size", 1))).size()
	if seated >= 2:
		paid.players = seated                # (the prize banner's pot: the fee of each player seated)


## Whether the START of the paid challenge's room reached this phone (a player's: Cloud.room_started_code)
## and its match is on its way: the room may close under it meanwhile.
func _start_came(cloud: Cloud) -> bool:
	var code := cloud.room_started_code()
	return code != "" and String(paid.get("role", "")) == "player" and code == String(paid.get("code", ""))


## This player's team (0 BLUE, 1 ORANGE) among a room's members, -1 when not seated there.
static func team_of(members: Array, id: String) -> int:
	for m: Variant in members:
		if m is Dictionary and String((m as Dictionary).get("id", "")) == id and id != "":
			var t := int((m as Dictionary).get("team", -1))
			return t if t in [0, 1] else -1
	return -1


## Calls the paid challenge off before its START: /cancel from its host (every fee back), /leave
## from a player (its own). Best effort, ahead of the calls waiting; done() when it is answered.
func drop_paid(done := Callable()) -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		if done.is_valid():
			done.call()
		return
	var tid := String(paid.tid)
	var what := "cancel" if String(paid.role) == "host" else "leave"
	paid = {}
	paid_changed.emit()
	request("POST", "/v1/t/%s/%s" % [tid, what], {}, func(ok: bool, data: Dictionary, _err: String) -> void:
		if ok:
			_take_coins(data)
			if active_tid == tid:
				_set_active("")              # (out of it: RESTORE COINS at once, not a poll later)
		if done.is_valid():
			done.call(), true)


## The lobby's QUIT: a paid challenge not started yet is called off first (drop_paid), then `quit`
## runs, at the latest QUIT_WAIT_S later.
func leave_then(quit: Callable) -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		quit.call()
		return
	var once := [false]
	var go := func() -> void:
		if not once[0]:
			once[0] = true
			quit.call()
	drop_paid(go)
	get_tree().create_timer(QUIT_WAIT_S).timeout.connect(go)


## A match starts on this phone (LobbyFriends._on_net_session, before the room closes for it): when
## it is the match of the paid challenge's own room, it is this challenge's (bind_match: started, no
## more /cancel or /leave; /beat until its result). Any other match is not.
func match_starting(cloud: Cloud) -> void:
	bind_match(cloud)


## G1: binds the match starting now on `cloud` to the paid challenge when it is the match of that
## challenge's own room (room_match_of): started (no more /cancel or /leave) and bound
## (paid_match_now: its /beat, its result and its prize banner). Also a challenge started already:
## the host's /start was answered and its room's start refused, and START tapped again starts this
## match. A challenge reported, or a match of anything else, binds nothing. True when it bound.
func bind_match(cloud: Cloud) -> bool:
	if paid.is_empty() or bool(paid.get("reported", false)) or bool(paid.get("bound", false)) or not room_match_of(paid, cloud):
		return false
	var was := bool(paid.get("started", false))
	paid.bound = true
	if not was:
		_mark_started()                  # (emits paid_changed)
	else:
		paid_changed.emit()
	_beat_t = 0.0                        # (its first /beat once the arena is up: in the match before NOSTART, also after a START tapped again)
	return true


## G1: whether the session that starts on `cloud` is the match of the room the paid challenge `p`
## was made for. A player's: that room's START reached this phone (Cloud.room_started_code: its
## host's start of that room, signed with the room's key). The host's: its room still carries the
## challenge (Cloud.room_tid) and the session is that room's START (Cloud.room_start): SOLO the
## 1 vs 1 it hosts against the player who joined the room (room_guest), DUO / SQUAD the all-human
## match it leads from the room. A session that starts while the room is open but is not its START
## (a friend's challenge taken meanwhile), or a room of another challenge, is not.
static func room_match_of(p: Dictionary, cloud: Cloud) -> bool:
	if p.is_empty() or cloud == null:
		return false
	if String(p.get("role", "")) == "player":
		var code := cloud.room_started_code()
		return code != "" and code == String(p.get("code", ""))
	if cloud.room_tid == "" or cloud.room_tid != String(p.get("tid", "")) or not cloud.in_room() \
			or String(cloud.group.get("leader", "")) != cloud.my_id:
		return false
	if cloud.session_multi:
		return cloud.session_host_id == cloud.my_id
	var guest := String(cloud.room_guest.get("id", ""))
	return cloud.in_session and cloud.is_host and guest != "" and String(cloud.opponent.get("id", "")) == guest


## G1: whether the match on this phone now is the paid challenge's own: bound to it (bind_match)
## and still that online match (match_is_paid). Only that match beats (/beat), reports its end
## (report_result) and shows the prize banner and the results' outcome line; a match against the
## bot or PLAY WITHOUT INTERNET never does.
func paid_match_now() -> bool:
	return match_is_paid(paid, Game.online, Game.session, _cloud())


## Whether a match is the paid challenge `p`'s: `p` started and bound to its room's match
## (bind_match), the match an online one (`online`: Game.online) on the relay's session (`session`
## is `relay`, the Cloud: never a Lan, PLAY WITHOUT INTERNET).
static func match_is_paid(p: Dictionary, online: bool, session: Cloud, relay: Cloud) -> bool:
	return not p.is_empty() and bool(p.get("bound", false)) and bool(p.get("started", false)) and online \
			and session != null and session == relay and not session is Lan


## G1: why a match against the bot or PLAY WITHOUT INTERNET may not start now, "" when it may.
## Seated in a paid room before its START (PAID_ROOM_TEXT: its host may START meanwhile, and a
## player away from that match has no vote and loses the fee), or a paid challenge started here and
## not over (PAID_WAIT_TEXT). Such a match never counts for the challenge all the same (paid_match_now).
func local_match_why() -> String:
	if paid.is_empty() or bool(paid.get("reported", false)):
		return ""
	return PAID_WAIT_TEXT if bool(paid.get("started", false)) else PAID_ROOM_TEXT


## G1: the paid challenge of the room this phone hosts whose START went to the server while its match
## did not start here (the room's start refused, or its player did not answer): START sends /start
## again first (the server answers the same roster's START again and takes nothing twice; another
## roster: 409 "state"), then starts the match. {} otherwise.
func room_paid_again(cloud: Cloud) -> Dictionary:
	if paid.is_empty() or cloud == null or String(paid.get("role", "")) != "host" or not bool(paid.get("started", false)) \
			or bool(paid.get("bound", false)) or bool(paid.get("reported", false)):
		return {}
	return paid if paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state) else {}


## G1: a challenge started here whose match never began (its START went to the server, then the
## room's start was refused) is forgotten once its room is gone (closed, left): nothing of it is sent
## from here, and the server gives every fee back by itself when nobody played it (NOSTART). While
## its room is open, START may still start it (room_paid_again).
func _forget_unplayed() -> void:
	if paid.is_empty() or not bool(paid.get("started", false)) or bool(paid.get("bound", false)) or bool(paid.get("reported", false)):
		return
	var cloud := _cloud()
	if cloud == null or cloud.in_session or cloud.session_multi or _start_came(cloud):
		return
	if not paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state):
		paid = {}
		paid_changed.emit()


func _mark_started() -> void:
	paid.started = true
	paid.started_ms = Time.get_ticks_msec()
	var scene := get_tree().current_scene if is_inside_tree() else null
	paid.lobby = scene.get_instance_id() if scene else 0
	_beat_t = BEAT_S
	paid_changed.emit()


## A played challenge is forgotten when a lobby opens again after its match (BACK TO ROOM, LOBBY).
func _forget_played() -> void:
	if paid.is_empty() or not bool(paid.get("started", false)) or not _lobby_shown():
		return
	if get_tree().current_scene.get_instance_id() != int(paid.get("lobby", 0)):
		paid = {}
		paid_changed.emit()


## The paid challenge of the room this phone is in now, before its START ({} for a free room).
func room_paid(cloud: Cloud) -> Dictionary:
	if paid.is_empty() or bool(paid.get("started", false)) or cloud == null:
		return {}
	return paid if paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state) else {}


## POST /v1/t/<tid>/invite (the host's INVITE ALL ONLINE, once): done(ok, data, err); "invited"
## (already done) counts as done.
func invite_all(done := Callable()) -> void:
	if paid.is_empty():
		return
	var tid := String(paid.tid)
	request("POST", "/v1/t/%s/invite" % tid, {}, func(ok: bool, data: Dictionary, err: String) -> void:
		if (ok or err == "invited") and String(paid.get("tid", "")) == tid:
			paid.invited = true
		if done.is_valid():
			done.call(ok, data, err))


## The roster START sends: the room's seated players [{id, team}] (team 0 BLUE, 1 ORANGE), in their
## places' order, at most `size` a team.
static func roster_from(members: Array, size: int) -> Array:
	var seated: Array = []
	for m: Variant in members:
		if m is Dictionary and String((m as Dictionary).get("id", "")) != "" and int((m as Dictionary).get("team", -1)) in [0, 1]:
			seated.append(m)
	seated.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.get("slot", 0)) < int(b.get("slot", 0)))
	var out: Array = []
	var per := [0, 0]
	for d: Dictionary in seated:
		var team := int(d.team)
		if per[team] < size:
			per[team] += 1
			out.append({"id": String(d.id), "team": team})
	return out


## The names of the players "unpaid" names (`ids`), from the room's members.
static func unpaid_names(ids: Variant, members: Array) -> String:
	var names := PackedStringArray()
	if ids is Array:
		for id: Variant in ids:
			var who := "PLAYER"
			for m: Variant in members:
				if m is Dictionary and String((m as Dictionary).get("id", "")) == String(id):
					who = String((m as Dictionary).get("name", "PLAYER"))
			names.append(who)
	return ", ".join(names)


## POST /v1/t/<tid>/start (the host's START in a paid room) with the roster: on ok the challenge is
## started (its pot held) and done(ok, data, err) starts the match; "unpaid": data.ids.
func start_challenge(roster: Array, done := Callable()) -> void:
	if paid.is_empty():
		return
	var tid := String(paid.tid)
	request("POST", "/v1/t/%s/start" % tid, {"roster": roster}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_take_coins(data)      # (the host's own fee is taken now, at START)
		if ok and String(paid.get("tid", "")) == tid and not bool(paid.get("started", false)):
			paid.players = roster.size()
			_mark_started()
		if done.is_valid():
			done.call(ok, data, err))


func _beat(delta: float) -> void:
	if paid.is_empty() or not bool(paid.get("started", false)) or bool(paid.get("reported", false)) or _lobby_shown() \
			or not paid_match_now():
		return
	if bool(paid.get("beat_over", false)):
		return
	if Time.get_ticks_msec() - int(paid.get("started_ms", 0)) > MATCH_MAX_MS:
		return
	_beat_t -= delta
	if _beat_t <= 0.0:
		_beat_t = BEAT_S
		var tid := String(paid.tid)
		request("POST", "/v1/t/%s/beat" % tid, {}, func(ok: bool, data: Dictionary, err: String) -> void:
			if beat_ends(ok, data, err) and String(paid.get("tid", "")) == tid:
				paid.beat_over = true)


## Whether a /beat answer ends the beats: the challenge no longer "started" (decided, refunded), or
## this phone not one of its roster's (403 "player"), or the challenge gone (404 "none").
static func beat_ends(ok: bool, data: Dictionary, err: String) -> bool:
	if ok:
		return String(data.get("state", "started")) != "started"
	return err in ["state", "player", "none", "closed"]


## Whether the paid challenge started and its result is still to be sent. Only its own match sends
## it (paid_match_now: the results screen then reports it and shows the outcome line).
func result_due() -> bool:
	return not paid.is_empty() and bool(paid.get("started", false)) and not bool(paid.get("reported", false))


## The side a results screen reports as the winner (win_team): this player's side (`my_team`, 0
## BLUE, 1 ORANGE) when it won, the other when it lost; -1 for a draw, no result, or a match this
## phone's Guard voided (its vote is dropped anyway: cheat).
static func win_team(won: bool, draw: bool, invalid: bool, my_team: int) -> int:
	if invalid or draw or not my_team in [0, 1]:
		return -1
	return my_team if won else 1 - my_team


## The outcome line of a paid challenge: the prize this player won (in diamonds: WON_FMT), ENTRY
## LOST, the fee back (REFUND_FMT), or WAITING_LINE while it is not decided. state: the challenge's ("open", "started", "done",
## "refunded"), outcome its {win_team, prize_each, winners, why} ({} before), my_st this player's
## entry ("won", "lost", "refunded", ...; "" when not known), my_prize what it won (GET /v1/t/<tid>'s
## me.prize: one winner may get the coins a share leaves over; -1 when not known: prize_each).
static func outcome_line(state: String, outcome: Dictionary, my_st: String, me_id: String, fee: int, my_prize := -1) -> String:
	var winners: Array = outcome.get("winners", []) if outcome.get("winners") is Array else []
	if state == "refunded" or my_st == "refunded" or (not outcome.is_empty() and int(outcome.get("win_team", -1)) == -1):
		return REFUND_FMT % fee
	if my_st == "won" or (state == "done" and winners.has(me_id)):
		return WON_FMT % (my_prize if my_prize > 0 else int(outcome.get("prize_each", 0)))
	if my_st == "lost" or state == "done":
		return "ENTRY LOST"
	return WAITING_LINE


## POST /v1/t/<tid>/result with this phone's view of the end, then the outcome line: on_line(text)
## with WAITING_LINE at once, the line once the server has decided (at /result, or by GET
## /v1/t/<tid> up to RESULT_TRIES times, RESULT_GAP_S apart), LATER_LINE after the last read. A
## /result the server did not answer is sent again (result_out) until it has it; the lines stay those of
## the first one.
func report_result(win: int, cheat: bool, on_line: Callable) -> void:
	if not result_due() or not paid_match_now():
		return                           # (G1: never a match against the bot or PLAY WITHOUT INTERNET)
	paid.reported = true
	var tid := String(paid.tid)
	var fee := int(paid.fee)
	var cloud := _cloud()
	var me := cloud.my_id if cloud else ""
	on_line.call(WAITING_LINE)
	result_out[tid] = {"body": {"win_team": win, "cheat": cheat}, "me": me, "tries": 0, "at": -1, "out": false}
	_send_result(tid, func(ok: bool, data: Dictionary, _err: String) -> void:
		var oc: Dictionary = data.get("outcome", {}) if data.get("outcome") is Dictionary else {}
		if ok and bool(data.get("settled", false)) and not oc.is_empty():
			var line := outcome_line("refunded" if int(oc.get("win_team", -1)) == -1 else "done", oc, "", me, fee)
			if on_line.is_valid():
				on_line.call(line)
			if line.ends_with("WON"):
				_read_prize(tid, fee, me, on_line)     # (this player's own prize: a share's leftover coins)
			return
		_read_outcome(tid, fee, me, RESULT_TRIES, on_line))


## POST /v1/t/<tid>/result of the vote result_out keeps for `tid` (one out at a time), then done(ok, data,
## err). A 200 or a RESULT_FINAL answer takes the vote out (the server has it, or never will); any other
## sets its next try RESULT_RESEND_S later, and after the last of them none until the app comes back to
## the foreground (_results_again). A 200's coins are taken (a prize: the coins that came are diamonds).
func _send_result(tid: String, done := Callable()) -> void:
	var out: Dictionary = result_out[tid]
	out.out = true
	request("POST", "/v1/t/%s/result" % tid, out.body, func(ok: bool, data: Dictionary, err: String) -> void:
		out.out = false
		if not is_same(result_out.get(tid), out):
			pass                         # (DELETE MY DATA meanwhile: that account's votes went with it)
		elif ok or err in RESULT_FINAL:
			result_out.erase(tid)
		else:
			var tries := int(out.tries)
			out.tries = tries + 1
			out.at = Time.get_ticks_msec() + int(float(RESULT_RESEND_S[tries]) * 1000.0) if tries < RESULT_RESEND_S.size() else -1
		if ok:
			var oc: Dictionary = data.get("outcome", {}) if data.get("outcome") is Dictionary else {}
			var won: bool = bool(data.get("settled", false)) and oc.get("winners") is Array and (oc.winners as Array).has(String(out.me))
			_take_coins(data, "coins", false, won)       # (a prize: the coins that came are diamonds)
		if done.is_valid():
			done.call(ok, data, err))


## Every frame (_process): the kept votes whose time came (result_out) go again, one /result each.
func _resend_results(now_ms: int) -> void:
	if result_out.is_empty():
		return
	for tid: String in result_out.keys():
		var out: Variant = result_out.get(tid)
		if out is Dictionary and not bool(out.out) and int(out.at) >= 0 and now_ms >= int(out.at):
			_send_result(tid)


## The app is back in the foreground: every kept vote goes again at once (the next frame), with its
## RESULT_RESEND_S tries anew.
func _results_again() -> void:
	for out: Dictionary in result_out.values():
		if not bool(out.out):
			out.tries = 0
			out.at = 0


## GET /v1/t/<tid> once, at once: the outcome line again with this player's own prize (me.prize).
func _read_prize(tid: String, fee: int, me: String, on_line: Callable) -> void:
	request("GET", "/v1/t/%s" % tid, null, func(ok: bool, data: Dictionary, _err: String) -> void:
		var line := page_line(data, me, fee) if ok else WAITING_LINE
		if line != WAITING_LINE and on_line.is_valid():
			on_line.call(line))


## The outcome line of a GET /v1/t/<tid> answer ({t, players, me}).
static func page_line(data: Dictionary, me: String, fee: int) -> String:
	var t: Dictionary = data.get("t", {}) if data.get("t") is Dictionary else {}
	var mine: Dictionary = data.get("me", {}) if data.get("me") is Dictionary else {}
	var oc: Dictionary = t.get("outcome", {}) if t.get("outcome") is Dictionary else {}
	return outcome_line(String(t.get("state", "")), oc, String(mine.get("st", "")), me, fee, int(mine.get("prize", -1)))


func _read_outcome(tid: String, fee: int, me: String, tries: int, on_line: Callable) -> void:
	if not on_line.is_valid():
		return
	if tries <= 0 or not is_inside_tree():
		on_line.call(LATER_LINE)
		return
	get_tree().create_timer(RESULT_GAP_S).timeout.connect(func() -> void:
		if not on_line.is_valid():
			return
		request("GET", "/v1/t/%s" % tid, null, func(ok: bool, data: Dictionary, _err: String) -> void:
			var line := page_line(data, me, fee) if ok else WAITING_LINE
			if line != WAITING_LINE:
				if on_line.is_valid():
					on_line.call(line)
				return
			_read_outcome(tid, fee, me, tries - 1, on_line)))


# ---------------------------------------------------------------- invites

## Takes /v1/lobby's invites: new ones (never one shown before) go first in `invites`.
func take_invites(list: Variant) -> void:
	if not list is Array:
		return
	var added := false
	for c: Variant in list:
		var card := clean_card(c)
		if card.is_empty() or _seen.has(String(card.tid)):
			continue
		_seen[String(card.tid)] = true
		invites.push_front(card)
		added = true
	if added:
		invites.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.invited) > int(b.invited))
		invites_changed.emit()


## Whether an invite may show now: somebody else's challenge (never this phone's own, never a
## blocked host's), PAID CHALLENGE INVITES on, this phone free (not in a room, a group, a search or
## a match: `busy`), and its INVITE ALL less than INVITE_TTL_MS ago (`now_ms`: the server's clock).
static func invite_shows(card: Dictionary, me: String, blocked: bool, on: bool, busy: bool, now_ms: int) -> bool:
	if not on or busy or blocked or card.is_empty():
		return false
	var host := String(card.get("host", ""))
	if host == "" or host == me:
		return false
	var at := int(card.get("invited", 0))
	return at <= 0 or now_ms - at <= INVITE_TTL_MS


## The invite to show now ({} none): the first of `invites` that may show (invite_shows), taken off
## the list; invites that can never show any more (too old, muted, blocked, own) go too.
func next_invite(busy: bool) -> Dictionary:
	var cloud := _cloud()
	var me := cloud.my_id if cloud else ""
	var on := bool(Game.settings.get("paid_invites", true))
	var now_ms := Cloud.unix_ms() + server_offset
	var keep: Array = []
	var found := {}
	for card: Dictionary in invites:
		var blocked := Game.is_blocked(String(card.host))
		if not on or blocked or String(card.host) == me or not invite_shows(card, me, false, true, false, now_ms):
			continue                     # (never: dropped)
		if found.is_empty() and invite_shows(card, me, blocked, on, busy, now_ms):
			found = card
		else:
			keep.append(card)
	if keep.size() != invites.size():
		invites = keep
		invites_changed.emit()
	return found
