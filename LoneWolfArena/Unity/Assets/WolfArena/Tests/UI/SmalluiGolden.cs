// Test helpers (smallui lane): Goldens/UI/smallui_help.json (make_smallui.gd: Godot 4.7.2 running the game's own
// hud_question.gd, how_to_play.gd, mode_help.gd and room_list.gd's draw_row at main b2353d6), Godot's text metrics
// from it, a recorded drawing compared with Godot's, and the services the screens use (as SettingsPanelTests registers
// them).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    static class SmalluiGolden
    {
        /// <summary>The Godot game's commit the golden was made from (main, the lane's base).</summary>
        public const string PIN = "b2353d6";
        /// <summary>GDScript computes in doubles and hands Godot float32s, as the port does.</summary>
        public const float TOLERANCE = 1e-4f;
        const string REGENERATE = " (after a move of the base: make Goldens/UI/smallui_help.json again with make_smallui.gd)";

        static Dictionary<string, object> golden;

        public static Dictionary<string, object> G()
        {
            if (golden == null)
            {
                golden = Switch(OurLook.Coins(OurLook.OfHud(OurLook.Of((Dictionary<string, object>)CanvasGolden.Load("UI", "smallui_help.json")))));
                Assert.That((string)golden["pin"], Is.EqualTo(PIN), "smallui_help.json is main " + PIN + "'s" + REGENERATE);
            }
            return golden;
        }

        public static Dictionary<string, object> Part(string key) => Golden.Obj(G()[key]);

        /// <summary>
        /// What the help says of SWITCH is the game's own (Tools/ported_from/own_look.txt: the two guns change places, Godot's went on
        /// to the fists): its two sentences, and in the kit's picture no arrow from the sidearm to the fists and the way back from
        /// the sidearm.
        /// </summary>
        static Dictionary<string, object> Switch(Dictionary<string, object> golden)
        {
            foreach (object o in Golden.List(Golden.Obj(golden["mode_help"])["picture_draw"]))
            {
                Dictionary<string, object> c = Golden.Obj(o);
                if ((string)c["kind"] != "kit")
                    continue;
                List<object> calls = Golden.List(c["calls"]);
                double slot = CanvasGolden.V(c["size"]).y * 0.34 + 40.0;       // (a slot and the gap after it)
                int way = calls.FindIndex(x => (string)Golden.Obj(x)["op"] == "draw_polyline");
                foreach (int i in new[] { 0, 1 })
                {
                    List<object> p = Golden.List(Golden.List(Golden.Obj(calls[way])["points"])[i]);
                    p[0] = Convert.ToDouble(p[0], CultureInfo.InvariantCulture) - slot;
                }
                int arrow = calls.FindLastIndex(way, x => (string)Golden.Obj(x)["op"] == "draw_line");
                Assert.That((string)Golden.Obj(calls[arrow + 1])["op"], Is.EqualTo("draw_colored_polygon"), "the second arrow's head");
                calls.RemoveRange(arrow, 2);
            }
            return (Dictionary<string, object>)Said(golden);
        }

        static object Said(object o)
        {
            switch (o)
            {
                case string s:
                    return s.Replace("SWITCH goes gun, WREN 9 sidearm, fists and round again (", "SWITCH goes from gun to WREN 9 sidearm and back (")
                        .Replace("SWITCH beside RELOAD goes gun, sidearm, fists;", "SWITCH beside RELOAD goes from gun to sidearm and back;");
                case Dictionary<string, object> d:
                {
                    var said = new Dictionary<string, object>();
                    foreach (KeyValuePair<string, object> kv in d)
                        said[(string)Said(kv.Key)] = Said(kv.Value);
                    return said;
                }
                case List<object> l:
                    return l.ConvertAll(Said);
                default:
                    return o;
            }
        }

        public static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>Godot's own text metrics (text_metrics: Font.get_string_size(text).x, get_ascent and get_descent of
        /// a face, per kind and size): a text Godot did not draw fails the test.</summary>
        public sealed class GodotMetrics : ITextMetrics
        {
            readonly Dictionary<string, object> byKind = Golden.Obj(G()["text_metrics"]);

            /// <summary>Whether Godot drew a text of that kind and size.</summary>
            public bool Drew(string kind, int size) => byKind.TryGetValue(kind, out var sizes) && Golden.Obj(sizes).ContainsKey(N(size));

            /// <summary>... and that text itself.</summary>
            public bool Measured(string kind, string text, int size) => Drew(kind, size) && Golden.Obj(At(kind, size)["widths"]).ContainsKey(text);

            Dictionary<string, object> At(string kind, int size)
            {
                if (byKind.TryGetValue(kind, out var sizes) && Golden.Obj(sizes).TryGetValue(N(size), out var m))
                    return Golden.Obj(m);
                throw new AssertionException("Godot drew no text in \"" + kind + "\" at " + N(size) + REGENERATE);
            }

            public float StringWidth(string fontKind, string text, int fontSize)
            {
                var widths = Golden.Obj(At(fontKind, fontSize)["widths"]);
                if (!widths.TryGetValue(text, out var w))
                    throw new AssertionException("Godot did not draw \"" + text + "\" in \"" + fontKind + "\" at " + N(fontSize) + REGENERATE);
                return Golden.F(w);
            }

            public float Ascent(string fontKind, int fontSize) => Golden.F(At(fontKind, fontSize)["ascent"]);

            public float Descent(string fontKind, int fontSize) => Golden.F(At(fontKind, fontSize)["descent"]);
        }

        /// <summary>No word of ours has letters under 17 units; he has some of 13 to 16.</summary>
        public const int LEAST = 17;

        /// <summary>His word `call` in our letters, where he has it: its left end (`end` 0), its middle (1) or its right end (2) and the middle of
        /// its line stay where they are, `down` units lower when ours stands lower; `says`: our words, where larger letters are cut sooner
        /// (null: his). A word of 17 and more stays as it is. Changes `call`.</summary>
        public static void InOurLetters(Dictionary<string, object> call, ITextMetrics his, ITextMetrics ours, int end, float down = 0f, string says = null)
        {
            int size = Golden.I(call["font_size"]);
            if (size >= LEAST)
                return;
            string kind = (string)Golden.Obj(call["font"])["font"], text = (string)call["text"];
            says = says ?? text;
            Vector2 at = CanvasGolden.V(call["pos"]);
            float Low(ITextMetrics m, int s) => (m.Ascent(kind, s) - m.Descent(kind, s)) * 0.5f;
            at.x += (his.StringWidth(kind, text, size) - ours.StringWidth(kind, says, LEAST)) * 0.5f * end;
            at.y += Low(ours, LEAST) - Low(his, size) + down;
            call["pos"] = new List<object> { (double)at.x, (double)at.y };
            call["font_size"] = (double)LEAST;
            call["text"] = says;
        }

        /// <summary>A canvas that records the calls, measuring text as Godot did.</summary>
        public static RecordingCanvas Canvas(Vector2 size) => new RecordingCanvas(new GodotMetrics()) { Size = size };

        /// <summary>The recorded calls are Godot's, one by one (Godot's parameter names; numbers within TOLERANCE), in our
        /// own colours; a striped strip is our wave line (OurLook). A filled polygon may start at another of its
        /// points.</summary>
        public static void AssertCalls(IReadOnlyList<CanvasCall> mine, object godot, string what)
        {
            var g = OurLook.Waves(Golden.List(godot));
            for (int i = 0; i < Math.Min(mine.Count, g.Count); i++)
            {
                var gc = Golden.Obj(g[i]);
                string at = what + ": call " + N(i) + " (" + (string)gc["op"] + ")";
                if ((string)gc["op"] == "wave")
                {
                    Assert.That(OurLook.WaveMismatch(mine[i], gc), Is.Null, at);
                    continue;
                }
                if ((string)gc["op"] == "draw_colored_polygon" && mine[i].Op == "draw_colored_polygon")
                {
                    UiKitDrawTests.AssertSamePolygon((Vector2[])mine[i]["points"], CanvasGolden.Vs(gc["points"]), at);
                    var c = (Color)mine[i]["color"];
                    var gcol = CanvasGolden.C(gc["color"]);
                    Assert.That(new[] { c.r, c.g, c.b, c.a }, Is.EqualTo(new[] { gcol.r, gcol.g, gcol.b, gcol.a }).Within(TOLERANCE), at + " color");
                    Assert.That(Golden.List(gc["uvs"]).Count == 0 && gc["texture"] == null, Is.True, at + ": untextured in Godot too");
                    continue;
                }
                Assert.That(CanvasGolden.Mismatch(mine[i], gc, TOLERANCE), Is.Null, at);
            }
            Assert.That(mine.Count, Is.EqualTo(g.Count), what + ": how many calls");
        }

        /// <summary>A copy of a golden tree without the Buttons' "disabled" (ScreenTree checks a button's own
        /// properties, and not that one): each disabled button's name goes to `disabled`.</summary>
        public static Dictionary<string, object> WithoutDisabled(Dictionary<string, object> node, List<string> disabled)
        {
            var copy = new Dictionary<string, object>(node, StringComparer.Ordinal);
            if (node.TryGetValue("props", out var p))
            {
                var props = new Dictionary<string, object>(Golden.Obj(p), StringComparer.Ordinal);
                if (props.TryGetValue("disabled", out var d))
                {
                    if ((bool)d)
                        disabled.Add((string)node["name"]);
                    props.Remove("disabled");
                }
                copy["props"] = props;
            }
            if (node.TryGetValue("children", out var ch))
            {
                var kids = new List<object>();
                foreach (var k in Golden.List(ch))
                    kids.Add(WithoutDisabled(Golden.Obj(k), disabled));
                copy["children"] = kids;
            }
            return copy;
        }
    }

    /// <summary>The services a screen of the lane uses, as SettingsPanelTests registers them (fonts, fakes, a fresh
    /// GameState with make_ui.gd's settings, an automated run's AUTO graphics); Dispose drops them.</summary>
    sealed class SmalluiServices : IDisposable
    {
        public readonly UiFonts Fonts = new UiFonts();
        public readonly FakeAudio Audio = new FakeAudio();
        public readonly FakeLog Log = new FakeLog();
        public readonly FakeClock Clock = new FakeClock { Ms = 1000 };
        public readonly FakeFiles Files = new FakeFiles();
        public readonly GameState Game;

        public SmalluiServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Game = new GameState(Files, Clock, new Guard("0123456789abcdef", "", new List<string>(), Clock, Log), Log);
            Game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) Game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) Game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            Game.Profile = profile;
            Services.Register<IUiFonts>(Fonts);
            Services.Register<IAudio>(Audio);
            Services.Register<ILog>(Log);
            Services.Register<IClock>(Clock);
            Services.Register<GameState>(Game);
            Services.Register<IPlatform>(new FakePlatform());
            Services.Register<AutoGraphics>(new AutoGraphics(Game, null, () => 1) { Autotest = "unit" });
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        public void Dispose()
        {
            CarryOver.ResetForTests();
            Services.Reset();
            Fonts.Dispose();
        }
    }
}
