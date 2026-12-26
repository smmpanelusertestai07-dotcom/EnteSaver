// results_screen.gd's _fit_cutout, _layout_table and _desaturate (smallui lane): the screen off a camera cutout with
// its shades under it, page 2's table width, and the DEFEAT medal in grey.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class ResultsScreenFitTests
    {
        static readonly Vector2 VIEW = new Vector2(1600f, 720f);

        UiFonts fonts;
        FakeLog log;
        FakeClock clock;
        GameState game;
        GameObject host;
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
        }

        [TearDown]
        public void DropTheServices()
        {
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            if (host != null)
                Object.DestroyImmediate(host);
            host = null;
            foreach (Object o in made)
                if (o != null)
                    Object.DestroyImmediate(o);
            made.Clear();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Result(bool won) => new GDict
        {
            { "won", won }, { "draw", false }, { "invalid", false }, { "kills", 3L }, { "damage", 412L }, { "headshots", 1L },
            { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L }, { "enemy", "Viper" }, { "mode", "TRAINING GROUND" },
            { "mode_id", "training" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 3L }, { "score_bot", 1L },
            { "hp_left", 120L }, { "difficulty", "NORMAL" }, { "taken", 140L }, { "deaths", 1L }, { "assists", 0L },
            { "enemy_id", "" }, { "local", false }, { "opponent_left", false },
        };

        /// The screen in a panel (a scene's UI document), as the arena shows it.
        ResultsScreen Shown(GDict r, List<GDict> rows = null)
        {
            host = new GameObject("Host");
            var root = UiRoot.Create(host.transform, fonts).rootVisualElement;
            var s = new ResultsScreen { Scoreboard = () => rows };
            root.Add(s);
            s.Setup(r, null, VIEW);
            return s;
        }

        static float Px(StyleLength l) => l.value.value;

        [Test]
        public void TheScreenStaysOffTheCutoutAndItsShadesReachUnderIt()
        {
            var s = Shown(Result(true));
            UiKit.MarginsForTest = new Vector2(64f, 12f);
            s.ApplyCutout();
            Assert.That(Px(s.style.left), Is.EqualTo(64f), "offset_left = m.x");
            Assert.That(Px(s.style.right), Is.EqualTo(12f), "offset_right = -m.y");
            for (int i = 0; i < 3; i++)
            {
                VisualElement shade = s[i];     // shade, side, low: the screen's first children
                Assert.That(Px(shade.style.left), Is.EqualTo(-64f), "shade " + i + ": offset_left = -m.x");
                Assert.That(Px(shade.style.right), Is.EqualTo(-12f), "shade " + i + ": offset_right = m.y");
                Assert.That(Px(shade.style.top) == 0f && Px(shade.style.bottom) == 0f, Is.True, "full height still");
            }
            Assert.That(s[3].name, Is.EqualTo("Page1"));
            Assert.That(Px(s[3].style.left), Is.Zero, "the content moves with the screen");
            UiKit.MarginsForTest = new Vector2(0f, 0f);
            s.ApplyCutout();
            Assert.That(Px(s.style.left) == 0f && Px(s.style.right) == 0f && Px(s[0].style.left) == 0f, Is.True, "no cutout: no offsets");
        }

        /// PLAY AGAIN's match card is over the whole screen (the live game's is a CanvasLayer of the scene), the strips beside the cutout
        /// too, and stays so when the phone is turned round while it is up.
        [Test]
        public void TheMatchCardReachesUnderTheCutoutAsWell()
        {
            var s = Shown(Result(true));
            UiKit.MarginsForTest = new Vector2(64f, 12f);
            s.ApplyCutout();
            s.PlayAgainButton.EmitPressed();
            VisualElement card = s.Find("MatchLoading");
            Assert.That(card, Is.Not.Null);
            Assert.That(Px(card.style.left), Is.EqualTo(-64f));
            Assert.That(Px(card.style.right), Is.EqualTo(-12f));
            UiKit.MarginsForTest = new Vector2(12f, 64f);
            s.ApplyCutout();
            Assert.That(Px(card.style.left), Is.EqualTo(-12f));
            Assert.That(Px(card.style.right), Is.EqualTo(-64f));
            Assert.That(Px(s[0].style.left), Is.EqualTo(-12f), "the shades as before");
        }

        /// The hall behind the hero and behind page 2's table goes under the cutout as the shades do: no strip of the match beside it. The hero
        /// stays in the middle of what the page's words stand in.
        [Test]
        public void TheHallReachesUnderTheCutoutOnBothPages()
        {
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            var s = Shown(Result(true));
            UiKit.MarginsForTest = new Vector2(64f, 12f);
            s.ApplyCutout();
            foreach (string node in new[] { "HeroBackdrop", HeroPlace.NODE, HeroPlace.VEIL, "TablePlace", "TableInk" })
            {
                Assert.That(s.Find(node), Is.Not.Null, node);
                Assert.That((Px(s.Find(node).style.left), Px(s.Find(node).style.right)), Is.EqualTo((-64f, -12f)), node);
            }
            Assert.That(Px(s.Find(HeroPlace.CORNER).style.left), Is.EqualTo(-64f), "the dark corner begins at the screen's own");
            Assert.That(s.Find(HeroPlace.GROUND).style.overflow.keyword == StyleKeyword.Null || s.Find(HeroPlace.GROUND).style.overflow.value == Overflow.Visible, Is.True,
                "nothing cuts it off there");
            foreach (string node in new[] { "HeroStage", HeroPlace.GROUND })
                Assert.That((Px(s.Find(node).style.left), Px(s.Find(node).style.right)), Is.EqualTo((0f, 0f)), node);
        }

        /// Page 2's table lies on the hall of page 1, under ink, not on the match behind the page.
        [TestCase(true, ResultsScreen.TABLE_INK_WIN)]
        [TestCase(false, ResultsScreen.TABLE_INK)]
        public void TheTableLiesOnTheHallUnderInk(bool won, float ink)
        {
            // (the arena knows both players: without its rows the table has the player's side alone)
            var s = Shown(Result(won), new List<GDict>
            {
                new GDict { { "me", true }, { "name", "NEO" }, { "kills", 3L }, { "deaths", 1L } },
                new GDict { { "me", false }, { "name", "Viper" }, { "kills", 1L }, { "deaths", 3L } },
            });
            VisualElement page = s.Find("Page2");
            Assert.That((page[0].name, page[1].name), Is.EqualTo(("TablePlace", "TableInk")), "behind everything of the page");
            Assert.That(((UiTextureRect)page[0]).Texture, Is.SameAs(Resources.Load<Texture2D>(HeroPlace.PICTURE)).And.Not.Null, "page 1's own picture: no second one in memory");
            Color c = ((UiColorRect)page[1]).Color;
            Assert.That((c.r, c.g, c.b, c.a), Is.EqualTo((UiKit.INK.r, UiKit.INK.g, UiKit.INK.b, ink)));
            Assert.That((page[0].pickingMode, page[1].pickingMode), Is.EqualTo((PickingMode.Ignore, PickingMode.Ignore)));
            foreach (string side in new[] { "SideHead_0", "SideHead_1" })
                Assert.That(((StyleBoxFlat)((UiPanel)s.Find(side)).Panel).BgColor.a, Is.EqualTo(1f), side + ": nothing shines through a side's name");
        }

        /// The two rounds hang at each side of the match's word, level with its letters, whatever the word: clear of it, of the match's own
        /// lines and of the medal. What a page has to explain stands right under the word's line, over the heads of the team.
        [Test]
        public void TheRoundsHangBesideTheWordWhateverItIs([Values("victory", "defeat", "draw", "invalid")] string kind, [Values(1280, 1600)] int width)
        {
            using var window = new GodotWindow(fonts, width, 720);
            GDict r = Result(kind == "victory");
            r["draw"] = kind == "draw";
            r["invalid"] = kind == "invalid";
            r["opponent_left"] = kind == "victory";
            r["mode"] = "TRAINING GROUND \u00B7 SQUAD";
            r["enemy"] = "WWWWWWWWWWWWWWWW";
            var s = new ResultsScreen { Scoreboard = () => null };
            s.Setup(r, null, new Vector2(width, 720f));
            window.Show(s);
            s.ShowTheEnd();
            for (int i = 0; i < 3; i++)
                window.LayOut();
            Assert.That(s.Kind, Is.EqualTo(kind));
            var title = s.Q<Label>("Title");
            float word = title.MeasureTextSize(title.text, float.NaN, VisualElement.MeasureMode.Undefined, float.NaN, VisualElement.MeasureMode.Undefined).x;
            float half = word * 0.5f + 11f + 11f;                   // (its outline, and how far its slant leans over)
            Rect blue = s.Q("PageTile_0").worldBound, orange = s.Q("PageTile_1").worldBound, at = title.worldBound;
            TestContext.WriteLine(kind + " at " + width + ": the word " + word.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " wide, the tiles at " + blue + " and " + orange);
            Assert.That(blue.xMax, Is.LessThan(width * 0.5f - half), "the own rounds left of it");
            Assert.That(orange.xMin, Is.GreaterThan(width * 0.5f + half), "the other's right of it");
            Assert.That(width * 0.5f - blue.xMax, Is.EqualTo(orange.xMin - width * 0.5f).Within(1f), "as far as the own ones");
            foreach (Rect tile in new[] { blue, orange })
            {
                Assert.That((tile.width, tile.height), Is.EqualTo((ResultsScreen.TILE, ResultsScreen.TILE)).Within(1f));
                Assert.That(tile.center.y, Is.EqualTo(at.center.y).Within(6f), "level with its letters");
                Assert.That(tile.Overlaps(s.Q("HeadPlate").worldBound), Is.False, "clear of the match's three lines: " + tile + " / " + s.Q("HeadPlate").worldBound);
                Assert.That(tile.Overlaps(s.Q("Medal").worldBound), Is.False, "clear of the medal");
            }
            VisualElement note = kind == "victory" ? s.Q("OpponentLeft") : kind == "invalid" ? s.Q("InvalidNote") : null;
            if (note == null)
                return;
            Assert.That(note.worldBound.yMin, Is.GreaterThanOrEqualTo(s.Q("Tagline").worldBound.yMax));
            Assert.That(note.worldBound.yMax, Is.LessThan(209f), "over the names of his mates");
        }

        [Test]
        public void AScreenNotShownIsLeftAsItIs()
        {
            var s = Built(Result(true));
            UiKit.MarginsForTest = new Vector2(64f, 12f);
            s.ApplyCutout();
            Assert.That(Px(s.style.left), Is.Zero, "is_inside_tree() false: nothing");
        }

        /// <summary>The match's three lines (mode, hall, VS) stand on a dark plate on both pages: under them in order, round all three, off
        /// the word in the middle, whatever the mode's name.</summary>
        [TestCase("TRAINING GROUND", 1280)]
        [TestCase("TRAINING GROUND \u00B7 SQUAD", 1280)]
        [TestCase("TRAINING GROUND \u00B7 SQUAD", 1600)]
        public void TheMatchsLinesStandOnADarkPlate(string mode, int width)
        {
            using var window = new GodotWindow(fonts, width, 720);
            GDict r = Result(false);
            r["mode"] = mode;
            var screen = new ResultsScreen { Scoreboard = () => null };
            screen.Setup(r, null, new Vector2(width, 720f));
            window.Show(screen);
            window.LayOut();
            VisualElement head = screen.Q("Head"), plate = screen.Q("HeadPlate");
            Assert.That(screen.IndexOf(plate), Is.LessThan(screen.IndexOf(head)), "behind the words");
            Rect at = plate.worldBound;
            head.Query<Label>().ForEach(l =>
            {
                Rect line = l.worldBound;
                Assert.That(at.xMin <= line.xMin - 20f && at.xMax >= line.xMax + 20f && at.yMin <= line.yMin && at.yMax >= line.yMax, Is.True,
                    l.text + " " + line + " on " + at);
            });
            Assert.That(at.xMax, Is.LessThan(width * 0.5f - 130f), "the word in the middle has its own place");
        }

        [Test]
        public void TheTableIsAsWideAsTheScreenAllows()
        {
            Assert.That(ResultsScreen.TableWidthFor(float.NaN, 1600f), Is.EqualTo(1120f), "no size yet: the canvas's, at most 1120");
            Assert.That(ResultsScreen.TableWidthFor(8f, 1000f), Is.EqualTo(920f), "10 px or less: the canvas's");
            Assert.That(ResultsScreen.TableWidthFor(1100f, 1600f), Is.EqualTo(1020f), "the screen's own width less 80");
            Assert.That(ResultsScreen.TableWidthFor(1600f - 64f - 12f, 1600f), Is.EqualTo(1120f));
            var s = Shown(Result(true));
            var table = s.Find("Stats");
            Assert.That(table, Is.Not.Null);
            s.LayoutTable();
            Assert.That(Px(table.style.marginLeft), Is.EqualTo(-560f), "offset_left = -w / 2");
            Assert.That(Px(table.style.width), Is.EqualTo(1120f), "offset_right = w / 2");
            Assert.That(Px(table.style.left), Is.EqualTo(50f), "around the middle (anchor 0.5)");
            Assert.That(table.style.left.value.unit, Is.EqualTo(LengthUnit.Percent));
        }

        static void AssertGrey(Color c, string what)
        {
            float l = c.b;      // the blue is l (x 1.0)
            Assert.That(new[] { c.r, c.g }, Is.EqualTo(new[] { l * 0.95f, l * 0.97f }).Within(1e-4f), what + ": grey (l * (0.95, 0.97, 1))");
        }

        [Test]
        public void TheShadersGreyIsTheLumaTintedCool()
        {
            Color g = ResultsScreen.Grey(new Color(1f, 0.5f, 0f, 0.6f));
            float l = 0.299f + 0.587f * 0.5f;
            Assert.That(new[] { g.r, g.g, g.b, g.a }, Is.EqualTo(new[] { l * 0.95f, l * 0.97f, l, 0.6f }).Within(1e-6f));
            Color w = ResultsScreen.Grey(Color.white);
            Assert.That(new[] { w.r, w.g, w.b }, Is.EqualTo(new[] { 0.95f, 0.97f, 1f }).Within(1e-6f), "white: the cool tint");
            Color32 t = ResultsScreen.GreyTexel(new Color32(255, 128, 0, 200), new Color(0.75f, 0.75f, 0.78f));
            float lt = 0.299f * 0.75f + 0.587f * (128f / 255f) * 0.75f;
            Assert.That(new[] { (int)t.r, t.g, t.b, t.a }, Is.EqualTo(new[] { Mathf.RoundToInt(lt * 0.95f * 255f),
                Mathf.RoundToInt(lt * 0.97f * 255f), Mathf.RoundToInt(lt * 255f), 200 }), "texel x tint, greyed; its alpha kept");
        }

        [Test]
        public void GreyingADrawingGreysEveryColourAndTexture()
        {
            var tex = new Texture2D(2, 1, TextureFormat.RGBA32, false, false);
            made.Add(tex);
            tex.SetPixels32(new[] { new Color32(255, 80, 0, 255), new Color32(10, 200, 30, 128) });
            tex.Apply();
            var tint = new Color(0.75f, 0.75f, 0.78f, 0.9f);
            var ci = new PolyCanvas();
            ci.DrawPolygon(new[] { Vector2.zero, Vector2.right, Vector2.up }, new[] { Color.red, Color.green, Color.blue });
            ci.DrawColoredPolygon(new[] { Vector2.zero, Vector2.right, Vector2.up }, new Color(1f, 0.6f, 0.1f));
            ci.DrawPolyline(new[] { Vector2.zero, Vector2.one }, new Color(1f, 1f, 1f, 0.5f), 2f, true);
            ci.DrawLine(Vector2.zero, Vector2.one, new Color(0.2f, 0.9f, 0.4f));
            ci.DrawRect(new Rect(0f, 0f, 4f, 4f), new Color(0.8f, 0.1f, 0.1f));
            Assert.That(ResultsScreen.GreyArt(tex, tint, false), Is.Null, "no copy until one is made");
            Texture2D copy = ResultsScreen.GreyArt(tex, tint, true);
            made.Add(copy);
            Assert.That(copy, Is.Not.Null);
            ci.DrawTextureRectRegion(tex, new Rect(0f, 0f, 2f, 1f), new Rect(0f, 0f, 1f, 1f), tint);
            ResultsScreen.GreyOut(ci);
            for (int i = 0; i < 3; i++)
                AssertGrey(ci.PointColors[i], "draw_polygon's colour " + i);
            Assert.That(ci.PointColors[0].b, Is.EqualTo(0.299f).Within(1e-6f), "red's luma");
            for (int i = 1; i <= 4; i++)
                AssertGrey(ci.Ops[i].Color, ci.Ops[i].Kind.ToString());
            Assert.That(ci.Ops[2].Color.a, Is.EqualTo(0.5f), "alphas kept");
            var texOp = ci.Ops[5];
            Assert.That(texOp.Texture, Is.SameAs(copy), "the texture drawn from its grey copy");
            Assert.That(new[] { texOp.Color.r, texOp.Color.g, texOp.Color.b, texOp.Color.a }, Is.EqualTo(new[] { 1f, 1f, 1f, 0.9f }),
                "under a white tint of the tint's alpha (its colour is in the copy)");
            Assert.That(ResultsScreen.GreyArt(tex, tint, false), Is.SameAs(copy), "made once");
            Assert.That(copy.isReadable, Is.False, "uploaded, the copy keeps no texels on the CPU");
            // its texels as they went up (the copy before its upload)
            Texture2D before = ResultsScreen.GreyCopyBeforeUpload(tex, tint);
            made.Add(before);
            Assert.That(new Vector2Int(before.width, before.height), Is.EqualTo(new Vector2Int(copy.width, copy.height)), "the copy's size");
            var px = before.GetPixels32();
            Assert.That(px[0], Is.EqualTo(ResultsScreen.GreyTexel(new Color32(255, 80, 0, 255), tint)));
            Assert.That(px[1], Is.EqualTo(ResultsScreen.GreyTexel(new Color32(10, 200, 30, 128), tint)));
        }

        [Test]
        public void TheDefeatMedalIsGreyAndTheVictoryMedalIsNot()
        {
            var lost = Shown(Result(false));
            var medal = (DrawnElement)lost.Find("Medal");
            var ci = new PolyCanvas();
            medal.OnDraw(ci, new Vector2(380f, 170f));
            Assert.That(ci.Ops.Count, Is.GreaterThan(0));
            int textures = 0;
            for (int i = 0; i < ci.Ops.Count; i++)
            {
                var op = ci.Ops[i];
                if (op.Kind == PolyCanvas.OpKind.Polygon)
                {
                    for (int k = op.Start; k < op.Start + op.Count; k++)
                        AssertGrey(ci.PointColors[k], "DEFEAT, call " + i + " point " + k);
                }
                else if (op.Kind == PolyCanvas.OpKind.Texture)
                {
                    textures++;
                    Texture emblem = UiKit.Texture("emblem.png");
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                    {
                        Assert.That(op.Texture, Is.Not.SameAs(emblem), "the emblem from its grey copy");
                        Assert.That(op.Texture.width == emblem.width && op.Texture.height == emblem.height, Is.True);
                        Assert.That(op.Color.r == 1f && op.Color.g == 1f && op.Color.b == 1f, Is.True);
                    }
                    else
                        AssertGrey(op.Color, "no graphics device: the emblem under a grey tint");
                }
                else
                    AssertGrey(op.Color, "DEFEAT, call " + i);
            }
            Assert.That(textures, Is.EqualTo(1), "the emblem");
            var won = Built(Result(true));
            var ci2 = new PolyCanvas();
            ((DrawnElement)won.Find("Medal")).OnDraw(ci2, new Vector2(380f, 170f));
            bool coloured = false;
            for (int k = 0; k < ci2.PointColors.Count; k++)
            {
                Color c = ci2.PointColors[k];
                if (c.a > 0f && Mathf.Abs(c.r - c.b * 0.95f) > 0.01f)
                    coloured = true;
            }
            Assert.That(coloured, Is.True, "VICTORY keeps its gold");
        }

        /// The screen built, not shown (no panel).
        static ResultsScreen Built(GDict r)
        {
            var s = new ResultsScreen { Scoreboard = () => null };
            new VisualElement().Add(s);
            s.Setup(r, null, VIEW);
            return s;
        }
    }
}
