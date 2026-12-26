using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// smallui STEP 1: scripts/mode_help.gd (main b2353d6), all of it, against Goldens/UI/smallui_help.json
    /// (make_smallui.gd: Godot 4.7.2's PAGES, turned and swipe_step, the help it built for each mode, show_page of every
    /// page, the arrows, dots, swipes and turns one after another with the sound each made, and the drawing of every
    /// picture, the dots and the arrows), and shots_menus.gd's tour of the help (dots, the arrows dimmed at the ends).
    /// </summary>
    public sealed class ModeHelpTests
    {
        SmalluiServices services;

        static Dictionary<string, object> G() => SmalluiGolden.Part("mode_help");

        [SetUp]
        public void RegisterTheServices()
        {
            services = new SmalluiServices();
        }

        [TearDown]
        public void DropTheServices()
        {
            services.Dispose();
        }

        // ------------------------------------------------------------------ the pages

        const string HIS_STRIP = ": the ROUNDS strip shows whose pick it is";

        static string Ours(string his) => his.Replace(HIS_STRIP, "");

        [Test]
        public void NoPageSpeaksOfAStripTheGunPickHasNoMore()
        {
            int spoke = 0;
            foreach (var pair in Golden.Obj(G()["PAGES"]))
                foreach (object page in Golden.List(pair.Value))
                    spoke += ((string)Golden.List(page)[2]).Contains(HIS_STRIP) ? 1 : 0;
            Assert.That(spoke, Is.EqualTo(2), "his two");
            foreach (var pages in ModeHelp.PAGES.Values)
                foreach (var page in pages)
                    Assert.That(page.Text, Does.Not.Contain("strip"));
        }

        /// <summary>PAGES: each mode's pages ([picture, title, text]) in Godot's order, Godot's texts exactly but for the strip of rounds the gun
        /// pick has no more (Ours).</summary>
        [Test]
        public void ThePagesAreGodots()
        {
            var pages = Golden.Obj(G()["PAGES"]);
            Assert.That(ModeHelp.PAGES.Keys, Is.EquivalentTo(pages.Keys));
            foreach (var pair in pages)
            {
                var g = Golden.List(pair.Value);
                var mine = ModeHelp.PAGES[pair.Key];
                Assert.That(mine.Count, Is.EqualTo(g.Count), pair.Key + ": how many pages");
                Assert.That(ModeHelp.PagesOf(pair.Key), Is.SameAs(mine));
                for (int i = 0; i < g.Count; i++)
                {
                    var page = Golden.List(g[i]);
                    string at = pair.Key + " page " + SmalluiGolden.N(i);
                    Assert.That(mine[i].Picture, Is.EqualTo((string)page[0]), at + " picture");
                    Assert.That(mine[i].Title, Is.EqualTo((string)page[1]), at + " title");
                    Assert.That(mine[i].Text, Is.EqualTo(Ours((string)page[2])), at + " text");
                }
                Assert.That(mine.Count >= 3 && mine.Count <= 4, Is.True, pair.Key + ": 3 or 4 pages (shots_menus.gd)");
            }
            Assert.That(ModeHelp.PagesOf("duo").Count, Is.EqualTo(Golden.List(G()["pages_of_unknown"]).Count), "an unknown mode: []");
            Assert.That(ModeHelp.PagesOf("duo").Count, Is.Zero);
            Assert.That(ModeHelp.PagesOf(null).Count, Is.Zero);
            Assert.That(ModeHelp.SWIPE_PX, Is.EqualTo((double)G()["SWIPE_PX"]));
            Assert.That(ModeHelp.PIC_H, Is.EqualTo(Golden.F(G()["PIC_H"])));
            Assert.That(UiKit.TOUCH_MIN, Is.EqualTo(Golden.F(G()["TOUCH_MIN"])), "the arrows' width");
        }

        [Test]
        public void TurnedIsGodots()
        {
            foreach (var o in Golden.List(G()["turned"]))
            {
                var c = Golden.List(o);
                int at = Golden.I(c[0]), step = Golden.I(c[1]), count = Golden.I(c[2]);
                Assert.That(ModeHelp.Turned(at, step, count), Is.EqualTo(Golden.I(c[3])),
                    "turned(" + SmalluiGolden.N(at) + ", " + SmalluiGolden.N(step) + ", " + SmalluiGolden.N(count) + ")");
            }
        }

        [Test]
        public void SwipeStepIsGodots()
        {
            foreach (var o in Golden.List(G()["swipe_step"]))
            {
                var c = Golden.List(o);
                double dx = (double)c[0];
                Assert.That(ModeHelp.SwipeStep(dx), Is.EqualTo(Golden.I(c[1])), "swipe_step(" + dx.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ")");
            }
        }

        // ------------------------------------------------------------------ the help

        /// <summary>The help as Godot built it for each mode ("duo", unknown: LONE WOLF's): the arrows either side of the
        /// picture, the title with the page count, the text, a dot per page; no page before the first.</summary>
        [Test]
        public void EachModesHelpIsGodots()
        {
            var trees = Golden.Obj(G()["trees"]);
            Assert.That(trees.Keys, Is.EquivalentTo(new[] { "lonewolf", "training", "duo" }));
            foreach (var pair in trees)
            {
                var h = new ModeHelp(pair.Key);
                var disabled = new List<string>();
                ScreenTree.AssertNode(h, SmalluiGolden.WithoutDisabled(Golden.Obj(pair.Value), disabled), "ModeHelp.new(\"" + pair.Key + "\")");
                var buttons = new List<UiButton> { h.Prev, h.Next };
                for (int i = 0; i < h.Dots.childCount; i++)
                    buttons.Add((UiButton)h.Dots[i]);
                foreach (var b in buttons)
                    Assert.That(b.Disabled, Is.EqualTo(disabled.Contains(b.name)), pair.Key + " " + b.name + " disabled");
                Assert.That(disabled, Is.EqualTo(new[] { "HelpPrev" }), pair.Key + ": no page before the first");
                Assert.That(h.name, Is.EqualTo("ModeHelp"), "found by name (lobby_dialogs.gd, shots_menus.gd)");
                Assert.That(h.Dots.childCount, Is.EqualTo(ModeHelp.PagesOf(h.Mode).Count), pair.Key + ": a dot per page");
                Assert.That(h.Q("HelpPicture"), Is.SameAs(h.Picture));
                Assert.That(h.Q("HelpPrev"), Is.SameAs(h.Prev));
                Assert.That(h.Q("HelpNext"), Is.SameAs(h.Next));
                Assert.That(h.Q("HelpDots"), Is.SameAs(h.Dots));
                Assert.That(h.Q("HelpTitle"), Is.SameAs(h.Title));
                Assert.That(h.Q("HelpText"), Is.SameAs(h.Text));
                Assert.That(h.Page, Is.Zero);
            }
        }

        /// <summary>show_page of each page and one past either end: kept in range, the title with "n / count", the arrows
        /// dimmed at the ends.</summary>
        [Test]
        public void ShowPageIsGodots()
        {
            foreach (var pair in Golden.Obj(G()["show_page"]))
            {
                var g = Golden.Obj(pair.Value);
                var h = new ModeHelp(pair.Key);
                Assert.That(h.Mode, Is.EqualTo((string)g["mode"]), pair.Key + ": the mode");
                foreach (var o in Golden.List(g["pages"]))
                {
                    var p = Golden.Obj(o);
                    int asked = Golden.I(p["asked"]);
                    string at = pair.Key + " show_page(" + SmalluiGolden.N(asked) + ")";
                    h.ShowPage(asked);
                    Assert.That(h.Page, Is.EqualTo(Golden.I(p["page"])), at + " page");
                    Assert.That(h.Title.text, Is.EqualTo((string)p["title"]), at + " title");
                    Assert.That(h.Text.text, Is.EqualTo(Ours((string)p["text"])), at + " text");
                    Assert.That(h.Prev.Disabled, Is.EqualTo((bool)p["prev_disabled"]), at + " prev disabled");
                    Assert.That(h.Next.Disabled, Is.EqualTo((bool)p["next_disabled"]), at + " next disabled");
                }
            }
        }

        /// <summary>TRAINING GROUND's help turned by its arrows, its dots, swipes across the picture and turn(): the page
        /// after each step and the click a turn plays (none where the page stays, none for a dot).</summary>
        [Test]
        public void TheArrowsDotsAndSwipesTurnAsGodots()
        {
            var h = new ModeHelp("training");
            var steps = Golden.List(G()["steps"]);
            Assert.That(steps.Count, Is.EqualTo(12));
            for (int i = 0; i < steps.Count; i++)
            {
                var s = Golden.Obj(steps[i]);
                var step = Golden.List(s["step"]);
                string what = (string)step[0];
                string at = "step " + SmalluiGolden.N(i) + " " + what;
                services.Audio.Played.Clear();
                switch (what)
                {
                    case "next":
                        h.Next.EmitPressed();
                        break;
                    case "prev":
                        h.Prev.EmitPressed();
                        break;
                    case "dot":
                        ((UiButton)h.Dots[Golden.I(step[1])]).EmitPressed();
                        break;
                    case "turn":
                        h.Turn(Golden.I(step[1]));
                        break;
                    case "swipe":
                        h.PictureInput(true, (double)step[1]);
                        h.PictureInput(false, (double)step[2]);
                        break;
                    default:
                        Assert.Fail(at + ": no such step");
                        break;
                }
                Assert.That(h.Page, Is.EqualTo(Golden.I(s["page"])), at + ": the page");
                if (s["sound"] == null)
                {
                    Assert.That(services.Audio.Played, Is.Empty, at + ": no sound");
                }
                else
                {
                    var sound = Golden.List(s["sound"]);
                    Assert.That(services.Audio.Played.Count, Is.EqualTo(1), at + ": one sound");
                    Assert.That(services.Audio.Played[0].name, Is.EqualTo((string)sound[0]), at + ": the sound");
                    Assert.That(services.Audio.Played[0].volumeDb, Is.EqualTo((double)sound[1]), at + ": its volume");
                }
            }
        }

        /// <summary>A let-go with no press on the picture first turns nothing.</summary>
        [Test]
        public void ALetGoWithoutAPressTurnsNothing()
        {
            var h = new ModeHelp("lonewolf");
            h.PictureInput(false, 0.0);
            Assert.That(h.Page, Is.Zero);
            h.PictureInput(true, 400.0);
            h.PictureInput(false, 100.0);
            Assert.That(h.Page, Is.EqualTo(1), "a swipe to the left: on");
            h.PictureInput(false, 900.0);
            Assert.That(h.Page, Is.EqualTo(1), "its press was used");
        }

        // ------------------------------------------------------------------ the drawing

        /// <summary>_draw_picture of every picture (and an unknown one: the plate only) at both of Godot's sizes.</summary>
        [Test]
        public void ThePicturesDrawWhatGodotDrew()
        {
            var pictures = Golden.List(G()["picture_draw"]);
            Assert.That(pictures.Count, Is.EqualTo(14));
            foreach (var o in pictures)
            {
                var c = Golden.Obj(o);
                var size = CanvasGolden.V(c["size"]);
                string kind = (string)c["kind"];
                var rec = new RecordingCanvas(new WithOurStrip(services.Fonts)) { Size = size };
                ModeHelp.DrawPicture(rec, size, kind);
                var his = Golden.List(c["calls"]);
                OurLook.Discs(his);
                // (his ground of a picture, not a small button's disc, which only has the same three numbers: OurLook made it that)
                Golden.Obj(his[0])["color"] = new List<object> { 0.06, 0.065, 0.075, 0.96 };
                if (kind == "duel")
                {
                    // (between VS and YOU stand his two score boxes, "OBJECTIVE: 5" and ten dots, and our strip: the test below)
                    int from = his.FindIndex(x => Says(x, "draw_string", "VS")) + 1;
                    his.RemoveRange(from, his.FindIndex(x => Says(x, "draw_string_outline", "YOU")) - from);
                    from = rec.Calls.FindIndex(x => x.Op == "draw_string" && (string)x["text"] == "VS") + 1;
                    rec.Calls.RemoveRange(from, rec.Calls.FindIndex(x => x.Op == "draw_string_outline" && (string)x["text"] == "YOU") - from);
                }
                SmalluiGolden.AssertCalls(rec.Calls, his, "_draw_picture(\"" + kind + "\") at " + size);
            }
        }

        /// <summary>The help's gun pick is the one the match has: guns with their names, the chosen one teal with a tick, one resting; no numbered
        /// discs, no rest in numbers.</summary>
        [Test]
        public void ThePickPictureIsTheMatchsOwnPage()
        {
            var size = new Vector2(760f, 300f);
            var rec = new RecordingCanvas(new FontMetrics(services.Fonts)) { Size = size };
            ModeHelp.DrawPicture(rec, size, "pick");
            var said = rec.Calls.FindAll(c => c.Op == "draw_string").ConvertAll(c => (string)c["text"]);
            var want = new List<string> { "RESTING", "BOTH" };
            foreach (string id in new[] { "ar", "smg", "sg", "sniper" })
                want.Add(Weapons.DEFS[id].Name);
            Assert.That(said, Is.EquivalentTo(want));
            var drawn = rec.Calls.FindAll(c => c.Op == "draw_texture_rect").ConvertAll(c => ((Texture2D)c["texture"]).name);
            Assert.That(drawn, Is.EquivalentTo(new[] { "pick_ar", "pick_smg", "pick_smg", "pick_sg", "pick_sniper", "v_tick" }));
            CanvasCall band = rec.Calls.Find(c => c.Op == "draw_rect" && (Color)c["color"] == UiKit.ACCENT);
            CanvasCall name = rec.Calls.Find(c => c.Op == "draw_string" && (string)c["text"] == Weapons.DEFS["smg"].Name);
            Assert.That(band, Is.Not.Null);
            Assert.That(((Rect)band["rect"]).Contains((Vector2)name["pos"]), Is.True, "the chosen gun's name on its band");
        }

        static readonly string FIRST_TO = "FIRST TO " + SmalluiGolden.N(GameState.ROUNDS_TO_WIN);

        /// <summary>Godot's measures of what he drew, and the game's own of the words only our strip has: its clock, each side's
        /// number and FIRST TO 5.</summary>
        sealed class WithOurStrip : ITextMetrics
        {
            readonly SmalluiGolden.GodotMetrics his = new SmalluiGolden.GodotMetrics();
            readonly ITextMetrics own;

            public WithOurStrip(UiFonts fonts) => own = new FontMetrics(fonts);

            static bool Ours(string fontKind, string text) => text == FIRST_TO || text == "1:05" || fontKind == "number" && (text == "3" || text == "4");

            ITextMetrics Of(string fontKind, int fontSize) => his.Drew(fontKind, fontSize) ? his : own;

            public float StringWidth(string fontKind, string text, int fontSize)
                => (Ours(fontKind, text) ? own : his).StringWidth(fontKind, text, fontSize);

            public float Ascent(string fontKind, int fontSize) => Of(fontKind, fontSize).Ascent(fontKind, fontSize);

            public float Descent(string fontKind, int fontSize) => Of(fontKind, fontSize).Descent(fontKind, fontSize);
        }

        static bool Says(object call, string op, string text)
        {
            var c = Golden.Obj(call);
            return (string)c["op"] == op && (string)c["text"] == text;
        }

        /// <summary>The duel's picture shows the score as a match does (HUD.Info.cs): one dark strip, the clock, a drop for each of the
        /// five rounds a side needs, three of ours and four of theirs full, and the words FIRST TO 5.</summary>
        [Test]
        public void TheDuelsPictureShowsTheMatchsOwnStrip()
        {
            foreach (var size in new[] { new Vector2(760f, 300f), new Vector2(828.5f, 300f) })
            {
                var rec = new RecordingCanvas(new WithOurStrip(services.Fonts)) { Size = size };
                ModeHelp.DrawPicture(rec, size, "duel");
                int full(Color c) => rec.Calls.FindAll(x => x.Op == "draw_colored_polygon" && (Color)x["color"] == c && ((Vector2[])x["points"]).Length > 6).Count;
                Assert.That(full(HudDraw.BLUE), Is.EqualTo(3), "ours");
                Assert.That(full(HudDraw.ORANGE), Is.EqualTo(4), "theirs");
                var words = rec.Calls.FindAll(x => x.Op == "draw_string").ConvertAll(x => (string)x["text"]);
                Assert.That(words, Is.EqualTo(new[] { "VS", "1:05", "3", "4", FIRST_TO, "YOU", "THEM" }));
            }
        }

        /// <summary>A page dot (the shown page's bar, the others' faint dot) and the arrows (faint while disabled, full
        /// while hovered or pressed), as their buttons' draw did.</summary>
        [Test]
        public void TheDotsAndArrowsDrawWhatGodotDrew()
        {
            foreach (var o in Golden.List(G()["dot_draw"]))
            {
                var c = Golden.Obj(o);
                var size = CanvasGolden.V(c["size"]);
                bool lit = (bool)c["lit"];
                var rec = SmalluiGolden.Canvas(size);
                ModeHelp.DrawDot(rec, size, lit);
                SmalluiGolden.AssertCalls(rec.Calls, c["calls"], "the dot, lit " + lit);
            }
            var arrows = Golden.List(G()["arrow_draw"]);
            Assert.That(arrows.Count, Is.EqualTo(10));
            foreach (var o in arrows)
            {
                var c = Golden.Obj(o);
                var size = CanvasGolden.V(c["size"]);
                bool right = (bool)c["right"], disabled = (bool)c["disabled"], hovered = (bool)c["hovered"], pressed = (bool)c["pressed"];
                var rec = SmalluiGolden.Canvas(size);
                ModeHelp.DrawArrow(rec, size, right, disabled, hovered || pressed);
                SmalluiGolden.AssertCalls(rec.Calls, c["calls"], "the arrow (right " + right + ", disabled " + disabled + ", hovered "
                    + hovered + ", pressed " + pressed + ")");
            }
        }

        /// <summary>Each page's picture draws on the help's own canvas (the geometry layer takes every call: shapes,
        /// texts in the kit's faces, the icons).</summary>
        [Test]
        public void EachPictureDrawsOnItsCanvas()
        {
            foreach (var mode in ModeHelp.PAGES.Keys)
            {
                var h = new ModeHelp(mode);
                for (int i = 0; i < ModeHelp.PagesOf(mode).Count; i++)
                {
                    h.ShowPage(i);
                    h.Picture.Size = new Vector2(760f, ModeHelp.PIC_H);
                    h.Picture.Rebuild();
                    string at = mode + " page " + SmalluiGolden.N(i);
                    Assert.That(h.Picture.Errors, Is.Zero, at + ": every call drawn");
                    Assert.That(h.Picture.Geometry.Commands.Count, Is.GreaterThan(0), at + ": drawn");
                }
            }
        }
    }
}
