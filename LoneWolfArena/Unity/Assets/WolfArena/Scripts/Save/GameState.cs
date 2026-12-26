// CONTRACT (data lane fills it): Assets/WolfArena/Scripts/Save/GameState.cs, assembly WolfArena.Save (engine-free).
// The data half of autoload/game.gd (settings v12, profile v3, friends, blocks, records, the HUD layout file),
// reading and writing the Godot game's own files byte-compatibly; autoload/guard.gd (the save signer) is Guard.cs.
// The engine half of game.gd (scene changes, colours, graphics levels, vibration calls) lives in App / UI and
// uses this. Members mirror game.gd (snake_case -> PascalCase); add the rest the same way.
//
// Data lane, ported from autoload/game.gd at the pin 19eeff1 (Tools/ported_from/data.txt). Done: the settings half
// (STEP 1d: the constants, _ready's settings load, _merge_into, _apply_saved_settings, _migrate_settings,
// reset_settings, _sanitize_settings, save_settings, persist_settings, write_json, the mode / team_size / practice /
// duel accessors, vibration_on, fps_options_for, crosshair_scale), CarryOver (PLAN 2.5 b, c), which replaces
// read_json's start-fresh-over-it for every lane, and the profile half (STEP 1e: its constants, _ready's profile load
// with the carry-over guards in place of keep-only-the-name-and-save, _apply_saved_profile, _migrate_profile,
// _sanitize_profile with _history_entry, _count, _flag, _player_map, _id_list and _blocked_list, save_profile, the
// friends and blocks, count_match, record_match, _mode_counts, team_mate_name, level, level_progress, clean_name,
// clean_text, _fold_letter, random_name, mode_name, rounds_to_win, team_type, set_team_type, is_player_id,
// avatar_ids, mark), with what the carry-over rules add: ProfileVerified and ProfileToShare (a profile that did not
// verify never leaves the phone), CarryOver.EraseCopies and AfterDeleteMyData (DELETE MY DATA leaves no quarantine
// copy), CarryOver.EraseSnapshot with ISnapshotKeeper (nor the snapshot of the Godot files: the decision of
// 10 Dec 2026). hud_layout and save_hud_layout are the hud lane's (HudLayout, LoadHudLayout, SaveHudLayout: the file's
// carry-over guards as the settings'; the layout's meaning is HudLayout.cs, hud_layout.gd). Goldens: Goldens/Save/settings/, profile/,
// game_constants.json, names.json (make_save.gd, Godot 4.7.2); tests: Tests/Save/CarryOverTests.cs,
// SettingsConstantsTests.cs, SettingsTests.cs, ProfileTests.cs, ProfileRulesTests.cs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Save
{
    public sealed partial class GameState
    {
        public const string SETTINGS_PATH = "user://settings.json";
        public const string PROFILE_PATH = "user://profile.json";
        public const string HUD_PATH = "user://hud_layout.json";
        /// The two modes START plays (the setting "mode", see Mode), both on the one map CARGO CAGE: TRAINING GROUND
        /// is 1 vs a bot (EASY, NORMAL, HARD; DUO / SQUAD with bot teammates), LONE WOLF online against real players.
        /// TRAINING GROUND is the default: on a new install START plays a bot match (the CI emulator test taps START
        /// and expects one).
        public static readonly ReadOnlyDictionary<string, string> MODE_NAMES = Texts(
            "training", "TRAINING GROUND", "lonewolf", "LONE WOLF");
        public const string DEFAULT_MODE = "training";
        /// What the profile counts matches as (CAREER's rows, HISTORY's "mode", the arena's "mode_id"): the two modes
        /// above, then LONE WOLF's DUO and SQUAD. TRAINING GROUND's DUO and SQUAD count as TRAINING GROUND.
        public static readonly ReadOnlyDictionary<string, string> RECORD_MODES = Texts(
            "training", "TRAINING GROUND", "lonewolf", "LONE WOLF", "duo", "LONE WOLF DUO", "squad", "LONE WOLF SQUAD");
        /// [Unity only] The big map (Game/Bay): counted beside RECORD_MODES, the Godot game's own four; it is in a profile's "modes"
        /// once a match there was counted. HISTORY keeps the place and how many they were.
        public const string BAY_MODE = "bay", BAY_NAME = "MONSOON BAY";
        public static bool IsRecordMode(string m) => m != null && (m == BAY_MODE || RECORD_MODES.ContainsKey(m));
        /// CAREER's rows, in their order.
        public static readonly ReadOnlyCollection<string> CAREER_MODES = Array.AsReadOnly(new[] { "training", "lonewolf", "duo", "squad", BAY_MODE });
        /// DUO / SQUAD between two phones: the release's off switch (false hides the TEAM bar).
        public const bool TEAMS_ONLINE = true;
        /// A match is first to ROUNDS_TO_WIN rounds; a custom room sets its own (RoundsToWin).
        public const int ROUNDS_TO_WIN = 5;
        public const int SETTINGS_VERSION = 13;

        /// game.gd DEFAULT_SETTINGS, in its order (a new install's settings; Settings starts as a copy of these).
        /// Ints are long, as Godot's.
        public static readonly ReadOnlyDictionary<string, object> DEFAULT_SETTINGS = Values(
            "settings_version", (long)SETTINGS_VERSION,
            "mode", DEFAULT_MODE,
            "graphics", 1L,
            "graphics_auto", true,         // the game picks the graphics level for the phone (see AUTO graphics)
            "graphics_auto_done", false,   // AUTO has measured this phone (until then the next lobby or match does)
            "fps", 60L,
            "sens_general", 65L,           // the look sensitivities, 0..200 (Player.LOOK: the reference's scale and defaults)
            "sens_reddot", 85L,
            "sens_2x", 65L,                // aiming through a 2x scope (Player.sens_key)
            "sens_sniper", 75L,
            "sens_freelook", 65L,          // free look (the eye button)
            "dynamic_joystick", true,      // the stick follows the thumb (the reference's default) or stays put
            // Vibration (vibrate(), VIBRATE_KEYS), the reference's rows and defaults: in a match (CONTROLS) an enemy's
            // footsteps close by, taking damage, shooting (heavy shots, a kill); out of a match (ONLINE) a duel
            // challenge or a friend request in the lobby.
            "vibrate_footsteps", true,
            "vibrate_damage", false,
            "vibrate_shooting", false,
            "vibration", true,
            "aim_precision", 0L,           // aim assist: 0 always, 1 not while aiming down a sight, 2 never (Player.assist_allowed)
            "left_fire", 1L,               // the left fire button: 0 always, 1 only while aiming (default, v8), 2 off (HUD.LEFT_FIRE_OFF)
            "reload_button", true,         // the RELOAD button up and left of FIRE (HUD)
            "switch_button", true,         // the SWITCH button left of the weapon panel: gun <-> fists
            "reload_on_crosshair", true,   // the reload's progress ring on the crosshair
            "hold_fire_scope", true,       // sniper rifles: holding FIRE looks through the scope, letting go fires
            "freelook_button", false,      // the free look (eye) button: off, as the reference ships it
            "run_mode", 2L,                // sprint: 0 TAP (the sprint button), 1 DRAG (push the stick past its ring), 2 MIXED (both)
            "visual_effects", true,        // muzzle / explosion lights and full particle bursts (Effects.configure)
            "minimap_turns", true,         // the minimap turns with the view (the player's arrow up) or stays north up (HudMinimap)
            "vol_sfx", 90L,
            "vol_music", 45L,
            "vol_voice", 80L,              // the other players' voice (NetVoice, bus "Voice"): SOUND > VOICE CHAT > VOICE
            // Voice (NetVoice), as the reference: the speaker plays everyone, the mic is off until picked.
            "mic_mode", 0L,                // MIC MODE: NetVoice.OFF, ALL (everyone in the match / room / group), GROUP (teammates)
            "speaker_mode", 1L,            // SPEAKER: NetVoice.OFF, ALL, GROUP
            "push_to_talk", false,         // PUSH TO TALK: the mic sends only while TALK is held
            "difficulty", 1L,
            "last_pick", "ar",
            "team_size", 1L,               // SOLO 1, DUO 2, SQUAD 4: the team size START plays (TeamSize)
            "practice", false,             // the target dummy for the match the mode page's TRAINING button starts (Practice)
            "duel", false,                 // LONE WOLF's team type DUEL instead of SOLO: 1 vs 1 against the friend in the group (Duel)
            // ONLINE (SettingsPanel's tab, scripts/settings_online.gd)
            "chat", true,                  // chat in an online match (NetChat)
            "friend_chat", true,           // FRIENDS CHAT: true friends only, false off
            "show_career", true,           // SHOW MY CAREER: the player card carries a career summary (Cloud card v3)
            "challenges_from", 0L,         // DUEL CHALLENGES FROM: CHALLENGES_EVERYONE, _FRIENDS, _NOBODY (Cloud.challenge_allowed)
            "team_status", 1L,             // the social panel's status (LobbySocial): 0 JOIN ME ANYTIME, 1 ONLINE, 2 BUSY
            "team_fill", true,             // the TEAM panel's FILL EMPTY PLACES: a DUO / SQUAD START finds players for the empty places
            "friend_requests", true,       // FRIEND REQUESTS: off, Cloud ignores them (never shown, never answered)
            "direct_connect", true,        // DIRECT CONNECTION: the match state straight to the other phone (NetDirect)
            "paid_invites", true,          // PAID CHALLENGE INVITES: other hosts' INVITE ALL ONLINE pops up in the lobby (LobbyCoins)
            // Round 8, the match (SETTINGS > IN-MATCH > CONTROLS / INFORMATION)
            "wall_quick", true,            // QUICK WALL: one tap on WALL places the shield wall at once (Player.use_shield)
            "gunshot_alerts", true,        // GUNSHOT ALERTS: marks toward unseen shooters within 60 m (HUD)
            "kill_badges", true,           // KILL STREAK BADGES: the elimination badge and streak words (HUD)
            "damage_numbers", true,        // DAMAGE NUMBERS (fixed on until v8; INFORMATION's one hit switch since v12)
            "dynamic_crosshair", true,     // CROSSHAIR DYNAMIC (widens with the spread) / FIXED (fixed on until v8)
            // (v12, 1.14: the hit marker, its colours and ring style, the hit sound, the number style and colours and the
            // damage direction are one fixed look, HudHits: no settings. REMOVED_V12 names the keys they had.) [sp-release]
            // v13, this game's own rows (not in game.gd 1.14, which had dropped the first)
            "enemy_outline", true,         // ENEMY OUTLINE: the thin line round enemies in sight (CharacterModel.Line.cs)
            "team_names", true,            // TEAM-MATE NAMES: the tags over team-mates in DUO / SQUAD (HudTeam)
            "auto_calls", true,            // AUTO CALLS: DOWN HERE, THANKS and ONE DOWN go out by themselves online (HUD.Down.cs, HudNet.Auto.cs)
            "kill_feed_full", true,        // KILL MESSAGES: FULL (who, how, whom, the gun) / SHORT (who and whom) (HUD.FeedParts)
            "scoreboard_hold", false,      // SCOREBOARD: a TAP on the score opens and closes it / it stands while the score is held (HUD)
            "bay_landing", -1L,            // MONSOON BAY: the landing chosen last (BayMatch.Choose; -1: none yet)
            "vibrate_enemy_shots", false); // ENEMY GUN SHOTS: a light buzz when an enemy fires within 60 m (HUD.ShotHeard)
        /// Round 8's on / off settings (checked like BOOL_SETTINGS).
        public static readonly ReadOnlyCollection<string> BOOL_SETTINGS_R8 = Array.AsReadOnly(new[] {
            "wall_quick", "gunshot_alerts", "kill_badges", "damage_numbers", "dynamic_crosshair", "practice", "duel",
            "enemy_outline", "team_names", "auto_calls", "kill_feed_full", "scoreboard_hold", "vibrate_enemy_shots" });
        /// game.gd REMOVED_V12: the settings of 1.13's HIT FEEDBACK page (v11) that v12 drops: the look they chose is
        /// fixed now, as their defaults were (the X alone, white, a headshot yellow, a kill red; FLOAT numbers, yellow, a
        /// headshot's red; the hit sound and the damage direction on; the outline's colour is one too, its switch is back in
        /// v13 and an older file's choice counts). An older file's values are
        /// dropped at the load, whatever they were (MigrateSettings); game.gd's merge drops any key it does not know in
        /// any case, so a newer or hand-edited file cannot bring one back, and LoadSettings never keeps one as an
        /// unknown key (PLAN 2.5c keeps the keys of a newer game, not the ones an older version left). [sp-release]
        public static readonly ReadOnlyCollection<string> REMOVED_V12 = Array.AsReadOnly(new[] {
            "hit_ring", "outline_color", "hit_marker", "hit_marker_color", "headshot_color",
            "hit_sound", "damage_color", "damage_style", "damage_direction" });
        /// The values of the setting challenges_from (SettingsOnline shows them in this order).
        public const long CHALLENGES_EVERYONE = 0;
        public const long CHALLENGES_FRIENDS = 1;
        public const long CHALLENGES_NOBODY = 2;
        /// Behaviour that is not a setting (the settings screen keeps to what the reference offers, plus what the
        /// owner asked for): always these values, whatever an older settings file says. Version 6 made two settings
        /// of version 5 fixed again: there is no FPS counter (the screenshot tours turn show_fps on in memory) and a
        /// drag that starts on FIRE turns at the view's own sensitivity (sens_fire 100 %, Player).
        public static readonly ReadOnlyDictionary<string, object> FIXED_SETTINGS = Values("show_fps", false, "sens_fire", 100L);
        /// Settings that FIXED_SETTINGS held until version 4, whatever the file said: a file from then has no say in
        /// them, they start from their defaults (what version 4 played with).
        public static readonly ReadOnlyCollection<string> FIXED_UNTIL_V4 = Array.AsReadOnly(new[] {
            "show_fps", "vibration", "crosshair_color", "crosshair_size", "sens_fire" });
        /// The master volume of version 5 (dropped in version 6): one a player left here is not folded into the other
        /// volumes (MigrateSettings).
        public const long OLD_MASTER_DEFAULT = 85;
        /// The settings version 6 dropped that are not FIXED_SETTINGS: game.gd's merge drops them, and MigrateSettings
        /// erases them from an older file, so they are not kept as unknown keys and written back (PLAN 2.5c keeps
        /// the keys of a newer game, not the ones an older version left).
        public static readonly ReadOnlyCollection<string> DROPPED_IN_V6 = Array.AsReadOnly(new[] {
            "crosshair_color", "crosshair_size", "vol_master" });
        /// Valid ranges of the numeric settings ([low, high], in game.gd's order). Values outside them (an edited or
        /// corrupted settings file) are clamped on load and on save, so nothing can index past a list or overdrive a
        /// value. (v12 dropped the hit look's colour and style ranges with their settings, REMOVED_V12.)
        public static readonly ReadOnlyDictionary<string, ReadOnlyCollection<long>> SETTING_RANGES = Ranges(
            "graphics", 0, 3, "sens_general", 0, 200, "sens_reddot", 0, 200, "sens_2x", 0, 200,
            "sens_sniper", 0, 200, "sens_freelook", 0, 200, "vol_sfx", 0, 100, "vol_music", 0, 100,
            "difficulty", 0, 2, "aim_precision", 0, 2, "left_fire", 0, 2, "run_mode", 0, 2,
            "vol_voice", 0, 100, "mic_mode", 0, 2, "speaker_mode", 0, 2,
            "challenges_from", CHALLENGES_EVERYONE, CHALLENGES_NOBODY, "team_status", 0, 2, "team_size", 1, 4);
        /// On/off settings: anything but true or false falls back to the default.
        public static readonly ReadOnlyCollection<string> BOOL_SETTINGS = Array.AsReadOnly(new[] {
            "graphics_auto", "graphics_auto_done", "dynamic_joystick", "vibrate_footsteps", "vibrate_damage",
            "vibrate_shooting", "vibration", "visual_effects", "reload_button", "switch_button", "reload_on_crosshair",
            "hold_fire_scope", "freelook_button", "chat", "friend_chat", "show_career", "push_to_talk", "friend_requests",
            "direct_connect", "minimap_turns", "team_fill", "paid_invites" });
        /// What each kind of buzz needs on: the reference's vibration rows (CONTROLS) and, out of a match, the lobby's
        /// (ONLINE).
        public static readonly ReadOnlyDictionary<string, string> VIBRATE_KEYS = Texts(
            "footsteps", "vibrate_footsteps", "damage", "vibrate_damage", "shooting", "vibrate_shooting", "lobby", "vibration",
            "enemy_shots", "vibrate_enemy_shots");
        /// Every frame rate the setting can hold; the settings offer those the screen can show (FpsOptionsFor).
        public static readonly ReadOnlyCollection<long> FPS_OPTIONS = Array.AsReadOnly(new[] { 30L, 60L, 90L, 120L });
        /// The crosshair's scale: the size the HUD drew before version 5 made it a setting (version 6 made it fixed
        /// again, white like the reference's; it turns red on an enemy).
        public const double CROSSHAIR_SCALE = 1.05;
        public static readonly ReadOnlyCollection<string> DIFFICULTY_NAMES = Array.AsReadOnly(new[] { "EASY", "NORMAL", "HARD" });
        public static readonly ReadOnlyCollection<string> GRAPHICS_NAMES = Array.AsReadOnly(new[] { "LOW", "MEDIUM", "HIGH", "EXTREME" });
        public const int XP_PER_LEVEL = 500;
        public const int PROFILE_VERSION = 3;
        /// A new player's profile (game.gd DEFAULT_PROFILE, in its order). Loading keeps only these keys, with these
        /// value types (MergeInto), so every key a save may hold is listed here; the HMAC signature covers the whole
        /// dictionary. Player ids are the 32 hex characters of Cloud.my_id. The profile page (LobbyProfile) shows them:
        /// CAREER the counters, HISTORY "history", NAME CARD the avatar, banner and signature, BLOCKED "blocked". Ints
        /// are long, as Godot's; Profile starts as a copy (DefaultProfile()). Four keys more are this game's own
        /// (MUTED_KEY, EMOTES_KEY, VICTORY_EMOTE_KEY, BOT_ROUNDS_KEY): they are not here, as a profile has each only while it says something;
        /// every other one is the Godot game's, byte for byte.
        public static readonly ReadOnlyDictionary<string, object> DEFAULT_PROFILE = Values(
            "profile_version", (long)PROFILE_VERSION,
            "name", "ROOKIE", "bundle", "default", "matches", 0L, "wins", 0L, "kills", 0L, "xp", 0L,
            "name_set", false,             // false until the player chose a name (also on installs from before the prompt)
            "guest_ok", false,             // the guest login was passed (version 1 profiles: whoever had chosen a name)
            "created", 0L,                 // unix time of the profile's first save (0: never saved)
            "avatar", "emblem",            // profile picture: the emblem, a drawn one or an outfit's portrait (AvatarIds)
            "banner", "default",           // name card background (BANNERS)
            "signature", "",               // a line under the name: CleanName characters, SIGNATURE_MAX at most
            "lobby_pose", "",              // WARDROBE > LOBBY POSE: a LOBBY_POSES value, "" = the game's own (AT EASE) [sp-coins]
            "victory_pose", "",            // WARDROBE > VICTORY POSE: a VICTORY_POSES clip, "" = the game's own choice
            // Lifetime numbers of counted matches, like Fighter.stats: shots and hits per trigger pull, headshots = hits
            // with a head pellet, damage dealt in HP, time_played in seconds.
            "deaths", 0L, "headshots", 0L, "damage", 0L, "shots", 0L, "hits", 0L, "rounds_won", 0L, "rounds_lost", 0L,
            "time_played", 0L,
            "modes", Values(
                "training", Values("matches", 0L, "wins", 0L, "kills", 0L),
                "lonewolf", Values("matches", 0L, "wins", 0L, "kills", 0L),
                "duo", Values("matches", 0L, "wins", 0L, "kills", 0L),
                "squad", Values("matches", 0L, "wins", 0L, "kills", 0L)),
            "friends", Values(),           // id -> {"name"}: players who accepted a friend request (online)
            "friend_in", Values(),         // id -> {"name", "t"}: friend requests to answer (t: unix time)
            "friend_out", Values(),        // id -> {"name", "t"}: friend requests sent, not answered yet
            // ids: friend requests taken back while offline (a block): the relay's waiting copy is deleted at the next
            // connection (Cloud.withdraw_request)
            "withdrawn", NoItems(),
            "recent", NoItems(),           // [{"id", "name", "t"}]: the latest online opponents, newest first
            // [{"id", "name" ("" when unknown), "t"}]: blocked players, oldest first; their invites and friend requests
            // are ignored (see Block)
            "blocked", NoItems(),
            // The last counted matches, newest first (RecordMatch, MAX_HISTORY at most): [{"result" (won, lost, draw,
            // left: quit with QUIT MATCH, a defeat, or ended: a team match the host left, no win, no loss), "mode"
            // (RECORD_MODES), "enemy" (name), "id" (an online opponent's id, else ""), "score" and "enemy_score"
            // (rounds), "kills", "damage", "headshots", "t" (unix time)}]; a DUO / SQUAD match also keeps "size" (2 |
            // 4), "bots" (how many fighters were bots) and "with" (the friend on this player's team, "" when none).
            "history", NoItems());
        /// The poses WARDROBE offers. LOBBY POSE: "" the game's own (AT EASE: CharacterClips.EASY; in the Godot game STAND TALL, up
        /// to its 1.13 a random gesture now and then), "random" a random gesture now and then, "lobby_stance" STAND TALL (not in
        /// the Godot game, whose own it was), else a gesture clip (WardrobeRules.LobbyPoseClip: game.gd lobby_pose_clip). VICTORY POSE: "" the
        /// game's own choice, else a clip. An unknown value reads as "" (an older game reads "random" so). game.gd
        /// LOBBY_POSES past the pin (RANDOM, 1.14): Goldens/Save/wardrobe_save.json (make_wardrobe_save.gd) holds it, and
        /// _sanitize_profile and a signed profile that keep it; game_constants.json keeps the pin's list.
        public static readonly ReadOnlyCollection<string> LOBBY_POSES = Array.AsReadOnly(new[] { "", "random", "lobby_hip", "lobby_shift", "lobby_look", "lobby_stance" });
        public static readonly ReadOnlyCollection<string> VICTORY_POSES = Array.AsReadOnly(new[] { "", "victory", "victory_pose" });
        /// Lifetime counters (whole numbers, 0..COUNTER_MAX) and the ones kept per mode (in "modes").
        public static readonly ReadOnlyCollection<string> PROFILE_COUNTERS = Array.AsReadOnly(new[] {
            "matches", "wins", "kills", "xp", "deaths", "headshots", "damage", "shots", "hits", "rounds_won", "rounds_lost",
            "time_played" });
        public static readonly ReadOnlyCollection<string> MODE_COUNTERS = Array.AsReadOnly(new[] { "matches", "wins", "kills" });
        public const long COUNTER_MAX = 1000000000;
        public const long UNIX_MAX = 4102444800;      // 2100-01-01: the latest time a profile entry may carry
        public const int NAME_MAX = 14;
        /// [Unity only] The longest name of a map HISTORY keeps.
        public const int MAP_NAME_MAX = 24;
        public const int SIGNATURE_MAX = 30;
        public const int MAX_FRIENDS = 50;
        public const int MAX_REQUESTS = 50;            // each of friend_in and friend_out
        public const int MAX_RECENT = 20;
        public const int MAX_BLOCKED = 200;            // (game.gd: 50) with MatchMeeting.BLOCKED_MAX and the servers' limit
        /// [Unity only] The profile's "muted": [{"id", "name" ("" when unknown), "t"}], the muted players, oldest first, as
        /// "blocked" holds the blocked ones (Mute). It is there only while somebody is muted. A build older than it (the
        /// Godot game too) reads such a file as any other: the profile's version is the same and the signature covers it;
        /// an older Unity build keeps the key it does not know and writes it back.
        internal const string MUTED_KEY = "muted";
        /// [Unity only] The profile's "emotes": which emote lies in which field of the wheel (Core.Rules' EmoteWheel.Write: the
        /// eight ids in the fields' order). It is there only when the player laid them otherwise than the game does.
        internal const string EMOTES_KEY = "emotes";
        /// [Unity only] The profile's "bot_rounds": the rounds won against bots as far as BotLadder counts them, or
        /// BotLadder.PICKED once the player has picked a bot's level himself. It is there only while it is not 0.
        internal const string BOT_ROUNDS_KEY = "bot_rounds";
        public const int MAX_MUTED = 200;
        public const int MAX_HISTORY = 20;
        public static readonly ReadOnlyCollection<string> HISTORY_RESULTS = Array.AsReadOnly(new[] { "won", "lost", "draw", "left", "ended" });
        /// The name card backgrounds, in the order of their art assets/ui/banners/banner_<n>.png (EMBER RIDGE, GOLD
        /// RUSH, HIVE, CONTOUR, SHARDS, SCOPE, NIGHT ALPHA, BLOOD MOON, THUNDERHEAD, AURORA, OVERDRIVE, CHAMPION). New
        /// ones go at the end: ids are saved and sent to other players, and a game that does not know one shows the
        /// first card ("default") instead.
        public static readonly ReadOnlyCollection<string> BANNERS = Array.AsReadOnly(new[] {
            "default", "gold_rush", "hive", "contour", "shards", "scope", "night_alpha", "blood_moon", "thunderhead", "aurora",
            "overdrive", "champion" });
        /// The drawn profile pictures, art assets/ui/avatars/<id>.png (their names: SaveTables.AVATAR_NAMES). Never an
        /// outfit's id (those are the outfits' portraits). New ones go at the end: a game that does not know an id
        /// shows the emblem instead.
        public static readonly ReadOnlyCollection<string> AVATAR_ART = Array.AsReadOnly(new[] {
            "night_mask", "howler", "frostbite", "neon_fang", "feral", "claw_mark", "visor", "toxic" });
        /// avatar_ids(), made once (as game.gd's _avatar_ids): the emblem, AVATAR_ART, every outfit's id.
        static readonly ReadOnlyCollection<string> AvatarIdList = MakeAvatarIds();
        /// A plain letter for each accented capital of Latin-1 and Latin Extended-A (FoldLetter): CleanText turns JOSÉ
        /// into JOSE, MÜLLER into MULLER, ß into SS, and drops anything else from U+00C0 on.
        public static readonly ReadOnlyDictionary<string, string> FOLD = Texts(
            "A", "\u00C0\u00C1\u00C2\u00C3\u00C4\u00C5\u0100\u0102\u0104",      // ÀÁÂÃÄÅĀĂĄ
            "C", "\u00C7\u0106\u0108\u010A\u010C",                                // ÇĆĈĊČ
            "D", "\u00D0\u010E\u0110",                                              // ÐĎĐ
            "E", "\u00C8\u00C9\u00CA\u00CB\u0112\u0114\u0116\u0118\u011A",      // ÈÉÊËĒĔĖĘĚ
            "G", "\u011C\u011E\u0120\u0122",                                       // ĜĞĠĢ
            "H", "\u0124\u0126",                                                     // ĤĦ
            "I", "\u00CC\u00CD\u00CE\u00CF\u0128\u012A\u012C\u012E\u0130",      // ÌÍÎÏĨĪĬĮİ
            "J", "\u0134",                                                            // Ĵ
            "K", "\u0136",                                                            // Ķ
            "L", "\u0139\u013B\u013D\u013F\u0141",                                // ĹĻĽĿŁ
            "N", "\u00D1\u0143\u0145\u0147",                                       // ÑŃŅŇ
            "O", "\u00D2\u00D3\u00D4\u00D5\u00D6\u00D8\u014C\u014E\u0150",      // ÒÓÔÕÖØŌŎŐ
            "R", "\u0154\u0156\u0158",                                              // ŔŖŘ
            "S", "\u015A\u015C\u015E\u0160",                                       // ŚŜŞŠ
            "T", "\u0162\u0164\u0166",                                              // ŢŤŦ
            "U", "\u00D9\u00DA\u00DB\u00DC\u0168\u016A\u016C\u016E\u0170\u0172", // ÙÚÛÜŨŪŬŮŰŲ
            "W", "\u0174",                                                            // Ŵ
            "Y", "\u00DD\u0176\u0178",                                              // ÝŶŸ
            "Z", "\u0179\u017B\u017D",                                              // ŹŻŽ
            "AE", "\u00C6", "OE", "\u0152", "SS", "\u00DF", "TH", "\u00DE");        // Æ Œ ß Þ
        // random_name's words (its local FIRST and SECOND).
        static readonly string[] FirstWords = {
            "SWIFT", "SILENT", "IRON", "NEON", "ROGUE", "BLAZE", "STORM", "FROST", "LUCKY", "GHOST", "RAPID", "WILD", "STEEL",
            "NIGHT", "DUSTY", "RED", "GOLD", "SHADOW", "TURBO", "STONE" };
        static readonly string[] SecondWords = {
            "WOLF", "FOX", "HAWK", "VIPER", "TIGER", "RAVEN", "LYNX", "SHARK", "FALCON", "BEAR", "RHINO", "COBRA", "PUMA",
            "BISON", "EAGLE", "JACKAL" };
        // record_match's CAREER counters: [profile counter, the arena result's key] (ResultsScreen.setup()).
        static readonly string[][] Career = {
            new[] { "deaths", "deaths" }, new[] { "headshots", "headshots" }, new[] { "damage", "damage" },
            new[] { "shots", "shots" }, new[] { "hits", "hits" }, new[] { "rounds_won", "score_player" },
            new[] { "rounds_lost", "score_bot" }, new[] { "time_played", "time" } };
        /// DUO / SQUAD. The team sizes START offers: 1 SOLO (the 1 vs 1), 2 DUO, 4 SQUAD.
        public static readonly ReadOnlyCollection<long> TEAM_SIZES = Array.AsReadOnly(new[] { 1L, 2L, 4L });
        /// The team types of the mode card's TEAM box: the sizes' words, and DUEL (LONE WOLF only: 1 vs 1 against the
        /// friend in the group). The player-facing words: TEAM_TYPE_NAMES.
        public static readonly ReadOnlyCollection<string> TEAM_TYPES = Array.AsReadOnly(new[] { "solo", "duo", "squad", "duel" });
        public static readonly ReadOnlyDictionary<string, string> TEAM_TYPE_NAMES = Texts(
            "solo", "SOLO", "duo", "DUO", "squad", "SQUAD", "duel", "DUEL");
        public static readonly ReadOnlyDictionary<long, string> SIZE_TYPES = new ReadOnlyDictionary<long, string>(
            new Dictionary<long, string> { { 1L, "solo" }, { 2L, "duo" }, { 4L, "squad" } });

        readonly IFileStore files;
        readonly IClock clock;
        readonly Guard guard;
        readonly ILog log;
        readonly bool logFromServices;
        GDict settings;
        /// The settings file's keys this version does not know (PLAN 2.5c): never in Settings (as in Godot), written
        /// back as they were read.
        GDict settingsUnknown;
        /// Fail closed: true until LoadAll has read and checked the settings file, so a GameState that has not
        /// loaded, or whose load stopped half way (anything that throws), never writes over it.
        bool settingsReadOnly = true;
        bool settingsNotSavedSaid;
        GDict profile;
        /// The profile file's keys this version does not know (PLAN 2.5c): never in Profile (as in Godot), signed and
        /// written back with it.
        GDict profileUnknown = new GDict();
        /// Fail closed, as the settings: true until LoadAll has read and checked the profile file.
        bool profileReadOnly = true;
        bool profileNotSavedSaid;
        bool noSecretSaid;
        /// False while Profile holds data whose signature failed (ProfileVerified); set false before any of it is
        /// taken in.
        bool profileVerified = true;
        GDict lastResult, teamMatch, roomRules;
        /// game.gd hud_layout (the hud lane's): {} until LoadAll has read hud_layout.json, never null.
        GDict hudLayout;
        /// Fail closed, as the settings: true until LoadAll has read and checked hud_layout.json.
        bool hudLayoutReadOnly = true;
        bool hudLayoutNotSavedSaid;
        readonly HashSet<string> marks = new HashSet<string>(StringComparer.Ordinal);     // _marks

        /// GameState as the game makes it: the log is Services' ILog, looked up each time a line is logged (AppRoot
        /// registers it first, in RegisterPlatform; a GameState made before that logs as soon as it is there). A
        /// release build until RegisterData says otherwise (ReleaseBuild: fail closed).
        public GameState(IFileStore files, IClock clock, Guard guard)
            : this(files, clock, guard, null)
        {
            logFromServices = true;
            ReleaseBuild = true;
        }

        /// files = user:// (on Android the app's files folder, as the Godot game's); clock names the quarantine
        /// copies; guard signs and verifies the profile; log takes the "[LoneWolf] ..." lines.
        public GameState(IFileStore files, IClock clock, Guard guard, ILog log)
        {
            this.files = files ?? throw new ArgumentNullException(nameof(files));
            this.clock = clock;
            this.guard = guard;
            this.log = log;
        }

        public event Action SettingsChanged;                 // signal settings_changed
        /// settings_changed.emit(): the SETTINGS panel raises it itself for changes it applied at once.
        public void EmitSettingsChanged() => SettingsChanged?.Invoke();
        /// game.gd settings, as LoadAll read them. Values: long, bool, string (the types of DEFAULT_SETTINGS).
        public GDict Settings => settings ??= new GDict();
        /// game.gd profile: a new install's (DefaultProfile()) until LoadAll has read profile.json, then what it holds
        /// (verified, migrated, merged and sanitized: LoadProfile; one whose signature failed as it reads, which
        /// never leaves the phone: ProfileToShare). Values: long, bool, string, GDict and List<object> (the types of
        /// DEFAULT_PROFILE). Setting it (DELETE MY DATA: a new install's profile; null is one too) also forgets the
        /// file's unknown keys, as a new install has none, and counts as verified (nothing of the file is in it); a
        /// read-only profile stays read-only until AfterDeleteMyData finds its file gone.
        public GDict Profile
        {
            get => profile ??= DefaultProfile();
            set
            {
                profile = value ?? DefaultProfile();
                profileUnknown = new GDict();
                profileVerified = true;
            }
        }

        /// False while Profile holds a profile.json whose signature failed (missing, malformed or not this phone's
        /// key: an edited file, one from another phone, or in the port more likely a port bug), taken in as it reads
        /// (PLAN 2.5b; game.gd keeps only its name). True for a verified file, a new install's profile, and the
        /// defaults kept in place of a file that could not be read. While it is false the profile is read-only too.
        public bool ProfileVerified => profileVerified;

        /// The profile as it may leave the phone: what other players are shown and what the game's server is sent.
        /// Profile itself while ProfileVerified (read it, never change it); else what game.gd's profile holds after
        /// a signature that fails (_apply_saved_profile: a new install's profile with only the name kept, sanitized),
        /// with the player's current name: a new dictionary each call. So numbers that did not verify (the level,
        /// the career, the modes' numbers, HISTORY) never reach anyone, as in Godot, while the player still sees
        /// what the file holds. THE RULE for the ports that read the profile for anyone else (PLAN 2.5b; the relay
        /// and server lanes; Tools/ported_from/data.txt): Cloud.my_card and my_look read this, never Profile, and
        /// take the level from LevelOf(it), never Level(); DeviceRestore files no copy of the profile (_save_due
        /// false, no _save) while ProfileReadOnly: a read-only profile holds what did not verify (a copy would launder
        /// an edit into a profile the restore signs) or less than the player has (a copy would replace the server's
        /// copy of the player's progress).
        public GDict ProfileToShare()
        {
            if (profileVerified)
                return Profile;
            GDict shared = DefaultProfile();
            shared["name"] = AsText(Profile.Get("name"));
            Sanitize(shared);
            return shared;
        }
        /// game.gd hud_layout: the HUD layout as hud_layout.json holds it (LoadAll; {} where there is none, or none that
        /// reads), then what SaveHudLayout was given last; HudLayout.Current(it) is the layout the HUD shows. Never null.
        /// DELETE MY DATA sets it to {} (settings_account.gd forget_everything). SaveHudLayout puts a new dictionary
        /// here (layout.duplicate(true)), so a reader that keeps the one it saw (the settings' HUD picture: is_same)
        /// sees a save.
        public GDict HudLayout
        {
            get => hudLayout ??= new GDict();
            set => hudLayout = value ?? new GDict();
        }

        /// hud_layout.json is read-only (PLAN 2.5 b, c: quarantined, or "_v" newer than HudLayout.VERSION; fail closed
        /// until LoadAll has read it): SaveHudLayout changes the layout in memory only.
        public bool HudLayoutReadOnly => hudLayoutReadOnly;
        /// game.gd last_result: the result RecordMatch was given last (the results screen); {} until then, never null.
        public GDict LastResult
        {
            get => lastResult ??= new GDict();
            set => lastResult = value;
        }
        /// game.gd team_match: the next arena run is a team match ({} = a 1 vs 1): {"size": 2 | 4 (players a team),
        /// "online", "coop", "mode_id" ("duo" | "squad" | "training": what the profile counts it as), "my_slot",
        /// "host", "roster": [{"slot", "id" ("" for a bot), "name", "bundle", "team" (0 | 1), "bot", "diff"}]}, built
        /// by TeamArena; cleared ({}) whenever a lobby opens or a 1 vs 1 starts. Never null.
        public GDict TeamMatch
        {
            get => teamMatch ??= new GDict();
            set => teamMatch = value;
        }
        /// game.gd room_rules: the custom room's rules the next online match is played with ({} = a plain duel; see
        /// Cloud.ROOM_RULES). Never null.
        public GDict RoomRules
        {
            get => roomRules ??= new GDict();
            set => roomRules = value;
        }
        public bool Online { get; set; }

        /// The hall picked for TRAINING GROUND (Core.Rules.Map.Maps); 0: the first. Kept while the game runs.
        public int TrainingMap { get; set; }

        /// The mode START plays (a key of MODE_NAMES), kept as the setting "mode": SaveSettings() stores it. Anything
        /// else sets the default mode. A mode picked ends a Way.
        public string Mode
        {
            get => GV.Str(Settings.Get("mode", DEFAULT_MODE));
            set
            {
                Settings["mode"] = value != null && MODE_NAMES.ContainsKey(value) ? value : DEFAULT_MODE;
                Way = "";
            }
        }

        /// This game's own: what PLAY starts in place of the mode, one of WAYS ("bay" the match on the big map, "counter" GUN COUNTER);
        /// "" the mode itself, which stays as it is. Kept in the settings' file beside the settings, as GraphicsPick.
        public string Way
        {
            get => settingsUnknown?.Get("way") is string w && WAYS.Contains(w) ? w : "";
            set
            {
                settingsUnknown ??= new GDict();
                if (value != null && WAYS.Contains(value))
                    settingsUnknown["way"] = value;
                else
                    settingsUnknown.Erase("way");
            }
        }
        public static readonly ReadOnlyCollection<string> WAYS = Array.AsReadOnly(new[] { "bay", "counter" });

        /// The team size START plays, kept as the setting "team_size" (anything else is SOLO).
        public int TeamSize
        {
            get
            {
                long n = GV.Int(Settings.Get("team_size", 1L));
                return TEAM_SIZES.Contains(n) ? (int)n : 1;
            }
            set => Settings["team_size"] = TEAM_SIZES.Contains(value) ? (long)value : 1L;
        }

        /// The next offline match is against the target dummy (the mode page's TRAINING button), kept as the setting
        /// "practice"; the lobby clears it whenever it opens.
        public bool Practice
        {
            get => Settings.Get("practice") is bool on && on;
            set => Settings["practice"] = value;
        }

        /// The gun the next training starts with in hand (the page GUNS' TRY IT), "" for the gun pick as ever: the match takes
        /// it once, and no file has it.
        public string TryGun
        {
            get => tryGun;
            set => tryGun = value ?? "";
        }
        string tryGun = "";

        /// LONE WOLF's team type DUEL (with team_size 1, START plays the 1 vs 1 against the friend in the group), kept
        /// as the setting "duel" (missing in older saves: SOLO).
        public bool Duel
        {
            get => Settings.Get("duel") is bool on && on;
            set => Settings["duel"] = value;
        }

        /// game.gd _ready's loads: the settings (and AUTO graphics' first run), the profile, then apply_settings().
        /// Then the HUD layout (LoadHudLayout), as game.gd reads it after the profile.
        public void LoadAll()
        {
            LoadSettings();
            if (GV.Truthy(settings["graphics_auto"]) && !GV.Truthy(settings["graphics_auto_done"]))
                StartAutoGraphics();        // the first run: a guess now, measured in the lobby
            LoadProfile();
            LoadHudLayout();
            ApplySettings();
        }

        /// The carry-over guards (PLAN 2.5 b, c): a Godot file that could not be read or verified, or is newer
        /// than this build knows, is quarantined (<name>.unreadable-<ms>), kept read-only and never written;
        /// Unreadable holds "<file>: <why>" lines for the error the UI shows (CarryOver.NOTICE). The settings and
        /// the profile are also read-only until LoadAll has read them (fail closed).
        public bool SettingsReadOnly => settingsReadOnly;
        public bool ProfileReadOnly => profileReadOnly;
        public List<string> Unreadable => CarryOver.Lines();

        /// PLAN 2.5d at run time: a release build (IPlatform.HasFeature("template_release"): the real game's package)
        /// writes its profile only with its own save secret. Where its Guard has none (Guard.HasSaveSecret false:
        /// WolfArena.App.BuildKeys without its release file, or a SAVE_SECRET shorter than 32 characters, so it would
        /// sign with "dev"), SaveProfile writes nothing and the log says "[LoneWolf] no save secret", once, at the
        /// load: a profile signed with "dev" would fail the real secret's check in every later build and in the Godot
        /// fallback build. The player still plays with the profile in memory; the settings are not signed and are
        /// written as always. RegisterData sets it from the platform. Fail closed: the game's GameState(files, clock,
        /// guard) is a release build until then; the tests' and tools' GameState(files, clock, guard, log) is not.
        public bool ReleaseBuild { get; set; }

        /// game.gd save_settings: checks and writes the settings, applies them and raises SettingsChanged.
        public void SaveSettings()
        {
            SanitizeSettings();
            SaveSettingsFile();
            ApplySettings();
            SettingsChanged?.Invoke();
        }

        /// This game's own, no setting of the pin's: the graphics level the player picked by hand and this phone was too slow
        /// for in a match (-1: none), and in how many runs of the app it was (0..2). The level in use is Settings["graphics"],
        /// lower than that; the pick is tried again at the next start (AutoGraphics). Kept in the settings' file beside
        /// the settings, where an older version passes them on as keys it does not know.
        public long GraphicsPick
        {
            get => Beside("graphics_pick", -1, 3);
            set => KeepBeside("graphics_pick", value, -1);
        }

        public long GraphicsPickFailed
        {
            get => Beside("graphics_pick_failed", 0, 2);
            set => KeepBeside("graphics_pick_failed", value, 0);
        }

        long Beside(string key, long none, long most)
        {
            object v = settingsUnknown?.Get(key);
            return GV.IsNum(v) ? Math.Max(none, Math.Min(GV.Int(v), most)) : none;
        }

        void KeepBeside(string key, long value, long none)
        {
            settingsUnknown ??= new GDict();
            if (value == none)
                settingsUnknown.Erase(key);
            else
                settingsUnknown[key] = value;
        }

        /// Writes the settings as they are now, without applying them again or raising SettingsChanged (the SETTINGS
        /// panel already applied each change): a change survives the app being killed while the panel is still open
        /// (SettingsPanel saves a moment after each change and when the app goes to the background).
        public void PersistSettings()
        {
            SanitizeSettings();
            SaveSettingsFile();
        }

        /// Every setting as on a new install (DELETE MY DATA): the defaults, the fixed behaviour, AUTO graphics
        /// measuring this phone again, applied at once. Like Godot's it writes nothing; the settings file's unknown
        /// keys go too (a new install has none); a read-only settings file stays read-only until AfterDeleteMyData
        /// finds it gone.
        public void ResetSettings()
        {
            settings = DefaultSettings();
            settingsUnknown = new GDict();
            ApplySavedSettings(new GDict());
            if (GV.Truthy(settings["graphics_auto"]))
                StartAutoGraphics();
            ApplySettings();
        }

        /// DELETE MY DATA once its files are gone: the ui lane's port of settings_account.gd calls it after erase_files
        /// and CarryOver.EraseCopies (forget_everything has already given the settings and the profile a new
        /// install's values: ResetSettings, Profile). A settings or profile file kept read-only (quarantined, or newer
        /// than this build) that is gone now with its .bak leaves nothing to protect, so from now on the new install's
        /// settings and profile are written as on a first run (the guest login saves the new profile), without the
        /// gone file's unknown keys. One still there (the store refused its deletion: FileStore writes nothing in a
        /// run whose snapshot could not be made) stays read-only, and so does a profile holding what did not verify
        /// (it is never signed by this build) or one without a Guard; a store that throws keeps it read-only. The HUD
        /// layout file the same way (forget_everything set HudLayout to {}: the editor's next save writes it).
        public void AfterDeleteMyData()
        {
            if (settingsReadOnly && FileGone(SETTINGS_PATH))
            {
                settingsReadOnly = false;
                settingsNotSavedSaid = false;
                settingsUnknown = new GDict();
            }
            if (profileReadOnly && profileVerified && guard != null && FileGone(PROFILE_PATH))
            {
                profileReadOnly = false;
                profileNotSavedSaid = false;
                profileUnknown = new GDict();
            }
            if (hudLayoutReadOnly && FileGone(HUD_PATH))
            {
                hudLayoutReadOnly = false;
                hudLayoutNotSavedSaid = false;
            }
        }

        /// Whether a save and its .bak are both gone (a store that throws: not gone).
        bool FileGone(string path)
        {
            try
            {
                return !files.Exists(path) && !files.Exists(path + ".bak");
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// game.gd apply_settings() (the frame cap, the audio buses) and start_auto_graphics() (PerfGovernor's first
        /// guess for this phone, then its measurement) are the engine half's (App / UI): it sets these hooks at start,
        /// and GameState calls them where game.gd calls those (LoadAll, SaveSettings, ResetSettings). Unset (tests,
        /// tools): nothing happens.
        public Action ApplySettingsHook { get; set; }
        public Action StartAutoGraphicsHook { get; set; }
        public void ApplySettings() => ApplySettingsHook?.Invoke();
        public void StartAutoGraphics() => StartAutoGraphicsHook?.Invoke();

        /// [Unity only] The emote in each field of the wheel (a copy: LayEmote changes it).
        public int[] EmoteWheelNow() => EmoteWheel.Read(Profile.Get(EMOTES_KEY) as string);

        /// [Unity only] WARDROBE > EMOTES: lays `emote` into `field` of the wheel, the one that lay there goes where it was, and
        /// saves. False: it lies there already.
        public bool LayEmote(int field, int emote)
        {
            int[] wheel = EmoteWheelNow();
            if (!EmoteWheel.Lay(wheel, field, emote))
                return false;
            Profile[EMOTES_KEY] = EmoteWheel.Write(wheel);
            SaveProfile();
            return true;
        }

        // [Unity only] The first steps against bots (Core.Rules' BotLadder), from the setting difficulty, the profile's
        // counter and the matches won.
        long BotRounds => BotLadder.Clean(IntOr(Profile.Get(BOT_ROUNDS_KEY), 0));
        long BotSetting => IntOr(Settings.Get("difficulty"), BotLadder.UNTOUCHED);
        long MatchesWon => IntOr(Profile.Get("wins"), 0);

        /// [Unity only] The level of the bots he meets, 0 EASY to 2 HARD: EASY on his first steps, else his setting.
        public long BotLevel() => BotLadder.Level(BotSetting, BotRounds, MatchesWon);

        /// [Unity only] He is on his first steps: the other side's bots follow BotLevel(), not his setting.
        public bool OnFirstSteps() => BotLadder.On(BotSetting, BotRounds, MatchesWon);

        /// [Unity only] The bots he meets are the first bot (BotRules.FIRST).
        public bool FirstBot() => BotLadder.First(BotSetting, BotRounds, MatchesWon);

        /// [Unity only] A round won against bots, counted at its end while he is on his first steps (a warm-up has no other
        /// record), at most BotLadder.FIRST_ROUNDS times in a profile's life; saved at once: nobody moves then.
        public void CountBotRound()
        {
            long now = BotLadder.Won(BotRounds);
            if (!OnFirstSteps() || now == BotRounds)
                return;
            Profile[BOT_ROUNDS_KEY] = now;
            SaveProfile();
        }

        /// [Unity only] The player picks a bot's level himself: the setting (the caller saves it), and his first steps are
        /// over: from now on what he picks counts.
        public void PickBotLevel(long level)
        {
            Settings["difficulty"] = BotRules.Difficulty(level);
            if (MatchesWon > 0 || BotRounds == BotLadder.PICKED)
                return;
            Profile[BOT_ROUNDS_KEY] = BotLadder.PICKED;
            SaveProfile();
        }

        /// save_profile: the profile signed (Guard.SignDict) and written (WriteJson), the file's unknown keys signed and
        /// written with it (PLAN 2.5c); its first save stamps "created". Nothing is written (or stamped) by a release
        /// build without its save secret (PLAN 2.5d: ReleaseBuild), while the profile is read-only (PLAN 2.5 b, c),
        /// each said once in the log, or by a GameState without a Guard (nothing to sign with: silent).
        public void SaveProfile()
        {
            if (guard == null)
                return;
            if (NoSaveSecret)
            {
                SayNoSaveSecret();
                return;
            }
            if (profileReadOnly)
            {
                if (!profileNotSavedSaid)
                    Log?.Print("[LoneWolf] profile not saved: " + CarryOver.Name(PROFILE_PATH) + " is read-only in this version");
                profileNotSavedSaid = true;
                return;
            }
            GDict p = Profile;
            if (IntOr(p.Get("created", 0L), 0) <= 0)
                p["created"] = UnixNow();
            GDict data = p;
            if (profileUnknown.Count > 0)
            {
                data = p.Duplicate();
                data.Merge(profileUnknown, false);     // (none of these keys is a profile key of this version)
            }
            WriteJson(files, PROFILE_PATH, guard.SignDict(data));
        }

        /// PLAN 2.5d: a release build whose Guard has no save secret of its own may not sign the profile (ReleaseBuild).
        bool NoSaveSecret => ReleaseBuild && guard != null && !guard.HasSaveSecret;

        /// "[LoneWolf] no save secret", once (a GameState made before the log was there says it at its next chance).
        void SayNoSaveSecret()
        {
            ILog l = Log;
            if (noSecretSaid || l == null)
                return;
            l.Print("[LoneWolf] no save secret");
            noSecretSaid = true;
        }

        /// game.gd save_hud_layout (the HUD editor's SAVE: HudLayout.ToSave of its layout): hud_layout = layout.duplicate(
        /// true), written to hud_layout.json; nothing is written while that file is read-only (said once in the log).
        public void SaveHudLayout(GDict layout)
        {
            hudLayout = layout == null ? new GDict() : layout.Duplicate(true);
            if (hudLayoutReadOnly)
            {
                if (!hudLayoutNotSavedSaid)
                    Log?.Print("[LoneWolf] HUD layout not saved: " + CarryOver.Name(HUD_PATH) + " is read-only in this version");
                hudLayoutNotSavedSaid = true;
                return;
            }
            WriteJson(files, HUD_PATH, hudLayout);
        }

        /// _ready's HUD layout load: hud_layout = _load_json(HUD_PATH) if it is a Dictionary, else {}. THE GUARDS (PLAN
        /// 2.5 b, c), in place of Godot's start-fresh-over-it: a file (or .bak) that does not read as a JSON object is
        /// quarantined and read-only (in memory what could be read: the .bak, else {}, the default layout); a layout
        /// whose "_v" is a number above HudLayout.VERSION (a newer HUD's: Godot ignores it, and its HUD editor would
        /// write the defaults over it) is quarantined (a copy) and read-only too. Any other layout is the player's as
        /// Godot reads it (an older or wrongly typed "_v" is ignored by HudLayout.Current, as in Godot, and the next
        /// save writes over it, as Godot's does). Fail closed: read-only until the last line.
        internal void LoadHudLayout()
        {
            hudLayoutReadOnly = true;
            hudLayout = new GDict();
            GDict saved = CarryOver.ReadJson(files, clock, Log, HUD_PATH, out bool unreadable, out string readFrom);
            bool readOnly = unreadable && CarryOver.MIGRATION_WINDOW;
            if (readFrom.Length > 0)
            {
                object version = saved.Get("_v", 0L);
                long gate = GateVersion(version);
                if (GV.IsNum(version) && !CarryOver.MayWrite(gate, global::WolfArena.Save.HudLayout.VERSION))
                {
                    readOnly = true;
                    CarryOver.Quarantine(files, clock, Log, readFrom, "_v " + VersionText(version, gate)
                        + " is newer than this game's " + Num(global::WolfArena.Save.HudLayout.VERSION));
                }
            }
            hudLayout = saved;
            hudLayoutReadOnly = readOnly;
        }

        /// The team type START plays in mode `m` (the current mode by default): "duel" for LONE WOLF with DUEL picked
        /// (team_size 1), else the team size's word: "solo", "duo", "squad".
        public string TeamType(string m = "")
        {
            string md = string.IsNullOrEmpty(m) ? Mode : m;
            if (md == "lonewolf" && TeamSize == 1 && Duel)
                return "duel";
            return SIZE_TYPES.TryGetValue(TeamSize, out string type) ? type : "solo";
        }

        /// Picks a team type (TEAM_TYPES): its size and, for DUEL, the duel flag (anything else clears it); anything
        /// else changes nothing. Not saved here: the caller saves with the mode (LobbyDialogs.pick_type).
        public void SetTeamType(string t)
        {
            if (t == null || !TEAM_TYPES.Contains(t))
                return;
            Duel = t == "duel";
            foreach (KeyValuePair<long, string> e in SIZE_TYPES)
            {
                if (e.Value == t)
                    TeamSize = (int)e.Key;
            }
            if (t == "duel")
                TeamSize = 1;
        }

        /// The player-facing name of mode `m` (a key of RECORD_MODES; the current mode by default): an unknown mode
        /// is TRAINING GROUND's.
        public string ModeName(string m = "") => RecordModeName(string.IsNullOrEmpty(m) ? Mode : m);

        public static string RecordModeName(string m) =>
            m == BAY_MODE ? BAY_NAME : m != null && RECORD_MODES.TryGetValue(m, out string name) ? name : MODE_NAMES[DEFAULT_MODE];

        /// The rounds a match is played to ("FIRST TO n"): ROUNDS_TO_WIN, online a custom room's own number
        /// (RoomRules "rounds", 1 to 7: a value int() cannot read, where game.gd stops with a script error, counts as
        /// ROUNDS_TO_WIN). Test runs may set LW_ROUNDS_TO_WIN (int() of it, at least 1), never an exported game: it
        /// counts only when Services' IPlatform says this is not one (HasFeature("template") false; no platform:
        /// an exported game). The arena plays by it; the lobby and the match card show it.
        public int RoundsToWin(bool onlineMatch = false)
        {
            long n = ROUNDS_TO_WIN;
            string test = TestRoundsToWin();
            if (test.Length > 0)
                n = Math.Max(GStr.ToInt(test), 1);       // tests: shorter matches
            if (onlineMatch && RoomRules.Count > 0)
                n = GMath.Clampi(IntOr(RoomRules.Get("rounds", (long)ROUNDS_TO_WIN), ROUNDS_TO_WIN), 1, 7);
            return ToInt32(n);
        }

        /// is_player_id: a player id is exactly the 32 lowercase hex characters of Cloud.my_id (SaveTables.IsIdText:
        /// Cloud.is_id_text), nothing else, as ids out of other phones' messages go into relay topics. This player's
        /// own id is Services' ICloudLink.MyId: GameState never references Cloud.
        public bool IsPlayerId(object id) => IsId(id);

        /// The profile pictures a player can have, in the pickers' order: the game's emblem (the default), the drawn
        /// ones (AVATAR_ART) and the outfits' portraits (by outfit id, SaveTables.BUNDLE_INFO_IDS). A new list each
        /// call (Godot hands out a copy-on-write PackedStringArray: a caller's change stays its own).
        public List<string> AvatarIds() => new List<string>(AvatarIdList);

        /// The profile picture this game keeps and passes on for one from outside (a save, a card, a room's list): one it has
        /// (AvatarIds), or the portrait of a look only a newer game has (Looks.Newer), its id as it is; the emblem for
        /// anything else.
        public static string KeepAvatar(string id) =>
            id != null && (AvatarIdList.Contains(id) || Looks.Newer(id)) ? id : (string)DEFAULT_PROFILE["avatar"];

        /// The picture shown for one: its own, or for a newer game's look the portrait of the look shown for it (Looks.Of);
        /// the emblem for anything else.
        public static string ShownAvatar(string id) =>
            Looks.Newer(id) ? Looks.Of(id).Id : KeepAvatar(id);

        public bool IsFriend(string id) => id != null && Profile.Get("friends") is GDict friends && friends.Has(id);

        /// Makes `id` a friend named friendName (cleaned), saved at once: a valid player id only, MAX_FRIENDS at most
        /// (a friend kept gets the new name, in its place).
        public void AddFriend(string id, string friendName)
        {
            if (!IsId(id))
                return;
            GDict friends = Map("friends");
            if (friends.Count >= MAX_FRIENDS && !friends.Has(id))
                return;
            friends[id] = Dict("name", CleanName(friendName));
            SaveProfile();
        }

        public void RemoveFriend(string id)
        {
            if (id != null && Profile.Get("friends") is GDict friends && friends.Erase(id))
                SaveProfile();
        }

        public bool IsBlocked(string id) => PlaceOf(ArrayOf(Profile.Get("blocked")), id) >= 0;

        /// The blocked ids as a set (id -> true): for filtering long lists (ALL PLAYERS).
        public GDict BlockedIds() => IdsOf(ArrayOf(Profile.Get("blocked")));

        /// Where `id` stands in a saved list of players (blocks, mutes), -1 when it is not there.
        static int PlaceOf(IList players, string id)
        {
            for (int i = 0; id != null && players != null && i < players.Count; i++)
            {
                if (players[i] is GDict d && d.Get("id") is string other && other == id)
                    return i;
            }
            return -1;
        }

        /// The ids of a saved list of players as a set (id -> true).
        static GDict IdsOf(IList players)
        {
            var ids = new GDict();
            for (int i = 0; players != null && i < players.Count; i++)
            {
                if (players[i] is GDict d && d.Get("id") is string id)
                    ids[id] = true;
            }
            return ids;
        }

        /// Blocks a player: their challenges and friend requests are ignored (Cloud) and the lobby's lists leave them
        /// out; a friend stops being one and requests either way are dropped. Their name (`who`, cleaned; "" when
        /// unknown) and the time are kept with the block, so BLOCKED still names them after a restart. At most
        /// MAX_BLOCKED players: blocking one more lifts the oldest block (the one BlockLifts() returns). Saved at once.
        public void Block(string id, string who = "")
        {
            if (!IsId(id) || IsBlocked(id))
                return;
            List<object> blocked = Items("blocked");
            blocked.Add(Dict("id", id, "name", CleanName(who), "t", UnixNow()));
            while (blocked.Count > MAX_BLOCKED)
                blocked.RemoveAt(0);
            Map("friends").Erase(id);
            Map("friend_in").Erase(id);
            Map("friend_out").Erase(id);
            SaveProfile();
        }

        /// The block that the next block would lift (BLOCKED is full: the oldest, the profile's own entry), else {}.
        public GDict BlockLifts()
        {
            IList blocked = ArrayOf(Profile.Get("blocked"));
            return blocked != null && blocked.Count >= MAX_BLOCKED && blocked[0] is GDict oldest ? oldest : new GDict();
        }

        /// Lifts the block of `id` (saved at once); nothing when there is none.
        public void Unblock(string id)
        {
            IList blocked = ArrayOf(Profile.Get("blocked"));
            int at = PlaceOf(blocked, id);
            if (at < 0)
                return;
            blocked.RemoveAt(at);
            SaveProfile();
        }

        /// [Unity only: the Godot game forgets a mute at its end] Mutes a player: their voice, typed lines, quick lines and
        /// marks are neither heard nor shown (NetVoice, Cloud's match room, the chat pages). Nothing else changes: a friend
        /// stays a friend and their invitations still come (a block stops those). Kept as a block is, with the name (`who`,
        /// cleaned; "" when unknown) and the time, so it holds after a restart and MUTED can name the player. At most
        /// MAX_MUTED players: one more lets the oldest go. Saved at once.
        public void Mute(string id, string who = "")
        {
            if (!IsId(id) || PlaceOf(ArrayOf(Profile.Get(MUTED_KEY)), id) >= 0)
                return;
            List<object> muted = Items(MUTED_KEY);
            muted.Add(Dict("id", id, "name", CleanName(who), "t", UnixNow()));
            while (muted.Count > MAX_MUTED)
                muted.RemoveAt(0);
            mutedOf = null;
            SaveProfile();
        }

        /// Lifts the mute of `id` (saved at once); nothing when there is none. The last one takes the key with it.
        public void Unmute(string id)
        {
            IList muted = ArrayOf(Profile.Get(MUTED_KEY));
            int at = PlaceOf(muted, id);
            if (at < 0)
                return;
            muted.RemoveAt(at);
            if (muted.Count == 0)
                Profile.Erase(MUTED_KEY);
            mutedOf = null;
            SaveProfile();
        }

        /// Whether this player muted `id`. The speaking indicators ask it every frame, so it is a set's answer, nothing
        /// allocated: made again when the profile's list is another one or another length, and by Mute and Unmute.
        public bool IsMuted(string id)
        {
            IList list = ArrayOf(Profile.Get(MUTED_KEY));
            if (id == null || list == null || list.Count == 0)
                return false;
            if (!ReferenceEquals(mutedOf, list) || mutedCount != list.Count)
            {
                mutedSet.Clear();
                foreach (string muted in IdsOf(list).Keys())
                    mutedSet.Add(muted);
                mutedOf = list;
                mutedCount = list.Count;
            }
            return mutedSet.Contains(id);
        }

        readonly HashSet<string> mutedSet = new HashSet<string>(StringComparer.Ordinal);
        IList mutedOf;
        int mutedCount;

        /// The muted ids as a set (id -> true), as BlockedIds().
        public GDict MutedIds() => IdsOf(ArrayOf(Profile.Get(MUTED_KEY)));

        /// A random player name (two short words and two digits, at most 14 characters), from Godot's global random
        /// numbers (Pcg32.Global: pick_random is randi() % size, then randi_range(1, 99)), so seed(s) gives Godot's
        /// names.
        public string RandomName()
        {
            Pcg32 rng = Pcg32.Global;
            string a = FirstWords[(int)(rng.Randi() % (uint)FirstWords.Length)];
            string b = SecondWords[(int)(rng.Randi() % (uint)SecondWords.Length)];
            if (GStr.Length(a + b) > 12)
                a = GStr.Substr(a, 0, 12 - GStr.Length(b));
            return a + b + GStr.Format("%02d", rng.RandiRange(1, 99));
        }

        /// Player names: upper-case A-Z, 0-9, space, _ - . and at most NAME_MAX characters (CleanText).
        public string CleanName(string t) => Clean(t, NAME_MAX);

        /// Text a player types for others to see (a name, the profile signature): upper-case A-Z, 0-9, space, _ - .
        /// and at most maxLen characters (Godot's substr: -1 keeps all, another negative none). Accented Latin
        /// letters become their plain letter (JOSÉ -> JOSE, MÜLLER -> MULLER, ß -> SS: FOLD); anything else (other
        /// scripts, symbols, emoji) is dropped. Cased as Godot cases letters (GStr.ToUpper), in every language.
        public string CleanText(string t, int maxLen) => Clean(t, maxLen);

        /// Whether a buzz of `kind` (a key of VIBRATE_KEYS) is on: its vibration row.
        public bool VibrationOn(string kind) =>
            GV.Truthy(Settings.Get(kind != null && VIBRATE_KEYS.TryGetValue(kind, out string key) ? key : "", false));

        /// The crosshair's scale (CROSSHAIR_SCALE: not a setting).
        public double CrosshairScale() => CROSSHAIR_SCALE;

        /// The frame rates the settings offer on a screen that refreshes `hz` times a second: 30 and 60 always, 90
        /// and 120 only where the screen can show them (an unknown rate, NaN or 0, offers 30 and 60).
        public static List<long> FpsOptionsFor(double hz)
        {
            var options = new List<long>();
            foreach (long f in FPS_OPTIONS)
            {
                if (f <= 60 || hz >= f - 2.0)
                    options.Add(f);
            }
            return options;
        }

        /// A fight counts as played once it starts, so leaving mid-fight (QUIT MATCH, closing the app) still records
        /// it, as a loss (QUIT MATCH also puts it into HISTORY as LEFT). `m` is the mode it is counted as (a key of
        /// RECORD_MODES; anything else counts as TRAINING GROUND): it counts in the totals and in that mode's numbers
        /// ("modes"). Saved at once.
        public void CountMatch(string m = DEFAULT_MODE)
        {
            GDict p = Profile;
            p["matches"] = IntOr(p.Get("matches"), 0) + 1;
            GDict c = ModeCounts(m);
            c["matches"] = IntOr(c.Get("matches"), 0) + 1;
            SaveProfile();
        }

        /// The end of a counted fight: wins, kills and XP, in the totals and in the numbers of the result's mode
        /// ("mode_id", see ResultsScreen); the profile page's CAREER counters (COUNTER_MAX at most, hits never above
        /// shots, headshots never above hits), a HISTORY entry and, online (not after a match without internet: "local"),
        /// the opponent among the recent players.
        /// "left": the match was quit before its end (HISTORY says LEFT; no win, whatever "won" says). "ended": a team
        /// match that could not go on (the host left a TEAM INVITE match: HISTORY says ENDED, no win). A team match
        /// ("team": true, "team_size", "bots") keeps its size, its bots and the friend on this player's team (from
        /// TeamMatch) in HISTORY. Saved at once. As game.gd's, the totals of wins, kills and XP are not clamped
        /// until the profile is next loaded.
        public void RecordMatch(GDict result)
        {
            result = result ?? new GDict();
            LastResult = result;
            GDict p = Profile;
            GDict c = ModeCounts(AsText(result.Get("mode_id", DEFAULT_MODE)));
            long kills = IntOr(result.Get("kills", 0L), 0);
            bool left = GV.Truthy(result.Get("left", false));
            bool ended = GV.Truthy(result.Get("ended", false)) && !left;
            bool won = GV.Truthy(result.Get("won", false)) && !left && !ended;
            if (won)
            {
                if (IntOr(p.Get("wins"), 0) == 0)
                    KeepFirstWin(result);
                p["wins"] = IntOr(p.Get("wins"), 0) + 1;
                c["wins"] = IntOr(c.Get("wins"), 0) + 1;
            }
            p["kills"] = IntOr(p.Get("kills"), 0) + kills;
            c["kills"] = IntOr(c.Get("kills"), 0) + kills;
            p["xp"] = IntOr(p.Get("xp"), 0) + IntOr(result.Get("xp", 0L), 0);
            foreach (string[] k in Career)
                p[k[0]] = Math.Min(IntOr(p.Get(k[0]), 0) + Count(result.Get(k[1])), COUNTER_MAX);
            p["hits"] = Math.Min(IntOr(p.Get("hits"), 0), IntOr(p.Get("shots"), 0));
            p["headshots"] = Math.Min(IntOr(p.Get("headshots"), 0), IntOr(p.Get("hits"), 0));
            string outcome = left ? "left" : ended ? "ended" : GV.Truthy(result.Get("draw", false)) ? "draw" : won ? "won" : "lost";
            GDict raw = Dict("result", outcome,
                "mode", result.Get("mode_id"), "enemy", result.Get("enemy"), "id", result.Get("enemy_id"),
                "score", result.Get("score_player"), "enemy_score", result.Get("score_bot"), "kills", result.Get("kills"),
                "damage", result.Get("damage"), "headshots", result.Get("headshots"), "t", UnixNow(),
                "local", result.Get("local", false), "left_by_them", won && Flag(result.Get("opponent_left")));
            if (GV.Truthy(result.Get("team", false)))
            {
                raw.Merge(Dict("size", result.Get("team_size", TeamMatch.Get("size", 0L)), "bots", result.Get("bots", 0L),
                    "with", result.Get("with", TeamMateName(TeamMatch))));
            }
            if (AsText(result.Get("mode_id")) == BAY_MODE)
                raw.Merge(Dict("place", result.Get("place"), "men", result.Get("men")));
            raw.Merge(Dict("map", result.Get("map"), "revives", result.Get("revives")));      // [Unity only]
            GDict entry = HistoryEntry(raw);
            List<object> history = Items("history");
            history.Insert(0, entry);
            if (history.Count > MAX_HISTORY)
                history.RemoveRange(MAX_HISTORY, history.Count - MAX_HISTORY);
            var id = (string)entry["id"];
            // (a match without internet stays in HISTORY only: RECENT lists online players, whom a tap can challenge or add
            // as a friend online)
            if (id != "" && !GV.Truthy(entry.Get("local", false)))
            {
                var recent = new List<object>();
                IList before = ArrayOf(p.Get("recent"));
                if (before != null)
                {
                    foreach (object r in before)
                    {
                        if (!(r is GDict d && d.Get("id") is string other && other == id))
                            recent.Add(r);
                    }
                }
                recent.Insert(0, Dict("id", id, "name", entry["enemy"], "t", entry["t"]));
                if (recent.Count > MAX_RECENT)
                    recent.RemoveRange(MAX_RECENT, recent.Count - MAX_RECENT);
                p["recent"] = recent;
            }
            if (!left && !ended)
                CountDay(result);
            SaveProfile();
        }

        /// The other player on this player's team in a team match (a TEAM INVITE: the friend; "PLAYER" when the
        /// roster has no name for them), "" when the team is this player and bots (`tm`: TeamMatch). A slot, team or
        /// my_slot that int() cannot read (where game.gd stops with a script error) counts as its default.
        public string TeamMateName(GDict tm)
        {
            IList roster = tm == null ? null : ArrayOf(tm.Get("roster"));
            if (roster == null)
                return "";
            long mine = IntOr(tm.Get("my_slot", 0L), 0);
            long myTeam = -1;
            foreach (object e in roster)
            {
                if (e is GDict d && IntOr(d.Get("slot", -1L), -1) == mine)
                    myTeam = IntOr(d.Get("team", 0L), 0);
            }
            foreach (object e in roster)
            {
                if (e is GDict d && IntOr(d.Get("slot", -1L), -1) != mine && IntOr(d.Get("team", -2L), -2) == myTeam
                    && !GV.Truthy(d.Get("bot", true)))
                    return AsText(d.Get("name", "PLAYER"));
            }
            return "";
        }

        /// The player's level: 1 + whole XP_PER_LEVELs of XP.
        public int Level() => LevelOf(Profile);

        /// The level of profile p (Level() is Profile's): what Cloud's card and look take from ProfileToShare().
        public static int LevelOf(GDict p) => ToInt32(1 + IntOr(p?.Get("xp"), 0) / XP_PER_LEVEL);

        /// Whether profile (or restore copy) `a` has played more than `b`: more XP, or as much of it in more matches. Not in
        /// game.gd (Tools/ported_from/gap_social.txt): the fuller one keeps its name and look when progress comes back
        /// (Cloud's SettleIdentity).
        public static bool PlayedMore(GDict a, GDict b)
        {
            long xpA = IntOr(a?.Get("xp"), 0), xpB = IntOr(b?.Get("xp"), 0);
            return xpA != xpB ? xpA > xpB : IntOr(a?.Get("matches"), 0) > IntOr(b?.Get("matches"), 0);
        }

        /// How far into the level the player is, 0 <= p < 1 (the level bar).
        public double LevelProgress() => (double)(IntOr(Profile.Get("xp"), 0) % XP_PER_LEVEL) / XP_PER_LEVEL;

        /// Logs a progress marker once per run ("[LoneWolf] <what>": the emulator test reads these from logcat), in the
        /// builds that log them (the Guard's LogsMarks: never a player's release build, where nothing is marked); a
        /// GameState without a Guard (tests, tools) logs them.
        public void Mark(string what)
        {
            if (guard != null && !guard.LogsMarks)
                return;
            what = what ?? "";
            if (marks.Add(what))
                Log?.Print("[LoneWolf] " + what);
        }

        // ---------------------------------------------------------------- settings (game.gd)

        /// _ready's settings load: settings = DEFAULT_SETTINGS.duplicate(true); _apply_saved_settings(read_json(...)).
        /// THE GUARDS (PLAN 2.5 b, c), in place of Godot's start-fresh-over-it: a settings file (or its .bak) that
        /// exists but does not read as a JSON object is quarantined and, in the migration window, the settings are
        /// read-only (in memory what could be read: the .bak, else the defaults); a settings_version above this
        /// version's is quarantined (a copy) and read-only; the file's unknown keys are kept and written back.
        /// Fail closed: the settings are read-only from the first line on and become writable only on the last, so
        /// a load that stops half way (a store, a log or a bug that throws) leaves nothing that writes the file.
        internal void LoadSettings()
        {
            settingsReadOnly = true;
            settings = DefaultSettings();
            settingsUnknown = new GDict();
            GDict saved = CarryOver.ReadJson(files, clock, Log, SETTINGS_PATH, out bool unreadable, out string readFrom);
            bool readOnly = unreadable && CarryOver.MIGRATION_WINDOW;
            if (readFrom.Length > 0)
            {
                object version = saved.Get("settings_version", 1L);
                long gate = GateVersion(version);
                if (!CarryOver.MayWrite(gate, SETTINGS_VERSION))
                {
                    readOnly = true;
                    CarryOver.Quarantine(files, clock, Log, readFrom, "settings_version " + VersionText(version, gate)
                        + " is newer than this game's " + Num(SETTINGS_VERSION));
                }
            }
            ApplySavedSettings(saved);                 // (migrates `saved` in place)
            foreach (KeyValuePair<string, object> e in saved)
            {
                // (not the hit settings v12 dropped, even from a file of version 12 or later: REMOVED_V12) [sp-release]
                if (!DEFAULT_SETTINGS.ContainsKey(e.Key) && !FIXED_SETTINGS.ContainsKey(e.Key) && !REMOVED_V12.Contains(e.Key))
                    settingsUnknown[e.Key] = e.Value;
            }
            settingsReadOnly = readOnly;
        }

        /// _apply_saved_settings: takes a saved settings file (as read from settings.json) over Settings: brought up
        /// to this version, merged (keys this version does not know and wrongly typed values stay out of Settings),
        /// the fixed behaviour forced and every value checked.
        internal void ApplySavedSettings(object saved)
        {
            if (saved is GDict d)
                MigrateSettings(d);
            MergeInto(Settings, saved);
            foreach (KeyValuePair<string, object> e in FIXED_SETTINGS)      // settings.merge(FIXED_SETTINGS, true)
                settings[e.Key] = e.Value;
            settings["settings_version"] = (long)SETTINGS_VERSION;
            SanitizeSettings();
        }

        /// _merge_into: each key `target` has takes `src`'s value when its type fits (an int or float setting takes
        /// any number, as an int or a float; anything else only a value of its own type).
        internal static void MergeInto(GDict target, object src)
        {
            if (!(src is GDict from))
                return;
            foreach (KeyValuePair<string, object> e in from)
            {
                if (!target.Has(e.Key))
                    continue;
                object cur = target[e.Key];
                object v = e.Value;
                switch (GV.TypeOf(cur))
                {
                    case GV.T.Int:
                        if (GV.IsNum(v))
                            target[e.Key] = GV.Int(v);
                        break;
                    case GV.T.Float:
                        if (GV.IsNum(v))
                            target[e.Key] = GV.Float(v);
                        break;
                    default:
                        if (GV.TypeOf(v) == GV.TypeOf(cur))
                            target[e.Key] = v;
                        break;
                }
            }
        }

        /// _migrate_settings: brings a settings file from an older version up to SETTINGS_VERSION, in place, before
        /// it is merged.
        internal static void MigrateSettings(GDict saved)
        {
            long version = SavedVersion(saved.Get("settings_version", 1L));
            if (version < 2)
            {
                // v1 used 0-100 sensitivities and a different crosshair palette: keep the rest.
                foreach (string k in new[] { "sens_general", "sens_reddot", "sens_fire", "settings_version" })
                    saved.Erase(k);
            }
            if (version < 4)
            {
                // v4: every player started on that version's default joystick (it stayed put).
                saved.Erase("dynamic_joystick");
            }
            if (version < 5)
            {
                // v5: the FPS counter, vibration, crosshair colour and size and the fire-button drag are settings
                // now; they start as version 4 played (crosshair_size 100 is that size). Free look and the 2x scope
                // get their own sensitivity, which starts at the one they turned with (General, Red Dot). AUTO
                // graphics stays off for a player who had picked a level other than the default.
                foreach (string k in FIXED_UNTIL_V4)
                    saved.Erase(k);
                foreach (string[] pair in new[] { new[] { "sens_freelook", "sens_general" }, new[] { "sens_2x", "sens_reddot" } })
                {
                    if (saved.Has(pair[1]))
                        saved[pair[0]] = saved[pair[1]];
                }
                object g = saved.Get("graphics");
                if (GV.IsNum(g) && GV.Int(g) != (long)DEFAULT_SETTINGS["graphics"])
                    saved["graphics_auto"] = false;
            }
            if (version < 6)
            {
                // v6, the reference's settings: the FPS counter, the crosshair colour and size, the fire-button drag
                // and the master volume are gone (the merge drops them). A master volume the player had turned from
                // its default goes into the volumes left, so the game sounds as before. Every player gets the
                // reference's defaults for the joystick (it follows the thumb) and the free look button (off). The
                // one vibration switch becomes the reference's rows: off, every buzz stays off; on, their defaults
                // (footsteps and the lobby on, taking damage and shooting off).
                object master = saved.Get("vol_master");
                if (GV.IsNum(master) && GV.Int(master) != OLD_MASTER_DEFAULT)
                {
                    double m = GMath.Clampf(GV.Float(master), 0.0, 100.0) / 100.0;
                    foreach (string k in new[] { "vol_sfx", "vol_music", "vol_voice" })
                    {
                        object v = saved.Get(k, DEFAULT_SETTINGS[k]);
                        if (GV.IsNum(v))
                            saved[k] = GMath.Roundi(GMath.Clampf(GV.Float(v), 0.0, 100.0) * m);
                    }
                }
                saved.Erase("dynamic_joystick");
                saved.Erase("freelook_button");
                if (saved.Get("vibration") is bool vibration && !vibration)
                    saved["vibrate_footsteps"] = false;
                foreach (string k in DROPPED_IN_V6)            // (Unity: what the merge drops is not an unknown key)
                    saved.Erase(k);
            }
            if (!saved.Has("mic_mode") && saved.Has("voice_chat"))
            {
                // 1.9: the reference's MIC MODE / SPEAKER / PUSH TO TALK replace VOICE CHAT (push to talk, off by
                // default). A player who had it on keeps talking the way they did: the mic to everyone, with PUSH TO
                // TALK. Either way the speaker plays the others (its new default). (game.gd's `== true` on a
                // voice_chat that is not a bool: the release build reads it as false and goes on, as here; the
                // debug build stops _migrate_settings there with a script error, Godot 4.7.2.)
                if (saved.Get("voice_chat") is bool voiceChat && voiceChat)
                {
                    saved["mic_mode"] = 1L;
                    saved["push_to_talk"] = true;
                }
                saved.Erase("voice_chat");
            }
            if (version < 7)
            {
                // v7: the minimap turns with the view, as the reference's does by default. Before it was always
                // north up and never a choice, so every older file starts on the new default (SETTINGS > DISPLAY >
                // MINIMAP sets NORTH UP back).
                saved.Erase("minimap_turns");
            }
            if (version < 8)
            {
                // v8: the left fire button shows only while aiming, as the reference ships it. A file that still has
                // the old default (0, always) never changed it, so it moves to the new default; a player who had
                // picked OFF keeps it.
                object lf = saved.Get("left_fire");
                if (GV.IsNum(lf) && GV.Int(lf) == 0)
                    saved["left_fire"] = 1L;
                // Damage numbers and the dynamic crosshair were fixed on until now: an older file has no say in them
                // (they start on, INFORMATION turns them off).
                saved.Erase("damage_numbers");
                saved.Erase("dynamic_crosshair");
            }
            if (version < 9)
            {
                // v9: the look turns as the reference's does (Player.LOOK) and the sensitivities are its own scale,
                // 0..200 with its defaults. A number of the old scale (1..200, 100 our old default speed) would mean
                // a different speed now, so every older file starts again on the defaults.
                foreach (string k in new[] { "sens_general", "sens_reddot", "sens_2x", "sens_sniper", "sens_freelook" })
                    saved.Erase(k);
            }
            if (version < 10)
            {
                // v10: PAID CHALLENGE INVITES (Settings, ONLINE) is new with the game's server and coins: an older
                // file has no say in it, it starts on (the invite popup's MUTE turns it off).
                saved.Erase("paid_invites");
            }
            if (version < 11)
            {
                // v11 (1.13): HIT FEEDBACK. The hit marker is an X at the crosshair; the orange ring bloom is a style
                // to pick (HIT MARKER STYLE), so every older file starts on the X alone. The new keys (colours, hit
                // sound, number style, damage direction) start on their defaults.
                saved.Erase("hit_ring");
            }
            if (version < 12)
            {
                // v12 (1.14): the hit feedback is one fixed look, HIT FEEDBACK's defaults (HudHits): its settings go,
                // whatever a player had picked (the merge would drop them anyway; named here so that none of them is ever
                // read again). DAMAGE NUMBERS stays, and since v13 the ENEMY OUTLINE's switch. (game.gd 1.14 _migrate_settings)
                foreach (string k in REMOVED_V12)
                    saved.Erase(k);
            }
        }

        /// _sanitize_settings: every number clamped into SETTING_RANGES, every on / off setting a bool (else its
        /// default), the frame rate one of FPS_OPTIONS, the gun a pickable one, the mode a known one.
        internal void SanitizeSettings()
        {
            GDict s = Settings;
            foreach (KeyValuePair<string, ReadOnlyCollection<long>> e in SETTING_RANGES)
                s[e.Key] = GMath.Clampi(GV.Int(s[e.Key]), e.Value[0], e.Value[1]);
            foreach (ReadOnlyCollection<string> list in new[] { BOOL_SETTINGS, BOOL_SETTINGS_R8 })
            {
                foreach (string k in list)
                {
                    if (!(s.Get(k) is bool))
                        s[k] = DEFAULT_SETTINGS[k];
                }
            }
            if (!FPS_OPTIONS.Contains(GV.Int(s["fps"])))
                s["fps"] = 60L;
            if (!SaveTables.PICKABLE.Contains(GV.Str(s["last_pick"])))
                s["last_pick"] = SaveTables.DEFAULT_PICK;
            if (!(s.Get("mode") is string mode && MODE_NAMES.ContainsKey(mode)))
                s["mode"] = DEFAULT_MODE;
        }

        /// _save_json(SETTINGS_PATH, settings), with the file's unknown keys merged back (PLAN 2.5c); nothing is
        /// written while the settings file is read-only (PLAN 2.5 b, c: said once in the log).
        void SaveSettingsFile()
        {
            if (settingsReadOnly)
            {
                if (!settingsNotSavedSaid)
                    Log?.Print("[LoneWolf] settings not saved: " + CarryOver.Name(SETTINGS_PATH) + " is read-only in this version");
                settingsNotSavedSaid = true;
                return;
            }
            GDict data = Settings;
            if (settingsUnknown != null && settingsUnknown.Count > 0)
            {
                data = settings.Duplicate();
                data.Merge(settingsUnknown, false);    // (none of these keys is a setting of this version)
            }
            WriteJson(files, SETTINGS_PATH, data);
        }

        /// A new install's settings: DEFAULT_SETTINGS.duplicate(true), in its order.
        static GDict DefaultSettings()
        {
            var d = new GDict();
            foreach (KeyValuePair<string, object> e in DEFAULT_SETTINGS)
                d[e.Key] = e.Value;
            return d;
        }

        /// A saved settings_version (or profile_version) as _migrate_settings (_migrate_profile) reads it: a
        /// number's int() (8.5 is 8), else 1.
        static long SavedVersion(object version) => GV.IsNum(version) ? GV.Int(version) : 1;

        const double TwoTo63 = 9223372036854775808.0;

        /// A saved settings_version (or profile_version) for PLAN 2.5c's version gate: its whole part, as
        /// _migrate_settings reads it (8.5 is 8), anything but a number version 1; but a number past a long's range
        /// (an edited file: 1e20, or 1e999 read as infinity) is the end of the range it lies on, so a positive one is
        /// newer than any build whatever int() makes of it on the phone's CPU (int() of such a float differs between
        /// ARM and x86).
        static long GateVersion(object version)
        {
            if (!(version is double d))
                return SavedVersion(version);
            if (double.IsNaN(d))
                return 1;
            if (d >= TwoTo63)
                return long.MaxValue;
            if (d < -TwoTo63)
                return long.MinValue;
            return (long)d;             // (toward zero, as int())
        }

        /// A saved version as a quarantine line names it: the gate's number, a float past a long's range as it is
        /// written (1E+20).
        static string VersionText(object version, long gate) =>
            version is double big && big >= TwoTo63 ? big.ToString("R", CultureInfo.InvariantCulture) : Num(gate);

        // ---------------------------------------------------------------- profile (game.gd)

        /// _ready's profile load (_load_profile): profile = DEFAULT_PROFILE.duplicate(true), then profile.json taken in
        /// (verified, migrated, merged, sanitized). THE GUARDS (PLAN 2.5 b, c), in place of Godot's keep-only-the-
        /// name-and-save, which writes over a profile whose signature fails at once and loses all of it but the name:
        /// a profile.json (or its .bak) that exists but does not read as a JSON object, one whose signature is
        /// missing, malformed or does not match (an edited file, or one from another phone: the key is this device's;
        /// in the port, more likely a port bug), and one whose profile_version is above this version's are
        /// quarantined (a copy) and read-only: in memory what could be read (the file's data, verified or not,
        /// migrated and sanitized; a failed signature still flags "save", as Godot's), never saved over the file; what
        /// did not verify never leaves the phone either (ProfileVerified false: ProfileToShare is Godot's profile).
        /// The file's unknown keys are kept and written back, signed. A missing file, or an empty object, is a first
        /// run (nothing to lose): a new install's profile, written at its first save. Fail closed: read-only from the
        /// first line on, writable only on the last, and the quarantine comes before the file's data is taken in, so
        /// a load that stops half way (a store, a log or a bug that throws) leaves nothing that writes the file. A
        /// GameState without a Guard (tools, the settings tests) can neither verify nor sign: it keeps a new install's
        /// profile, read-only, and never reads or writes the file. A release build without its save secret (PLAN
        /// 2.5d: ReleaseBuild) says so first, then reads the file as always; it never writes it.
        internal void LoadProfile()
        {
            profileReadOnly = true;
            profile = DefaultProfile();
            profileUnknown = new GDict();
            profileVerified = true;                    // (a new install's: nothing of a file in it yet)
            if (guard == null)
                return;
            if (NoSaveSecret)
                SayNoSaveSecret();
            GDict raw = CarryOver.ReadJson(files, clock, Log, PROFILE_PATH, out bool unreadable, out string readFrom);
            bool readOnly = unreadable && CarryOver.MIGRATION_WINDOW;
            if (raw.Count > 0)
            {
                object version = raw.Get("profile_version", 1L);
                long gate = GateVersion(version);
                if (!CarryOver.MayWrite(gate, PROFILE_VERSION))
                {
                    readOnly = true;
                    CarryOver.Quarantine(files, clock, Log, readFrom, "profile_version " + VersionText(version, gate)
                        + " is newer than this game's " + Num(PROFILE_VERSION));
                }
                GDict check = guard.VerifyDict(raw);
                if (!Verified(check))
                {
                    readOnly = true;                   // PLAN 2.5b: a file that fails to verify is read-only
                    profileVerified = false;           // (and never leaves the phone: ProfileToShare)
                    CarryOver.Quarantine(files, clock, Log, readFrom, SignatureProblem(raw));
                }
                ApplyVerified(check);
            }
            profileReadOnly = readOnly;
        }

        /// _apply_saved_profile: takes a saved profile (the signed dictionary of profile.json) into Profile: verified,
        /// brought up to this version, merged (keys this version does not know and wrongly typed values stay out of
        /// Profile; the unknown keys are kept to write back) and sanitized; returns whether the signature matched.
        /// One that does not match flags "save" (Guard) and, unlike Godot's, which keeps only its name, is taken in as
        /// it reads (PLAN 2.5b: nothing is reset in the migration window), the profile then read-only and unverified:
        /// what did not verify is never signed by this build and never leaves the phone (ProfileToShare).
        internal bool ApplySavedProfile(GDict raw)
        {
            if (guard == null)
                throw new InvalidOperationException("GameState has no Guard: a saved profile cannot be verified");
            GDict check = guard.VerifyDict(raw ?? new GDict());
            if (!Verified(check))
            {
                profileReadOnly = true;
                profileVerified = false;
            }
            return ApplyVerified(check);
        }

        /// The rest of _apply_saved_profile, for Guard.VerifyDict's answer (its "data" verified or not).
        bool ApplyVerified(GDict check)
        {
            bool ok = Verified(check);
            GDict data = check.Get("data") as GDict ?? new GDict();
            MigrateProfile(data);
            TakeFirsts(data);                               // (GameState.First.cs)
            var unknown = new GDict();
            foreach (KeyValuePair<string, object> e in data)
            {
                if (e.Key != MUTED_KEY && e.Key != EMOTES_KEY && e.Key != VICTORY_EMOTE_KEY && e.Key != BOT_ROUNDS_KEY && !DEFAULT_PROFILE.ContainsKey(e.Key))
                    unknown[e.Key] = e.Value;
            }
            profileUnknown = unknown;
            MergeInto(Profile, data);
            if (data.Has(MUTED_KEY))
                Profile[MUTED_KEY] = data[MUTED_KEY];      // (SanitizeProfile cleans it, or takes it away again)
            if (data.Has(EMOTES_KEY))
                Profile[EMOTES_KEY] = data[EMOTES_KEY];    // (and this one)
            if (data.Has(VICTORY_EMOTE_KEY))
                Profile[VICTORY_EMOTE_KEY] = data[VICTORY_EMOTE_KEY];    // (and this one)
            if (data.Has(BOT_ROUNDS_KEY))
                Profile[BOT_ROUNDS_KEY] = data[BOT_ROUNDS_KEY];    // (and this one)
            if (!ok)
                guard.Flag("save");
            SanitizeProfile();
            return ok;
        }

        static bool Verified(GDict check) => check.Get("ok") is bool ok && ok;

        /// Why a profile does not verify, as its quarantine line says: no "_sig" at all, a "_sig" that is not a
        /// non-empty text, or one that does not match.
        static string SignatureProblem(GDict raw)
        {
            if (!raw.Has("_sig"))
                return "is not signed";
            return raw["_sig"] is string sig && sig.Length > 0 ? "has a signature that does not match" : "has a malformed signature";
        }

        /// _migrate_profile: brings a saved profile from an older version up to PROFILE_VERSION, in place, before it
        /// is merged.
        internal static void MigrateProfile(GDict data)
        {
            long version = SavedVersion(data.Get("profile_version", 1L));
            if (version < 2)
            {
                // Version 2 added the guest login, the profile page's keys and the numbers per mode. A player who had
                // chosen a name was playing already: no login for them. Until then START was the bot duel (now
                // TRAINING GROUND) and every match counted only in the totals, so the totals become its numbers.
                data["guest_ok"] = Flag(data.Get("name_set"));
                data["modes"] = Dict("training", Dict("matches", data.Get("matches", 0L), "wins", data.Get("wins", 0L),
                    "kills", data.Get("kills", 0L)));
            }
            if (version < 3)
                data["history"] = new List<object>();     // version 3 keeps the last matches (HISTORY): none were kept before
            data["profile_version"] = (long)PROFILE_VERSION;
        }

        /// _sanitize_profile: the name cleaned (ROOKIE when nothing is left), the outfit a known one (or a newer game's:
        /// SaveTables.BundleInfoId, and the avatar likewise: KeepAvatar), every counter a
        /// whole number 0..COUNTER_MAX (wins never above matches, hits never above shots, headshots never above hits),
        /// the flags bools, "created" a time up to UNIX_MAX, the avatar, banner and poses known ones, the signature
        /// cleaned (SIGNATURE_MAX), one set of numbers per RECORD_MODES mode, and the friends, requests, recent
        /// players, blocks, mutes and HISTORY checked entry by entry (valid ids each once, names cleaned, at most their
        /// MAX_*). A value of another type (a profile set by hand) reads as its default; a name that is not a text
        /// reads as str() of it (Godot 4's String() of one stops _sanitize_profile half way with a script error).
        internal void SanitizeProfile() => Sanitize(Profile);

        /// _sanitize_profile on any profile dictionary (SanitizeProfile: on Profile).
        static void Sanitize(GDict p)
        {
            string n = Clean(AsText(p.Get("name")), NAME_MAX);
            p["name"] = n != "" ? n : "ROOKIE";
            p["bundle"] = SaveTables.BundleInfoId(AsText(p.Get("bundle")));
            foreach (string k in PROFILE_COUNTERS)
                p[k] = Count(p.Get(k));
            p["wins"] = Math.Min((long)p["wins"], (long)p["matches"]);
            p["hits"] = Math.Min((long)p["hits"], (long)p["shots"]);
            p["headshots"] = Math.Min((long)p["headshots"], (long)p["hits"]);
            p["name_set"] = Flag(p.Get("name_set"));
            p["guest_ok"] = Flag(p.Get("guest_ok"));
            p["created"] = Count(p.Get("created"), UNIX_MAX);
            p["avatar"] = KeepAvatar(AsText(p.Get("avatar", "")));
            if (!BANNERS.Contains(AsText(p.Get("banner", ""))))
                p["banner"] = DEFAULT_PROFILE["banner"];
            p["signature"] = Clean(AsText(p.Get("signature", "")), SIGNATURE_MAX);
            p["lobby_pose"] = p.Get("lobby_pose") is string lobby && LOBBY_POSES.Contains(lobby) ? lobby : "";
            p["victory_pose"] = p.Get("victory_pose") is string victory && VICTORY_POSES.Contains(victory) ? victory : "";
            var modes = new GDict();
            var savedModes = p.Get("modes") as GDict;
            foreach (string m in RECORD_MODES.Keys)
            {
                var src = savedModes?.Get(m) as GDict;
                var c = new GDict();
                foreach (string k in MODE_COUNTERS)
                    c[k] = Count(src?.Get(k));
                c["wins"] = Math.Min((long)c["wins"], (long)c["matches"]);
                modes[m] = c;
            }
            if (savedModes?.Get(BAY_MODE) is GDict bay && Count(bay.Get("matches")) > 0)
            {
                GDict c = ZeroCounts();
                foreach (string k in MODE_COUNTERS)
                    c[k] = Count(bay.Get(k));
                c["wins"] = Math.Min((long)c["wins"], (long)c["matches"]);
                modes[BAY_MODE] = c;
            }
            p["modes"] = modes;
            p["friends"] = PlayerMap(p.Get("friends"), MAX_FRIENDS, false);
            p["friend_in"] = PlayerMap(p.Get("friend_in"), MAX_REQUESTS, true);
            p["friend_out"] = PlayerMap(p.Get("friend_out"), MAX_REQUESTS, true);
            p["withdrawn"] = IdList(p.Get("withdrawn"), MAX_REQUESTS);
            var recent = new List<object>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            IList savedRecent = ArrayOf(p.Get("recent"));
            if (savedRecent != null)
            {
                foreach (object e in savedRecent)
                {
                    var d = e as GDict;
                    object id = d?.Get("id");
                    if (recent.Count < MAX_RECENT && IsId(id) && seen.Add((string)id))
                    {
                        recent.Add(Dict("id", id, "name", Clean(AsText(d.Get("name", "")), NAME_MAX),
                            "t", Count(d.Get("t"), UNIX_MAX)));
                    }
                }
            }
            p["recent"] = recent;
            p["blocked"] = BlockedList(p.Get("blocked"), MAX_BLOCKED);
            List<object> muted = BlockedList(p.Get(MUTED_KEY), MAX_MUTED);
            if (muted.Count > 0)
                p[MUTED_KEY] = muted;
            else
                p.Erase(MUTED_KEY);
            string wheel = EmoteWheel.Write(EmoteWheel.Read(p.Get(EMOTES_KEY) as string));
            if (wheel != EmoteWheel.Write(EmoteWheel.Read("")))
                p[EMOTES_KEY] = wheel;
            else
                p.Erase(EMOTES_KEY);
            KeepVictoryEmote(p, WinnersEmote.Read(p.Get(VICTORY_EMOTE_KEY)));
            long botRounds = BotLadder.Clean(Count(p.Get(BOT_ROUNDS_KEY)));
            if (botRounds > 0)
                p[BOT_ROUNDS_KEY] = botRounds;
            else
                p.Erase(BOT_ROUNDS_KEY);
            var history = new List<object>();
            IList savedHistory = ArrayOf(p.Get("history"));
            if (savedHistory != null)
            {
                foreach (object e in savedHistory)
                {
                    GDict h = HistoryEntry(e);
                    if (h.Count > 0 && history.Count < MAX_HISTORY)
                        history.Add(h);
                }
            }
            p["history"] = history;
            CleanFirsts(p);
        }

        /// _history_entry: one HISTORY entry from saved or untrusted data (see DEFAULT_PROFILE "history"): every value
        /// checked, names cleaned; {} when it is not one (an unknown result). A match played without internet (PLAY
        /// WITHOUT INTERNET) also has "local": true, a win because the opponent left the match "left_by_them": true
        /// (old entries have neither: false); a DUO / SQUAD match "size", "bots" and "with" (1 vs 1 entries keep their
        /// ten keys).
        internal static GDict HistoryEntry(object e)
        {
            if (!(e is GDict d) || !(d.Get("result") is string result) || !HISTORY_RESULTS.Contains(result))
                return new GDict();
            string who = d.Get("enemy") is string enemy ? Clean(enemy, NAME_MAX) : "";
            object id = d.Get("id");
            GDict entry = Dict("result", result,
                "mode", d.Get("mode") is string mode && IsRecordMode(mode) ? mode : DEFAULT_MODE,
                "enemy", who != "" ? who : "PLAYER", "id", IsId(id) ? (string)id : "",
                "score", Count(d.Get("score"), 99), "enemy_score", Count(d.Get("enemy_score"), 99),
                "kills", Count(d.Get("kills"), 999), "damage", Count(d.Get("damage"), 999999),
                "headshots", Count(d.Get("headshots"), 9999), "t", Count(d.Get("t"), UNIX_MAX));
            if (Flag(d.Get("local")))
                entry["local"] = true;                 // PLAY WITHOUT INTERNET (HISTORY shows LONE WOLF · LOCAL)
            if (Flag(d.Get("left_by_them")))
                entry["left_by_them"] = true;          // won because the opponent left (HISTORY: VICTORY, OPPONENT LEFT)
            long size = Count(d.Get("size"), 4);
            if (size == 2 || size == 4)                // DUO / SQUAD (HISTORY shows "DUO · VS BOTS", "SQUAD · WITH NAME")
            {
                entry["size"] = size;
                entry["bots"] = Count(d.Get("bots"), size * 2 - 1);
                entry["with"] = d.Get("with") is string mate ? Clean(mate, NAME_MAX) : "";
                long revives = Count(d.Get("revives"), 99);
                if (revives > 0)
                    entry["revives"] = revives;        // [Unity only] the mates he got up
            }
            string where = d.Get("map") is string map ? Clean(map, MAP_NAME_MAX) : "";
            if (where != "")
                entry["map"] = where;                  // [Unity only] where it was played
            if ((string)entry["mode"] == BAY_MODE)     // [Unity only] "#4 OF 20"
            {
                long men = Math.Max(Count(d.Get("men"), 99), 2);
                entry["men"] = men;
                entry["place"] = GMath.Clampi(Count(d.Get("place"), 99), 1, men);
            }
            return entry;
        }

        /// _count: a whole number 0..hi from a saved value (int() of a number; anything else counts as 0).
        internal static long Count(object v, long hi = COUNTER_MAX) => GV.IsNum(v) ? GMath.Clampi(GV.Int(v), 0, hi) : 0;

        /// _flag: a saved on / off value (anything but true counts as false).
        internal static bool Flag(object v) => v is bool on && on;

        /// _player_map: id -> {"name"} (with "t", a unix time, when timed) from a saved player list: valid ids only,
        /// names cleaned, at most `limit` entries.
        static GDict PlayerMap(object saved, int limit, bool timed)
        {
            var map = new GDict();
            if (!(saved is GDict from))
                return map;
            foreach (KeyValuePair<string, object> e in from)
            {
                if (IsId(e.Key) && e.Value is GDict d && map.Count < limit)
                {
                    GDict entry = Dict("name", Clean(AsText(d.Get("name", "")), NAME_MAX));
                    if (timed)
                        entry["t"] = Count(d.Get("t"), UNIX_MAX);
                    map[e.Key] = entry;
                }
            }
            return map;
        }

        /// _id_list: player ids from a saved value: valid ids only, each once, at most `limit`.
        static List<object> IdList(object saved, int limit)
        {
            var ids = new List<object>();
            IList from = ArrayOf(saved);
            if (from == null)
                return ids;
            foreach (object id in from)
            {
                if (ids.Count < limit && IsId(id) && !ids.Contains(id))
                    ids.Add(id);
            }
            return ids;
        }

        /// _blocked_list: the saved blocks (DEFAULT_PROFILE "blocked"), and the mutes the same way: valid ids only, each
        /// once, at most `limit` (MAX_BLOCKED, MAX_MUTED), names cleaned. A bare id, as builds before the name was kept
        /// saved a block, is a block without a name.
        static List<object> BlockedList(object saved, int limit)
        {
            var blocks = new List<object>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            IList from = ArrayOf(saved);
            if (from == null)
                return blocks;
            foreach (object e in from)
            {
                GDict d = e as GDict ?? Dict("id", e);
                object id = d.Get("id");
                if (blocks.Count < limit && IsId(id) && seen.Add((string)id))
                {
                    blocks.Add(Dict("id", id, "name", d.Get("name") is string who ? Clean(who, NAME_MAX) : "",
                        "t", Count(d.Get("t"), UNIX_MAX)));
                }
            }
            return blocks;
        }

        /// _mode_counts: a mode's numbers in the profile (profile.modes[m]: matches, wins, kills; m a key of
        /// RECORD_MODES); an unknown mode counts as the default one. Missing numbers (a profile set by hand) start
        /// at 0.
        GDict ModeCounts(string m)
        {
            GDict modes = Map("modes");
            if (!modes.Has(DEFAULT_MODE))
                modes[DEFAULT_MODE] = ZeroCounts();
            bool known = IsRecordMode(m);
            if (known && !modes.Has(m))
                modes[m] = ZeroCounts();
            string key = known ? m : DEFAULT_MODE;
            if (modes[key] is GDict counts)
                return counts;
            counts = ZeroCounts();
            modes[key] = counts;
            return counts;
        }

        static GDict ZeroCounts() => Dict("matches", 0L, "wins", 0L, "kills", 0L);

        /// clean_text: see CleanText. Godot walks the text's code points: a pair of surrogates is one (dropped).
        static string Clean(string t, int maxLen)
        {
            string upper = GStr.ToUpper(GStr.StripEdges(t ?? ""));
            var kept = new StringBuilder(upper.Length);
            for (int i = 0; i < upper.Length; i++)
            {
                char ch = upper[i];
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == ' ' || ch == '_' || ch == '-' || ch == '.')
                {
                    kept.Append(ch);
                }
                else if (ch >= 'À')
                {
                    int units = char.IsHighSurrogate(ch) && i + 1 < upper.Length && char.IsLowSurrogate(upper[i + 1]) ? 2 : 1;
                    kept.Append(FoldLetter(upper.Substring(i, units)));
                    i += units - 1;
                }
            }
            return GStr.Substr(GStr.StripEdges(kept.ToString()), 0, maxLen);
        }

        /// _fold_letter: the plain letter (a FOLD key) of an accented capital, "" for anything else (Godot's
        /// contains("") is false: "" too).
        internal static string FoldLetter(string ch)
        {
            if (string.IsNullOrEmpty(ch))
                return "";
            foreach (KeyValuePair<string, string> e in FOLD)
            {
                if (e.Value.IndexOf(ch, StringComparison.Ordinal) >= 0)
                    return e.Key;
            }
            return "";
        }

        /// A new install's profile: DEFAULT_PROFILE.duplicate(true), in its order (its dictionaries GDict, its lists
        /// List<object>); a new deep copy each call.
        public static GDict DefaultProfile() => (GDict)Mutable(DEFAULT_PROFILE);

        static object Mutable(object v)
        {
            switch (v)
            {
                case ReadOnlyDictionary<string, object> d:
                    var copy = new GDict();
                    foreach (KeyValuePair<string, object> e in d)
                        copy[e.Key] = Mutable(e.Value);
                    return copy;
                case ReadOnlyCollection<object> items:
                    var list = new List<object>(items.Count);
                    foreach (object x in items)
                        list.Add(Mutable(x));
                    return list;
                default:
                    return v;
            }
        }

        static ReadOnlyCollection<string> MakeAvatarIds()
        {
            var ids = new List<string> { (string)DEFAULT_PROFILE["avatar"] };
            ids.AddRange(AVATAR_ART);
            ids.AddRange(SaveTables.BUNDLE_INFO_IDS);
            return ids.AsReadOnly();
        }

        /// Profile[key] as the dictionary it holds: one that is missing or not a dictionary (a profile set by hand,
        /// where game.gd stops with a script error) is replaced by an empty one first.
        GDict Map(string key)
        {
            GDict p = Profile;
            if (p.Get(key) is GDict d)
                return d;
            d = new GDict();
            p[key] = d;
            return d;
        }

        /// Profile[key] as the list it holds (a List<object>): another list's items are copied into one, anything
        /// else (a profile set by hand) is replaced by an empty one first.
        List<object> Items(string key)
        {
            GDict p = Profile;
            object v = p.Get(key);
            if (v is List<object> list)
                return list;
            list = new List<object>();
            IList other = ArrayOf(v);
            if (other != null)
            {
                foreach (object x in other)
                    list.Add(x);
            }
            p[key] = list;
            return list;
        }

        /// v as Godot's Array (GV: a List<object> or another IList), else null.
        static IList ArrayOf(object v) => GV.TypeOf(v) == GV.T.Array ? (IList)v : null;

        /// is_player_id (see IsPlayerId).
        static bool IsId(object id) => id is string s && SaveTables.IsIdText(s);

        /// String(v) where game.gd converts a value it expects to be a text: the text itself, "" for null, else
        /// str() of it (Godot 4's String() of a number is a script error).
        static string AsText(object v) => v == null ? "" : GV.Str(v);

        /// int(v) where game.gd reads a number it keeps or made itself (a counter, a result, a team roster, the room's
        /// rules): a number, bool or text as int() reads it; anything else (null, a list or a dictionary, where int()
        /// stops game.gd with a script error) reads as `otherwise`.
        static long IntOr(object v, long otherwise)
        {
            switch (GV.TypeOf(v))
            {
                case GV.T.Int:
                case GV.T.Float:
                case GV.T.Bool:
                case GV.T.String:
                    return GV.Int(v);
                default:
                    return otherwise;
            }
        }

        /// A long as an int, past int's range its end (Godot's int is 64-bit).
        static int ToInt32(long v) => v > int.MaxValue ? int.MaxValue : (v < int.MinValue ? int.MinValue : (int)v);

        /// int(Time.get_unix_time_from_system()): the clock's wall time in whole seconds (the system's when the
        /// GameState has no clock).
        long UnixNow() => clock != null ? GV.Int(clock.UnixTime) : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        /// LW_ROUNDS_TO_WIN where game.gd reads it (not OS.has_feature("template")), else "".
        static string TestRoundsToWin()
        {
            IPlatform platform = Service<IPlatform>();
            if (platform == null || platform.HasFeature("template"))
                return "";
            return Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN") ?? "";
        }

        // ---------------------------------------------------------------- the saves' files (game.gd)

        /// write_json: writes a save so that a write cut short (a full phone, the app killed) never leaves a broken
        /// file in its place: the JSON (Godot's: tab-indented, keys sorted) goes to path + ".tmp" and is checked
        /// whole; only then does the old file become path + ".bak" and the new one take its name (renames, so one of
        /// the two is always complete). Returns whether the save was written; when it was not, the old file is
        /// untouched and no .tmp is left. Every lane's save of a Godot file goes through this (server_api.gd,
        /// net_chat.gd and device_restore.gd call Game.write_json); reading one: CarryOver.ReadJson.
        public static bool WriteJson(IFileStore files, string path, GDict data)
        {
            string text = GodotJson.Stringify(data, "\t");
            string tmp = path + ".tmp";
            if (!files.WriteText(tmp, text) || !string.Equals(files.ReadText(tmp), text, StringComparison.Ordinal))
            {
                files.Remove(tmp);
                return false;
            }
            if (files.Exists(path) && !files.Rename(path, path + ".bak"))
            {
                files.Remove(tmp);
                return false;
            }
            return files.Rename(tmp, path);
        }

        /// The log lines go to: the constructor's log, or Services' ILog at this moment (the game's constructor).
        ILog Log => logFromServices ? Service<ILog>() : log;

        static T Service<T>() where T : class => Services.TryGet(out T found) ? found : null;

        static string Num(long v) => v.ToString(CultureInfo.InvariantCulture);

        static ReadOnlyDictionary<string, object> Values(params object[] keysAndValues)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal);      // only ever added to: Godot's order
            for (int i = 0; i < keysAndValues.Length; i += 2)
                d.Add((string)keysAndValues[i], keysAndValues[i + 1]);
            return new ReadOnlyDictionary<string, object>(d);
        }

        /// A dictionary literal: the keys in their order.
        static GDict Dict(params object[] keysAndValues)
        {
            var d = new GDict();
            for (int i = 0; i < keysAndValues.Length; i += 2)
                d[(string)keysAndValues[i]] = keysAndValues[i + 1];
            return d;
        }

        /// An empty list of DEFAULT_PROFILE (read-only; DefaultProfile() makes each a List<object>).
        static ReadOnlyCollection<object> NoItems() => Array.AsReadOnly(new object[0]);

        static ReadOnlyDictionary<string, string> Texts(params string[] keysAndValues)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < keysAndValues.Length; i += 2)
                d.Add(keysAndValues[i], keysAndValues[i + 1]);
            return new ReadOnlyDictionary<string, string>(d);
        }

        static ReadOnlyDictionary<string, ReadOnlyCollection<long>> Ranges(params object[] keysAndBounds)
        {
            var d = new Dictionary<string, ReadOnlyCollection<long>>(StringComparer.Ordinal);
            for (int i = 0; i < keysAndBounds.Length; i += 3)
            {
                d.Add((string)keysAndBounds[i], Array.AsReadOnly(new[] {
                    Convert.ToInt64(keysAndBounds[i + 1], CultureInfo.InvariantCulture),
                    Convert.ToInt64(keysAndBounds[i + 2], CultureInfo.InvariantCulture) }));
            }
            return new ReadOnlyDictionary<string, ReadOnlyCollection<long>>(d);
        }
    }

    /// The files store that keeps PLAN 2.5a's snapshot of the Godot files (App's FileStore, the game's IFileStore) as
    /// DELETE MY DATA reaches it: the one way into the store's erase of the snapshot (the decision (a) of 10 Dec
    /// 2026; Tools/ported_from/data.txt, carry-over rule 3). Only CarryOver.EraseSnapshot calls it, and FileStore
    /// implements it explicitly (Tests/App/SnapshotTests.NothingButDeleteMyDataAndTheWindowsEndReachesTheErase).
    public interface ISnapshotKeeper
    {
        /// Erases every snapshot folder at the top of the files folder (godot_snapshot_*: the snapshot, its late copies,
        /// a copy left half made) and keeps their marker (unity_snapshot_done), so no later start snapshots the new
        /// guest's files; returns how many files went. A run whose snapshot could not be made writes nothing: this
        /// erases nothing there.
        int EraseSnapshotForDeleteMyData();
    }

    /// PLAN 2.5's carry-over guards, for every lane that reads a file the Godot game wrote (the data lane fills
    /// it; relay, server, social and hud call it). Nothing here ever deletes or changes the original file; its
    /// copies go only when the player asks DELETE MY DATA (EraseCopies), and so does the snapshot (EraseSnapshot).
    public static class CarryOver
    {
        /// True until the integrator ends the migration window (PLAN 2.5b): no new identity key, no reset
        /// profile, no settings written over an existing file this build could not read.
        public const bool MIGRATION_WINDOW = true;
        /// The words the settings panel and the lobby show while Unreadable has a line (PLAN 2.5b).
        public const string NOTICE = "Your saved data could not be read; nothing was changed";
        /// What a quarantine copy's name adds to its file's: <name>.unreadable-<unix ms>.
        public const string COPY_MARK = ".unreadable-";

        static readonly object Gate = new object();
        /// This run's quarantined files, oldest first: the user path and the line Lines() shows.
        static readonly List<KeyValuePair<string, string>> Remembered = new List<KeyValuePair<string, string>>();

        /// Copies user://<path> to <path>.unreadable-<unix ms>, logs "[LoneWolf] unreadable <path> <why>",
        /// remembers "<path>: <why>" for the UI's error, and returns the copy's user:// path.
        /// <path> in the lines is the user path without "user://". The copy is byte for byte and never replaces an
        /// earlier one (the next free millisecond is taken); the original is only read. One copy per content: a file
        /// that stays unreadable is quarantined again at every start, so when an earlier copy of it (a file of its
        /// folder named <name>.unreadable-<digits>) has the same bytes, no new copy is made and that one is returned
        /// (the lines are logged and remembered as for a new copy). A file that cannot be read or copied is logged
        /// and remembered all the same, with an error line, and "" is returned. It never throws for the store: a call
        /// that throws (IFileStore's contract says null or false) is a read or a copy that failed, its exception in
        /// the error line. The copy is made before any line is logged, so not even a log that throws can stop it.
        public static string Quarantine(IFileStore files, IClock clock, ILog log, string userPath, string why)
        {
            string name = Name(userPath);
            string line = name + ": " + (why ?? "");
            lock (Gate)
            {
                if (Remembered.FindIndex(r => r.Value == line) < 0)
                    Remembered.Add(new KeyValuePair<string, string>(userPath ?? "", line));
            }
            string copy = KeepACopy(files, clock, userPath, out string said, out bool kept);
            log?.Print("[LoneWolf] unreadable " + name + " " + (why ?? ""));
            if (kept)
                log?.Warn(said);
            else
                log?.Error(said);
            return copy;
        }

        /// Quarantine's copy of userPath: its path ("" when none could be made) and the line that says what became of
        /// it (kept: a copy exists). Every store call is caught here.
        static string KeepACopy(IFileStore files, IClock clock, string userPath, out string said, out bool kept)
        {
            string name = Name(userPath);
            kept = false;
            byte[] bytes;
            try
            {
                bytes = files?.ReadBytes(userPath);
            }
            catch (Exception e)
            {
                said = "[CarryOver] " + name + " could not be read, so no copy was made; the file is left as it is" + Thrown(e);
                return "";
            }
            if (bytes == null)
            {
                said = "[CarryOver] " + name + " could not be read, so no copy was made; the file is left as it is";
                return "";
            }
            string earlier = EarlierCopy(files, userPath, bytes);
            if (earlier != null)
            {
                kept = true;
                said = "[CarryOver] " + name + " is kept as it was; its copy: " + Name(earlier) + " (made before)";
                return earlier;
            }
            long ms = clock != null ? clock.UnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            try
            {
                for (int tries = 0; tries < 1000; tries++, ms++)
                {
                    string copy = userPath + COPY_MARK + ms.ToString(CultureInfo.InvariantCulture);
                    if (files.Exists(copy))
                        continue;
                    if (!files.WriteBytes(copy, bytes))
                        break;
                    kept = true;
                    said = "[CarryOver] " + name + " is kept as it was; its copy: " + Name(copy);
                    return copy;
                }
            }
            catch (Exception e)
            {
                said = "[CarryOver] " + name + " could not be copied; the file is left as it is" + Thrown(e);
                return "";
            }
            said = "[CarryOver] " + name + " could not be copied; the file is left as it is";
            return "";
        }

        /// The copy an earlier Quarantine made of these bytes: a file of userPath's folder named
        /// <name>.unreadable-<digits> with exactly these bytes (the first in ordinal order), or null. A folder that
        /// cannot be listed or a copy that cannot be read is no match: then a new copy is made (one too many, never
        /// one too few).
        static string EarlierCopy(IFileStore files, string userPath, byte[] bytes)
        {
            int slash = userPath.LastIndexOf('/');
            string folder = userPath.Substring(0, slash + 1);          // "user://" (or "user://sub/")
            string prefix = userPath.Substring(slash + 1) + COPY_MARK;
            try
            {
                string[] listed = files.List(folder);
                if (listed == null)
                    return null;
                var names = new List<string>(listed);
                names.Sort(StringComparer.Ordinal);
                foreach (string n in names)
                {
                    if (n == null || !n.StartsWith(prefix, StringComparison.Ordinal) || !DigitsFrom(n, prefix.Length))
                        continue;
                    byte[] other = files.ReadBytes(folder + n);
                    if (other != null && SameBytes(other, bytes))
                        return folder + n;
                }
            }
            catch (Exception)
            {
                // (the store threw: no earlier copy is known)
            }
            return null;
        }

        /// Whether s has one or more characters from `from` on and all of them are the digits 0-9.
        static bool DigitsFrom(string s, int from)
        {
            if (from >= s.Length)
                return false;
            for (int i = from; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9')
                    return false;
            }
            return true;
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        /// " (<exception type>: <its message>)" for an error line.
        static string Thrown(Exception e) => " (" + e.GetType().Name + ": " + e.Message + ")";

        /// Every "<path>: <why>" quarantined in this run (GameState.Unreadable shows them), oldest first; a copy.
        /// After DELETE MY DATA (EraseCopies) only the lines of files still there.
        public static List<string> Lines()
        {
            lock (Gate)
                return Remembered.ConvertAll(r => r.Value);
        }

        /// Tests only: forgets this run's lines.
        public static void ResetForTests()
        {
            lock (Gate)
                Remembered.Clear();
        }

        /// Whether a file name (no folder) is a quarantine copy's: <name>.unreadable-<digits>, <name> not empty.
        public static bool IsCopy(string fileName)
        {
            if (string.IsNullOrEmpty(fileName) || fileName.IndexOf('/') >= 0)
                return false;
            int at = fileName.LastIndexOf(COPY_MARK, StringComparison.Ordinal);
            return at > 0 && DigitsFrom(fileName, at + COPY_MARK.Length);
        }

        /// DELETE MY DATA's half for the quarantine copies: the ui lane's port of settings_account.gd erase_files
        /// calls it right after its own deletes (with the same root) and adds what it returns to its count. Godot's
        /// erase_files deletes a file at the top of user:// by its extension (SAVE_EXTENSIONS: json, key, bak, tmp,
        /// bin), and get_extension of a copy's name is "unreadable-<ms>", so that rule alone keeps every copy
        /// Quarantine made, and with them the profile, the settings, the identity key and the chats the player asked
        /// to delete (settings_account.gd DELETE_TEXT). This removes every file at the top of `root` (user:// in the
        /// game: every Godot save sits there, and so does each copy, beside its file) named <name>.unreadable-<digits>,
        /// then forgets this run's line of each file that is gone with all its copies (Unreadable, and the error the
        /// UI shows, are about files no longer there). Returns how many copies went. A copy the store does not
        /// remove (FileStore writes nothing in a run whose snapshot could not be made) stays, and so does its file's
        /// line; a store that throws throws nothing out of here. Nothing else is touched: not the saves themselves
        /// (erase_files'), not a file whose name only looks like a copy's, not a sub-folder, never a snapshot
        /// (godot_snapshot_<versionCode>/: PLAN 2.5a; DELETE MY DATA erases it in its own last step, EraseSnapshot).
        public static int EraseCopies(IFileStore files, string root = "user://")
        {
            if (files == null)
                return 0;
            string folder = string.IsNullOrEmpty(root) ? "user://" : root;
            if (!folder.EndsWith("/", StringComparison.Ordinal))
                folder += "/";
            int erased = 0;
            string[] listed;
            try
            {
                listed = files.List(folder);
            }
            catch (Exception)
            {
                listed = null;                  // (nothing listed: nothing erased, every line kept)
            }
            foreach (string name in listed ?? new string[0])
            {
                if (!IsCopy(name))
                    continue;
                try
                {
                    if (files.Remove(folder + name))
                        erased++;
                }
                catch (Exception)
                {
                    // (kept: the store let an error through; the file's line stays)
                }
            }
            lock (Gate)
                Remembered.RemoveAll(r => Gone(files, r.Key));
            return erased;
        }

        /// Whether a quarantined file and every copy of it are gone (a store that throws: not gone).
        static bool Gone(IFileStore files, string userPath)
        {
            try
            {
                if (string.IsNullOrEmpty(userPath) || files.Exists(userPath))
                    return false;
                int slash = userPath.LastIndexOf('/');
                string prefix = userPath.Substring(slash + 1) + COPY_MARK;
                string[] listed = files.List(userPath.Substring(0, slash + 1));
                if (listed == null)
                    return false;
                foreach (string n in listed)
                {
                    if (n != null && n.StartsWith(prefix, StringComparison.Ordinal) && DigitsFrom(n, prefix.Length))
                        return false;
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// DELETE MY DATA's last step (the decision (a) of 10 Dec 2026, PLAN 2.5a's one exception;
        /// Tools/ported_from/data.txt, carry-over rule 3): the snapshot the Unity app's first start made of the Godot
        /// files (godot_snapshot_<versionCode>/, with its late and half-made copies) holds the profile, the settings, the
        /// identity key, the friends and the chats that settings_account.gd's DELETE_TEXT promises to delete, so it goes
        /// too; its marker stays, so no later start takes the new guest's files for the Godot game's. The ui lane's port
        /// of run_delete calls it last, with the store it erased the saves with: after forget_everything, erase_files,
        /// EraseCopies and GameState.AfterDeleteMyData. Returns how many files of the snapshot went: 0 for a store that
        /// keeps none (a test's in-memory store), and in a run whose snapshot could not be made (nothing is written
        /// there). It never throws. Nothing else calls it, and nothing else erases a snapshot but the first start of a
        /// build whose migration window has ended (FileStore.OpenForGame: decision (b)).
        public static int EraseSnapshot(IFileStore files)
        {
            if (files is IFileStoreLayer layer)
                files = layer.Inner;            // a phone's sealing layer (SealedFileStore): the files folder's store keeps the snapshot
            if (files is not ISnapshotKeeper keeper)
                return 0;
            try
            {
                return keeper.EraseSnapshotForDeleteMyData();
            }
            catch (Exception)
            {
                return 0;                       // (FileStore's never throws: nothing here stops DELETE MY DATA)
            }
        }

        /// PLAN 2.5c: a file is written back only when its version is not newer than this build knows.
        public static bool MayWrite(long versionRead, long versionKnown) => versionRead <= versionKnown;

        /// game.gd read_json(path) with PLAN 2.5b: the file, or its .bak when the file is missing or does not read as
        /// a JSON object; an empty dictionary when neither does (what Godot reads). Each of the two that exists but
        /// does not read as a JSON object is quarantined (Quarantine): unreadable is then true, and in the migration
        /// window the caller keeps that save read-only. readFrom = the user path the data came from ("" = none).
        /// A store that throws for one of the two (its contract says false or null) cannot say whether that file
        /// exists, so it counts as a file that could not be read ("could not be read (<exception type>)"). ReadJson
        /// throws only what the log or the JSON parser throws: a caller keeps its save read-only until ReadJson has
        /// returned (fail closed, as GameState.LoadSettings does), so a load that stops there writes nothing.
        public static GDict ReadJson(IFileStore files, IClock clock, ILog log, string userPath, out bool unreadable, out string readFrom)
        {
            unreadable = false;
            readFrom = "";
            foreach (string p in new[] { userPath, userPath + ".bak" })
            {
                string text;
                try
                {
                    if (!files.Exists(p))
                        continue;
                    text = files.ReadText(p);
                }
                catch (Exception e)
                {
                    unreadable = true;
                    Quarantine(files, clock, log, p, "could not be read (" + e.GetType().Name + ")");
                    continue;
                }
                string why = JsonObjectProblem(text, out GDict data);
                if (why == null)
                {
                    readFrom = p;
                    return data;
                }
                unreadable = true;
                Quarantine(files, clock, log, p, why);
            }
            return new GDict();
        }

        /// Why a save's text is not a JSON object as Godot reads one (JSON.parse == OK and data is Dictionary), or
        /// null when it is (data = the object).
        static string JsonObjectProblem(string text, out GDict data)
        {
            data = null;
            if (text == null)
                return "could not be read";
            if (!GodotJson.TryParse(text, out object parsed, out int errorLine, out string errorMessage))
                return "is not JSON (line " + errorLine.ToString(CultureInfo.InvariantCulture) + ": " + errorMessage + ")";
            data = parsed as GDict;
            return data == null ? "is not a JSON object" : null;
        }

        /// A user path as the lines name it: "user://settings.json" -> "settings.json".
        internal static string Name(string userPath)
        {
            const string user = "user://";
            if (userPath == null)
                return "";
            return userPath.StartsWith(user, StringComparison.Ordinal) ? userPath.Substring(user.Length) : userPath;
        }
    }
}
