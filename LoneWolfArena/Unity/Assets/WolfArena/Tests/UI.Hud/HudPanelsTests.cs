// EditMode tests of the HUD's panels (hud lane; hud_panels.gd main): the weapon pick's title, its read-only side and its
// timer (round_rules_unit.gd _pick_panel), that it holds nothing but the choice (a title, a clock, twelve guns with their
// names, SELECT) and fills the screen from 16:9 to 21:9, the taps through the HUD's router (a card, a resting card, SELECT,
// on_pick once), what stands and works beside it, the watched pick closing, the scoreboard clear of the minimap and the weapon
// panel, and what the panels draw (a RecordingCanvas whose text is half an em wide per character).
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudPanelsTests
    {
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);

        ScriptedTouchSource source;
        HUD hud;
        GameState game;
        FakeKitControls player;
        FakeArena arena;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            player = new FakeKitControls();
            arena = new FakeArena { PhaseNow = 0, PrepLeftNow = 14f };
            hud.Bind(player, arena);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        void Frame(float delta = 1f / 60f)
        {
            hud.PollTouches(Space);
            hud.Process(delta);
        }

        void Tap(Vector2 at)
        {
            source.Down(0, Space.ToScreen(at));
            Frame();
            source.Up(0);
            Frame();
        }

        static string Words(IReadOnlyList<TextPart> parts)
        {
            string s = "";
            foreach (TextPart p in parts)
                s += p.Text;
            return s;
        }

        static List<string> Texts(Action<ICanvas2D> draw)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            draw(canvas);
            var texts = new List<string>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string")
                    texts.Add((string)c["text"]);
            return texts;
        }

        // ------------------------------------------------------------------ the pick (round_rules_unit.gd _pick_panel)

        [Test]
        public void ThePickHeaderNamesItsRounds()
        {
            Assert.That(Words(HudPanels.PickHeader(1, 9)), Is.EqualTo("GUN FOR ROUNDS 1-2"), "the picker's title names its rounds");
            Assert.That(Words(HudPanels.PickHeader(2, 3, true)), Is.EqualTo("GUN FOR ROUND 2"), "DUO / SQUAD's");
            Assert.That(Words(HudPanels.PickHeader(1, 0)), Is.EqualTo("PICK YOUR GUN"), "the target dummy's");
            Assert.That(Words(HudPanels.PickHeader(9, 9)), Is.EqualTo("GUN FOR ROUND 9"), "the last round alone");
            Assert.That(HudPanels.PickHeader(3, 9)[1].Color, Is.EqualTo(UiKit.ACCENT_LINE), "the rounds in light teal");
        }

        [Test]
        public void TheWaitingSideHasNoWindowAndThePickersTimerPicks()
        {
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            var got = new List<string>();
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, got.Add, 3, new Dictionary<string, int> { ["ar"] = 4 }, "REX", 9);
            Assert.That(p.Watching && p.PickChoice == "", Is.True, "the waiting side has a strip, and no choice");
            Assert.That(p.Visible, Is.False, "no panel: what the HUD hides under one stays");
            Assert.That(p.Tap(p.CardRect(1).center) || p.Tap(p.SelectRect().center) || p.Tap(p.WaitRect().center), Is.False, "no finger is taken: the stick works");
            Assert.That(p.PickChoice == "" && p.PickOpen && got.Count == 0, Is.True, "and nothing is picked");
            p.Tick(20.0, 0.1);
            Assert.That(p.PickOpen && got.Count == 0 && p.PickLeft == 0.0, Is.True, "its seconds run out without a pick");
            p.OpenBoard();
            Assert.That(p.BoardOpen && p.Visible && p.Watching, Is.True, "the scoreboard opens over it");
            p.CloseBoard();
            p.ClosePick();
            Assert.That(!p.PickOpen && !p.Watching, Is.True, "gone: no gun was taken");
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, got.Add, 1, new Dictionary<string, int>(), "", 9);
            Assert.That(!p.Watching && p.PickChoice == "ar", Is.True, "the picker's panel keeps its choice");
            p.Tick(20.0, 0.1);
            Assert.That(got, Is.EqualTo(new[] { "ar" }), "the picker's timer still picks");
            Assert.That(p.PickOpen, Is.False);
        }

        // ------------------------------------------------------------------ its fit (weapons_unit.gd _panel_fits)

        /// From 16:9 to 21:9, and with a camera's hole at a side: two rows of six large pictures from edge to edge, a big SELECT
        /// under the thumb that fires, everything large enough for a finger and for the eye.
        [Test]
        public void ThePickFillsTheScreenWithLargeGunsAndNames([Values(1280f, 1560f, 1607f, 1680f)] float width, [Values(0f, 48f)] float cutout)
        {
            HudLayout.Inset = new GVec2(cutout, 0f);
            var vs = new Vector2(width, 720f);
            var p = new HudPanels { Size = vs };
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, null, 1, new Dictionary<string, int> { ["ak"] = 2 }, "", 9);
            p.Tick(0.5, 0.5);
            Rect r = p.PickRect();
            Assert.That(r.y >= vs.y * 0.105f - 0.01f && r.yMax <= vs.y * 0.93f + 0.01f, Is.True, "between the score and the health line " + r);
            Assert.That(r.x >= cutout && r.x <= cutout + 25f && r.xMax <= width && r.xMax >= width - 25f, Is.True, "from side to side " + r);
            var places = new List<Rect> { p.SelectRect() };
            for (int i = 0; i < HudKit.PICKABLE.Length; i++)
                places.Add(p.CardRect(i));
            for (int i = 0; i < places.Count; i++)
            {
                Assert.That(Encloses(r, places[i]), Is.True, i + ": on the page " + places[i]);
                Assert.That(Mathf.Min(places[i].width, places[i].height), Is.GreaterThanOrEqualTo(60f), i + ": room for a finger " + places[i]);
                for (int j = 0; j < i; j++)
                    Assert.That(places[i].Overlaps(places[j]), Is.False, i + " and " + j);
            }
            for (int i = 0; i < 6; i++)
            {
                Rect up = p.CardRect(i), low = p.CardRect(i + 6);
                Assert.That(up.y == p.CardRect(0).y && up.x == low.x && low.y > up.yMax, Is.True, "two rows of six");
                Assert.That(up.width * up.height, Is.GreaterThanOrEqualTo(180f * 170f), "a large card " + up);
            }
            Assert.That(p.CardRect(0).x - r.x, Is.EqualTo(r.xMax - p.CardRect(5).xMax).Within(0.05f), "the rows fill the page");
            Rect select = p.SelectRect();
            Assert.That(select.width >= 280f && select.height >= 68f, Is.True, "a big button " + select);
            Assert.That(select.center.x, Is.GreaterThan(width * 0.72f), "under the right thumb");
            using var fonts = new UiFonts();
            var canvas = new RecordingCanvas(new FontMetrics(fonts));
            p.DrawOn(canvas);
            for (int i = 0; i < p.PickOptions.Count; i++)
            {
                string name = HudKit.Name(p.PickOptions[i]);
                Rect card = p.CardRect(i);
                CanvasCall said = canvas.Calls.Find(c => c.Op == "draw_string" && (string)c["text"] == name);
                Assert.That((int)said["font_size"], Is.GreaterThanOrEqualTo(22), name + ": large letters");
                Assert.That(canvas.Metrics.StringWidth("bold", name, (int)said["font_size"]), Is.LessThanOrEqualTo(card.width - 8f), name + " in its card");
                CanvasCall picture = canvas.Calls.Find(c => c.Op == "draw_texture_rect" && card.Contains(((Rect)c["rect"]).center) && ((Texture2D)c["texture"]).name.StartsWith("pick_", StringComparison.Ordinal));
                var at = (Rect)picture["rect"];
                // the gun itself, not the frame of its picture: what is painted in it fills the room over the name
                Rect gun = Painted(((Texture2D)picture["texture"]).name, at);
                var room = Rect.MinMaxRect(card.x, card.y, card.xMax, card.yMax - 0.066f * 720f);
                Assert.That(gun.width >= room.width * 0.8f || gun.height >= room.height * 0.8f, Is.True, name + " fills its card " + gun + " " + room);
                Assert.That(gun.width * gun.height, Is.GreaterThanOrEqualTo(room.width * room.height * 0.4f), name + " is no thin strip " + gun + " " + room);
                Assert.That(Encloses(room, gun), Is.True, name + " stands over its name " + gun + " " + room);
                Assert.That(Vector2.Distance(gun.center, room.center), Is.LessThan(3f), name + " in the middle of it");
            }
        }

        static readonly Dictionary<string, Rect> painted = new Dictionary<string, Rect>(StringComparer.Ordinal);

        /// What is painted of the gun picture `name` when it is drawn at `at`: its box without the clear edge.
        static Rect Painted(string name, Rect at)
        {
            if (!painted.TryGetValue(name, out Rect of))
            {
                var t = new Texture2D(2, 2);
                Assert.That(t.LoadImage(File.ReadAllBytes("Assets/WolfArena/Resources/Art/guns/" + name + ".png")), Is.True, name);
                Color32[] px = t.GetPixels32();
                int w = t.width, h = t.height, x0 = w, x1 = 0, y0 = h, y1 = 0;
                for (int i = 0; i < px.Length; i++)
                    if (px[i].a > 127)
                    {
                        (x0, x1) = (Math.Min(x0, i % w), Math.Max(x1, i % w + 1));
                        (y0, y1) = (Math.Min(y0, h - 1 - i / w), Math.Max(y1, h - i / w));
                    }
                UnityEngine.Object.DestroyImmediate(t);
                painted[name] = of = Rect.MinMaxRect(x0 / (float)w, y0 / (float)h, x1 / (float)w, y1 / (float)h);
            }
            return new Rect(at.x + of.x * at.width, at.y + of.y * at.height, of.width * at.width, of.height * at.height);
        }

        /// The strip while the other side picks: at the top, in the middle, clear of the sides at every width; its texts inside it,
        /// and nothing in it but who picks, for which rounds and how long.
        [Test]
        public void TheWaitingStripStandsInTheTopMiddle([Values(1280f, 1560f, 1607f, 1680f)] float width)
        {
            var p = new HudPanels { Size = new Vector2(width, 720f) };
            foreach (string name in new[] { "REX", "MWMWMWMWMWMWMWMW" })
            {
                p.OpenPick(HudKit.PICKABLE, "", 14.0, null, 3, new Dictionary<string, int> { ["ar"] = 4, ["kar98k"] = 2 }, name, 9);
                p.Tick(0.5, 0.5);
                Rect r = p.WaitRect();
                Assert.That(r.center.x, Is.EqualTo(width * 0.5f).Within(0.01f));
                Assert.That(r.x >= width * 0.5f - (width - 0.98f * 720f) * 0.5f - 0.01f && r.width <= 520f && r.width >= 500f, Is.True, "beside the voice and the gun's panel " + r);
                Assert.That(r.y >= 0.13f * 720f && r.yMax <= 0.24f * 720f, Is.True, "under the score, over the middle " + r);
                var canvas = new RecordingCanvas(new HalfEm());
                p.DrawOn(canvas);
                foreach (CanvasCall c in canvas.Calls)
                    if (c.Op == "draw_string")
                        Assert.That(Grow(r, 0.5f).Contains((Vector2)c["pos"]), Is.True, name + ": \"" + c["text"] + "\"");
                Assert.That(Texts(p.DrawOn), Is.EquivalentTo(new[] { name, " IS PICKING", "ROUNDS 3-4", "14" }));
            }
        }

        /// The gun the other side took is shown in the strip: it grows, stays for a moment, and the prep's own words come back.
        [Test]
        public void TheTakenGunIsShownForAMoment()
        {
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            Frame(0.5f);
            Assert.That(hud.Panels.Taken, Is.EqualTo(""));
            arena.Picked = "kar98k";
            Frame(0.001f);
            Assert.That(hud.Panels.Watching, Is.False);
            Assert.That(hud.Panels.Taken, Is.EqualTo("kar98k"));
            Assert.That(hud.PickOpen, Is.True, "the top middle is still taken");
            Assert.That(hud.Panels.Visible, Is.False);
            float first = PictureWidth();
            Frame((float)HudPanels.POP_S);
            Assert.That(PictureWidth() / first, Is.EqualTo(1.2f).Within(0.02f), "it grew by a fifth");
            Assert.That(Texts(hud.Panels.DrawOn), Does.Contain(HudKit.Name("kar98k")));
            Frame(0.5f);
            Assert.That(hud.Panels.Taken, Is.EqualTo("kar98k"), "and stays");
            Frame(0.2f);
            Assert.That(hud.Panels.Taken, Is.EqualTo(""));
            Assert.That(hud.PickOpen, Is.False);
            Assert.That(Texts(hud.Panels.DrawOn), Is.Empty);
        }

        float PictureWidth()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Panels.DrawOn(canvas);
            CanvasCall c = canvas.Calls.Find(k => k.Op.StartsWith("draw_texture_rect", StringComparison.Ordinal));
            Assert.That(c, Is.Not.Null, "the gun's picture");
            return ((Rect)c["rect"]).width;
        }

        static bool Encloses(Rect outer, Rect inner) =>
            inner.x >= outer.x && inner.y >= outer.y && inner.xMax <= outer.xMax && inner.yMax <= outer.yMax;

        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        // ------------------------------------------------------------------ the stat panel's numbers (weapons.gd)

        /// <summary>
        /// The integration (unity/integrate, the hud lane's F8): HudKit holds no copy of weapons.gd's DEFS but reads the
        /// combat lane's port (Core.Rules Weapons): every weapon's name, icon, rounds, sight and crosshair, the pick grid,
        /// SWITCH's cycle, the icons the HUD preloads.
        /// </summary>
        [Test]
        public void TheKitIsTheCombatLanesWeapons()
        {
            Assert.That(HudKit.PICKABLE, Is.EqualTo(Weapons.PICKABLE));
            Assert.That(HudKit.CYCLE, Is.EqualTo(Weapons.CYCLE));
            Assert.That(HudKit.Icons(), Is.EqualTo(Weapons.Icons()));
            foreach (string id in Weapons.DEF_ORDER)
            {
                WeaponDef w = Weapons.DEFS[id];
                Assert.That(HudKit.Has(id), Is.True, id);
                Assert.That(HudKit.Name(id), Is.EqualTo(w.Name), id);
                Assert.That(GV.Str(HudKit.Def(id)["icon"]), Is.EqualTo(w.Icon), id);
                Assert.That(HudKit.Mag(id), Is.EqualTo(w.Mag), id);
                Assert.That(HudKit.Reserve(id), Is.EqualTo(w.Reserve), id);
                Assert.That(HudKit.Crosshair(id), Is.EqualTo(w.Crosshair), id);
                Assert.That(HudKit.Sight(id), Is.EqualTo(Player.SightOf(w)), id + ": player.gd sight_of");
                Assert.That(HudKit.IsMelee(id), Is.EqualTo(w.Melee), id);
                Assert.That(HudKit.MoveMult(HudKit.Def(id)), Is.EqualTo(Weapons.MoveMult(w)), id);
            }
            Assert.That(HudKit.Has("nope"), Is.False);
            Assert.That(HudKit.Name("nope"), Is.EqualTo(Weapons.DEFS[HudKit.DEFAULT_PICK].Name), "the default pick");
        }

        // ------------------------------------------------------------------ taps through the HUD

        [Test]
        public void ACardTapChoosesItsGunARestingOneDoesNothingAndSelectPicksOnce()
        {
            var got = new List<string>();
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, got.Add, new Dictionary<string, int> { ["sg"] = 2 });
            HudPanels p = hud.Panels;
            Assert.That(p.PickOpen && p.PickChoice == "ar", Is.True);
            Tap(p.CardRect(p.CardOf("smg")).center);
            Assert.That(hud.PickChoice, Is.EqualTo("smg"), "a card tap chooses its gun");
            Tap(p.CardRect(p.CardOf("sg")).center);
            Assert.That(hud.PickChoice, Is.EqualTo("smg"), "a gun on cooldown cannot be chosen");
            Assert.That(got, Is.Empty);
            Tap(p.SelectRect().center);
            Assert.That(got, Is.EqualTo(new[] { "smg" }), "SELECT picks the choice");
            Assert.That(hud.PickOpen, Is.False);
            for (int i = 0; i < 700; i++)
                Frame();
            Assert.That(got.Count, Is.EqualTo(1), "on_pick once");
            Assert.That(player.Log, Is.Empty, "the panel's taps never reach the player");
        }

        [Test]
        public void TheCloseXConfirmsTheChoiceToo()
        {
            var got = new List<string>();
            hud.OpenWeaponPick(HudKit.PICKABLE, "sks", 10f, got.Add);
            Tap(hud.Panels.PickCloseRect().center);
            Assert.That(got, Is.EqualTo(new[] { "sks" }));
        }

        [Test]
        public void TheWatchedPickClosesWhenThePickArrivesOrThePrepEnds()
        {
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            Assert.That(hud.Panels.Watching, Is.True);
            Frame();
            Assert.That(hud.Panels.Watching, Is.True);
            arena.Picked = "ak";
            Frame();
            Assert.That(hud.Panels.Watching, Is.False, "the pick arrived");
            Frame((float)HudPanels.TAKEN_S);
            Assert.That(hud.PickOpen, Is.False, "and its gun was shown");
            arena.Picked = "";
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "");
            Frame(0.3f);
            Assert.That(Texts(hud.Panels.DrawOn), Does.Contain("THE OTHER PLAYER"), "a rival without a name");
            arena.PhaseNow = 1;
            Frame();
            Assert.That(hud.PickOpen, Is.False, "the prep is over");
            Assert.That(hud.Panels.Taken, Is.EqualTo(""), "nothing over a fight");
        }

        [Test]
        public void TheRingShowsThePrepClockDuringThePrep()
        {
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 12f, null);
            arena.PrepLeftNow = 9.5f;
            Assert.That(hud.Panels.RingSeconds(), Is.EqualTo(9.5).Within(1e-6));
            arena.PrepLeftNow = 30f;
            Assert.That(hud.Panels.RingSeconds(), Is.EqualTo(12.0).Within(1e-6), "at most the pick's own time");
            arena.PhaseNow = 1;
            Assert.That(hud.Panels.RingSeconds(), Is.EqualTo(hud.Panels.PickLeft), "after the prep: the panel's own time left");
        }

        [Test]
        public void TheWeaponPanelShowsTheGunBeingChosen()
        {
            player.Picking = true;
            hud.OpenWeaponPick(HudKit.PICKABLE, "groza", 10f, null);
            Assert.That(hud.WeaponPicking(), Is.EqualTo("groza"));
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            Assert.That(hud.WeaponPicking(), Is.EqualTo("picking"), "the other side picks");
        }

        // ------------------------------------------------------------------ the scoreboard

        [Test]
        public void TheScoreboardKeepsClearOfTheMinimapAndTheWeaponPanel([Values(1280f, 1560f)] float width)
        {
            hud.Size = new Vector2(width, 720f);
            var vs = new GVec2(width, 720f);
            Tap(hud.ScoreRect().center);
            Assert.That(hud.BoardOpen, Is.True);
            Rect b = hud.Panels.BoardRect();
            double u = HudLayout.Unit(vs);
            GRect2 mm = HudLayout.MinimapRect((GDict)hud.Layout["minimap"], vs);
            var minimap = new Rect(mm.position.x, mm.position.y, mm.size.x, (float)(mm.size.y + mm.size.x * HudLayout.STRIP_H + 2.0));
            GRect2 wm = HudLayout.WeaponMain((GDict)hud.Layout["weapons"], vs);
            Assert.That(b.Overlaps(minimap), Is.False, "clear of the minimap " + b + " " + minimap);
            Assert.That(b.Overlaps(new Rect(wm.position.x, wm.position.y, wm.size.x, wm.size.y)), Is.False, "clear of the weapon panel");
            Assert.That(b.width, Is.InRange(0.8 * u - 1e-3, 1.34 * u + 1e-3));
            Tap(hud.Panels.BoardCloseRect().center);
            Assert.That(hud.BoardOpen, Is.False, "its X closes it");
            Assert.That(player.Log, Is.Empty);
        }

        [Test]
        public void TheScoreboardDrawsTheArenasRowsOrItsStandIns()
        {
            arena.RowsNotYet = true;
            Tap(hud.ScoreRect().center);
            Frame();
            List<string> texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Does.Contain("YOU").And.Contain("BOT").And.Contain("TAP THE SCORE TO CLOSE"), "the stand-in rows");
            Assert.That(texts, Does.Contain("SCOREBOARD   ").And.Contain("HEADSHOTS"));
            arena.RowsNotYet = false;
            arena.Rows.Add(new GDict
            {
                ["name"] = "Wolf", ["me"] = true, ["alive"] = true, ["hp"] = 154L, ["kills"] = 2L, ["damage"] = 310L, ["headshots"] = 1L,
                ["accuracy"] = 47.6, ["rounds"] = 1L,
            });
            arena.Rows.Add(new GDict
            {
                ["name"] = "Rex", ["me"] = false, ["alive"] = false, ["hp"] = 0L, ["kills"] = 0L, ["damage"] = 120L, ["headshots"] = 0L,
                ["accuracy"] = 12L, ["rounds"] = 0L,
            });
            Frame(0.3f);
            texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Does.Contain("Wolf").And.Contain("Rex").And.Contain("310").And.Contain("47%").And.Contain("154"));
            Assert.That(texts, Does.Contain("ELIMINATED"), "a fighter out of the round");
            Assert.That(texts, Does.Not.Contain("YOU"));
            Assert.That(texts, Does.Contain("12%"));
            arena.Rows[1].Erase("accuracy");
            Frame(0.3f);
            Assert.That(Texts(hud.Panels.DrawOn), Does.Contain("-").And.Contain("47%").And.Not.Contain("12%"), "an accuracy nobody told this phone");
        }

        [Test]
        public void ATeamArenasBoardIsGroupedByTeamAndItsPickIsEveryonesOwn()
        {
            var team = new FakeTeamArena { PhaseNow = 0, PrepLeftNow = 14f, ScorePlayerNow = 1 };
            hud.Bind(player, team);
            team.Rows.Add(new GDict { ["name"] = "Wolf", ["me"] = true, ["ally"] = true, ["status"] = "up", ["hp"] = 200L, ["kills"] = 1L });
            team.Rows.Add(new GDict { ["name"] = "Ava", ["me"] = false, ["ally"] = true, ["status"] = "knocked", ["hp"] = 0L });
            team.Rows.Add(new GDict { ["name"] = "Rex", ["me"] = false, ["ally"] = false, ["status"] = "left", ["hp"] = 0L });
            Tap(hud.ScoreRect().center);
            Frame();
            Assert.That(hud.Panels.TeamBoard(), Is.True);
            List<string> texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Does.Contain("BLUE TEAM").And.Contain("ORANGE TEAM").And.Contain("ROUNDS 1").And.Contain("ROUNDS 0"));
            Assert.That(texts, Does.Contain("WOLF").And.Contain("AVA").And.Contain("KNOCKED").And.Contain("LEFT").And.Contain("REVIVES"));
            Tap(hud.Panels.BoardCloseRect().center);
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, null);
            Assert.That(Words(hud.Panels.Header), Is.EqualTo("GUN FOR ROUND 1"));
            Frame();                           // (the pick fades in: nothing shows before its first frame)
            texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Is.EquivalentTo(Choice("GUN FOR ", "ROUND 1", "10")), "the title says it all");
        }

        [Test]
        public void AOneVsOneOnAnArenaThatCanPlayTeamsKeepsTheOneVsOnesPick()
        {
            // the Arena is an ITeamArenaView in every mode, with team size 0 in the 1 vs 1: its board and its pick stay
            // the 1 vs 1's (hud_panels.gd: arena is TeamArena)
            var duel = new FakeTeamArena { PhaseNow = 0, PrepLeftNow = 14f, TeamSizeNow = 0 };
            hud.Bind(player, duel);
            Assert.That(hud.Panels.TeamBoard(), Is.False);
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, null);
            Assert.That(Words(hud.Panels.Header), Is.EqualTo("PICK YOUR GUN"), "not DUO / SQUAD's header");
            Frame();                           // (the pick fades in: nothing shows before its first frame)
            List<string> texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Is.EquivalentTo(Choice("PICK YOUR GUN", "10")));
        }

        // ------------------------------------------------------------------ the pick's drawing

        /// What the page says when nothing rests: `words` (its title and its clock), the guns' names, SELECT.
        static List<string> Choice(params string[] words)
        {
            var all = new List<string>(words) { "SELECT" };
            foreach (string id in HudKit.PICKABLE)
                all.Add(HudKit.Name(id));
            return all;
        }

        /// Nothing on the page but the choice. Whatever comes to it one day has to come here too.
        [Test]
        public void ThePickSaysNothingButItsRoundsTheClockTheGunsNamesAndSelect()
        {
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            p.OpenPick(HudKit.PICKABLE, "sniper", 10.0, null, 3, null, "", 9);
            p.Tick(0.0, 0.5);
            Assert.That(Texts(p.DrawOn), Is.EquivalentTo(Choice("GUN FOR ", "ROUNDS 3-4", "10")));
            foreach (string id in HudKit.PICKABLE)
            {
                p.Select(id);
                Assert.That(Texts(p.DrawOn), Is.EquivalentTo(Choice("GUN FOR ", "ROUNDS 3-4", "10")), id + ": a choice says nothing more");
            }
            p.OpenPick(HudKit.PICKABLE, "sniper", 10.0, null, 3, new Dictionary<string, int> { ["ar"] = 2, ["smg"] = 1 }, "", 9);
            p.Tick(0.0, 0.5);
            List<string> want = Choice("GUN FOR ", "ROUNDS 3-4", "10");
            want.Add(HudPanels.RESTING);
            want.Add(HudPanels.RESTING);
            Assert.That(Texts(p.DrawOn), Is.EquivalentTo(want), "a resting gun has its one word");
        }

        /// A resting gun is dim and says so in its card; the chosen one has a band of teal under its name, an edge and a tick.
        [Test]
        public void TheChosenGunIsUnmistakableAndARestingOneIsDim()
        {
            hud.OpenWeaponPick(HudKit.PICKABLE, "sniper", 10f, null, new Dictionary<string, int> { ["ar"] = 2 });
            HudPanels p = hud.Panels;
            List<CanvasCall> calls = PanelCalls();
            foreach (string id in HudKit.PICKABLE)
            {
                Rect card = p.CardRect(p.CardOf(id));
                bool chosen = id == "sniper", rests = id == "ar";
                Assert.That(TextsIn(calls, card), Is.EquivalentTo(rests ? new[] { HudKit.Name(id), HudPanels.RESTING } : new[] { HudKit.Name(id) }), id);
                var picture = (Color)calls.Find(c => c.Op == "draw_texture_rect" && card.Contains(((Rect)c["rect"]).center) && ((Rect)c["rect"]).width > 60f)["modulate"];
                Assert.That(picture.a, rests ? (NUnit.Framework.Constraints.IResolveConstraint)Is.LessThan(0.35f) : Is.EqualTo(1f).Within(1e-3f), id + "'s picture");
                Color name = InkOf(calls, HudKit.Name(id));
                AssertRgb(name, chosen ? UiKit.INK : rests ? UiKit.TEXT_DIM : UiKit.TEXT, id + "'s name");
                CanvasCall band = calls.Find(c => c.Op == "draw_rect" && Mathf.Abs(((Rect)c["rect"]).yMax - card.yMax) < 0.01f && Mathf.Abs(((Rect)c["rect"]).x - card.x) < 0.01f);
                Assert.That(band != null, Is.EqualTo(chosen), id + ": the band under the name");
                if (chosen)
                    AssertRgb((Color)band["color"], UiKit.ACCENT, "the chosen name's band");
                Assert.That(calls.Exists(c => c.Op == "draw_texture_rect" && card.Contains(((Rect)c["rect"]).center) && ((Texture2D)c["texture"]).name == "v_tick"), Is.EqualTo(chosen), id + "'s tick");
            }
        }

        /// The page has the screen: the fight's buttons and the gun's panel, which would look out at its edges, are neither drawn
        /// nor pressed until it closes. The stick and the gear stay.
        [Test]
        public void TheFightsButtonsAreAwayUnderThePage()
        {
            hud.Size = new Vector2(1560f, 720f);
            hud.ReloadLayout();
            Vector2 At(string id)
            {
                GVec2 c = HudLayout.Center((GDict)hud.Layout[id], new GVec2(1560f, 720f));
                return new Vector2(c.x, c.y);
            }
            int Icons()
            {
                var canvas = new RecordingCanvas(new HalfEm());
                hud.DrawOn(canvas);
                return canvas.Calls.FindAll(c => c.Op == "draw_texture_rect").Count;
            }
            Frame();
            int before = Icons();
            var buttons = new[] { "fire_r", "jump", "crouch", "prone", "reload" };
            foreach (string id in buttons)
                Assert.That(hud.WidgetAt(At(id)), Is.EqualTo(id));
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, null);
            Frame();
            foreach (string id in buttons)
                Assert.That(hud.WidgetAt(At(id)), Is.Empty, id + " is not there");
            Assert.That(hud.WidgetAt(At("settings")), Is.EqualTo("settings"), "the gear is");
            Assert.That(Icons(), Is.LessThan(before - buttons.Length), "nor are they drawn");
            hud.CloseWeaponPick();
            Frame();
            foreach (string id in buttons)
                Assert.That(hud.WidgetAt(At(id)), Is.EqualTo(id), "back with the page's end");
            Assert.That(Icons(), Is.EqualTo(before));
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            Frame();
            Assert.That(hud.WidgetAt(At("jump")), Is.EqualTo("jump"), "who waits keeps them all");
        }

        /// The page has a clock of its own: the strip over it says the score alone, and the waiting player's empty gun panel does not say
        /// again what the strip in the middle says.
        [Test]
        public void NothingIsSaidTwiceWhileAGunIsPicked()
        {
            arena.PrepLeftNow = 13f;
            player.Picking = true;
            Frame();
            List<string> before = Texts(hud.DrawOn);
            Assert.That(before, Does.Contain(HudDraw.TimeText(13.0)));
            Assert.That(before.Exists(t => t.StartsWith("Picking", StringComparison.Ordinal)), Is.True, "nothing else says it yet");
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 14f, null);
            Frame();
            List<string> now = Texts(hud.DrawOn);
            Assert.That(now, Does.Not.Contain(HudDraw.TimeText(13.0)).And.Contain("-"));
            Assert.That(now.FindAll(t => t.Contains("PREPARE")), Is.Empty);
            Assert.That(Texts(hud.Panels.DrawOn).FindAll(t => t == "13").Count, Is.EqualTo(1), "one clock");
            hud.CloseWeaponPick();
            hud.WatchWeaponPick(HudKit.PICKABLE, 14f, "Rex");
            Frame();
            now = Texts(hud.DrawOn);
            Assert.That(now, Does.Contain(HudDraw.TimeText(13.0)), "who waits has the match's clock");
            Assert.That(now.Exists(t => t.StartsWith("Picking", StringComparison.Ordinal)), Is.False, "the strip says who picks");
        }

        /// The ring moves in every frame, and only it: the page (twelve cards and their words) is not painted again for it.
        [Test]
        public void WhileOnlyTheClockMovesThePageIsNotPaintedAgain([Values(false, true)] bool waits)
        {
            string Drawn(Action<ICanvas2D> draw)
            {
                var canvas = new RecordingCanvas(new HalfEm());
                draw(canvas);
                Assert.That(canvas.Calls, Is.Not.Empty);
                return string.Join("\n", canvas.Calls);
            }
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, null, 1, null, waits ? "REX" : "", 9);
            p.Tick(0.5, 0.5);
            string page = Drawn(p.DrawPage), clock = Drawn(p.DrawClock);
            for (int i = 0; i < 90; i++)
            {
                p.Tick(1.0 / 60.0, 1.0 / 60.0);
                Assert.That(Drawn(p.DrawPage), Is.EqualTo(page), "frame " + i);
                string now = Drawn(p.DrawClock);
                Assert.That(now, Is.Not.EqualTo(clock), "the ring moves");
                clock = now;
            }
            var element = p.MakeElement(null);
            Assert.That(element.childCount, Is.EqualTo(1), "a canvas for the page and one over it for its clock");
        }

        /// Who moved FIRE to the left half presses with the left thumb: SELECT stands there.
        [Test]
        public void SelectStandsUnderTheThumbThatFires()
        {
            var got = new List<string>();
            hud.OpenWeaponPick(HudKit.PICKABLE, "smg", 10f, got.Add);
            Rect page = hud.Panels.PickRect(), right = hud.Panels.SelectRect();
            Assert.That(hud.LeftHanded, Is.False);
            var layout = new GDict();
            foreach (string id in HudLayout.ORDER)
                layout[id] = hud.Layout[id];
            GDict fire = ((GDict)hud.Layout["fire_r"]).Duplicate();
            fire["x"] = 0.15;
            fire["a"] = "l";
            layout["fire_r"] = fire;
            hud.Layout = layout;
            Assert.That(hud.LeftHanded, Is.True);
            Rect left = hud.Panels.SelectRect();
            Assert.That(left.x - page.x, Is.EqualTo(page.xMax - right.xMax).Within(0.05f), "the same place, mirrored");
            Assert.That((left.size, left.y), Is.EqualTo((right.size, right.y)));
            Tap(left.center);
            Assert.That(got, Is.EqualTo(new[] { "smg" }));
        }

        // ------------------------------------------------------------------ the panels' look (Tools/ported_from/look.txt)

        List<CanvasCall> PanelCalls()
        {
            Frame(0.5f);                       // (a panel slides in)
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Panels.DrawOn(canvas);
            return canvas.Calls;
        }

        /// The colour of the plate that fills `r`: straight, its upper left corner cut and no other.
        static Color Plate(List<CanvasCall> calls, Rect r, string what)
        {
            foreach (CanvasCall c in calls)
            {
                if (c.Op != "draw_colored_polygon" || !(c["points"] is Vector2[] p) || p.Length != 5)
                    continue;
                if (Has(p, new Vector2(r.xMax, r.y)) && Has(p, new Vector2(r.xMax, r.yMax)) && Has(p, new Vector2(r.x, r.yMax)))
                {
                    Assert.That(Has(p, r.position), Is.False, what + ": the upper left corner is cut");
                    return (Color)c["color"];
                }
            }
            Assert.Fail(what + ": no plate at " + r);
            return default;
        }

        static bool Has(Vector2[] points, Vector2 at)
        {
            foreach (Vector2 p in points)
                if (Vector2.Distance(p, at) < 0.01f)
                    return true;
            return false;
        }

        static void AssertRgb(Color mine, Color want, string what)
            => Assert.That(new[] { mine.r, mine.g, mine.b }, Is.EqualTo(new[] { want.r, want.g, want.b }).Within(1e-4f), what);

        static Color InkOf(List<CanvasCall> calls, string text)
        {
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_string" && (string)c["text"] == text)
                    return (Color)c["modulate"];
            Assert.Fail("\"" + text + "\" is not drawn");
            return default;
        }

        /// Gold is a reward's colour: a panel over the match shows none.
        static void AssertNoGold(List<CanvasCall> calls, string what)
        {
            foreach (CanvasCall c in calls)
                foreach (object v in c.Values)
                    foreach (Color one in v is Color single ? new[] { single } : v is Color[] many ? many : Array.Empty<Color>())
                    {
                        Color.RGBToHSV(one, out float hue, out float sat, out float val);
                        Assert.That(sat > 0.35f && val > 0.5f && hue * 360f > 28f && hue * 360f < 70f, Is.False, what + ": " + c);
                    }
        }

        [Test]
        public void ThePickIsMadeOfTheMenusPlates()
        {
            hud.OpenWeaponPick(HudKit.PICKABLE, "sniper", 10f, null);
            List<CanvasCall> calls = PanelCalls();
            AssertRgb(Plate(calls, hud.Panels.PickRect(), "the panel"), UiKit.PAGE_BOTTOM, "the panel is ink");
            int at = hud.Panels.CardOf("sniper");
            for (int i = 0; i < HudKit.PICKABLE.Length; i++)
                AssertRgb(Plate(calls, hud.Panels.CardRect(i), "card " + i), UiKit.CARD, "card " + i);
            AssertRgb(Plate(calls, hud.Panels.SelectRect(), "SELECT"), UiKit.ACCENT, "SELECT is the teal button");
            AssertRgb(InkOf(calls, "SELECT"), UiKit.INK, "SELECT's word");
            Rect chosen = hud.Panels.CardRect(at);
            int edges = 0;
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_polyline" && c["points"] is Vector2[] line && line.Length == 6 && line[0] == line[5])
                {
                    Assert.That(Has(line, new Vector2(chosen.xMax, chosen.yMax)) && !Has(line, chosen.position), Is.True, "round the chosen card");
                    AssertRgb((Color)c["color"], UiKit.ACCENT_LINE, "the chosen card's edge");
                    edges++;
                }
            Assert.That(edges, Is.EqualTo(1), "one card is chosen");
            AssertNoGold(calls, "the pick");
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            calls = PanelCalls();
            Assert.That(calls.Exists(c => c.Op == "draw_string" && Equals(c["text"], "SELECT")), Is.False, "no button of a window while the other side picks");
            AssertNoGold(calls, "the other side's pick");
        }

        // ------------------------------------------------------------------ the guns' order, what each is for, the calm ground

        /// The texts drawn inside `r`.
        static List<string> TextsIn(List<CanvasCall> calls, Rect r)
        {
            var texts = new List<string>();
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_string" && r.Contains((Vector2)c["pos"]))
                    texts.Add((string)c["text"]);
            return texts;
        }

        /// The rifles and the guns that shoot fast stand in the upper row, the ones for close by and for far away in the lower:
        /// only for the eye. The places in PICKABLE are the numbers the match is played with.
        [Test]
        public void TheGunsStandByTheirKindAndATapGivesTheGunDrawnThere()
        {
            var got = new List<string>();
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, got.Add);
            HudPanels p = hud.Panels;
            Assert.That(p.PickOptions, Is.EqualTo(new[]
            {
                "ar", "ak", "groza", "smg", "bizon", "sks",
                "lever", "sg", "pistol", "m1917", "sniper", "kar98k",
            }));
            Assert.That(p.PickOptions, Is.EquivalentTo(Weapons.PICKABLE), "each gun once");
            List<CanvasCall> calls = PanelCalls();
            for (int i = 0; i < p.PickOptions.Count; i++)
            {
                string id = p.PickOptions[i];
                Assert.That(TextsIn(calls, p.CardRect(i)), Does.Contain(HudKit.Name(id)), "card " + i + " shows " + id);
                Assert.That(p.CardOf(id), Is.EqualTo(i));
                Tap(p.CardRect(i).center);
                Assert.That(p.PickChoice, Is.EqualTo(id), "and a tap there chooses it");
            }
            Tap(p.CardRect(p.CardOf("m1917")).center);
            Tap(p.SelectRect().center);
            Assert.That(got, Is.EqualTo(new[] { "m1917" }), "SELECT sends the gun's own id");
            Assert.That(p.CardOf("fists"), Is.EqualTo(-1));
        }

        [Test]
        public void AShorterListKeepsTheOrderAndTheFirstFreeGunIsStillTheListsFirst()
        {
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            p.OpenPick(new[] { "sniper", "fists", "smg", "ak" }, "ar", 14.0, null);
            Assert.That(p.PickOptions, Is.EqualTo(new[] { "ak", "smg", "sniper", "fists" }), "a thing without a place stands last");
            Assert.That(p.PickChoice, Is.EqualTo("sniper"), "nothing of the list was asked for: its first, as it came");
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, null, 3, new Dictionary<string, int> { ["ar"] = 4 }, "", 9);
            Assert.That(p.PickChoice, Is.EqualTo(RoundRules.LegalPick("ar", Weapons.PICKABLE, 3, new Dictionary<long, string> { [1L] = "ar" })),
                "the gun marked while the one asked for rests is the one the match would give");
        }

        /// SELECT and the X did the same: a pick in a match is made once, and an X does not say so. Only where the page can be
        /// closed (the target dummy, whose guns can be changed at any time) has it one.
        [Test]
        public void ThePageHasAnXOnlyWhereItCanBeClosed()
        {
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            var got = new List<string>();
            p.OpenPick(HudKit.PICKABLE, "sks", 14.0, got.Add, 1, null, "", 9);
            p.Tick(0.5, 0.5);
            Assert.That(HasX(p), Is.False, "a 1 VS 1");
            Assert.That(p.Tap(p.PickCloseRect().center), Is.True, "the finger is still on the page");
            Assert.That(p.PickOpen && got.Count == 0 && p.PickChoice == "sks", Is.True, "and picks nothing");
            p.Tap(p.SelectRect().center);
            Assert.That(got, Is.EqualTo(new[] { "sks" }), "SELECT does");
            p.OpenPick(HudKit.PICKABLE, "sks", 14.0, got.Add);
            p.Tick(0.5, 0.5);
            Assert.That(HasX(p), Is.True, "the target dummy");
            hud.Bind(player, new FakeTeamArena { PhaseNow = 0, PrepLeftNow = 14f });
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, got.Add);
            Frame(0.5f);
            Assert.That(HasX(hud.Panels), Is.False, "DUO and SQUAD");
        }

        static bool HasX(HudPanels p)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            p.DrawOn(canvas);
            Rect at = p.PickCloseRect();
            return canvas.Calls.Exists(c => c.Op == "draw_line" && at.Contains((Vector2)c["from"]) && at.Contains((Vector2)c["to"]));
        }

        [Test]
        public void ThePickIsACalmGround()
        {
            hud.OpenWeaponPick(HudKit.PICKABLE, "sniper", 10f, null, new Dictionary<string, int> { ["ar"] = 2 });
            List<CanvasCall> calls = PanelCalls();
            Assert.That(Plate(calls, hud.Panels.PickRect(), "the panel").a, Is.EqualTo(1f), "the arena does not show through");
            for (int i = 0; i < HudKit.PICKABLE.Length; i++)
                Assert.That(Plate(calls, hud.Panels.CardRect(i), "card " + i).a, Is.EqualTo(1f), "card " + i);
            Color rests = Plate(calls, hud.Panels.CardRect(hud.Panels.CardOf("ar")), "the resting gun's card");
            AssertRgb(rests, UiKit.INK, "a resting gun's card is a darker colour, no thinner one");
            Assert.That(rests.grayscale, Is.LessThan(UiKit.CARD.grayscale));
            hud.Panels.ClosePick();
            Tap(hud.ScoreRect().center);
            Assert.That(Plate(PanelCalls(), hud.Panels.BoardRect(), "the scoreboard").a, Is.EqualTo(HudDraw.PANEL_BG.a).Within(0.005f));
        }

        [Test]
        public void TheScoreboardSaysWhatTheRoundsAreFor()
        {
            arena.RoundsToWinNow = 5;
            Tap(hud.ScoreRect().center);
            List<CanvasCall> calls = PanelCalls();
            AssertRgb(Plate(calls, hud.Panels.BoardRect(), "the board"), UiKit.PAGE_BOTTOM, "the board is ink");
            var texts = new List<string>();
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_string")
                    texts.Add((string)c["text"]);
            int goal = texts.FindIndex(t => t.EndsWith("FIRST TO ", StringComparison.Ordinal));
            Assert.That(goal, Is.GreaterThanOrEqualTo(0), "the first side with so many rounds wins");
            Assert.That(texts[goal + 1], Is.EqualTo("5"));
            AssertNoGold(calls, "the board");
        }

        // ------------------------------------------------------------------ SETTINGS' MY HUD picture (draw_layout)

        static readonly Rect Tile = new Rect(0f, 30f, 760f, 427.5f);       // the HUD page's tile under its tab, 1280 x 720

        static List<CanvasCall> LayoutCalls(GameState g)
        {
            var rec = new RecordingCanvas { Size = new Vector2(Tile.xMax, Tile.yMax) };
            HUD.DrawLayout(rec, Tile, g);
            return rec.Calls;
        }

        /// The places (the rect's centres) where `calls` draw `tex`.
        static List<Vector2> Drawn(List<CanvasCall> calls, Texture tex)
        {
            var at = new List<Vector2>();
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_texture_rect" && ReferenceEquals(c["texture"], tex))
                    at.Add(((Rect)c["rect"]).center);
            return at;
        }

        /// A widget's centre in the picture (HudLayout.center in the tile's rect, as the screen).
        static Vector2 At(GDict lay, string id)
        {
            GVec2 c = HudLayout.Center((GDict)lay[id], new GVec2(Tile.width, Tile.height));
            return Tile.position + new Vector2(c.x, c.y);
        }

        static void AssertAt(List<Vector2> drawn, Vector2 want, string what)
        {
            Assert.That(drawn.Count, Is.EqualTo(1), what + ": drawn once");
            Assert.That(Vector2.Distance(drawn[0], want), Is.LessThan(0.01f), what + ": at its place");
        }

        /// <summary>settings_panel.gd draw_layout: the player's own layout (HudLayout.current()) drawn into the tile as
        /// if it were the screen, with the HUD's drawing: the stick first (the last in ORDER), the gear last (the first,
        /// on top), each round button's glyph at its centre, the weapon panel's gun in its main slot and the minimap's
        /// square with its arrow; a camera cutout is no part of a picture.</summary>
        [Test]
        public void TheSettingsPictureIsThePlayersLayoutAsTheHudDrawsIt()
        {
            var vs = new GVec2(Tile.width, Tile.height);
            GDict lay = HudLayout.Current(game.HudLayout);
            List<CanvasCall> calls = LayoutCalls(game);
            var stick = (GDict)lay["joystick"];
            Assert.That(calls[0].Op, Is.EqualTo("draw_circle"), "the stick under all");
            Assert.That(Vector2.Distance((Vector2)calls[0]["position"], At(lay, "joystick")), Is.LessThan(0.01f));
            Assert.That((float)calls[0]["radius"], Is.EqualTo((float)HudLayout.Radius(stick, vs)).Within(1e-3f));
            Assert.That(((Color)calls[0]["color"]).a, Is.EqualTo((float)(0.22 * GV.Float(stick["o"]))).Within(1e-4f));
            CanvasCall last = calls[calls.Count - 1];
            Assert.That(last.Op, Is.EqualTo("draw_texture_rect"));
            Assert.That(last["texture"], Is.SameAs(HudDraw.Tex("v_settings")), "the gear on top");
            AssertAt(Drawn(calls, HudDraw.Tex("v_settings")), At(lay, "settings"), "the gear");
            AssertAt(Drawn(calls, HudDraw.Tex("v_scope")), At(lay, "scope"), "SCOPE");
            AssertAt(Drawn(calls, HudDraw.Tex("v_mag")), At(lay, "reload"), "RELOAD");
            AssertAt(Drawn(calls, HudDraw.Tex("v_fist")), At(lay, "swap"), "SWITCH");
            AssertAt(Drawn(calls, HudDraw.Tex("v_medkit")), At(lay, "medkit"), "the medkit");
            AssertAt(Drawn(calls, HudDraw.Tex("stance_jump", "v_chevron")), At(lay, "jump"), "JUMP");
            Assert.That(Drawn(calls, HudDraw.Tex("v_fire")).Count, Is.EqualTo(2), "both fire buttons (left: while aiming, shown)");
            Assert.That(Drawn(calls, HudDraw.Tex("v_eye")), Is.Empty, "free look: off by default, left out");
            Assert.That(Drawn(calls, HudDraw.Tex("v_change_gun")), Is.Empty, "CHANGE GUN is no part of a match's HUD");
            GRect2 main = HudLayout.WeaponMain((GDict)lay["weapons"], vs);
            AssertAt(Drawn(calls, HudDraw.Tex("weapon_ar")), Tile.position + new Vector2(main.position.x + main.size.x * 0.5f,
                main.position.y + main.size.y * 0.5f), "the gun in the panel's main slot");
            GRect2 m = HudLayout.MinimapRect((GDict)lay["minimap"], vs);
            var square = new Rect(Tile.x + m.position.x, Tile.y + m.position.y, m.size.x, m.size.y);
            AssertAt(Drawn(calls, HudDraw.Tex("v_chevron")), square.center, "the minimap's arrow");
            Assert.That(calls.Exists(c => c.Op == "draw_rect" && (Rect)c["rect"] == square && (bool)c["filled"]), Is.True, "its square");
            Assert.That(calls.Exists(c => c.Op == "draw_rect" && (Rect)c["rect"] == square && !(bool)c["filled"] && (float)c["width"] == 1.5f),
                Is.True, "and its edge");
            // a camera cutout: the picture is the same, and the HUD's cutout is back after it
            HudLayout.Inset = new GVec2(64f, 30f);
            List<CanvasCall> again = LayoutCalls(game);
            Assert.That(HudLayout.Inset, Is.EqualTo(new GVec2(64f, 30f)), "HudLayout.inset back");
            Assert.That(again.Count, Is.EqualTo(calls.Count));
            for (int i = 0; i < calls.Count; i++)
                Assert.That(again[i].ToString(), Is.EqualTo(calls[i].ToString()), "call " + i + ": no cutout in a picture");
        }

        /// <summary>draw_layout leaves out the buttons the settings turn off (HUD.button_enabled; SPRINT under the run
        /// mode DRAG) and follows the player's saved places, sizes and see-through.</summary>
        [Test]
        public void TheSettingsPictureFollowsTheSettingsAndTheSavedLayout()
        {
            game.Settings["left_fire"] = (long)HUD.LEFT_FIRE_OFF;
            game.Settings["reload_button"] = false;
            game.Settings["switch_button"] = false;
            game.Settings["freelook_button"] = true;
            game.Settings["run_mode"] = 1L;
            GDict lay = HudLayout.Current(game.HudLayout);
            List<CanvasCall> calls = LayoutCalls(game);
            Assert.That(Drawn(calls, HudDraw.Tex("v_fire")).Count, Is.EqualTo(1), "the left fire button off");
            Assert.That(Drawn(calls, HudDraw.Tex("v_mag")), Is.Empty, "RELOAD off");
            Assert.That(Drawn(calls, HudDraw.Tex("v_fist")), Is.Empty, "SWITCH off");
            Assert.That(Drawn(calls, HudDraw.Tex("stance_sprint", "v_sprint")), Is.Empty, "SPRINT under DRAG");
            AssertAt(Drawn(calls, HudDraw.Tex("v_eye")), At(lay, "freelook"), "free look on");
            game.Settings["run_mode"] = 2L;
            AssertAt(Drawn(LayoutCalls(game), HudDraw.Tex("stance_sprint", "v_sprint")), At(lay, "sprint"), "SPRINT under MIXED");
            // the player's own layout (the HUD editor's save): JUMP moved, bigger and fainter
            var mine = HudLayout.ToSave(HudLayout.Current(new GDict()));
            var jump = (GDict)mine["jump"];
            jump["x"] = 0.5;
            jump["y"] = 0.5;
            jump["s"] = GV.Float(jump["s"]) * 1.2;
            jump["o"] = 0.5;
            game.SaveHudLayout(mine);
            GDict saved = HudLayout.Current(game.HudLayout);
            Assert.That(GV.Float(((GDict)saved["jump"])["o"]), Is.EqualTo(0.5).Within(1e-9), "the saved see-through");
            calls = LayoutCalls(game);
            List<Vector2> at = Drawn(calls, HudDraw.Tex("stance_jump", "v_chevron"));
            AssertAt(at, At(saved, "jump"), "JUMP where the player put it");
            Assert.That(Vector2.Distance(at[0], At(lay, "jump")), Is.GreaterThan(10f), "not at the default place");
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_texture_rect" && ReferenceEquals(c["texture"], HudDraw.Tex("stance_jump", "v_chevron")))
                    Assert.That(((Color)c["modulate"]).a, Is.EqualTo(0.96f * 0.5f).Within(1e-3f), "its glyph as see-through as saved");
        }
    }
}
