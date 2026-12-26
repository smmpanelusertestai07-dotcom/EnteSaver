// sp-fixnow (S18, the lobby's goldens: the lobby lane's review, finding 10, found its tests typing Godot's values by
// hand): the constants of the Godot lobby's three scripts, scripts/lobby.gd, lobby_dialogs.gd and lobby_coins.gd at the
// pin 45b75c41, as Godot 4.7.2 evaluates them (Goldens/UI/lobby.json, made by Goldens/UI/make_lobby.gd, whose head says
// how each value is written), held to their Unity ports in the UI and Server assemblies: every copy of a constant that
// more than one class keeps, a private copy too (read by reflection). The lobby stage's (LobbyStage, LobbyEntry: the
// App assembly) are Tests/App/LobbyStageGoldenTests'. Each constant of the golden is held here or there, or named in
// NOT_HERE with whose it is: a constant the Godot lobby gains fails EveryConstantIsHeldOrNamed until it is one or the
// other. A float is held as the float the port keeps: (float) of Godot's double, exactly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyGoldenTests
    {
        const string LOBBY = "scripts/lobby.gd";
        const string DIALOGS = "scripts/lobby_dialogs.gd";
        const string COINS = "scripts/lobby_coins.gd";
        const string PIN = "45b75c41";
        const string LINEUP = "the line-up's (TODO(lineup): the group's row on the stage, its camera and lights)";
        const string CHAT_STRIP = "the chat strip's and the voice pill's places beside it (TODO(lineup): the chat strip)";

        /// <summary>The constants Tests/App/LobbyStageGoldenTests holds (LobbyStage and LobbyEntry: the App assembly).</summary>
        static readonly string[] ON_THE_STAGE =
        {
            "PODIUM_TOP", "PODIUM_BACK", "PODIUM_EDGE", "PODIUM_POOL", "RIM2_COLOR", "CAM_DIST", "CAM_Y", "CAM_LOOK_Y",
            "CAM_WARD_DIST", "CAM_WARD_Y", "CAM_WARD_LOOK_Y", "CAM_FOV", "MODEL_YAW", "KEY_ANGLE", "FILL_POS", "FILL_RANGE",
            "FACE_LIGHT_POS", "FACE_LIGHT_AT", "FACE_LIGHT_ANGLE", "FACE_LIGHT_ENERGY", "SKYLINE", "STAGE_QUALITY",
        };

        /// <summary>The constants no Unity code keeps yet, and whose they are.</summary>
        static readonly Dictionary<string, string> NOT_HERE = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "LINEUP_TOP", LINEUP }, { "MEMBER_SCALE", LINEUP }, { "MEMBER_SPOTS", LINEUP }, { "MEMBER_YAWS", LINEUP },
            { "MEMBER_COLORS", LINEUP }, { "HERO_RING", LINEUP }, { "PLATFORM_R", LINEUP }, { "PLATFORM_R_MEMBER", LINEUP },
            { "HERO_X_GROUP", LINEUP }, { "CAM_GROUP_DIST", LINEUP }, { "CAM_GROUP_Y", LINEUP }, { "CAM_GROUP_LOOK_Y", LINEUP },
            { "CAM_GROUP_ASPECT", LINEUP }, { "MEMBER_LIGHT_BIT", LINEUP }, { "MEMBER_LIGHT", LINEUP },
            { "CHAT_W", CHAT_STRIP }, { "VOICE_PLACE_LEFT", CHAT_STRIP }, { "SOLO_PILL_GAP", CHAT_STRIP },
        };

        /// <summary>The constants this class holds, by script.</summary>
        static readonly Dictionary<string, string[]> HELD_HERE = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { LOBBY, new[] { "HERO_X", "WARD_X", "CARD_ICON_W", "MODE_ART", "GATE_REASONS", "MODE_CARD_DIM" } },
            { DIALOGS, new[] { "PAGE_TAB_W", "MODE_ORDER", "MODE_WAYS", "ARENA", "WAY_SIZE", "TILE_H", "LEVEL_TILE_H" } },
            { COINS, new[] {
                "PILL_W", "PILL_GAP", "BAR_X", "BAR_W", "NOTICE_W", "NOTICE_STRIP_Y", "NOTICE_STRIP_H", "ONLINE_ROUTES",
                "COIN_DARK", "GEM_BIG_FILL", "GEM_SMALL_FILL", "GEM_BLUE", "GEM_EDGE", "GEM_PLATE", "COIN_PLATE", "GREEN",
                "SHINE_S", "SHINE_LEN", "MINI_BODY_COL", "MINI_CROWN_COL", "MINI_MID_COL", "BURST_S", "PLUS_FROM",
                "PLUS_FALL", "PLUS_HALF", "SCROLL_GAP", "OFF_BOTH", "TX_CHIPS", "TX_REASON_LINES", "WITHDRAW_FORM_W",
                "AMOUNT_ROW", "AMOUNT_COLS", "RESTORE_MINE", "RESTORE_HELD_FMT", "BONUS_BACK_FMT", "FEE_RULES", "BONUS_RULE",
                "GEM_TEX", "GEM_SMALL_TEX" } },
        };

        static GDict golden;

        static GDict TheGolden => golden ??= Load();

        /// <summary>Goldens/UI/lobby.json, found by walking up from the working folder (the project folder in Unity) to
        /// the first folder with Goldens/, read by Godot's own JSON reader (GodotJson: every number a double).</summary>
        static GDict Load()
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "no Goldens folder above " + Directory.GetCurrentDirectory());
            string path = Path.Combine(dir, "Goldens", "UI", "lobby.json");
            Assert.That(File.Exists(path), Is.True, "missing golden Goldens/UI/lobby.json");
            bool ok = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string why);
            Assert.That(ok, Is.True, "Goldens/UI/lobby.json, line " + line + ": " + why);
            return (GDict)data;
        }

        static GDict Of(string script) => (GDict)((GDict)TheGolden.Get("constants")).Get(script);

        static object Value(string script, string name)
        {
            GDict c = Of(script);
            Assert.That(c.Has(name), Is.True, script + " has no " + name + " in the golden");
            return c.Get(name);
        }

        static double Num(string script, string name) => (double)Value(script, name);

        static List<object> List(string script, string name) => (List<object>)Value(script, name);

        static void Same(float port, string script, string name, string who) =>
            Assert.That(port, Is.EqualTo((float)Num(script, name)), who + " is " + script + " " + name);

        static void Same(int port, string script, string name, string who) =>
            Assert.That(port, Is.EqualTo((int)Num(script, name)), who + " is " + script + " " + name);

        static void Same(string port, string script, string name, string who) =>
            Assert.That(port, Is.EqualTo((string)Value(script, name)), who + " is " + script + " " + name);

        static void Same(Color port, string script, string name, string who)
        {
            List<object> c = List(script, name);
            var godot = new Color((float)(double)c[0], (float)(double)c[1], (float)(double)c[2], (float)(double)c[3]);
            Assert.That(port, Is.EqualTo(godot), who + " is " + script + " " + name);
        }

        static void Same(IEnumerable<string> port, string script, string name, string who) =>
            Assert.That(port.ToList(), Is.EqualTo(List(script, name).Cast<string>().ToList()), who + " is " + script + " " + name);

        /// <summary>A static field of `type` (a const or a static readonly; a private one too: a copy no other class reads).</summary>
        static object Field(Type type, string name)
        {
            FieldInfo f = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(f, Is.Not.Null, type.Name + "." + name);
            return f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null);
        }

        // ------------------------------------------------------------------ the golden

        [Test]
        public void TheGoldenIsGodotsAtThePin()
        {
            Assert.That(TheGolden.Get("pin"), Is.EqualTo(PIN), "the last commit of the three scripts it is made from");
            Assert.That((string)TheGolden.Get("godot"), Does.StartWith("4.7.2-stable"));
            Assert.That(TheGolden.Get("made_by"), Is.EqualTo("LoneWolfArena/Unity/Goldens/UI/make_lobby.gd"));
            GDict sources = (GDict)TheGolden.Get("sources");
            Assert.That(sources.Keys(), Is.EquivalentTo(new[] { LOBBY, DIALOGS, COINS }));
            foreach (string s in sources.Keys())
                Assert.That((string)sources.Get(s), Does.Match("^[0-9a-f]{64}$"), s + "'s SHA-256");
        }

        [Test]
        public void EveryConstantIsHeldOrNamed()
        {
            var unaccounted = new List<string>();
            var gone = new List<string>();
            foreach (string script in new[] { LOBBY, DIALOGS, COINS })
            {
                var held = new HashSet<string>(HELD_HERE[script], StringComparer.Ordinal);
                if (script == LOBBY)
                {
                    held.UnionWith(ON_THE_STAGE);
                    held.UnionWith(NOT_HERE.Keys);
                }
                List<string> keys = Of(script).Keys();
                unaccounted.AddRange(keys.Where(k => !held.Contains(k)).Select(k => script + " " + k));
                gone.AddRange(held.Where(k => !keys.Contains(k)).Select(k => script + " " + k));
            }
            Assert.That(unaccounted, Is.Empty, "constants of the Godot lobby neither held to a port nor named in NOT_HERE");
            Assert.That(gone, Is.Empty, "constants held or named here that the golden does not have");
        }

        // ------------------------------------------------------------------ lobby.gd

        [Test]
        public void TheLobbyGdsConstantsAreGodots()
        {
            Same(Lobby.HERO_X, LOBBY, "HERO_X", "Lobby.HERO_X");
            // not as Godot (Tools/ported_from/wardrobe.txt): he stands in the middle of what the list leaves free
            Assert.That(Num(LOBBY, "WARD_X"), Is.EqualTo(0.78), "where it had him");
            Assert.That(WardrobeRules.WardX(16.0 / 9.0, WardrobeRules.COL_RIGHT), Is.EqualTo(0.7602).Within(1e-3), "WardrobeRules.WardX");
            // not as Godot (Tools/ported_from/look.txt, THE LOBBY'S FOOT): the team's figure stands in the joined bar, a finger wide
            Assert.That(Num(LOBBY, "CARD_ICON_W"), Is.EqualTo(74.0), "the card it had");
            Assert.That(Lobby.TEAM_ICON_W, Is.EqualTo(UiKit.TOUCH_MIN));
            Same(LobbyRules.MODE_CARD_DIM, LOBBY, "MODE_CARD_DIM", "LobbyRules.MODE_CARD_DIM");

            // MODE_ART: {mode: [the picture's file in assets/ui, the part of it shown (a Rect2)]}
            GDict art = (GDict)Value(LOBBY, "MODE_ART");
            Assert.That(Lobby.MODE_ART.Keys, Is.EquivalentTo(art.Keys()), "Lobby.MODE_ART's modes");
            foreach (string mode in art.Keys())
            {
                var godot = (List<object>)art.Get(mode);
                var part = (List<object>)godot[1];
                // not as Godot (Tools/ported_from/look.txt, THE PICTURES OF THE MODES): our own people in our own hall, a picture each
                bool duel = string.Equals(mode, "lonewolf", StringComparison.Ordinal);
                Assert.That((string)godot[0], Is.EqualTo(duel ? "mode_lonewolf.jpg" : "keyart_clean.jpg"), "the picture it had");
                Assert.That(Lobby.MODE_ART[mode].path, Is.EqualTo(UiKit.LOOK_DIR + (duel ? "duel.jpg" : "practice.jpg")));
                Assert.That(Lobby.MODE_ART[mode].part.width / Lobby.MODE_ART[mode].part.height,
                    Is.EqualTo((float)((double)part[2] / (double)part[3])).Within(0.3f), "Lobby.MODE_ART[" + mode + "]'s part: about the shape it had");
            }

            // GATE_REASONS: {route: the dimmed START's reason}, every route and every text
            GDict gates = (GDict)Value(LOBBY, "GATE_REASONS");
            Assert.That(LobbyRules.GATE_REASONS.Keys, Is.EquivalentTo(gates.Keys()), "LobbyRules.GATE_REASONS' routes");
            foreach (string route in gates.Keys())
                Assert.That(LobbyRules.GATE_REASONS[route], Is.EqualTo(OurLook.Words((string)gates.Get(route))), "LobbyRules.GATE_REASONS[" + route + "]");
        }

        // ------------------------------------------------------------------ lobby_dialogs.gd

        [Test]
        public void TheLobbyDialogsGdsConstantsAreGodots()
        {
            Same(LobbyDialogs.PAGE_TAB_W, DIALOGS, "PAGE_TAB_W", "LobbyDialogs.PAGE_TAB_W");
            Same(CoinsFrame.PAGE_TAB_W, DIALOGS, "PAGE_TAB_W", "CoinsFrame.PAGE_TAB_W (open_page's, for the coins pages)");
            Same(SocialDialogs.PAGE_TAB_W, DIALOGS, "PAGE_TAB_W", "SocialDialogs.PAGE_TAB_W (open_page's, for the social pages)");
            Same(LobbyRules.MODE_ORDER, DIALOGS, "MODE_ORDER", "LobbyRules.MODE_ORDER");
            Same(LobbyRules.ARENA, DIALOGS, "ARENA", "LobbyRules.ARENA");
            Same(LobbyRules.TILE_H, DIALOGS, "TILE_H", "LobbyRules.TILE_H");
            Same(LobbyRules.LEVEL_TILE_H, DIALOGS, "LEVEL_TILE_H", "LobbyRules.LEVEL_TILE_H");
            List<object> way = List(DIALOGS, "WAY_SIZE");
            Assert.That(LobbyDialogs.WAY_SIZE, Is.EqualTo(new Vector2((float)(double)way[0], (float)(double)way[1])),
                "LobbyDialogs.WAY_SIZE is " + DIALOGS + " WAY_SIZE (Vector2(170, UI.TOUCH_MIN))");

            // MODE_WAYS: [kind, caption, icon] in Godot's order; the port's row leaves out PLAY WITHOUT INTERNET ("local")
            // while LobbyRules.LAN_SHOWN is off (OWNER CHANGE 15 Dec), and is Godot's whole row with it on
            var godot = List(DIALOGS, "MODE_WAYS").Select(o => (List<object>)o)
                .Select(w => ((string)w[0], (string)w[1], (string)w[2])).ToList();
            Assert.That(LobbyRules.ModeWays(true).ToList(), Is.EqualTo(godot), "LobbyRules.ModeWays(true) is " + DIALOGS + " MODE_WAYS");
            var shown = LobbyRules.LAN_SHOWN ? godot : godot.Where(w => w.Item1 != "local").ToList();
            Assert.That(LobbyRules.MODE_WAYS.Skip(2).ToList(), Is.EqualTo(shown), "LobbyRules.MODE_WAYS: Godot's, PLAY WITHOUT INTERNET only while LAN_SHOWN");
            Assert.That(LobbyRules.MODE_WAYS[0], Is.EqualTo(LobbyRules.BAY_WAY), "and before them the big map, which only this game has");
            Assert.That(LobbyRules.MODE_WAYS[1], Is.EqualTo(LobbyRules.COUNTER_WAY), "and GUN COUNTER, which only this game has");
        }

        // ------------------------------------------------------------------ lobby_coins.gd

        [Test]
        public void TheLobbyCoinsGdsSizesAndColoursAreGodots()
        {
            Same(LobbyRules.PILL_W, COINS, "PILL_W", "LobbyRules.PILL_W");
            Same(LobbyRules.PILL_GAP, COINS, "PILL_GAP", "LobbyRules.PILL_GAP");
            Same(LobbyRules.BAR_X, COINS, "BAR_X", "LobbyRules.BAR_X");
            Same(LobbyRules.BAR_W, COINS, "BAR_W", "LobbyRules.BAR_W");
            Same(LobbyRules.NOTICE_W, COINS, "NOTICE_W", "LobbyRules.NOTICE_W");
            Same(LobbyRules.NOTICE_STRIP_Y, COINS, "NOTICE_STRIP_Y", "LobbyRules.NOTICE_STRIP_Y");
            Same(LobbyRules.NOTICE_STRIP_H, COINS, "NOTICE_STRIP_H", "LobbyRules.NOTICE_STRIP_H");
            Same(LobbyRules.ONLINE_ROUTES, COINS, "ONLINE_ROUTES", "LobbyRules.ONLINE_ROUTES");

            // the wallet pills' and the coins pages' colours, in every class that keeps a copy
            foreach (Type t in new[] { typeof(LobbyWallets), typeof(CoinsDraw), typeof(PaidArt) })
                Same((Color)Field(t, "COIN_DARK"), COINS, "COIN_DARK", t.Name + ".COIN_DARK");
            foreach (Type t in new[] { typeof(LobbyWallets), typeof(CoinsDraw), typeof(PaidArt), typeof(ResultsScreen) })
                Same((Color)Field(t, "GEM_BLUE"), COINS, "GEM_BLUE", t.Name + ".GEM_BLUE");
            foreach (Type t in new[] { typeof(LobbyWallets), typeof(CoinsDraw) })
                Same((Color)Field(t, "GEM_EDGE"), COINS, "GEM_EDGE", t.Name + ".GEM_EDGE");
            foreach (Type t in new[] { typeof(LobbyWallets), typeof(CoinsDraw), typeof(PaidArt) })
            {
                Same((float)Field(t, "GEM_BIG_FILL"), COINS, "GEM_BIG_FILL", t.Name + ".GEM_BIG_FILL");
                Same((float)Field(t, "GEM_SMALL_FILL"), COINS, "GEM_SMALL_FILL", t.Name + ".GEM_SMALL_FILL");
            }
            Same(CoinsDraw.GEM_PLATE, COINS, "GEM_PLATE", "CoinsDraw.GEM_PLATE");
            Same(CoinsDraw.COIN_PLATE, COINS, "COIN_PLATE", "CoinsDraw.COIN_PLATE");
            Same(CoinsDraw.GREEN, COINS, "GREEN", "CoinsDraw.GREEN");
            Same(CoinsDraw.SHINE_S, COINS, "SHINE_S", "CoinsDraw.SHINE_S");
            Same(CoinsDraw.SHINE_LEN, COINS, "SHINE_LEN", "CoinsDraw.SHINE_LEN");
            foreach (string mini in new[] { "MINI_BODY_COL", "MINI_CROWN_COL", "MINI_MID_COL" })
                Same((Color)Field(typeof(PaidArt), mini), COINS, mini, "PaidArt." + mini);

            // the pills' bursts (PillFx) and the pages' scroll room
            Same(PillFx.BURST_S, COINS, "BURST_S", "PillFx.BURST_S");
            Same(PillFx.PLUS_FROM, COINS, "PLUS_FROM", "PillFx.PLUS_FROM");
            Same(PillFx.PLUS_FALL, COINS, "PLUS_FALL", "PillFx.PLUS_FALL");
            Same(PillFx.PLUS_HALF, COINS, "PLUS_HALF", "PillFx.PLUS_HALF");
            Same(CoinsPage.SCROLL_GAP, COINS, "SCROLL_GAP", "CoinsPage.SCROLL_GAP");

            // the gem pictures: the same files (UiKit.IconTexture reads assets/ui/icons/<name>.png's Unity copy)
            foreach ((string name, string icon) in new[] { ("GEM_TEX", "gem"), ("GEM_SMALL_TEX", "gem_small") })
            {
                var res = (GDict)Value(COINS, name);
                Assert.That(UiKit.ICON_DIR + icon + ".png", Is.EqualTo((string)res.Get("res")), COINS + " " + name + "'s file");
                Assert.That(UiKit.IconTexture(icon), Is.Not.Null, "UiKit.IconTexture(\"" + icon + "\")");
            }
        }

        [Test]
        public void TheLobbyCoinsGdsTextsAndCountsAreGodots()
        {
            Same(CoinsTexts.OFF_BOTH, COINS, "OFF_BOTH", "CoinsTexts.OFF_BOTH");
            Same(CoinsTexts.RESTORE_MINE, COINS, "RESTORE_MINE", "CoinsTexts.RESTORE_MINE");
            Same(CoinsTexts.RESTORE_HELD_FMT, COINS, "RESTORE_HELD_FMT", "CoinsTexts.RESTORE_HELD_FMT");
            Same(CoinsTexts.BONUS_BACK_FMT, COINS, "BONUS_BACK_FMT", "CoinsTexts.BONUS_BACK_FMT");
            // (but its end: Godot's players had to agree on a result, here the match server names the winner, and who left loses)
            string fees = (string)Value(COINS, "FEE_RULES");
            Assert.That(fees, Does.EndWith(" or no result is agreed."));
            fees = fees.Replace(" or no result is agreed.", " or has no winner. A side that leaves or stays offline for 30 seconds loses.");
            Assert.That(CoinsTexts.FEE_RULES, Is.EqualTo(fees), "CoinsTexts.FEE_RULES is " + COINS + " FEE_RULES but its end");
            Assert.That(RoomTexts.FEE_RULES, Is.EqualTo(fees), "RoomTexts.FEE_RULES (the room page's PAID chip) too");
            Same(CoinsTexts.BONUS_RULE, COINS, "BONUS_RULE", "CoinsTexts.BONUS_RULE");
            Same(CoinsTexts.TX_REASON_LINES, COINS, "TX_REASON_LINES", "CoinsTexts.TX_REASON_LINES");
            Same(CoinsTexts.WITHDRAW_FORM_W, COINS, "WITHDRAW_FORM_W", "CoinsTexts.WITHDRAW_FORM_W");
            Same(CoinsTexts.AMOUNT_ROW, COINS, "AMOUNT_ROW", "CoinsTexts.AMOUNT_ROW");
            Same(CoinsTexts.AMOUNT_COLS, COINS, "AMOUNT_COLS", "CoinsTexts.AMOUNT_COLS");
            var chips = List(COINS, "TX_CHIPS").Select(o => ((List<object>)o).Cast<string>().ToArray()).ToList();
            Assert.That(CoinsTexts.TX_CHIPS, Is.EqualTo(chips), "CoinsTexts.TX_CHIPS is " + COINS + " TX_CHIPS");
        }
    }
}
