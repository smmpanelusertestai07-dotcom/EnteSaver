// The tours lane (STEP 2): tests/shots_menus.gd (main 8dca1cd), the MENUS tour, its engine-free half: the PNG names in
// the order the Godot tour saves them (the names tools/qa/capture.sh's script tours give), its lines (a check, a part
// of a lane this base does not have yet, the last line), the results it builds (_sample, and the rows its stub
// scoreboard gives), the honour cases, and the texts and numbers its checks compare. MenusTour runs the tour (the
// engine side); MenusRulesTests check this. It needs WolfArena.Core only (it builds under dotnet too).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class MenusRules
    {
        /// <summary>The Godot script the tour ports (--autotest=script:res://tests/shots_menus.gd).</summary>
        public const string SCRIPT = "res://tests/shots_menus.gd";

        /// <summary>LW_MENUS_STOP=lobby: "quick look while tuning the stage": the run stops after m02_lobby (no last
        /// line).</summary>
        public const string STOP_ENV = "LW_MENUS_STOP";
        public const string STOP_AT_LOBBY = "lobby";

        /// <summary>The lanes whose parts of the tour this base does not have: a part of theirs is skipped with a
        /// Skipped line naming the lane (TODO(lane)). (The smallui and social lanes' parts are in since sp-fixnow R6-2:
        /// the picture help, HOW TO PLAY, the HUD under the in-match settings and its editor; PROFILE, the ONLINE window
        /// and the TEAM bar.)</summary>
        public static readonly ReadOnlyCollection<string> LANES = Array.AsReadOnly(new[]
        {
            "lineup", "matchmake", "duelnet",
        });

        /// <summary>The results the tour shows, in its order (_sample's kinds).</summary>
        public static readonly ReadOnlyCollection<string> KINDS = Array.AsReadOnly(new[]
        {
            "victory", "defeat", "draw", "invalid", "online",
        });

        /// <summary>The modes whose "?" help the tour opens, in its order.</summary>
        public static readonly ReadOnlyCollection<string> HELP_MODES = Array.AsReadOnly(new[] { "lonewolf", "training" });

        /// <summary>ModeHelp.pages_of(m).size() at main (scripts/mode_help.gd PAGES): four pages for each mode.</summary>
        public const int HELP_PAGES = 4;

        /// <summary>Every PNG the tour saves, in the order it saves them (a run that skips a part saves fewer, in this
        /// order).</summary>
        public static readonly ReadOnlyCollection<string> SHOTS = Array.AsReadOnly(BuildShots());

        static string[] BuildShots()
        {
            var s = new List<string> { "m01_loading", "m02a_name_prompt", "m02_lobby", "m02b_select_mode" };
            foreach (string m in HELP_MODES)
                for (int i = 1; i <= HELP_PAGES; i++)
                    s.Add(HelpShot(m, i));
            s.AddRange(new[]
            {
                "m02c_lobby_lone_wolf", "m02d_lone_wolf_start", "m02g_size_box", "m02f_lobby_training",
                "m03_name_edit", "m03b_long_name", "m04_online", "m04b_friends",
                "m05_wardrobe", "m05b_wardrobe_pose", "m05c_wardrobe_equipped",
                "m07a_settings_hud", "m07_settings_display", "m07b_settings_extreme", "m08_settings_controls",
                "m09_settings_controls_more", "m10_settings_sensitivity", "m10b_settings_reset_confirm",
                "m11_settings_sound", "m11b_settings_account", "m11c_settings_privacy", "m11d_settings_delete_ask",
                "m04_how_to_play", "m12b_quit_dialog", "m13b_match_loading_online", "m13c_online_called_off",
                "m13_match_loading", "m14_pause", "m15_pause_settings", "m15b_pause_hud_editor",
            });
            foreach (string kind in KINDS)
            {
                s.Add(ResultsShot(kind));
                s.Add(TablesShot(kind));
            }
            return s.ToArray();
        }

        /// <summary>"m02h_help_%s_%d": page `page` (from 1) of mode `m`'s picture help.</summary>
        public static string HelpShot(string m, int page) => GStr.Format("m02h_help_%s_%d", m ?? "", (long)page);

        public static string ResultsShot(string kind) => GStr.Format("m16_results_%s", kind ?? "");

        public static string TablesShot(string kind) => GStr.Format("m16b_results_%s_tables", kind ?? "");

        /// <summary>Whether `saved` (PNG names, without .png) are SHOTS in SHOTS' order, each once.</summary>
        public static bool InOrder(IEnumerable<string> saved)
        {
            int at = 0;
            foreach (string name in saved ?? Array.Empty<string>())
            {
                int i = at;
                while (i < SHOTS.Count && !string.Equals(SHOTS[i], name, StringComparison.Ordinal))
                    i++;
                if (i >= SHOTS.Count)
                    return false;
                at = i + 1;
            }
            return true;
        }

        // ------------------------------------------------------------------ the lines

        /// <summary>_check's line: "ok   &lt;what&gt;" or "FAIL &lt;what&gt;".</summary>
        public static string CheckLine(bool ok, string what) => (ok ? "ok   " : "FAIL ") + (what ?? "");

        public const string DONE_PREFIX = "MENUS TOUR DONE fails=";

        /// <summary>The last line: "MENUS TOUR DONE fails=%d".</summary>
        public static string DoneLine(long fails) => GStr.Format("MENUS TOUR DONE fails=%d", fails);

        /// <summary>A DONE line's count of failed checks; false for any other line.</summary>
        public static bool IsDoneLine(string line, out long fails)
        {
            fails = 0;
            if (line == null || !line.StartsWith(DONE_PREFIX, StringComparison.Ordinal))
                return false;
            string n = line.Substring(DONE_PREFIX.Length);
            if (n.Length == 0 || n.Length > 9)
                return false;
            foreach (char c in n)
                if (c < '0' || c > '9')
                    return false;
            fails = long.Parse(n, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        public const string SKIP_PREFIX = "skipped: TODO(";

        /// <summary>A part of the tour that only `lane` makes (not on this base): "skipped: TODO(&lt;lane&gt;)
        /// &lt;what&gt;", where `what` is the check's own words. Not a failed check.</summary>
        public static string Skipped(string lane, string what) => SKIP_PREFIX + (lane ?? "") + ") " + (what ?? "");

        /// <summary>A PNG of such a part, not saved: "skipped: TODO(&lt;lane&gt;) &lt;shot&gt;.png: &lt;what&gt;".</summary>
        public static string SkippedShot(string lane, string shot, string what) =>
            Skipped(lane, (shot ?? "") + ".png: " + (what ?? ""));

        /// <summary>A Skipped line's lane; false for any other line.</summary>
        public static bool IsSkip(string line, out string lane)
        {
            lane = "";
            if (line == null || !line.StartsWith(SKIP_PREFIX, StringComparison.Ordinal))
                return false;
            int end = line.IndexOf(") ", SKIP_PREFIX.Length, StringComparison.Ordinal);
            if (end <= SKIP_PREFIX.Length)
                return false;
            lane = line.Substring(SKIP_PREFIX.Length, end - SKIP_PREFIX.Length);
            return true;
        }

        /// <summary>The run's line when there is no renderer (the Editor under -nographics): no PNG, the checks run.</summary>
        public const string NO_RENDERER = "menus: no renderer: no PNG is saved, the checks run";

        /// <summary>A check that reads the drawn screen, not made without a renderer (not a failed check).</summary>
        public static string NoRenderer(string what) => "menus: no renderer: not checked: " + (what ?? "");

        public const string NO_RENDERER_PREFIX = "menus: no renderer: ";

        public const string NOTE_PREFIX = "menus: ";

        /// <summary>A line on what the port does differently from the Godot tour at that point (not a check).</summary>
        public static string Note(string what) => NOTE_PREFIX + (what ?? "");

        /// <summary>
        /// The note when an Android back in the lobby opened the quit dialog over the SETTINGS instead of reaching them
        /// (the lobby's back skips a panel with a later visible sibling that is no layer of the lobby's own:
        /// SettingsPanel.Covered; its search layer, match card, notices and asks are marked as such since sp-fixnow
        /// R6-2). The check stays as it is (it fails); `undo` is what the tour taps then to go on where the Godot tour
        /// goes on.
        /// </summary>
        public static string StrayQuit(string undo) =>
            Note("back opened the quit dialog over the SETTINGS (Lobby.GoBack: SettingsPanel.Covered() counted a layer "
                + "over it): its CANCEL, then " + (undo ?? ""));

        // ------------------------------------------------------------------ the texts and numbers the checks compare

        public const string TRAINING_NAME = "TRAINING GROUND";
        public const string LONE_WOLF_NAME = "LONE WOLF";

        /// <summary>The mode card's line under the mode: the arena and, for TRAINING GROUND, the bot's level.</summary>
        public const string FORMAT_NORMAL = "Cargo Cage  ·  Bot: Normal";
        public const string FORMAT_HARD = "Cargo Cage  ·  Bot: Hard";
        public const string FORMAT_ARENA = "Cargo Cage";

        /// <summary>The bot match's card status (Loading.MatchStatus of TRAINING GROUND).</summary>
        public const string LOADING_TRAINING = "LOADING TRAINING GROUND (CARGO CAGE)...";

        public const string QUIT_MATCH = "QUIT MATCH";

        /// <summary>The 14-character name the pencil's editor gets (GameState.NAME_MAX).</summary>
        public const string LONG_NAME = "SHADOWHUNTER99";
        public const int NAME_MAX = 14;

        /// <summary>The online match's opponent (the online card and the online result).</summary>
        public const string ONLINE_OPPONENT = "SHADOWHUNTER77";

        /// <summary>What the lobby's notice says when an online match did not start.</summary>
        public const string CALLED_OFF = "before the match began";

        /// <summary>The bot match card's chips, as its labels join with "|".</summary>
        public static string MatchChips(long rounds) => GStr.Format("FIRST TO %d|1 VS BOT|BOT: NORMAL", rounds);

        /// <summary>HOW TO PLAY's line on the match's length.</summary>
        public static string FirstTo(long rounds) => GStr.Format("FIRST TO %d ROUNDS", rounds);

        /// <summary>The name label fits the player card at most this wide (px).</summary>
        public const double NAME_FITS_W = 170.0;

        /// <summary>The first start's name field ends above this share of the screen's height (the keyboard below).</summary>
        public const double NAME_TOP = 0.42;

        /// <summary>The bar's captions are drawn at least this bright (0..255).</summary>
        public const double CAPTION_LUM = 230.0;

        /// <summary>The drag on the character: from (0.42, 0.5) of the screen, 6 moves of 30 px to the right; it must turn
        /// it more than DRAG_TURN radians.</summary>
        public const double DRAG_X = 0.42;
        public const double DRAG_Y = 0.5;
        public const int DRAG_STEPS = 6;
        public const double DRAG_STEP_PX = 30.0;
        public const double DRAG_TURN = 0.3;

        /// <summary>A tap on a mode card's art: its middle, this far down from its top (never the DUEL tick or the "?").</summary>
        public const double TAP_ART_Y = 90.0;

        /// <summary>A tap on the player card: this far into it from its top left.</summary>
        public const double CARD_TAP_X = 34.0;
        public const double CARD_TAP_Y = 31.0;

        /// <summary>A tap outside the TEAM box: the screen's middle, this far from its top.</summary>
        public const double OUTSIDE_TAP_Y = 60.0;

        /// <summary>The picture the LoadingCache check loads (Godot: keyart.jpg; the Unity copy has keyart_clean.jpg).</summary>
        public const string CACHE_ART = "keyart_clean.jpg";

        /// <summary>The picture behind the results in their empty scene (as Godot's: UI.texture("keyart_clean.jpg")).</summary>
        public const string RESULTS_ART = "keyart_clean.jpg";

        /// <summary>A pixel's luminance (Rec. 709), in the units of r, g and b.</summary>
        public static double Luminance(double r, double g, double b) => r * 0.2126 + g * 0.7152 + b * 0.0722;

        /// <summary>How the picture help's page `i` (from 0) is reached: ["", "a swipe", "its dot", "the arrow"][min(i, 3)].</summary>
        public static string PageBy(int i)
        {
            switch (Math.Min(Math.Max(i, 0), 3))
            {
                case 1: return "a swipe";
                case 2: return "its dot";
                case 3: return "the arrow";
                default: return "";
            }
        }

        // The picture help's checks (_tour_mode_help's words), in the tour's order: the "?" opens it, its dots, each page
        // turned (HelpTurned, then its PNG: HelpShot), none after the last, the back arrow.

        /// <summary>"the ? opens %s's picture help on page 1 of %d (the mode is not picked)": mode `m`, `n` pages.</summary>
        public static string HelpOpens(string m, int n) =>
            GStr.Format("the ? opens %s's picture help on page 1 of %d (the mode is not picked)", m ?? "", (long)n);

        /// <summary>"%d page dots; no page before the first".</summary>
        public static string HelpDots(int n) => GStr.Format("%d page dots; no page before the first", (long)n);

        /// <summary>"%s help: page %d by %s": mode `m`'s page `i` (from 0) turned to as PageBy(i) says.</summary>
        public static string HelpTurned(string m, int i) =>
            GStr.Format("%s help: page %d by %s", m ?? "", (long)(i + 1), PageBy(i));

        public const string HELP_LAST = "no page after the last";
        public const string HELP_BACK = "the back arrow turns back a page";

        /// <summary>str(array) of strings, as GDScript prints it: [] or ["a", "b"].</summary>
        public static string ArrayText(IEnumerable<string> items)
        {
            var sb = new StringBuilder("[");
            bool first = true;
            foreach (string s in items ?? Array.Empty<string>())
            {
                if (!first)
                    sb.Append(", ");
                first = false;
                sb.Append('"').Append(s ?? "").Append('"');
            }
            return sb.Append(']').ToString();
        }

        // ------------------------------------------------------------------ the results (_sample, _results_scene)

        // [your rounds, theirs, your kills (one per round won), damage, headshots, HP left, XP]
        static readonly Dictionary<string, long[]> Numbers = new Dictionary<string, long[]>(StringComparer.Ordinal)
        {
            { "victory", new long[] { 5, 2, 5, 1176, 3, 112, 330 } },
            { "defeat", new long[] { 2, 5, 2, 537, 1, 0, 74 } },
            { "draw", new long[] { 4, 4, 4, 912, 1, 84, 150 } },
            { "invalid", new long[] { 1, 0, 1, 200, 1, 84, 0 } },
            { "online", new long[] { 5, 3, 5, 1214, 3, 96, 330 } },
        };

        // the opponent's numbers match the outcome: beaten, winner, or level on HP at the time-out [hp, kills, damage,
        // headshots]
        static readonly Dictionary<string, long[]> Theirs = new Dictionary<string, long[]>(StringComparer.Ordinal)
        {
            { "victory", new long[] { 0, 2, 488, 0 } },
            { "defeat", new long[] { 64, 5, 1000, 2 } },
            { "draw", new long[] { 84, 4, 916, 1 } },
            { "invalid", new long[] { 140, 0, 60, 0 } },
            { "online", new long[] { 0, 3, 652, 1 } },
        };

        /// <summary>
        /// _sample(kind): a result as the arena builds it: TRAINING GROUND against BOT VIPER (victory, defeat, draw,
        /// invalid), or an online LONE WOLF win against another player (online). `modeName`: Game.mode_name(m);
        /// `weapon`: the default pick's name. Godot's keys in its order; its ints as long, its floats as double.
        /// </summary>
        public static GDict Sample(string kind, Func<string, string> modeName, string weapon)
        {
            if (kind == null || !Numbers.TryGetValue(kind, out long[] n))
                throw new ArgumentException("no such result kind: " + kind, nameof(kind));
            bool online = kind == "online";
            bool won = kind == "victory" || online;
            string m = online ? "lonewolf" : "training";
            return new GDict
            {
                { "kind", kind },
                { "won", won },
                { "draw", kind == "draw" },
                { "invalid", kind == "invalid" },
                { "kills", n[2] },
                { "damage", n[3] },
                { "headshots", n[4] },
                { "accuracy", 46.7 },
                { "time", 412.0 },
                { "xp", n[6] },
                { "enemy", online ? ONLINE_OPPONENT : "BOT VIPER" },
                { "mode", modeName != null ? modeName(m) ?? "" : m },
                { "mode_id", m },
                { "map", "CARGO CAGE" },
                { "weapon", weapon ?? "" },
                { "score_player", n[0] },
                { "score_bot", n[1] },
                { "hp_left", n[5] },
                { "difficulty", online ? "ONLINE" : "NORMAL" },
                { "taken", won ? 88L : 200L },
                { "enemy_id", online ? GStr.Left(GStr.Sha256Text("shadowhunter77"), 32) : "" },
            };
        }

        /// <summary>The stub scoreboard's rows for result `r` (what the arena's scoreboard_rows() gives): the player
        /// (ROOKIE), then the opponent with the numbers of the outcome.</summary>
        public static List<GDict> ScoreRows(GDict r)
        {
            string kind = GV.Str(r.Get("kind", ""));
            if (!Theirs.TryGetValue(kind, out long[] e))
                throw new ArgumentException("no such result kind: " + kind, nameof(r));
            string gun = GV.Str(r.Get("weapon", ""));
            long hpLeft = GV.Int(r.Get("hp_left", 0L));
            return new List<GDict>
            {
                new GDict
                {
                    { "name", "ROOKIE" }, { "me", true }, { "alive", hpLeft > 0 }, { "hp", hpLeft },
                    { "kills", GV.Int(r.Get("kills", 0L)) }, { "damage", GV.Int(r.Get("damage", 0L)) },
                    { "headshots", GV.Int(r.Get("headshots", 0L)) }, { "accuracy", 47L },
                    { "rounds", GV.Int(r.Get("score_player", 0L)) }, { "weapon", gun },
                },
                new GDict
                {
                    { "name", GV.Str(r.Get("enemy", "")) }, { "me", false }, { "alive", e[0] > 0 }, { "hp", e[0] },
                    { "kills", e[1] }, { "damage", e[2] }, { "headshots", e[3] }, { "accuracy", 31L },
                    { "rounds", GV.Int(r.Get("score_bot", 0L)) }, { "weapon", gun },
                },
            };
        }

        /// <summary>The honour checks at the end: [result, the honour it earns, the check's words].</summary>
        public static List<(GDict result, string honour, string what)> HonourCases() => new List<(GDict, string, string)>
        {
            (new GDict { { "headshots", 2L }, { "hp_left", 50L }, { "taken", 150L } }, "SHARPSHOOTER", "honour SHARPSHOOTER"),
            (new GDict { { "headshots", 0L }, { "hp_left", 180L }, { "taken", 20L } }, "UNTOUCHABLE", "honour UNTOUCHABLE"),
            (new GDict { { "won", true }, { "headshots", 1L }, { "hp_left", 12L }, { "taken", 188L } }, "CLUTCH", "honour CLUTCH"),
            (new GDict { { "won", false }, { "headshots", 1L }, { "hp_left", 12L }, { "taken", 188L } }, "FIGHTER", "no CLUTCH without a win"),
            (new GDict { { "headshots", 0L }, { "hp_left", 0L }, { "taken", 200L } }, "FIGHTER", "honour FIGHTER"),
        };
    }
}
