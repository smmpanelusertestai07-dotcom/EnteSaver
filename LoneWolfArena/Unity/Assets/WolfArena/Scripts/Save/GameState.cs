// CONTRACT (data lane fills it): Assets/WolfArena/Scripts/Save/GameState.cs, assembly WolfArena.Save (engine-free).
// The data half of autoload/game.gd (settings v11, profile v3, friends, blocks, records, the HUD layout file),
// reading and writing the Godot game's own files byte-compatibly; autoload/guard.gd (the save signer) is Guard.cs.
// The engine half of game.gd (scene changes, colours, graphics levels, vibration calls) lives in App / UI and
// uses this. Members mirror game.gd (snake_case -> PascalCase); add the rest the same way.
//
// Data lane, ported from autoload/game.gd at the pin 19eeff1 (Tools/ported_from/data.txt). Done: the settings half
// (STEP 1d: the constants, _ready's settings load, _merge_into, _apply_saved_settings, _migrate_settings,
// reset_settings, _sanitize_settings, save_settings, persist_settings, write_json, the mode / team_size / practice /
// duel accessors, vibration_on, fps_options_for, crosshair_scale) and CarryOver (PLAN 2.5 b, c), which replaces
// read_json's start-fresh-over-it for every lane. The profile half is STEP 1e. Goldens: Goldens/Save/settings/,
// game_constants.json, names.json (make_save.gd, Godot 4.7.2); tests: Tests/Save/CarryOverTests.cs,
// SettingsConstantsTests.cs, SettingsTests.cs.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Save
{
    public sealed class GameState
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
        /// DUO / SQUAD between two phones: the release's off switch (false hides the TEAM bar).
        public const bool TEAMS_ONLINE = true;
        /// A match is first to ROUNDS_TO_WIN rounds; a custom room sets its own (RoundsToWin).
        public const int ROUNDS_TO_WIN = 5;
        public const int SETTINGS_VERSION = 11;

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
            "hit_ring", false,             // HIT MARKER STYLE: the X with the ring bloom (true) or the X alone (false, v11)
            "enemy_outline", true,         // ENEMY OUTLINE: a coloured edge round the other side's fighters (CharacterModel)
            "gunshot_alerts", true,        // GUNSHOT ALERTS: marks toward unseen shooters within 60 m (HUD)
            "kill_badges", true,           // KILL STREAK BADGES: the elimination badge and streak words (HUD)
            "damage_numbers", true,        // DAMAGE NUMBERS (fixed on until v8)
            "dynamic_crosshair", true,     // CROSSHAIR DYNAMIC (widens with the spread) / FIXED (fixed on until v8)
            // 1.13, SETTINGS > IN-MATCH > HIT FEEDBACK (v11): the colours are indices into the lists named
            "outline_color", 0L,           // OUTLINE COLOR: CharacterModel.OUTLINE_COLORS (RED)
            "hit_marker", true,            // HIT MARKER: the X at the crosshair on a hit (HUD)
            "hit_marker_color", 0L,        // HIT MARKER COLOR: HUD.MARKER_COLORS (WHITE)
            "headshot_color", 0L,          // HEADSHOT COLOR: HUD.HEAD_COLORS (YELLOW), the head's marker and numbers
            "hit_sound", true,             // HIT SOUND: the tick of a hit and a headshot (the kill's sound stays)
            "damage_color", 0L,            // DAMAGE COLOR: HUD.DAMAGE_COLORS (YELLOW)
            "damage_style", 0L,            // DAMAGE NUMBERS STYLE: HUD.DMG_FLOAT (each hit rises from where it hit) / HUD.DMG_STACK
            "damage_direction", true);     // DAMAGE DIRECTION: the red marks toward whoever hit you (HUD)
        /// Round 8's on / off settings (checked like BOOL_SETTINGS).
        public static readonly ReadOnlyCollection<string> BOOL_SETTINGS_R8 = Array.AsReadOnly(new[] {
            "wall_quick", "hit_ring", "enemy_outline", "gunshot_alerts", "kill_badges", "damage_numbers",
            "dynamic_crosshair", "practice", "duel", "hit_marker", "hit_sound", "damage_direction" });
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
        /// Valid ranges of the numeric settings ([low, high], in game.gd's order). Values outside them (an edited or
        /// corrupted settings file) are clamped on load and on save, so nothing can index past a list or overdrive a
        /// value. Each colour and style range ends at its SaveTables table's last index (SettingsConstantsTests).
        public static readonly ReadOnlyDictionary<string, ReadOnlyCollection<long>> SETTING_RANGES = Ranges(
            "graphics", 0, 3, "sens_general", 0, 200, "sens_reddot", 0, 200, "sens_2x", 0, 200,
            "sens_sniper", 0, 200, "sens_freelook", 0, 200, "vol_sfx", 0, 100, "vol_music", 0, 100,
            "difficulty", 0, 2, "aim_precision", 0, 2, "left_fire", 0, 2, "run_mode", 0, 2,
            "vol_voice", 0, 100, "mic_mode", 0, 2, "speaker_mode", 0, 2,
            "challenges_from", CHALLENGES_EVERYONE, CHALLENGES_NOBODY, "team_status", 0, 2, "team_size", 1, 4,
            "outline_color", 0, 4, "hit_marker_color", 0, 4, "headshot_color", 0, 4, "damage_color", 0, 4,
            "damage_style", 0, 1);
        /// On/off settings: anything but true or false falls back to the default.
        public static readonly ReadOnlyCollection<string> BOOL_SETTINGS = Array.AsReadOnly(new[] {
            "graphics_auto", "graphics_auto_done", "dynamic_joystick", "vibrate_footsteps", "vibrate_damage",
            "vibrate_shooting", "vibration", "visual_effects", "reload_button", "switch_button", "reload_on_crosshair",
            "hold_fire_scope", "freelook_button", "chat", "friend_chat", "show_career", "push_to_talk", "friend_requests",
            "direct_connect", "minimap_turns", "team_fill", "paid_invites" });
        /// What each kind of buzz needs on: the reference's vibration rows (CONTROLS) and, out of a match, the lobby's
        /// (ONLINE).
        public static readonly ReadOnlyDictionary<string, string> VIBRATE_KEYS = Texts(
            "footsteps", "vibrate_footsteps", "damage", "vibrate_damage", "shooting", "vibrate_shooting", "lobby", "vibration");
        /// Every frame rate the setting can hold; the settings offer those the screen can show (FpsOptionsFor).
        public static readonly ReadOnlyCollection<long> FPS_OPTIONS = Array.AsReadOnly(new[] { 30L, 60L, 90L, 120L });
        /// The crosshair's scale: the size the HUD drew before version 5 made it a setting (version 6 made it fixed
        /// again, white like the reference's; it turns red on an enemy).
        public const double CROSSHAIR_SCALE = 1.05;
        public static readonly ReadOnlyCollection<string> DIFFICULTY_NAMES = Array.AsReadOnly(new[] { "EASY", "NORMAL", "HARD" });
        public static readonly ReadOnlyCollection<string> GRAPHICS_NAMES = Array.AsReadOnly(new[] { "LOW", "MEDIUM", "HIGH", "EXTREME" });
        public const int XP_PER_LEVEL = 500;
        public const int PROFILE_VERSION = 3;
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

        /// GameState as the game makes it: the log is Services' ILog, looked up each time a line is logged (AppRoot
        /// registers it first, in RegisterPlatform; a GameState made before that logs as soon as it is there).
        public GameState(IFileStore files, IClock clock, Guard guard)
            : this(files, clock, guard, null)
        {
            logFromServices = true;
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
        public GDict Profile => throw new NotImplementedException();
        public GDict HudLayout => throw new NotImplementedException();
        public GDict LastResult { get; set; }
        public GDict TeamMatch { get; set; }
        public GDict RoomRules { get; set; }
        public bool Online { get; set; }

        /// The mode START plays (a key of MODE_NAMES), kept as the setting "mode": SaveSettings() stores it. Anything
        /// else sets the default mode.
        public string Mode
        {
            get => GV.Str(Settings.Get("mode", DEFAULT_MODE));
            set => Settings["mode"] = value != null && MODE_NAMES.ContainsKey(value) ? value : DEFAULT_MODE;
        }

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

        /// LONE WOLF's team type DUEL (with team_size 1, START plays the 1 vs 1 against the friend in the group), kept
        /// as the setting "duel" (missing in older saves: SOLO).
        public bool Duel
        {
            get => Settings.Get("duel") is bool on && on;
            set => Settings["duel"] = value;
        }

        /// game.gd _ready's loads: the settings (and AUTO graphics' first run), then apply_settings(). The profile
        /// (STEP 1e) and the HUD layout (the hud lane's HudLayout) join here.
        public void LoadAll()
        {
            LoadSettings();
            if (GV.Truthy(settings["graphics_auto"]) && !GV.Truthy(settings["graphics_auto_done"]))
                StartAutoGraphics();        // the first run: a guess now, measured in the lobby
            ApplySettings();
        }

        /// The carry-over guards (PLAN 2.5 b, c): a Godot file that could not be read or verified, or is newer
        /// than this build knows, is quarantined (<name>.unreadable-<ms>), kept read-only and never written;
        /// Unreadable holds "<file>: <why>" lines for the error the UI shows (CarryOver.NOTICE). The settings are
        /// also read-only until LoadAll has read them (fail closed).
        public bool SettingsReadOnly => settingsReadOnly;
        public bool ProfileReadOnly => throw new NotImplementedException();
        public List<string> Unreadable => CarryOver.Lines();

        /// game.gd save_settings: checks and writes the settings, applies them and raises SettingsChanged.
        public void SaveSettings()
        {
            SanitizeSettings();
            SaveSettingsFile();
            ApplySettings();
            SettingsChanged?.Invoke();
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
        /// keys go too (a new install has none); a read-only settings file stays read-only.
        public void ResetSettings()
        {
            settings = DefaultSettings();
            settingsUnknown = new GDict();
            ApplySavedSettings(new GDict());
            if (GV.Truthy(settings["graphics_auto"]))
                StartAutoGraphics();
            ApplySettings();
        }

        /// game.gd apply_settings() (the frame cap, the audio buses) and start_auto_graphics() (PerfGovernor's first
        /// guess for this phone, then its measurement) are the engine half's (App / UI): it sets these hooks at start,
        /// and GameState calls them where game.gd calls those (LoadAll, SaveSettings, ResetSettings). Unset (tests,
        /// tools): nothing happens.
        public Action ApplySettingsHook { get; set; }
        public Action StartAutoGraphicsHook { get; set; }
        public void ApplySettings() => ApplySettingsHook?.Invoke();
        public void StartAutoGraphics() => StartAutoGraphicsHook?.Invoke();

        public void SaveProfile() => throw new NotImplementedException();
        public void SaveHudLayout(GDict layout) => throw new NotImplementedException();
        public string TeamType(string m = "") => throw new NotImplementedException();
        public void SetTeamType(string t) => throw new NotImplementedException();
        public string ModeName(string m = "") => throw new NotImplementedException();
        public int RoundsToWin(bool onlineMatch = false) => throw new NotImplementedException();
        public bool IsPlayerId(object id) => throw new NotImplementedException();
        public List<string> AvatarIds() => throw new NotImplementedException();
        public bool IsFriend(string id) => throw new NotImplementedException();
        public void AddFriend(string id, string friendName) => throw new NotImplementedException();
        public void RemoveFriend(string id) => throw new NotImplementedException();
        public bool IsBlocked(string id) => throw new NotImplementedException();
        public GDict BlockedIds() => throw new NotImplementedException();
        public void Block(string id, string who = "") => throw new NotImplementedException();
        public void Unblock(string id) => throw new NotImplementedException();
        public string RandomName() => throw new NotImplementedException();
        public string CleanName(string t) => throw new NotImplementedException();
        public string CleanText(string t, int maxLen) => throw new NotImplementedException();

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

        public void CountMatch(string m = DEFAULT_MODE) => throw new NotImplementedException();
        public void RecordMatch(GDict result) => throw new NotImplementedException();
        public string TeamMateName(GDict tm) => throw new NotImplementedException();
        public int Level() => throw new NotImplementedException();
        public double LevelProgress() => throw new NotImplementedException();
        public void Mark(string what) => throw new NotImplementedException();  // "[LoneWolf] <what>" once per run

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
                    string shown = version is double big && big >= TwoTo63 ? big.ToString("R", CultureInfo.InvariantCulture) : Num(gate);
                    CarryOver.Quarantine(files, clock, Log, readFrom, "settings_version " + shown
                        + " is newer than this game's " + Num(SETTINGS_VERSION));
                }
            }
            ApplySavedSettings(saved);                 // (migrates `saved` in place)
            foreach (KeyValuePair<string, object> e in saved)
            {
                if (!DEFAULT_SETTINGS.ContainsKey(e.Key) && !FIXED_SETTINGS.ContainsKey(e.Key))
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

        /// A saved settings_version as _migrate_settings reads it: a number's int() (8.5 is 8), else 1.
        static long SavedVersion(object version) => GV.IsNum(version) ? GV.Int(version) : 1;

        const double TwoTo63 = 9223372036854775808.0;

        /// A saved settings_version for PLAN 2.5c's version gate: its whole part, as _migrate_settings reads it (8.5
        /// is 8), anything but a number version 1; but a number past a long's range (an edited file: 1e20, or 1e999
        /// read as infinity) is the end of the range it lies on, so a positive one is newer than any build whatever
        /// int() makes of it on the phone's CPU (int() of such a float differs between ARM and x86).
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

    /// PLAN 2.5's carry-over guards, for every lane that reads a file the Godot game wrote (the data lane fills
    /// it; relay, server, social and hud call it). Nothing here ever deletes or changes the original file.
    public static class CarryOver
    {
        /// True until the integrator ends the migration window (PLAN 2.5b): no new identity key, no reset
        /// profile, no settings written over an existing file this build could not read.
        public const bool MIGRATION_WINDOW = true;
        /// The words the settings panel and the lobby show while Unreadable has a line (PLAN 2.5b).
        public const string NOTICE = "Your saved data could not be read; nothing was changed";

        static readonly object Gate = new object();
        static readonly List<string> Remembered = new List<string>();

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
                if (!Remembered.Contains(line))
                    Remembered.Add(line);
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
                    string copy = userPath + ".unreadable-" + ms.ToString(CultureInfo.InvariantCulture);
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
            string prefix = userPath.Substring(slash + 1) + ".unreadable-";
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
        public static List<string> Lines()
        {
            lock (Gate)
                return new List<string>(Remembered);
        }

        /// Tests only: forgets this run's lines.
        public static void ResetForTests()
        {
            lock (Gate)
                Remembered.Clear();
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
