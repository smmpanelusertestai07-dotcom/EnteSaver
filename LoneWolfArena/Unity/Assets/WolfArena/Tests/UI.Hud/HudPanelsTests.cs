// EditMode tests of the HUD's panels (hud lane; hud_panels.gd main): the weapon pick's header, its read-only side and
// its timer (round_rules_unit.gd _pick_panel), its fit on the screen with the stat panel and the chips
// (weapons_unit.gd _panel_fits), the stat panel's numbers (weapons.gd stat_bars, magazine_text, attach_effect: the
// values Godot 4.7.2 computes at 041233d, typed in), the taps through the HUD's router (a card, a resting card, SELECT,
// on_pick once), the watched pick closing, the scoreboard clear of the minimap and the weapon panel, and what the
// panels draw (a RecordingCanvas whose text is half an em wide per character).
using System;
using System.Collections.Generic;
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
            Assert.That(Words(HudPanels.PickHeader(1, 9)), Is.EqualTo("PICK FOR ROUNDS 1-2"), "the picker's header names its rounds");
            Assert.That(Words(HudPanels.PickHeader(2, 3, true)), Is.EqualTo("PICK YOUR GUN FOR ROUND 2"), "DUO / SQUAD's");
            Assert.That(Words(HudPanels.PickHeader(1, 0)), Is.EqualTo("PICK YOUR GUN"), "the target dummy's");
            Assert.That(Words(HudPanels.PickHeader(9, 9)), Is.EqualTo("PICK FOR ROUND 9"), "the last round alone");
            Assert.That(HudPanels.PickHeader(3, 9)[1].Color, Is.EqualTo(UiKit.ACCENT_LINE), "the rounds in light teal");
        }

        [Test]
        public void TheWaitingSideHasNoWindowAndThePickersTimerPicks()
        {
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            var got = new List<string>();
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, got.Add, 3, new Dictionary<string, int> { ["ar"] = 4 }, RoundRules.PickerRows(9, true), "REX", 9);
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
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, got.Add, 1, new Dictionary<string, int>(), RoundRules.PickerRows(9, true), "", 9);
            Assert.That(!p.Watching && p.PickChoice == "ar", Is.True, "the picker's panel keeps its choice");
            p.Tick(20.0, 0.1);
            Assert.That(got, Is.EqualTo(new[] { "ar" }), "the picker's timer still picks");
            Assert.That(p.PickOpen, Is.False);
        }

        // ------------------------------------------------------------------ its fit (weapons_unit.gd _panel_fits)

        [Test]
        public void ThePickFitsTheScreenWithItsStatPanelAndChips([Values(1280f, 1560f)] float width)
        {
            var vs = new Vector2(width, 720f);
            var p = new HudPanels { Size = vs };
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, null, 1, null, RoundRules.PickerRows(9, true), "", 9);
            double u = HudLayout.Unit(new GVec2(vs.x, vs.y));
            Rect r = p.PickRect();
            Rect sr = p.StatsRect();
            Rect last = p.CardRect(HudKit.PICKABLE.Length - 1);
            Rect sel = p.SelectRect();
            Assert.That(Encloses(new Rect(Vector2.zero, vs), r) && r.yMax <= vs.y * 0.93f, Is.True, "the pick fits the screen above the HP bar " + r);
            Assert.That(Encloses(r, sr) && sr.y > last.yMax && sr.yMax < sel.y, Is.True,
                "the stat panel sits under the cards and above SELECT, inside the pick " + sr);
            for (int i = 0; i <= GunFacts.BARS.Count; i++)           // (the last place is MAGAZINE's)
            {
                Rect row = p.StatRect(i);
                Assert.That(Encloses(Grow(sr, 0.5f), row) && row.height >= 28f && row.width >= 0.5 * u, Is.True, "bar " + i + " has its row " + row);
                for (int j = 0; j < i; j++)
                    Assert.That(row.Overlaps(p.StatRect(j)), Is.False, "stats " + i + " and " + j + " each have their own row");
            }
            var canvas = new RecordingCanvas(new HalfEm());
            double room = sel.x - 0.11 * u - (r.x + 0.03 * u);
            foreach (string id in HudKit.PICKABLE)
            {
                p.Select(id);
                p.Chips(id);
                Assert.That(p.ChipSize(canvas, room, u), Is.GreaterThanOrEqualTo(11), id + "'s attachment chips fit at a readable size");
            }
        }

        /// The strip while the other side picks: at the top, in the middle, clear of the sides at every width; its texts inside it.
        [Test]
        public void TheWaitingStripStandsInTheTopMiddle([Values(1280f, 1560f, 1607f)] float width)
        {
            var p = new HudPanels { Size = new Vector2(width, 720f) };
            foreach (string name in new[] { "REX", "MWMWMWMWMWMWMWMW" })
            {
                p.OpenPick(HudKit.PICKABLE, "", 14.0, null, 3, new Dictionary<string, int> { ["ar"] = 4, ["kar98k"] = 2 }, RoundRules.PickerRows(9, true), name, 9);
                p.Tick(0.5, 0.5);
                Rect r = p.WaitRect();
                Assert.That(r.center.x, Is.EqualTo(width * 0.5f).Within(0.01f));
                Assert.That(r.x >= width * 0.5f - (width - 0.98f * 720f) * 0.5f - 0.01f && r.width <= 645.2f && r.width >= 500f, Is.True, "beside the voice and the gun's panel " + r);
                Assert.That(r.y >= 0.13f * 720f && r.yMax <= 0.24f * 720f, Is.True, "under the score, over the middle " + r);
                var canvas = new RecordingCanvas(new HalfEm());
                p.DrawOn(canvas);
                Assert.That(canvas.Calls.FindAll(c => c.Op == "draw_string").Count, Is.GreaterThanOrEqualTo(6));
                foreach (CanvasCall c in canvas.Calls)
                    if (c.Op == "draw_string")
                        Assert.That(Grow(r, 0.5f).Contains((Vector2)c["pos"]), Is.True, name + ": \"" + c["text"] + "\"");
                Assert.That(Texts(p.DrawOn), Does.Contain(name).And.Contain(" IS PICKING").And.Contain("ROUNDS 3-4  ").And.Contain("ONE GUN FOR BOTH")
                    .And.Contain("4 Rounds").And.Contain("2 Rounds").And.Contain("14"));
                Assert.That(Texts(p.DrawOn), Does.Not.Contain("SELECT").And.Not.Contain("GUN"));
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

        /// What a gun is for and how many hits it needs, in the GUN row: true for every gun, and inside the row at every width.
        [Test]
        public void TheGunRowSaysWhatTheChosenGunIsFor([Values(1280f, 1560f, 1607f)] float width)
        {
            var p = new HudPanels { Size = new Vector2(width, 720f) };
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, null, 1, null, RoundRules.PickerRows(9, true), "", 9);
            p.Tick(0.5, 0.5);
            double u = HudLayout.Unit(new GVec2(width, 720f));
            foreach (string id in HudKit.PICKABLE)
            {
                p.Select(id);
                WeaponDef d = Weapons.DEFS[id];
                int near = GunFacts.HitsToDown(d, "body", 10.0), far = GunFacts.HitsToDown(d, "body", 20.0), head = GunFacts.HitsToDown(d, "head", 10.0);
                (string words, string hits) = p.Purpose(id);
                Assert.That(words, Is.EqualTo(GunWords.Short(id)), id);
                Assert.That(hits, Is.EqualTo("10 M " + near + " HIT" + (near == 1 ? "" : "S") + "   20 M " + far + " HIT" + (far == 1 ? "" : "S") + "   HEAD " + head), id);
                var canvas = new RecordingCanvas(new HalfEm());
                p.DrawOn(canvas);
                CanvasCall said = canvas.Calls.Find(c => c.Op == "draw_string" && (string)c["text"] == words);
                Assert.That(said, Is.Not.Null, id);
                Assert.That((int)said["font_size"], Is.GreaterThanOrEqualTo(width > 1300f ? 15 : 11), id + ": readable");
                Rect r = p.PickRect();
                CanvasCall use = canvas.Calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "THIS GUN");
                float left = ((Vector2)said["pos"]).x, taken = ((Vector2)use["pos"]).x + new HalfEm().StringWidth("semi", "THIS GUN", (int)use["font_size"]);
                Assert.That(left, Is.GreaterThan(taken), id + ": beside who uses it");
                CanvasCall last = canvas.Calls.FindLast(c => c.Op == "draw_string" && Mathf.Abs(((Vector2)c["pos"]).y - ((Vector2)said["pos"]).y) < 3f);
                Assert.That(((Vector2)last["pos"]).x + new HalfEm().StringWidth("semi", (string)last["text"], (int)last["font_size"]), Is.LessThanOrEqualTo(r.xMax - 0.02 * u), id);
            }
        }

        static bool Encloses(Rect outer, Rect inner) =>
            inner.x >= outer.x && inner.y >= outer.y && inner.xMax <= outer.xMax && inner.yMax <= outer.yMax;

        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        // ------------------------------------------------------------------ the stat panel's numbers (weapons.gd)

        static readonly Dictionary<string, double[]> GodotBars = new Dictionary<string, double[]>
        {
            // Godot 4.7.2, weapons.gd stat_bars at 041233d (STATS order)
            ["ar"] = new[] { 39.400001525878906, 56.19317118326823, 79.0, 69.875, 30, 51.3417119032592, 75.1125, 8.0 },
            ["smg"] = new[] { 26.26666768391927, 88.99090853604403, 19.0, 69.875, 28, 33.82398566878318, 90.1, 10.0 },
            ["lever"] = new[] { 92.1999992957482, 38.39638629591609, 12.0, 65.76470588235294, 2, 5.321934433892149, 75.385, 8.0 },
            ["sg"] = new[] { 87.10399883563701, 35.39962519977923, 10.0, 46.583333333333336, 6, 5.321934433892149, 72.52374999999998, 0.0 },
            ["pistol"] = new[] { 66.19999694824219, 31.062665628000225, 81.0, 78.18181818181819, 7, 28.861355469888935, 82.33375, 0.0 },
            ["sniper"] = new[] { 100.0, 16.803335977568103, 97.9, 41.407407407407405, 7, 100.0, 57.80875, 10.0 },
            ["ak"] = new[] { 43.37037121808088, 52.92704806301763, 73.0, 62.11111111111111, 30, 38.034875658925856, 68.3, 10.0 },
            ["groza"] = new[] { 40.392593948929395, 56.19317118326823, 77.0, 69.875, 30, 80.25187979624785, 68.3, 30.0 },
            ["bizon"] = new[] { 33.92777909172906, 71.95724066018255, 22.2, 62.11111111111111, 25, 49.32857458465257, 90.1, 0.0 },
            ["m1917"] = new[] { 42.129630689267756, 56.19317118326823, 18.0, 49.68888888888889, 12, 35.91554413294046, 82.33375, 20.0 },
            ["sks"] = new[] { 67.49999706561749, 33.74599244387484, 94.30000000000001, 52.0, 10, 92.31163463866358, 61.21499999999999, 10.0 },
            ["kar98k"] = new[] { 83.74999853280875, 18.253417008713466, 84.0, 37.266666666666666, 5, 100.0, 57.80875, 54.0 },
            ["sidearm"] = new[] { 25.1722231970893, 50.32386856462488, 27.0, 97.21739130434783, 17, 40.118471038323136, 82.33375, 0.0 },
            ["fists"] = new[] { 33.92777909172906, 33.71666802300347, 2.0, 100.0, -1, 100.0, 95.55, 0.0 },
            ["nope"] = new[] { 39.400001525878906, 56.19317118326823, 79.0, 69.875, 30, 51.3417119032592, 75.1125, 8.0 },
        };

        [Test]
        public void TheStatPanelHasGodotsNumbers()
        {
            foreach (KeyValuePair<string, double[]> e in GodotBars)
            {
                double[] bars = HudKit.StatBars(e.Key);
                for (int i = 0; i < bars.Length; i++)
                    Assert.That(bars[i], Is.EqualTo(e.Value[i]).Within(1e-9), e.Key + " " + HudKit.STATS[i]);
            }
            Assert.That(HudKit.MagazineText("sniper"), Is.EqualTo("5 -> 7"));
            Assert.That(HudKit.MagazineText("ar"), Is.EqualTo("30"));
            Assert.That(HudKit.MagazineText("fists"), Is.EqualTo("-1"));
            Assert.That(HudKit.MagazineText("nope"), Is.EqualTo("30"));
            Assert.That(HudKit.AttachEffect("MAGAZINE", "sniper"), Is.EqualTo("5 -> 7 ROUNDS"));
            Assert.That(HudKit.AttachEffect("MAGAZINE", "ar"), Is.EqualTo("30 -> 30 ROUNDS"));
            Assert.That(HudKit.AttachEffect("FOREGRIP", "ak"), Is.EqualTo("STEADIER LONG BURSTS"));
            Assert.That(HudKit.AttachEffect("LASER", "ar"), Is.EqualTo(""));
            var p = new HudPanels();
            Assert.That(p.Facts("ar"), Is.SameAs(GunFacts.For("ar")), "the bars say what the page GUNS says");
            Assert.That(p.Chips("sniper"), Is.EqualTo(new[] { "ZOOM WHEN AIMING", "5 -> 7 ROUNDS" }), "the sniper's chips");
            Assert.That(p.Chips("smg"), Is.EqualTo(new[] { "20 -> 28 ROUNDS" }));
            Assert.That(p.Chips("lever"), Is.Empty, "no attachments");
        }

        /// <summary>
        /// The integration (unity/integrate, the hud lane's F8): HudKit holds no copy of weapons.gd's DEFS but reads the
        /// combat lane's port (Core.Rules Weapons): every weapon's name, class, icon, rounds, sight, crosshair and kit, the
        /// pick grid, SWITCH's cycle, the stats and their bars, the icons the HUD preloads.
        /// </summary>
        [Test]
        public void TheKitIsTheCombatLanesWeapons()
        {
            Assert.That(HudKit.PICKABLE, Is.EqualTo(Weapons.PICKABLE));
            Assert.That(HudKit.CYCLE, Is.EqualTo(Weapons.CYCLE));
            Assert.That(HudKit.STATS, Is.EqualTo(Weapons.STATS));
            Assert.That(HudKit.Icons(), Is.EqualTo(Weapons.Icons()));
            foreach (string id in Weapons.DEF_ORDER)
            {
                WeaponDef w = Weapons.DEFS[id];
                Assert.That(HudKit.Has(id), Is.True, id);
                Assert.That(HudKit.Name(id), Is.EqualTo(w.Name), id);
                Assert.That(HudKit.Class(id), Is.EqualTo(w.Class), id);
                Assert.That(GV.Str(HudKit.Def(id)["icon"]), Is.EqualTo(w.Icon), id);
                Assert.That(HudKit.Mag(id), Is.EqualTo(w.Mag), id);
                Assert.That(HudKit.Reserve(id), Is.EqualTo(w.Reserve), id);
                Assert.That(HudKit.Crosshair(id), Is.EqualTo(w.Crosshair), id);
                Assert.That(HudKit.Attach(id), Is.EqualTo(w.Attach), id);
                Assert.That(HudKit.Sight(id), Is.EqualTo(Player.SightOf(w)), id + ": player.gd sight_of");
                Assert.That(HudKit.IsMelee(id), Is.EqualTo(w.Melee), id);
                Assert.That(HudKit.MoveMult(HudKit.Def(id)), Is.EqualTo(Weapons.MoveMult(w)), id);
                GDict bars = Weapons.StatBars(id);
                double[] mine = HudKit.StatBars(id);
                for (int i = 0; i < HudKit.STATS.Length; i++)
                    Assert.That(mine[i], Is.EqualTo(GV.Float(bars[HudKit.STATS[i]])), id + " " + HudKit.STATS[i]);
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
            Assert.That(Words(hud.Panels.Header), Is.EqualTo("PICK YOUR GUN FOR ROUND 1"));
            Frame();                           // (the pick fades in: nothing shows before its first frame)
            texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Does.Contain("EVERY PLAYER PICKS ").And.Contain("THEIR OWN GUN"));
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
            Assert.That(texts, Does.Contain("BOTH PLAYERS GET ").And.Contain("THIS GUN"));
            Assert.That(texts, Does.Not.Contain("EVERY PLAYER PICKS "));
        }

        // ------------------------------------------------------------------ the pick's drawing

        [Test]
        public void ThePickDrawsItsCardsStatsStripAndSelect()
        {
            hud.OpenWeaponPick(HudKit.PICKABLE, "sniper", 10f, null, new Dictionary<string, int> { ["ar"] = 2, ["smg"] = 1 },
                RoundRules.PickerRows(9, true));
            Frame();
            List<string> texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Does.Contain("GUN").And.Contain("SELECT").And.Contain("BOTH PLAYERS GET ").And.Contain("THIS GUN"));
            Assert.That(texts, Does.Contain("M4A1").And.Contain("ASSAULT RIFLE").And.Contain("FALCON SR").And.Contain("SNIPER RIFLE")
                .And.Contain("MARKSMAN RIFLE"));
            Assert.That(texts, Does.Contain("2 Rounds").And.Contain("1 Round"), "the resting guns");
            Assert.That(texts, Does.Contain("Rounds").And.Contain("THE GUN YOU PICK RESTS FOR THE 4 ROUNDS AFTER").And.Contain("9"), "the strip");
            foreach (string question in GunFacts.BARS)
                Assert.That(texts, Does.Contain(question), "the five questions of a fight");
            GunFacts f = GunFacts.For("sniper");
            for (int k = 0; k < GunFacts.BARS.Count; k++)
                Assert.That(texts, Does.Contain(f.Value(k)), GunFacts.BARS[k] + ": the sniper's own number");
            Assert.That(texts, Does.Contain("5").And.Contain("7"), "its magazine 5 -> 7");
            foreach (string gone in new[] { "DAMAGE", "RATE OF FIRE", "ACCURACY", "MOVEMENT SPEED", "ARMOR PENETRATION" })
                Assert.That(texts, Does.Not.Contain(gone), "no number without a meaning in a fight");
            Assert.That(texts, Does.Contain("SCOPE 8X").And.Contain("ZOOM WHEN AIMING").And.Contain("MAGAZINE"), "its chips");
            Assert.That(texts, Does.Contain("10"), "the countdown");
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex", null, RoundRules.PickerRows(9, false));
            Frame();
            texts = Texts(hud.Panels.DrawOn);
            Assert.That(texts, Does.Contain("REX").And.Contain(" IS PICKING").And.Contain("ONE GUN FOR BOTH"), "the other side picks: a strip");
            Assert.That(texts, Does.Not.Contain(GunFacts.BARS[0]).And.Not.Contain("SELECT"), "no window");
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
            hud.OpenWeaponPick(HudKit.PICKABLE, "sniper", 10f, null, null, RoundRules.PickerRows(9, true));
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
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex", null, RoundRules.PickerRows(9, false));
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
            p.OpenPick(HudKit.PICKABLE, "ar", 14.0, null, 3, new Dictionary<string, int> { ["ar"] = 4 }, RoundRules.PickerRows(9, true), "", 9);
            Assert.That(p.PickChoice, Is.EqualTo(RoundRules.LegalPick("ar", Weapons.PICKABLE, 3, new Dictionary<long, string> { [1L] = "ar" })),
                "the gun marked while the one asked for rests is the one the match would give");
        }

        [Test]
        public void TheFirstChipSaysHowFarAGunIsFor()
        {
            var want = new Dictionary<string, (string Word, Color Ground)>
            {
                ["sg"] = ("SHORT RANGE", UiKit.TEXT), ["lever"] = ("SHORT RANGE", UiKit.TEXT), ["m1917"] = ("SHORT RANGE", UiKit.TEXT),
                ["smg"] = ("SHORT RANGE", UiKit.TEXT), ["bizon"] = ("SHORT RANGE", UiKit.TEXT),        // (a red box with CLOSE read like a button)
                ["ak"] = ("MID RANGE", UiKit.GOLD), ["groza"] = ("MID RANGE", UiKit.GOLD), ["ar"] = ("MID RANGE", UiKit.GOLD),
                ["pistol"] = ("MID RANGE", UiKit.GOLD),
                ["kar98k"] = ("LONG RANGE", UiKit.ACCENT), ["sks"] = ("LONG RANGE", UiKit.ACCENT), ["sniper"] = ("LONG RANGE", UiKit.ACCENT),
            };
            Assert.That(want.Keys, Is.EquivalentTo(Weapons.PICKABLE));
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, null, null, RoundRules.PickerRows(9, true));
            HudPanels p = hud.Panels;
            double u = HudLayout.Unit(new GVec2(hud.Size.x, hud.Size.y));
            foreach (KeyValuePair<string, (string Word, Color Ground)> e in want)
            {
                p.Select(e.Key);
                List<CanvasCall> calls = PanelCalls();
                CanvasCall word = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == e.Value.Word);
                Assert.That(word, Is.Not.Null, e.Key + " is for " + e.Value.Word);
                AssertRgb((Color)word["modulate"], UiKit.INK, e.Key + ": ink letters");
                Assert.That((int)word["font_size"], Is.GreaterThanOrEqualTo(15), "20 px on a phone 960 high");
                Vector2 at = (Vector2)word["pos"];
                CanvasCall chip = calls.FindLast(c => c.Op == "draw_rect" && ((Rect)c["rect"]).Contains(at));
                Assert.That(chip, Is.Not.Null, "the chip under the word");
                var box = (Rect)chip["rect"];
                AssertRgb((Color)chip["color"], e.Value.Ground, e.Key + "'s chip");
                Assert.That(box.height, Is.GreaterThanOrEqualTo(30f), "40 px high there");
                Assert.That(box.x, Is.EqualTo(p.StatsRect().x).Within(0.5f), "the first of the footer");
                Assert.That(box.center.y, Is.EqualTo(p.SelectRect().center.y).Within(0.5f));
                foreach (CanvasCall c in calls)
                    if (c.Op == "draw_string" && !ReferenceEquals(c, word))
                        Assert.That(box.Contains((Vector2)c["pos"]), Is.False, e.Key + ": \"" + c["text"] + "\" stands beside it");
                Assert.That(((Vector2)word["pos"]).x + new HalfEm().StringWidth("bold", e.Value.Word, (int)word["font_size"]), Is.LessThanOrEqualTo(box.xMax));
            }
        }

        /// SELECT and the X did the same: a pick in a match is made once, and an X does not say so. Only where the page can be
        /// closed (the target dummy, whose guns can be changed at any time) has it one.
        [Test]
        public void ThePageHasAnXOnlyWhereItCanBeClosed()
        {
            var p = new HudPanels { Size = new Vector2(1560f, 720f) };
            var got = new List<string>();
            p.OpenPick(HudKit.PICKABLE, "sks", 14.0, got.Add, 1, null, RoundRules.PickerRows(9, true), "", 9);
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
        public void ThePickIsACalmGroundAndItsStatsAreEasyToRead()
        {
            hud.OpenWeaponPick(HudKit.PICKABLE, "sniper", 10f, null, null, RoundRules.PickerRows(9, true));
            List<CanvasCall> calls = PanelCalls();
            Assert.That(Plate(calls, hud.Panels.PickRect(), "the panel").a, Is.EqualTo(0.98f).Within(0.005f), "the arena does not show through");
            for (int i = 0; i < HudKit.PICKABLE.Length; i++)
                Assert.That(Plate(calls, hud.Panels.CardRect(i), "card " + i).a, Is.EqualTo(0.98f).Within(0.005f), "card " + i);
            var sizes = new List<int>();
            foreach (string stat in new List<string>(GunFacts.BARS) { "MAGAZINE" })
                sizes.Add((int)calls.Find(c => c.Op == "draw_string" && (string)c["text"] == stat && hud.Panels.StatsRect().Contains((Vector2)c["pos"]))["font_size"]);
            Assert.That(sizes, Is.All.EqualTo(18), "24 px on a phone 960 high: " + string.Join(", ", sizes));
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
