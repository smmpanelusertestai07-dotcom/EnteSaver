// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): tests/shots_results.gd (pin
// 524c5cd, its last commit ed20d823), the RESULTS tour, its engine-free half: the kinds in the tour's order, the results
// it builds (_sample) and the rows of its stub scoreboard (_scene), its PNG names (res_<kind>_1, res_<kind>_2: the
// names tools/qa/capture.sh's script tours give, so each pairs with Godot's own PNG of that name), its lines and its
// verdict. ResultsTour runs the tour (the engine side); ShotToursRulesTests check this. It needs WolfArena.Core only (it
// builds under dotnet too: Dotnet/WolfArena.Tour.Tests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class ResultsTourRules
    {
        /// <summary>The Godot script the tour ports (--autotest=script:res://tests/shots_results.gd).</summary>
        public const string SCRIPT = "res://tests/shots_results.gd";

        /// <summary>The results the tour shows, in its order (run()'s kinds).</summary>
        public static readonly ReadOnlyCollection<string> KINDS = Array.AsReadOnly(new[]
        {
            "victory", "defeat", "draw", "squad", "online", "left",
        });

        /// <summary>The profile's name while the tour runs (Game.profile.name = "ROOKIE"; put back at the end).</summary>
        public const string PLAYER = "ROOKIE";

        /// <summary>The online results' opponent (online and left).</summary>
        public const string ONLINE_OPPONENT = "SHADOWHUNTER77";

        /// <summary>The key art behind the results (_scene: UI.texture("keyart_clean.jpg")).</summary>
        public const string ART = "keyart_clean.jpg";

        /// <summary>The empty scene's root name (_scene: root.name = "ResultsTest"): back on page 2 stays in it.</summary>
        public const string STAGE = "ResultsTest";

        /// <summary>at.wait(2.4) after the results are up (their intro), 0.6 after CONTINUE, 0.2 after back.</summary>
        public const double INTRO_S = 2.4, TURN_S = 0.6, BACK_S = 0.2;

        /// <summary>_scene's at.wait(0.3) between the empty scene and the results on top of it.</summary>
        public const double STAGE_S = 0.3;

        /// <summary>"res_%s_1": page 1 of a result (the character, the title, the plate, CONTINUE).</summary>
        public static string PageShot(string kind, int page) => GStr.Format("res_%s_%d", kind ?? "", (long)page);

        /// <summary>Every PNG the tour saves, in the order it saves them: each kind's page 1, then its page 2.</summary>
        public static readonly ReadOnlyCollection<string> SHOTS = Array.AsReadOnly(BuildShots());

        static string[] BuildShots()
        {
            var s = new List<string>();
            foreach (string kind in KINDS)
            {
                s.Add(PageShot(kind, 1));
                s.Add(PageShot(kind, 2));
            }
            return s.ToArray();
        }

        // ------------------------------------------------------------------ the lines

        /// <summary>_check's line: "ok   &lt;what&gt;" or "FAIL &lt;what&gt;".</summary>
        public static string CheckLine(bool ok, string what) => (ok ? "ok   " : "FAIL ") + (what ?? "");

        public const string DONE_PREFIX = "RESULTS TOUR DONE fails=";

        /// <summary>The last line: "RESULTS TOUR DONE fails=%d".</summary>
        public static string DoneLine(long fails) => GStr.Format("RESULTS TOUR DONE fails=%d", fails);

        /// <summary>run()'s return: 1 when a check failed, else 0 (not the count: shots_results.gd returns 1 or 0).</summary>
        public static int Verdict(int fails) => fails > 0 ? 1 : 0;

        /// <summary>The run's line when there is no renderer (the Editor under -nographics): no PNG, the checks run.</summary>
        public const string NO_RENDERER = "results: no renderer: no PNG is saved, the checks run";

        /// <summary>The line before the character check without a renderer: the port's results screen makes the character
        /// model only with a graphics device (ModelHeroView), so the check holds the hero view's kind and its box instead.</summary>
        public const string NO_RENDERER_HERO =
            "results: no renderer: page 1's hero is the character model's view (ModelHeroView), its model is made only with a graphics device";

        // the check's words, as shots_results.gd writes them (%s: the kind)
        public static string OnPage1(string kind) => GStr.Format("%s: the results open on page 1", kind ?? "");
        public static string HeroAndPlate(string kind) => GStr.Format("%s: page 1 has the character and its plate", kind ?? "");
        public static string ContinueNoLobby(string kind) => GStr.Format("%s: CONTINUE, no LOBBY on page 1", kind ?? "");
        public static string ContinueOpens(string kind) => GStr.Format("%s: CONTINUE opens page 2 with LOBBY", kind ?? "");
        public static string TwoSides(string kind, string s0, string s1) =>
            GStr.Format("%s: two side names (%s / %s)", kind ?? "", s0 ?? "", s1 ?? "");
        public static string BackToPage1(string kind) => GStr.Format("%s: back on page 2 goes back to page 1", kind ?? "");

        // ------------------------------------------------------------------ the results (_sample, _scene)

        // [your rounds, theirs, your kills, damage, headshots, HP left, XP]
        static readonly Dictionary<string, long[]> Numbers = new Dictionary<string, long[]>(StringComparer.Ordinal)
        {
            { "victory", new long[] { 5, 2, 5, 1176, 3, 112, 330 } },
            { "defeat", new long[] { 2, 5, 2, 537, 1, 0, 74 } },
            { "draw", new long[] { 4, 4, 4, 912, 1, 84, 150 } },
            { "squad", new long[] { 4, 2, 6, 1420, 2, 96, 420 } },
            { "online", new long[] { 5, 3, 5, 1214, 3, 96, 330 } },
            { "left", new long[] { 2, 1, 2, 400, 0, 160, 220 } },
        };

        // the SQUAD result's eight rows, by slot
        static readonly string[] SquadNames = { "ROOKIE", "KAI", "NOVA", "REX", "ONYX", "TITAN", "ZED", "BLAZE" };
        static readonly long[] SquadKills = { 6, 3, 2, 1, 2, 1, 1, 0 };
        static readonly long[] SquadDeaths = { 1, 2, 2, 3, 4, 4, 4, 4 };
        static readonly long[] SquadKnocks = { 5, 2, 2, 1, 2, 1, 1, 0 };
        static readonly long[] SquadRevives = { 1, 2, 0, 1, 0, 1, 0, 0 };
        static readonly long[] SquadDamage = { 1420, 860, 702, 455, 690, 540, 320, 110 };
        static readonly long[] SquadHeadshots = { 2, 1, 0, 0, 1, 0, 0, 0 };

        /// <summary>
        /// _sample(kind): a result as the arena builds it: TRAINING GROUND against BOT VIPER (victory, defeat, draw), a
        /// SQUAD win with its eight rows (squad), an online LONE WOLF win against another player (online) and one whose
        /// opponent left (left). `modeName`: Game.mode_name(m); `weapon`: the default pick's name. Godot's keys in its
        /// order (squad's merge keeps the keys it replaces where they were and adds the new ones at the end); its ints as
        /// long, its floats as double.
        /// </summary>
        public static GDict Sample(string kind, Func<string, string> modeName, string weapon)
        {
            if (kind == null || !Numbers.TryGetValue(kind, out long[] n))
                throw new ArgumentException("no such result kind: " + kind, nameof(kind));
            bool online = kind == "online" || kind == "left";
            bool won = kind == "victory" || kind == "online" || kind == "left" || kind == "squad";
            string m = online ? "lonewolf" : "training";
            var r = new GDict
            {
                { "kind", kind },
                { "won", won },
                { "draw", kind == "draw" },
                { "invalid", false },
                { "kills", n[2] },
                { "damage", n[3] },
                { "headshots", n[4] },
                { "accuracy", 46.7 },
                { "time", 412.0 },
                { "xp", n[6] },
                { "deaths", won ? 2L : 5L },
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
                { "opponent_left", kind == "left" },
            };
            if (kind == "squad")
            {
                var rows = new List<object>();
                for (int i = 0; i < 8; i++)
                {
                    bool mine = i < 4;
                    rows.Add(new GDict
                    {
                        { "name", SquadNames[i] }, { "me", i == 0 }, { "ally", mine }, { "team", mine ? 0L : 1L },
                        { "slot", (long)i }, { "status", i < 6 ? "up" : "down" }, { "bot", i > 0 }, { "kills", SquadKills[i] },
                        { "deaths", SquadDeaths[i] }, { "knocks", SquadKnocks[i] }, { "revives", SquadRevives[i] },
                        { "damage", SquadDamage[i] }, { "headshots", SquadHeadshots[i] }, { "accuracy", 38L }, { "hp", 96L },
                        { "alive", i < 6 },
                    });
                }
                // r.merge({...}, true): the replaced keys stay where they are, the new ones come last in the merge's order
                r["team"] = true;
                r["team_size"] = 4L;
                r["rows"] = rows;
                r["mode"] = "SQUAD";
                r["mode_id"] = "squad";
                r["enemy"] = "ORANGE TEAM";
                r["knocks"] = 5L;
                r["revives"] = 1L;
                r["bots"] = 7L;
                r["online"] = false;
            }
            return r;
        }

        /// <summary>The stub scoreboard's rows for result `r` (_scene's root.rows: what the arena's scoreboard_rows()
        /// gives): the player (ROOKIE), then the opponent, beaten (0 HP) after a win.</summary>
        public static List<GDict> ScoreRows(GDict r)
        {
            if (r == null)
                throw new ArgumentNullException(nameof(r));
            bool won = GV.Truthy(r.Get("won", false));
            return new List<GDict>
            {
                new GDict
                {
                    { "name", PLAYER }, { "me", true }, { "hp", GV.Int(r.Get("hp_left", 0L)) }, { "kills", GV.Int(r.Get("kills", 0L)) },
                    { "damage", GV.Int(r.Get("damage", 0L)) }, { "headshots", GV.Int(r.Get("headshots", 0L)) }, { "accuracy", 47L },
                    { "deaths", GV.Int(r.Get("deaths", 0L)) },
                },
                new GDict
                {
                    { "name", GV.Str(r.Get("enemy", "")) }, { "me", false }, { "hp", won ? 0L : 64L },
                    { "kills", GV.Int(r.Get("score_bot", 0L)) }, { "damage", 652L }, { "headshots", 1L }, { "accuracy", 31L },
                    { "deaths", GV.Int(r.Get("score_player", 0L)) },
                },
            };
        }
    }
}
