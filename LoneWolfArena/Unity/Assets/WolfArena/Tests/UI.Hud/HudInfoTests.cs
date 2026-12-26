// EditMode tests of the HUD's info widgets and hits (hud lane; hud.gd main: _on_hit_landed, _add_float_number,
// confirm_kill, _on_damaged, add_damage_dir, gun_alert_alpha, the HP bar's lag, hit_kind, hp_label, feed_verb,
// solo_feed_y, the kill feed's parts, _draw's texts; hud_minimap.gd's view; Image.adjust_bcs and the scope's lens as
// Godot 4.7.2 makes them, checked against its own output). The HUD has no canvas: it draws on a RecordingCanvas whose
// text is half an em wide per character.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudInfoTests
    {
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        HUD hud;
        GameState game;
        FakeControls player;
        FakeArena arena;
        long tick;
        System.Func<long> framesBefore;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            framesBefore = HUD.PhysicsFrames;
            tick = 100;
            HUD.PhysicsFrames = () => tick;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            player = new FakeControls();
            arena = new FakeArena();
            hud.Bind(player, arena);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HUD.PhysicsFrames = framesBefore;
            HudLayout.Inset = GVec2.ZERO;
        }

        sealed class RoundsArena : FakeArena, ILastRound
        {
            public int LastRound() => 5;
        }

        string PickHeader()
        {
            string all = "";
            foreach (TextPart p in hud.Panels.Header)
                all += p.Text;
            return all;
        }

        [Test]
        public void ThePicksHeaderNamesItsRoundsForAnyArenaThatHasALastRound()
        {
            var guns = new[] { "ar", "smg" };
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK YOUR GUN"), "_last_round: an arena without last_round");
            hud.CloseWeaponPick();

            var rounds = new RoundsArena { RoundNow = 1, PhaseNow = 0 };          // (the prep, and as the online match's: no Arena)
            hud.Bind(player, rounds);
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK FOR ROUNDS 1-2"));
            hud.CloseWeaponPick();
            rounds.RoundNow = 3;
            hud.WatchWeaponPick(guns, 10f, "Mate");
            hud.Process(0.3f);                                     // (it fades in)
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Panels.DrawOn(canvas);
            Assert.That(string.Concat(canvas.Calls.FindAll(c => c.Op == "draw_string").ConvertAll(c => (string)c["text"])), Does.Contain("MATE IS PICKING")
                .And.Contain("ROUNDS 3-4"), "the other side's strip");
            hud.CloseWeaponPick();
            rounds.RoundNow = 5;
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK FOR ROUND 5"), "a pair cut short by the last round");
            hud.CloseWeaponPick();
            rounds.PracticeNow = true;
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK YOUR GUN"), "the target dummy");
        }

        List<string> Texts()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            var texts = new List<string>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string")
                    texts.Add((string)c["text"]);
            return texts;
        }

        [Test]
        public void TheLayoutEditorsSampleNamesAGunOfTheGame()
        {
            hud.EditorMode = true;
            string gun = Texts().Single(t => t.StartsWith("  (", System.StringComparison.Ordinal)).Trim(' ', '(', ')');
            Assert.That(WolfArena.Core.Rules.Combat.Weapons.DEFS.Values.Select(w => w.Name), Has.Member(gun));
        }

        // ------------------------------------------------------------------ hits

        void Shot(IFighterView at, float amount, bool head, float after)
        {
            tick++;
            hud.Process(after);
            player.Hit(at, amount, head, at.Position + new Vector3(0f, head ? 1.6f : 1f, 0f), false);
        }

        [Test]
        public void AShotsPartsAndABurstOnOneManAreOneNumberThatGrows()
        {
            var bot = new FakeFighter { At = new Vector3(0f, 0f, 5f) };
            player.Hit(bot, 30f, false, new Vector3(0f, 1f, 5f), false);
            player.Hit(bot, 25f, false, new Vector3(0f, 1.1f, 5f), false);      // the same shell's next pellet
            Assert.AreEqual(1, hud.DamageNumbers.Count);
            Assert.AreEqual(55.0, hud.DamageNumbers[0].Amount, 1e-9);
            double small = HudHits.NumberSize(55.0, false, 720.0);
            for (int i = 0; i < 12; i++)                    // (longer than a number's life: it stays while it grows)
                Shot(bot, 10f, false, 0.1f);
            Assert.AreEqual(1, hud.DamageNumbers.Count, "a burst");
            Assert.AreEqual(175.0, hud.DamageNumbers[0].Amount, 1e-9);
            Assert.That(HudHits.NumberSize(175.0, false, 720.0), Is.GreaterThan(small).And.LessThanOrEqualTo(36), "it grows, and stays small");
            Shot(bot, 40f, true, 0.1f);                     // a headshot in it: its own number, beside
            Assert.AreEqual(2, hud.DamageNumbers.Count);
            Assert.AreEqual(40.0, hud.DamageNumbers[1].Amount, 1e-9);
            Assert.AreNotEqual(hud.DamageNumbers[0].Lane, hud.DamageNumbers[1].Lane);
            hud.Process((float)HudHits.FLOAT_LIFE);
            Assert.AreEqual(0, hud.DamageNumbers.Count, "a number lives FLOAT_LIFE after its last hit");
        }

        [Test]
        public void AManHasThreeNumbersAtMostAndTheNewestStays()
        {
            var a = new FakeFighter { At = new Vector3(0f, 0f, 5f) };
            var b = new FakeFighter { At = new Vector3(3f, 0f, 5f) };
            Shot(b, 11f, false, 0f);
            Shot(a, 21f, false, 0f);
            Shot(a, 22f, true, 0f);
            Shot(a, 23f, false, (float)HUD.FLOAT_RUN + 0.01f);     // past the burst: a number of its own
            Shot(a, 24f, true, 0f);                               // (four in 0.36 s: the first one's time is not up)
            var his = new List<double>();
            var lanes = new HashSet<int>();
            foreach (HUD.DmgNumber n in hud.DamageNumbers)
            {
                if (n.Target != a)
                    continue;
                his.Add(n.Amount);
                Assert.That(lanes.Add(n.Lane), "two numbers of one man in lane " + n.Lane);
            }
            CollectionAssert.AreEqual(new[] { 22.0, 23.0, 24.0 }, his);
            Assert.AreEqual(4, hud.DamageNumbers.Count, "the other man keeps his");
        }

        [Test]
        public void ANumberGoesWithTheManAndRisesOnce()
        {
            var bot = new FakeFighter { At = new Vector3(0f, 0f, 5f) };
            Shot(bot, 30f, false, 0f);
            Assert.AreEqual(new Vector3(0f, 1f, 5f), hud.DamageNumbers[0].Pos, "where the shot hit");
            float before = 0f;
            for (int i = 1; i <= 8; i++)
            {
                bot.At += new Vector3(0.4f, 0f, 0f);
                hud.Process(0.1f);
                Assert.AreEqual(bot.At + new Vector3(0f, 1f, 0f), hud.DamageNumbers[0].Pos, "beside him");
                float up = -HUD.DmgOffset(hud.DamageNumbers[0], 720.0).y;
                Assert.That(up, Is.GreaterThan(before), "it rises");
                before = up;
                tick++;
                player.Hit(bot, 10f, false, bot.At + new Vector3(0f, 0.3f, 0f), false);     // (the leg: the number does not jump there)
                Assert.That(-HUD.DmgOffset(hud.DamageNumbers[0], 720.0).y, Is.EqualTo(up).Within(0.001), "a new hit does not set it back");
            }
            bot.AliveNow = false;
            bot.At = Vector3.zero;
            Vector3 last = hud.DamageNumbers[0].Pos;
            hud.Process(0.1f);
            Assert.AreEqual(last, hud.DamageNumbers[0].Pos, "over the man who fell");
        }

        /// A frag's way reads on a pale floor: marigold dots, each on ink, and a vermilion ring on ink where it lands. On level
        /// ground a thin pale ring shows how far its blast reaches, the part behind the eye left out; against a wall there is none.
        [Test]
        public void AFragsWayReadsOnAPaleFloorAndShowsHowFarItReaches()
        {
            var me = new FightPlayer { ReadyItemNow = "grenade" };
            me.CameraNow = player.CameraNow = HudTeamTests.MakeCamera(new Vector3(0f, 1.6f, 0f), out RenderTexture film);
            void LandsAt(float far)
            {
                me.Arc = new Vector3[20];
                for (int i = 0; i < 20; i++)
                    me.Arc[i] = new Vector3(0f, 1.4f * (1f - i / 19f), 1f + (far - 1f) * i / 19f);
            }
            LandsAt(12f);
            hud.Bind(me, arena);
            List<CanvasCall> drawn = Drawn();
            List<CanvasCall> dots = drawn.FindAll(c => c.Op == "draw_circle" && Same(A1((Color)c["color"]), UiKit.GOLD));
            Assert.That(dots.Count, Is.EqualTo(9));
            foreach (CanvasCall dot in dots)
            {
                Assert.That((float)dot["radius"], Is.EqualTo(4.5f).Within(0.01f), "6 of 960");
                Assert.That(((Color)dot["color"]).a, Is.GreaterThanOrEqualTo(0.8f));
                Assert.That(drawn.Exists(c => c.Op == "draw_circle" && (float)c["radius"] > 5.9f && Same(A1((Color)c["color"]), A1(UiKit.INK))
                    && Vector2.Distance((Vector2)c["position"], (Vector2)dot["position"]) < 0.01f), Is.True, "on ink");
            }
            List<CanvasCall> Rings(int points) => Drawn().FindAll(c => c.Op == "draw_polyline" && ((Vector2[])c["points"]).Length == points
                && (Same(A1((Color)c["color"]), UiKit.DANGER) || Same(A1((Color)c["color"]), A1(UiKit.INK))));
            List<CanvasCall> land = Rings(33), blast = Rings(49);
            Assert.That(land.Count, Is.EqualTo(2));
            Assert.That(Same(A1((Color)land[0]["color"]), A1(UiKit.INK)) && Same((Color)land[1]["color"], UiKit.DANGER), Is.True, "vermilion on ink");
            Assert.That((float)land[0]["width"], Is.GreaterThan((float)land[1]["width"] + 2f));
            Assert.That(blast.Count, Is.EqualTo(1));
            Assert.That(Same(A1((Color)blast[0]["color"]), UiKit.DANGER) && ((Color)blast[0]["color"]).a < 0.4f, Is.True, "thin and pale");
            var ring = (Vector2[])blast[0]["points"];
            Vector2 near = Seen(new Vector3(0f, 0.04f, 12f - (float)WolfArena.Core.Rules.Combat.GrenadeRules.RADIUS));
            Assert.That(System.Array.Exists(ring, p => Vector2.Distance(p, near) < 3f), Is.True, "as far as the blast reaches");

            LandsAt(3f);                                                     // (he stands inside: part of the ring is behind him)
            Assert.That(Rings(49), Is.Empty);
            Assert.That(Drawn().FindAll(c => c.Op == "draw_line" && Same(A1((Color)c["color"]), UiKit.DANGER)).Count, Is.InRange(10, 47));
            LandsAt(12f);
            me.LandsOn = Vector3.back;
            Assert.That(Rings(49), Is.Empty, "against a wall");
            Assert.That(Rings(33).Count, Is.EqualTo(2));
            HudTeamTests.Drop(me.CameraNow, film);
        }

        /// The X that takes an item back: cream strokes on a button's dark disc with a thin vermilion ring, and the item's picture on
        /// the button beside it, which is where RUN was.
        [Test]
        public void TheXBesideTheLeftThrowButtonIsCreamOnADarkDiscWithAVermilionRing()
        {
            player.ReadyItemNow = "grenade";
            List<CanvasCall> drawn = Drawn();
            GVec2 at = HudLayout.Center((GDict)hud.Layout["sprint"], new GVec2(1280f, 720f));
            Vector2 run = new Vector2(at.x, at.y), x = run + new Vector2(105f, 0f);
            List<CanvasCall> strokes = drawn.FindAll(c => c.Op == "draw_line"
                && Vector2.Distance(((Vector2)c["from"] + (Vector2)c["to"]) * 0.5f, x) < 0.5f);
            Assert.That(strokes.Count, Is.EqualTo(2));
            foreach (CanvasCall c in strokes)
            {
                Assert.That(Same(A1((Color)c["color"]), A1(UiKit.TEXT)), Is.True);
                Assert.That((float)c["width"], Is.EqualTo(6f).Within(0.01f), "8 of 960");
            }
            Assert.That(drawn.Exists(c => c.Op == "draw_arc" && Vector2.Distance((Vector2)c["center"], x) < 0.5f
                && Same(A1((Color)c["color"]), UiKit.DANGER)), Is.True, "the ring");
            Assert.That(drawn.Exists(c => Shows(c, "item_grenade") && Vector2.Distance(((Rect)c["rect"]).center, run) < 1f), Is.True, "what it throws");
            Assert.That(drawn.Exists(c => Shows(c, "stance_sprint")), Is.False, "RUN is away");
            player.ReadyItemNow = "";
            drawn = Drawn();
            Assert.That(drawn.Exists(c => Shows(c, "stance_sprint")), Is.True);
            Assert.That(drawn.Exists(c => c.Op == "draw_line" && Vector2.Distance(((Vector2)c["from"] + (Vector2)c["to"]) * 0.5f, x) < 0.5f), Is.False);
        }

        /// A headshot's sign goes with its number, directly at its left, and fades with it: nothing of it stands at the crosshair,
        /// where the eye aims the next shot. A body hit's number has none.
        [Test]
        public void AHeadshotsSignIsAtItsNumber()
        {
            List<CanvasCall> Signs() => Drawn().FindAll(c => Shows(c, "v_headshot"));
            player.CameraNow = HudTeamTests.MakeCamera(new Vector3(0f, 1.6f, 0f), out RenderTexture film);
            var man = new FakeFighter { At = new Vector3(0f, 0f, 9f) };
            Shot(man, 30f, false, 0.1f);
            Assert.That(Signs(), Is.Empty, "a body hit's number");
            var other = new FakeFighter { At = new Vector3(2f, 0f, 9f) };
            tick++;
            player.Hit(other, 80f, true, other.At + new Vector3(0f, 1.6f, 0f), false);
            float top = float.MaxValue, alpha = 2f;
            foreach (float later in new[] { 0.12f, 0.2f, 0.3f })
            {
                hud.Process(later);
                List<CanvasCall> signs = Signs(), all = Drawn();
                Assert.That(signs.Count, Is.EqualTo(2), "the sign and its dark edge");
                CanvasCall number = all.FindLast(c => c.Op == "draw_string" && (string)c["text"] == "80");
                Vector2 at = ((Rect)signs[1]["rect"]).center;
                HUD.DmgNumber n = null;
                foreach (HUD.DmgNumber one in hud.DamageNumbers)
                    n = one.Head ? one : n;
                Vector2 middle = Seen(n.Pos) + HUD.DmgOffset(n, 720.0);
                Assert.That(at.x, Is.InRange(middle.x - 45f, middle.x - 15f), "directly at its left");
                Assert.That(at.y, Is.EqualTo(middle.y).Within(1f), "level with it");
                Assert.That(at.y, Is.LessThan(top), "rises with it");
                Assert.That(((Rect)signs[1]["rect"]).height, Is.InRange(13f, 17f), "20 of 960");
                Color sign = (Color)signs[1]["modulate"];
                Assert.That(Same(A1(sign), HudCross.HOT), "vermilion");
                Assert.That(sign.a, Is.EqualTo(((Color)number["modulate"]).a).Within(0.001f), "as strong as the number");
                Assert.That(sign.a, Is.LessThanOrEqualTo(alpha));
                top = at.y;
                alpha = sign.a;
            }
            Vector2 cross = hud.Size * 0.5f;
            Assert.That(Drawn().Exists(c => c.Op == "draw_circle" && Vector2.Distance((Vector2)c["position"], cross + new Vector2(54f, -43f)) < 30f), Is.False,
                "no disc beside the crosshair");
            HudTeamTests.Drop(player.CameraNow, film);
        }

        Vector2 Seen(Vector3 at)
        {
            Vector3 s = player.Camera.WorldToViewportPoint(at);
            return new Vector2(s.x * hud.Size.x, (1f - s.y) * hud.Size.y);
        }

        [Test]
        public void TheDamageNumbersSettingIsTheOnlyHitSetting()
        {
            game.Settings["damage_numbers"] = false;
            game.Settings["hit_marker"] = false;           // (the removed HIT FEEDBACK page's: no longer read)
            player.Hit(new FakeFighter(), 30f, true, Vector3.zero, false);
            Assert.AreEqual(0, hud.DamageNumbers.Count);
            Assert.AreEqual("head", hud.HitKind());
        }

        /// What a shot did is told by its mark (ours: Tools/ported_from/cross.txt): a hit's cream, a headshot's and a kill's
        /// vermilion, a headshot's a little longer than a hit's and the kill's the longest; a body hit's number is marigold, a
        /// headshot's vermilion (look.txt).
        [Test]
        public void AHeadshotIsToldFromABodyHitAndFromAKill()
        {
            Color body = HudHits.MarkerColor("body"), head = HudHits.MarkerColor("head"), kill = HudHits.MarkerColor("kill");
            Assert.That(HudTeamTests.Apart(body, head), Is.GreaterThan(0.2), "marks: body, head");
            Assert.That(kill, Is.EqualTo(head), "marks: head and kill are one colour");
            Assert.That(HudHits.Life("body"), Is.EqualTo(0.28).Within(1e-9), "a hit's");
            Assert.That(HudHits.Life("head"), Is.EqualTo(0.34).Within(1e-9), "a headshot's");
            Assert.That(HudHits.Life("kill"), Is.EqualTo(0.5).Within(1e-9), "a kill's");
            Assert.That(HudTeamTests.Apart(HudHits.NumberColor(false), HudHits.NumberColor(true)), Is.GreaterThan(0.3), "the numbers");
            Assert.That(HudTeamTests.Apart(HudHits.NumberColor(false), HudCross.REST), Is.GreaterThan(0.15), "a number and the crosshair under it");
        }

        /// The number of a hit in the middle of the screen is born over the crosshair and a little to its right: from its first
        /// picture on nothing of it, its ink included, is nearer to the middle than 34 of 960, and once the marks of that hit have
        /// their size they stand under it. It rises 43 of 960 in 1.1 s.
        [Test]
        public void ANumberIsBornClearOfTheCrosshairAndOfItsHitsMarks([Values(1f, 31f, 100f, 200f)] float amount, [Values(false, true)] bool head)
        {
            player.CameraNow = HudTeamTests.MakeCamera(new Vector3(0f, 1.6f, 0f), out RenderTexture film);
            hud.Process(1f);                                                // (the crosshair as wide as the gun opens it)
            Vector2 middle = hud.Size * 0.5f;
            tick++;
            var man = new FakeFighter { At = new Vector3(0f, 0f, 9f) };
            player.Hit(man, amount, head, new Vector3(0f, 1.6f, 9f), false);
            Assert.That(Vector2.Distance(Seen(hud.DamageNumbers[0].Pos), middle), Is.LessThan(0.5f));
            Rect Box()
            {
                List<CanvasCall> calls = Drawn();
                string text = HudHits.NumberText(amount);
                int i = calls.Count - 1;
                while (calls[i].Op != "draw_string_outline" || (string)calls[i]["text"] != text || calls[i - 1].Op != "draw_set_transform_matrix")
                    i--;                                                    // (another "1" on the glass stands upright)
                var how = (Transform2D)calls[i - 1]["xform"];
                int fs = (int)calls[i]["font_size"], edge = (int)calls[i]["size"];
                // (a digit is 0.72 of its size high and at most 0.6 wide; they lean by 0.22)
                Vector2 half = new Vector2(0.3f * text.Length * fs + 0.22f * 0.36f * fs + edge, 0.36f * fs + edge) * how.X.x;
                return new Rect(how.Origin - half, half * 2f);
            }

            Rect born = Box();
            var near = new Vector2(Mathf.Clamp(middle.x, born.xMin, born.xMax), Mathf.Clamp(middle.y, born.yMin, born.yMax));
            Assert.That(Vector2.Distance(near, middle), Is.GreaterThan(34f * 0.75f), "in its first picture");
            Assert.That(born.yMax, Is.LessThan(middle.y), "over it");
            Assert.That(born.center.x, Is.GreaterThan(middle.x + 15f), "and to its right");
            hud.Process((float)HudHits.POP_T);
            Rect rest = Box();
            Color mark = HudHits.MarkerColor(head ? "head" : "body");
            float top = middle.y;
            foreach (CanvasCall c in Drawn())
                if (Wedge(c, mark))
                    foreach (Vector2 p in (Vector2[])c["points"])
                        top = Mathf.Min(top, p.y);
            Assert.That(top, Is.LessThan(middle.y - 20f), "the marks of the hit are there");
            Assert.That(rest.yMax, Is.LessThan(top), "they stand under it");
            float from = rest.center.y;
            hud.Process((float)HudHits.FLOAT_LIFE - 0.12f);
            Assert.That(from - Box().center.y, Is.InRange(20f, 43f * 0.75f + 1f), "it rises");
            HudTeamTests.Drop(player.CameraNow, film);
        }

        [Test]
        public void TheMarkerShowsTheNewestOfAKillAHeadshotOrAHit()
        {
            Assert.AreEqual("", hud.HitKind());
            player.Hit(new FakeFighter(), 30f, false, Vector3.zero, false);
            Assert.AreEqual("body", hud.HitKind());
            player.Hit(new FakeFighter(), 30f, true, Vector3.zero, false);
            Assert.AreEqual("head", hud.HitKind());
            hud.Process((float)HudHits.BODY_T + 0.01f);
            Assert.AreEqual("head", hud.HitKind(), "a headshot's mark stays a little longer");
            hud.Process((float)(HudHits.HEAD_T - HudHits.BODY_T));
            Assert.AreEqual("", hud.HitKind());
            tick++;
            player.Hit(new FakeFighter(), 30f, true, Vector3.zero, false);
            tick++;
            player.Hit(new FakeFighter(), 30f, false, Vector3.zero, false);
            Assert.AreEqual("body", hud.HitKind(), "a new shot's body hit is a body hit again");
            player.Hit(new FakeFighter { At = new Vector3(1f, 0f, 2f) }, 30f, false, Vector3.zero, true);
            Assert.AreEqual("kill", hud.HitKind());
            Assert.AreEqual(new Vector3(1f, HudFighters.CHEST_Y, 2f), hud.KillXPos, "the red X at the target's chest");
            Assert.AreEqual(HUD.KILL_X_TIME, hud.KillXTime, 1e-9);
        }

        /// A man falls and the next one is hit at once: the marks at the crosshair are that hit's, and the kill's do not come back
        /// after it. The red X stays on the fallen man.
        [Test]
        public void AHitOnTheNextManIsToldRightAfterAKill()
        {
            var fell = new FakeFighter { At = new Vector3(1f, 0f, 9f) };
            var next = new FakeFighter { At = new Vector3(3f, 0f, 9f) };
            player.Hit(fell, 80f, true, fell.At, true);
            player.Hit(next, 40f, false, next.At, false);
            Assert.AreEqual("kill", hud.HitKind(), "one shot or one frag did both");
            hud.Process(0.1f);
            tick++;
            player.Hit(next, 30f, false, next.At, false);
            Assert.AreEqual("body", hud.HitKind());
            Assert.AreEqual(HudFighters.Chest(fell), hud.KillXPos);
            Assert.That(hud.KillXTime, Is.GreaterThan(0.0));
            hud.Process((float)HudHits.BODY_T + 0.01f);
            Assert.AreEqual("", hud.HitKind());
        }

        [Test]
        public void ADamageDirectionFromTheSameShooterIsRefreshedNotStacked()
        {
            var a = new FakeFighter();
            player.Hurt(50f, new Vector3(5f, 0f, 0f), false, a);
            player.Hurt(50f, new Vector3(6f, 0f, 0f), false, a);
            Assert.AreEqual(1, hud.DamageDirs.Count);
            Assert.AreEqual(75.0, hud.DamageDirs[0].Dmg, 1e-9);
            Assert.AreEqual(new Vector3(6f, 0f, 0f), hud.DamageDirs[0].Pos);
            for (int i = 0; i < 5; i++)
                hud.AddDamageDir(Vector3.zero, 10f, new FakeFighter());
            Assert.AreEqual(4, hud.DamageDirs.Count, "four marks at most");
            hud.Process((float)HUD.DIR_LIFE + 0.01f);
            Assert.AreEqual(0, hud.DamageDirs.Count);
            player.Hurt(5f, Vector3.zero, false, null);         // the zone: an edge glow, no direction
            Assert.AreEqual(0, hud.DamageDirs.Count);
        }

        [Test]
        public void AGunshotAlertFadesWithTheDistance()
        {
            Assert.AreEqual(1.0, HUD.GunAlertAlpha(0.0), 1e-9);
            Assert.AreEqual(0.5, HUD.GunAlertAlpha(30.0), 1e-9);
            Assert.AreEqual(0.0, HUD.GunAlertAlpha(60.0), 1e-9);
            Assert.AreEqual(0.0, HUD.GunAlertAlpha(90.0), 1e-9);
        }

        /// <summary>A phone that counts its buzzes.</summary>
        sealed class Phone : IPlatform
        {
            public int Buzzes;
            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => tag == "mobile";
            public void Vibrate(int ms) => Buzzes++;
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(System.Action<bool> done) => done?.Invoke(false);
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "";
            public string ArchitectureName => "";
            public bool PerAppIds() => false;
        }

        /// <summary>SETTINGS > VIBRATION > Enemy gun shots: off for a new install; on, a shot within 60 m buzzes, a burst not at every shot.</summary>
        [Test]
        public void AnEnemysShotBuzzesWithItsRowOn()
        {
            var phone = new Phone();
            Services.Register<IPlatform>(phone);
            try
            {
                var near = new FakeFighter { At = new Vector3(10f, 0f, 0f) };
                hud.ShotHeard(near);
                Assert.AreEqual(0, phone.Buzzes, "off for a new install");
                game.Settings["vibrate_enemy_shots"] = true;
                hud.ShotHeard(new FakeFighter { At = new Vector3(0f, 0f, 61f) });
                Assert.AreEqual(0, phone.Buzzes, "too far away");
                hud.ShotHeard(near);
                hud.ShotHeard(near);
                Assert.AreEqual(1, phone.Buzzes, "a burst is no hum");
                hud.Process((float)HUD.SHOT_BUZZ_S + 0.01f);
                hud.ShotHeard(near);
                Assert.AreEqual(2, phone.Buzzes);
            }
            finally
            {
                Services.Reset();
            }
        }

        /// <summary>The water takes HP many times a second: with VIBRATION's row for damage on it is felt as often as it is heard.</summary>
        [Test]
        public void TheWaterIsFeltAsOftenAsItIsHeard()
        {
            var phone = new Phone();
            Services.Register<IPlatform>(phone);
            try
            {
                hud.OnDamaged(1f, Vector3.zero, false, null);
                Assert.AreEqual(0, phone.Buzzes, "off for a new install");
                game.Settings["vibrate_damage"] = true;
                hud.Process(1f);
                for (int k = 0; k < 10; k++)
                {
                    hud.OnDamaged(1f, Vector3.zero, false, null);
                    hud.Process(0.1f);
                }
                Assert.AreEqual(2, phone.Buzzes, "ten times in a second: felt at once, and again after 0.8 s");
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void AGunshotAlertNeedsTheSettingAndAnotherShooterInRange()
        {
            // hud_feedback_unit.gd _test_gun_alert's second half.
            var foe = new FakeFighter { At = new Vector3(10f, 0f, 0f) };
            game.Settings["gunshot_alerts"] = false;
            hud.GunAlert(foe);
            Assert.AreEqual(0, hud.GunAlertCount, "GUNSHOT ALERTS off: no alert");
            game.Settings["gunshot_alerts"] = true;
            hud.GunAlert(foe);
            hud.GunAlert(foe);
            Assert.AreEqual(1, hud.GunAlertCount, "the same shooter's alert is refreshed, not doubled");
            hud.GunAlert(new FakeFighter { At = new Vector3(0f, 0f, 61f) });
            Assert.AreEqual(1, hud.GunAlertCount, "none beyond GUN_ALERT_M");
        }

        [Test]
        public void TheHpBarsLagHoldsThenFallsToTheHp()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Process(0.016f);
            player.HpNow = 100f;
            hud.Process(0.25f);
            Assert.AreEqual(200.0, HpLagDrawn(canvas), 1e-3, "it stands a moment");
            hud.Process(0.05f);
            double lag = HpLagDrawn(canvas);
            Assert.That(lag, Is.InRange(110.0, 160.0), "then it goes, a long part fast");
            hud.Process(0.05f);
            Assert.That(HpLagDrawn(canvas), Is.LessThan(lag - 5.0));
            hud.Process(1f);
            Assert.AreEqual(100.0, HpLagDrawn(canvas), 1e-3, "never under the HP");
        }

        /// Under steady fire the line says what is left: a hit each 0.3 s down to 9 of 200, and no more than a tenth of the line stands
        /// over it for longer than half a second. What is gone has not the colour of what is left, in white or in light red.
        [Test]
        public void TheHealthLineKeepsUpWithHitAfterHit()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Process(0.016f);
            double over = 0.0;
            for (int i = 0; i < 90; i++)
            {
                if (i % 9 == 0)
                    player.HpNow = Mathf.Max(player.HpNow - 35f, 9f);
                hud.Process(1f / 30f);
                over = HpLagDrawn(canvas) - player.HpNow > 20.0 ? over + 1.0 / 30.0 : 0.0;
                Assert.That(over, Is.LessThan(0.5), "after " + i + " pictures");
            }
            Assert.That(player.HpNow, Is.EqualTo(9f));
            Assert.AreEqual(9.0, HpLagDrawn(canvas), 1e-3);
            float Light(Color c) => 0.2126f * Mathf.GammaToLinearSpace(c.r) + 0.7152f * Mathf.GammaToLinearSpace(c.g) + 0.0722f * Mathf.GammaToLinearSpace(c.b) + 0.05f;
            Assert.That(Light(HUD.HP_LOW) / Light(HUD.HP_LOST), Is.GreaterThan(2.3f), "light red over dark red");
            Assert.That(Light(HudDraw.HP_WHITE) / Light(HUD.HP_LOST), Is.GreaterThan(4f));
        }

        // The end of what was just lost, in HP: the last dark red block's right end on the health line.
        double HpLagDrawn(RecordingCanvas canvas)
        {
            List<Rect> track = HealthLine(canvas, HUD.HP_TRACK), lost = HealthLine(canvas, HUD.HP_LOST);
            Assert.That(track, Is.Not.Empty, "the health line's dark places");
            if (lost.Count == 0)
                return player.HpNow;
            float left = track[0].x, right = track[track.Count - 1].xMax;
            return (lost[lost.Count - 1].xMax - left) / (right - left) * 200.0;
        }

        // The health line's rects of one colour, from the left.
        List<Rect> HealthLine(RecordingCanvas canvas, Color color)
        {
            canvas.Clear();
            hud.DrawOn(canvas);
            var rects = new List<Rect>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_rect" && (Color)c["color"] == color && Mathf.Abs(((Rect)c["rect"]).center.y - 720f * 0.948f) < 0.01f)
                    rects.Add((Rect)c["rect"]);
            return rects;
        }

        [Test]
        public void TheHealthLineIsBlocksOfTwenty()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Process(0.016f);
            List<Rect> places = HealthLine(canvas, HUD.HP_TRACK);
            Assert.That(places.Count, Is.EqualTo(10), "200 HP: ten blocks");
            for (int i = 1; i < 10; i++)
            {
                Assert.That(places[i].x - places[i - 1].xMax, Is.InRange(1.5f, 4f), "a gap between two");
                Assert.That(places[i].x - places[i - 1].x, Is.EqualTo(places[1].x - places[0].x).Within(0.01f), "all the same");
            }
            Assert.That(HealthLine(canvas, HudDraw.HP_WHITE).Count, Is.EqualTo(10), "all full");
            Assert.That(HealthLine(canvas, HUD.HP_LOST), Is.Empty, "nothing was lost");

            // a hit of 57: seven blocks and a part of the eighth are left, what is gone stands in dark red for a moment
            player.HpNow = 143f;
            hud.Process(0.1f);
            List<Rect> left = HealthLine(canvas, HudDraw.HP_WHITE), lost = HealthLine(canvas, HUD.HP_LOST);
            Assert.That(left.Count, Is.EqualTo(8));
            for (int i = 0; i < 7; i++)
                Assert.That(left[i].width, Is.EqualTo(places[i].width).Within(0.01f), "block " + (i + 1) + " is full");
            Assert.That(left[7].width, Is.LessThan(places[7].width * 0.3f), "3 of the eighth's 20");
            Assert.That(lost.Count, Is.EqualTo(3), "the rest of it and the two after it");
            Assert.That(lost[0].x, Is.EqualTo(left[7].xMax).Within(0.01f));
            Assert.That(lost[2].xMax, Is.EqualTo(places[9].xMax).Within(0.01f));
            hud.Process(5f);
            Assert.That(HealthLine(canvas, HUD.HP_LOST), Is.Empty, "and is gone");

            // little left: the line itself is light red
            player.HpNow = 60f;
            hud.Process(5f);
            Assert.That(HealthLine(canvas, HUD.HP_LOW).Count, Is.EqualTo(3));
            Assert.That(HealthLine(canvas, HudDraw.HP_WHITE), Is.Empty);

            // a room with 50 HP: two blocks and a half one over the same width
            canvas.Clear();
            HUD.HpBlocks(canvas, new Rect(10f, 0f, 250f, 9f), 2.5, 50.0, 0.0, 50.0, Color.white);
            Assert.That(canvas.Calls.ConvertAll(c => (Rect)c["rect"]), Is.EqualTo(new[]
                { new Rect(10f, 0f, 97.5f, 9f), new Rect(110f, 0f, 97.5f, 9f), new Rect(210f, 0f, 50f, 9f) }));
        }

        // ------------------------------------------------------------------ the flood's plate under the score

        /// The plate comes down to its place, stands, and fades when its words are over; water to come has the flood's own sign, the red
        /// triangle is for who stands in it.
        [Test]
        public void TheFloodsPlateComesDownStandsAndFades()
        {
            CanvasCall Said(List<CanvasCall> calls, string text) => calls.Find(c => c.Op == "draw_string" && (string)c["text"] == text);
            bool Triangle(List<CanvasCall> calls) => calls.Exists(c => c.Op == "draw_string" && (string)c["text"] == "!");
            hud.Process(0.5f);
            arena.ZoneWarningNow = "WATER RISING";
            hud.Process(0.02f);
            CanvasCall first = Said(Drawn(), "WATER RISING");
            hud.Process(0.2f);
            List<CanvasCall> all = Drawn();
            CanvasCall there = Said(all, "WATER RISING");
            float down = ((Vector2)there["pos"]).y - ((Vector2)first["pos"]).y;
            Assert.That(down, Is.InRange(7f, 720f * 12f / 960f + 0.01f), "from 12 of 960 above its place");
            Assert.That(((Color)there["modulate"]), Is.EqualTo(UiKit.TEXT), "cream");
            CanvasCall sign = all.Find(c => Shows(c, "v_zone") && Same((Color)c["modulate"], UiKit.ACCENT_LINE));
            Assert.That(sign, Is.Not.Null, "the flood's own sign");
            Assert.That(((Rect)sign["rect"]).xMax, Is.LessThan(((Vector2)there["pos"]).x), "before the words");
            Assert.That(Triangle(all), Is.False);
            Assert.That(hud.PlatesFoot, Is.EqualTo(720.0 * (0.105 + 0.05)).Within(0.1));
            hud.Process(1f);
            Assert.That(((Vector2)Said(Drawn(), "WATER RISING")["pos"]).y, Is.EqualTo(((Vector2)there["pos"]).y), "it stands still");
            arena.ZoneWarningNow = "";
            hud.Process(0.1f);
            Assert.That(((Color)Said(Drawn(), "WATER RISING")["modulate"]).a, Is.InRange(0.3f, 0.7f), "it fades");
            hud.Process(0.11f);
            Assert.That(Said(Drawn(), "WATER RISING"), Is.Null);
            Assert.That(hud.PlatesFoot, Is.EqualTo(0.0));
            arena.ZoneRadiusNow = 30f;
            arena.InZoneNow = false;
            hud.Process(0.3f);
            all = Drawn();
            Assert.That(Said(all, "GET OUT OF THE WATER!"), Is.Not.Null);
            Assert.That(Triangle(all), Is.True);
        }

        /// The big map's words on the same plate: a place's name alone, a call of the flood in two lines, marigold for his own place; the
        /// kill's badge and the last man's plate stand under it.
        [Test]
        public void ThePlacesAndTheFloodsCallsStandOnThePlateToo()
        {
            CanvasCall Said(List<CanvasCall> calls, string text) => calls.Find(c => c.Op == "draw_string" && (string)c["text"] == text);
            arena.ZoneRadiusNow = 300f;
            hud.ShowPlace("Ferry Ghat", 2.2f);
            hud.Process(0.3f);
            List<CanvasCall> all = Drawn();
            Assert.That((int)Said(all, "FERRY GHAT")["font_size"], Is.EqualTo((int)(30.0 / 960.0 * 720.0)));
            Assert.That((Color)Said(all, "FERRY GHAT")["modulate"], Is.EqualTo(UiKit.TEXT));
            double one = hud.PlatesFoot;
            hud.ShowFlood("FERRY GHAT", "FLOODS IN 45 S", false, 3.4f);
            hud.Process(0.3f);
            all = Drawn();
            Assert.That(Same((Color)Said(all, "FLOODS IN 45 S")["modulate"], UiKit.ACCENT_LINE), Is.True);
            Assert.That((int)Said(all, "FLOODS IN 45 S")["font_size"], Is.EqualTo((int)(26.0 / 960.0 * 720.0)));
            Assert.That(hud.PlatesFoot, Is.GreaterThan(one + 15.0), "two lines");
            hud.ShowFlood("FERRY GHAT", "FLOODS IN 45 S: LEAVE NOW", true, 3.4f);
            hud.KillBanner("Rex", true);
            hud.Process(0.4f);
            all = Drawn();
            Assert.That(Same((Color)Said(all, "FLOODS IN 45 S: LEAVE NOW")["modulate"], UiKit.GOLD), Is.True);
            CanvasCall badge = all.Find(c => Shows(c, "badge_elim"));
            Assert.That(((Rect)badge["rect"]).yMin, Is.GreaterThanOrEqualTo((float)hud.PlatesFoot - 1f), "the badge under it");
            hud.Process(3.1f);
            Assert.That(Said(Drawn(), "FERRY GHAT"), Is.Null, "its seconds are over");
            arena.PhaseNow = 0;
            hud.ShowPlace("FERRY GHAT", 2.2f);
            Assert.That(hud.Place.T, Is.EqualTo(0.0), "the prep says nothing over itself");
        }

        // ------------------------------------------------------------------ the bottom row reads on a pale floor

        static bool Shows(CanvasCall c, string icon) => c.Op == "draw_texture_rect" && c["texture"] is Texture t && t != null && t.name == icon;

        /// The dark plates under the health line's row.
        List<Rect> HpPlates(List<CanvasCall> calls)
        {
            var plates = new List<Rect>();
            foreach (CanvasCall c in calls)
                if (c.Op == "draw_rect" && Same(A1((Color)c["color"]), HUD.PLATE_INK) && ((Rect)c["rect"]).yMax > hud.Size.y * 0.95f)
                    plates.Add((Rect)c["rect"]);
            return plates;
        }

        [TestCase(1280f, false)]
        [TestCase(1600f, false)]
        [TestCase(1760f, false)]
        [TestCase(1600f, true)]
        public void TheHelmetTheVestAndTheHealthLineStandOnDarkPlates(float width, bool stacked)
        {
            hud.Size = new Vector2(width, 720f);
            if (stacked)                                    // (the medkit and the frag close to the middle leave little room)
            {
                ((GDict)hud.Layout["medkit"])["x"] = 0.39;
                ((GDict)hud.Layout["grenade"])["x"] = 0.59;
            }
            List<CanvasCall> calls = Drawn();
            List<Rect> plates = HpPlates(calls);
            Assert.That(plates.Count, Is.EqualTo(stacked ? 2 : 1), "one plate, or the signs' own beside it");
            CanvasCall helmet = calls.Find(c => Shows(c, "v_helmet")), vest = calls.Find(c => Shows(c, "v_vest"));
            Rect ground = plates[plates.Count - 1];
            foreach (CanvasCall sign in new[] { helmet, vest })
            {
                var r = (Rect)sign["rect"];
                Assert.That(ground.Contains(r.min) && ground.Contains(r.max), sign + " on " + ground);
                Assert.That(r.center.y, Is.EqualTo(720f * 0.948f).Within(0.01f), "level with the health line");
                Assert.That(Mathf.Max(r.width, r.height), Is.InRange(22f, 25f), "31 of 960");
                Assert.That((Color)sign["modulate"], Is.EqualTo(UiKit.TEXT), "cream");
                Assert.That(calls.Exists(c => c.Op == "draw_circle" && r.Contains((Vector2)c["position"])), Is.False, "no disc of its own");
                Assert.That(calls.FindAll(c => c.Op == "draw_line" && Same((Color)c["color"], HUD.ARMOR_LEVEL) &&
                    Vector2.Distance((Vector2)c["from"], r.center) < 20f).Count, Is.EqualTo(2), "its level, two strokes");
            }
            CanvasCall label = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "HP 200/200");
            Assert.That(plates[0].Contains((Vector2)label["pos"]), "the number on the first plate");
            Color floor = new Color(155f / 255f, 146f / 255f, 131f / 255f);
            Color plate = Color.Lerp(floor.linear, HUD.PLATE_INK.linear, 0.87f);
            double Lum(Color c) => 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
            Assert.That((Lum(HUD.ARMOR_LEVEL.linear) + 0.05) / (Lum(plate) + 0.05), Is.GreaterThanOrEqualTo(3.0), "a stroke on the plate");
            Assert.That((Lum(UiKit.TEXT.linear) + 0.05) / (Lum(plate) + 0.05), Is.GreaterThanOrEqualTo(4.5), "a sign on it");
        }

        /// The arc round the medkit's disc.
        CanvasCall KitArc()
        {
            GDict w = (GDict)hud.Layout["medkit"];
            GVec2 c = HudLayout.Center(w, new GVec2(hud.Size.x, hud.Size.y));
            return Drawn().Find(k => k.Op == "draw_arc" && Vector2.Distance((Vector2)k["center"], new Vector2(c.x, c.y)) < 0.01f
                && (float)k["end_angle"] - (float)k["start_angle"] < 4.5f);
        }

        /// From half the health down a medkit that would help has a green arc, four pixels of 960 wide; it stands still.
        [Test]
        public void TheMedkitInvitesFromHalfTheHealthDown()
        {
            player.MedkitsNow = 2;
            player.HpNow = 101f;
            Assert.That(Same(A1((Color)KitArc()["color"]), Color.white), "more than half: white as ever");
            player.HpNow = 100f;
            CanvasCall arc = KitArc();
            Assert.That(Same(A1((Color)arc["color"]), HudDraw.HEAL_GREEN), "half: green");
            Assert.That((float)arc["width"], Is.EqualTo(3f).Within(0.01f), "4 of 960");
            float a = ((Color)arc["color"]).a;
            hud.Process(0.4f);
            Assert.That(((Color)KitArc()["color"]).a, Is.EqualTo(a), "it stands still");
            player.HealingNow = true;
            Assert.That(Same(A1((Color)KitArc()["color"]), HudDraw.ON_INK), "one is in use");
            player.HealingNow = false;
            player.MedkitsNow = 0;
            Assert.That(KitArc(), Is.Null, "none left: no arc");
        }

        static Color A1(Color c) => new Color(c.r, c.g, c.b, 1f);

        /// The rounds in the gun's panel and its tiles are written in the number face, not in its light cut.
        [Test]
        public void TheRoundsAreInTheStrongNumberFace()
        {
            player.AmmoNow = 27;
            player.ReserveNow = 180;
            List<CanvasCall> calls = Drawn();
            CanvasCall mag = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "27");
            CanvasCall rest = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "180");
            Assert.That(new[] { mag["font"], rest["font"] }, Is.EqualTo(new object[] { "number", "number" }));
            Assert.That(calls.FindAll(c => c.Op == "draw_string" && (string)c["font"] == "light").Count, Is.EqualTo(0), "no number is in the light cut");
            Assert.That(((Vector2)rest["pos"]).x, Is.EqualTo(((Vector2)mag["pos"]).x), "the bag's under the gun's own");
            Assert.That(((Vector2)rest["pos"]).y, Is.GreaterThan(((Vector2)mag["pos"]).y + 15f));
            Assert.That(Same((Color)rest["modulate"], UiKit.AMBER), "in old cream");
        }

        /// The panel of the gun in hand: a tick for each round, a word only while there is something to say, and nothing on it that
        /// repeats what the hand knows; the fists are the fist alone. The numbers stay at the left, where the eye comes from.
        [Test]
        public void TheGunsPanelCountsItsRoundsInTicksAndSpeaksOnlyWhenItMust()
        {
            var vs = new GVec2(hud.Size.x, hud.Size.y);
            GRect2 m = HudLayout.WeaponMain((GDict)hud.Layout["weapons"], vs);
            Rect main = new Rect(m.position.x, m.position.y, m.size.x, m.size.y);
            float u = hud.Size.y / 960f;
            List<CanvasCall> Ticks(List<CanvasCall> calls) => calls.FindAll(c => c.Op == "draw_rect" && (bool)c["filled"] && main.Contains(((Rect)c["rect"]).center)
                && Mathf.Abs(((Rect)c["rect"]).height - 7f * u) < 0.01f && (Same((Color)c["color"], UiKit.TEXT) || Same((Color)c["color"], UiKit.GOLD)));
            bool Says(List<CanvasCall> calls, string word) => calls.Exists(c => c.Op == "draw_string" && string.Equals((string)c["text"], word, System.StringComparison.OrdinalIgnoreCase));
            List<CanvasCall> now = Drawn(), ticks = Ticks(now);
            Assert.That(ticks.Count, Is.EqualTo(30), "30 of 30");
            Assert.That(ticks.TrueForAll(c => Same((Color)c["color"], UiKit.TEXT)), "cream");
            for (int i = 1; i < ticks.Count; i++)
                Assert.That(((Rect)ticks[i]["rect"]).x - ((Rect)ticks[i - 1]["rect"]).xMax, Is.EqualTo(2f * u).Within(0.02f), "2 of 960 apart");
            Assert.That(((Rect)ticks[29]["rect"]).xMax, Is.LessThanOrEqualTo(main.xMax - 5f).And.GreaterThan(main.xMax - 0.1f * main.width), "a full magazine fills the row");
            foreach (string word in new[] { "Reload", "Reloading", "Empty", "/120" })
                Assert.That(Says(now, word), Is.False, word + " says nothing new");
            Assert.That(now.Exists(c => c.Op == "draw_polyline" && main.Contains(((Vector2[])c["points"])[0])), Is.False, "no sign for endless rounds");
            CanvasCall plate = now.Find(c => c.Op == "draw_colored_polygon" && ((Vector2[])c["points"]).Length == 5 && main.Contains(((Vector2[])c["points"])[0] + Vector2.one));
            Assert.That(Close(((Vector2[])plate["points"])[3], new Vector2(main.x + 12f * u, main.yMax)), "its lower left corner is cut");

            player.AmmoNow = 5;
            ticks = Ticks(now = Drawn());
            Assert.That(ticks.Count, Is.EqualTo(5));
            Assert.That(ticks.TrueForAll(c => Same((Color)c["color"], UiKit.GOLD)), "marigold in the last quarter");
            player.AmmoNow = 0;
            now = Drawn();
            Assert.That(Ticks(now), Is.Empty);
            Assert.That(Says(now, "EMPTY"), Is.True);
            player.ReloadingNow = true;
            player.ReloadNow = 0.5f;
            now = Drawn();
            Assert.That((Says(now, "RELOADING"), Says(now, "EMPTY")), Is.EqualTo((true, false)));
            Assert.That(Ticks(now).Count, Is.EqualTo(15), "half of it is in");
            player.ReloadingNow = false;
            player.AmmoNow = 30;

            player.CurrentNow = 1;                               // the fists
            now = Drawn();
            CanvasCall fist = now.Find(c => Shows(c, "v_fist") && main.Contains(((Rect)c["rect"]).center));
            Assert.That(Close(((Rect)fist["rect"]).center, main.center), "in the middle of the panel");
            Assert.That(Ticks(now), Is.Empty);
            Assert.That(now.Exists(c => c.Op == "draw_polyline" && main.Contains(((Vector2[])c["points"])[0])), Is.False);
        }

        static bool Close(Vector2 a, Vector2 b) => (a - b).magnitude < 0.05f;

        // ------------------------------------------------------------------ the stick

        /// The stick's discs, the largest first, and its ring; a thumb holds it `push` times the ring's radius to the right.
        List<CanvasCall> Stick(double push)
        {
            var source = new ScriptedTouchSource();
            var space = new CanvasSpace(1f, 720f);
            GameObject old = hud.gameObject;
            hud = HUD.Create(null, source, false);
            Object.DestroyImmediate(old);
            hud.Size = new Vector2(1600f, 720f);
            hud.Game = game;
            hud.ReloadLayout();
            hud.Bind(player, arena);
            GDict w = (GDict)hud.Layout["joystick"];
            var vs = new GVec2(1600f, 720f);
            GVec2 c = HudLayout.Center(w, vs);
            if (push >= 0.0)
            {
                source.Down(1, space.ToScreen(new Vector2(c.x, c.y)));
                hud.PollTouches(space);
                source.Move(1, space.ToScreen(new Vector2((float)(c.x + HudLayout.Radius(w, vs) * push), c.y)));
                hud.PollTouches(space);
            }
            hud.Process(0.016f);
            float r = (float)HudLayout.Radius(w, vs);
            return Drawn().FindAll(k => (k.Op == "draw_circle" && Vector2.Distance((Vector2)k["position"], new Vector2(c.x, c.y)) < r * 1.2f)
                || (k.Op == "draw_arc" && Vector2.Distance((Vector2)k["center"], new Vector2(c.x, c.y)) < 0.5f));
        }

        /// Held, the stick's thumb is cream and goes out to the ring itself at full push, no further; at rest it is the grey one.
        [Test]
        public void TheSticksThumbGoesToTheRingAndTurnsCream()
        {
            GDict w = (GDict)HudLayout.DEFAULTS["joystick"];
            var vs = new GVec2(1600f, 720f);
            GVec2 c = HudLayout.Center(w, vs);
            float r = (float)HudLayout.Radius(w, vs);
            CanvasCall thumb = Stick(-1.0).FindLast(k => k.Op == "draw_circle");
            Assert.That((Vector2)thumb["position"], Is.EqualTo(new Vector2(c.x, c.y)), "nobody holds it");
            Assert.That(((Color)thumb["color"]).b, Is.GreaterThan(((Color)thumb["color"]).r), "grey");
            foreach (double push in new[] { 0.5, 1.0, 1.4 })
            {
                List<CanvasCall> stick = Stick(push);
                thumb = stick.FindLast(k => k.Op == "draw_circle");
                Assert.That(((Vector2)thumb["position"]).x - c.x, Is.EqualTo(r * Mathf.Min((float)push, 1f)).Within(0.6f), "pushed to " + push);
                Assert.That((float)thumb["radius"], Is.EqualTo(r * 0.3f).Within(0.01f));
                Color col = (Color)thumb["color"];
                Assert.That(Same(A1(col), UiKit.TEXT), "cream");
                Assert.That(((Color)stick.Find(k => k.Op == "draw_circle")["color"]).r, Is.LessThan(0.1f), "on ink");
                Assert.That(((Color)stick.Find(k => k.Op == "draw_arc")["color"]).a, Is.GreaterThan(0.3f), "the ring stands out");
            }
        }

        // ------------------------------------------------------------------ texts

        [Test]
        public void TheHpLabelRoundsUp()
        {
            Assert.AreEqual("HP 200/200", hud.HpLabel());
            player.HpNow = 57.2f;
            Assert.AreEqual("HP 58/200", hud.HpLabel());
            Assert.AreSame(hud.HpLabel(), hud.HpLabel(), "made once while it does not change");
        }

        [Test]
        public void AFeedVerbIsInSentenceCase()
        {
            Assert.AreEqual("Eliminated", HUD.FeedVerb("", false));
            Assert.AreEqual("Headshot", HUD.FeedVerb("", true));
            Assert.AreEqual("Knocked", HUD.FeedVerb("KNOCKED", false));
        }

        [Test]
        public void TheSecondSoloFeedLineStacksUnderTheFirst()
        {
            Assert.AreEqual(HUD.FEED_Y_SOLO, HUD.SoloFeedY(0, 1), 1e-9);
            Assert.AreEqual(HUD.FEED_Y_SOLO2, HUD.SoloFeedY(0, 2), 1e-9);
            Assert.AreEqual(HUD.FEED_Y_SOLO, HUD.SoloFeedY(1, 2), 1e-9);
        }

        /// <summary>SETTINGS > INFORMATION > Kill messages SHORT: who and whom, a sign in the verb's colour, no gun; what is no elimination
        /// keeps its word.</summary>
        [Test]
        public void AShortKillMessageIsTheTwoNames()
        {
            game.Settings["kill_feed_full"] = false;
            hud.AddKillFeed("WOLF", "BOT REX", "AR", "weapon_ar", true, true);
            HUD.FeedLine k = hud.KillFeed[0];
            Assert.AreEqual(3, k.Parts.Length);
            Assert.AreEqual("WOLF  >  BOT REX", k.Parts[0].Text + k.Parts[1].Text + k.Parts[2].Text);
            Assert.AreEqual(HudDraw.FEED_HEAD, k.Parts[1].Color, "a headshot's colour");
            hud.AddTeamFeed("A", true, "B", false, "AR", "weapon_ar", false, false);
            Assert.AreEqual("A  >  B", hud.KillFeed[0].Parts[0].Text + hud.KillFeed[0].Parts[1].Text + hud.KillFeed[0].Parts[2].Text);
            hud.AddTeamFeed("A", true, "B", false, "AR", "weapon_ar", false, false, "REVIVED");
            Assert.AreEqual("Revived  ", hud.KillFeed[0].Parts[1].Text);
        }

        [Test]
        public void AKillFeedLineIsDrawnFromItsPartsMadeOnce()
        {
            hud.AddKillFeed("WOLF", "BOT REX", "AR", "weapon_ar", true, true);
            HUD.FeedLine k = hud.KillFeed[0];
            Assert.AreEqual(4, k.Parts.Length);
            Assert.AreEqual("WOLF  ", k.Parts[0].Text);
            Assert.AreEqual(new Color(0.75f, 0.9f, 1.0f), k.Parts[0].Color, "the player's own kill");
            Assert.AreEqual("Headshot  ", k.Parts[1].Text);
            Assert.AreEqual(HudDraw.FEED_HEAD, k.Parts[1].Color);
            Assert.AreEqual("BOT REX", k.Parts[2].Text);
            Assert.AreEqual("  (AR)", k.Parts[3].Text);
            hud.Process(0.6f);
            List<string> texts = Texts();
            CollectionAssert.IsSubsetOf(new[] { "WOLF", "BOT REX" }, texts, "drawn as two names with the gun's picture (HudFeedTests)");
            CollectionAssert.DoesNotContain(texts, "Headshot  ");
            hud.AddTeamFeed("A", true, "B", false, "AR", "weapon_ar", false, false, "REVIVED");
            Assert.AreEqual(3, hud.KillFeed[0].Parts.Length, "REVIVED names no gun");
            Assert.AreEqual(HUD.BLUE_TEXT, hud.KillFeed[0].Parts[0].Color);
            Assert.AreEqual(HUD.ORANGE_TEXT, hud.KillFeed[0].Parts[2].Color);
        }

        /// A line of the feed is read by its verb: marigold (a headshot's red) and in the bold face between the lighter names;
        /// KNOCKED is cream, so that it is not taken for an elimination. A line about the player's own kill has a teal bar at
        /// the left end of its plate, nobody else's has.
        [Test]
        public void TheVerbOfALineStandsOutAndMyOwnLinesHaveATealBar()
        {
            hud.AddKillFeed("WOLF", "BOT REX", "AR", "", false, true);           // (a line in words: nothing to show for a gun)
            hud.AddKillFeed("BOT REX", "WOLF", "AR", "", false, false);
            hud.Process(0.6f);
            List<CanvasCall> calls = Drawn();
            Assert.That(HudDraw.FEED_ELIM, Is.EqualTo(UiKit.GOLD));
            List<CanvasCall> verbs = calls.FindAll(c => c.Op == "draw_string" && (string)c["text"] == "Eliminated  ");
            Assert.That(verbs.Count, Is.EqualTo(2));
            foreach (CanvasCall v in verbs)
            {
                Assert.That((string)v["font"], Is.EqualTo("bold"));
                Assert.That(Same(A1((Color)v["modulate"]), UiKit.GOLD), "marigold");
            }
            Assert.That((string)calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "WOLF  ")["font"], Is.EqualTo("semi"), "a name");
            List<CanvasCall> Bars() => Drawn().FindAll(c => c.Op == "draw_rect" && Same(A1((Color)c["color"]), UiKit.ACCENT) &&
                Mathf.Abs(((Rect)c["rect"]).width - 3f) < 0.01f);
            Assert.That(Bars().Count, Is.EqualTo(1), "my kill has one, his has none");
            Rect bar = (Rect)Bars()[0]["rect"];
            CanvasCall mine = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "WOLF  ");
            Assert.That(bar.xMax, Is.LessThan(((Vector2)mine["pos"]).x), "left of the line");
            Assert.That(((Vector2)mine["pos"]).y, Is.InRange(bar.y, bar.yMax), "beside it");
            hud.AddTeamFeed("A", true, "B", false, "AR", "weapon_ar", false, false, "KNOCKED");
            Color knocked = hud.KillFeed[0].Parts[1].Color;
            Assert.That(HudTeamTests.Apart(knocked, UiKit.GOLD), Is.GreaterThan(0.2), "KNOCKED beside Eliminated");
            Assert.That(HudTeamTests.Apart(HudDraw.FEED_HEAD, UiKit.GOLD), Is.GreaterThan(0.1), "a headshot's, which stays red");
        }

        [Test]
        public void TheHpBlockTheClockAndTheCentreTextAreDrawn()
        {
            arena.ScorePlayerNow = 2;
            arena.ScoreBotNow = 1;
            arena.StageLeftNow = 65f;
            hud.ShowCenter("fight!", 2f);
            List<string> texts = Texts();
            CollectionAssert.IsSubsetOf(new[] { "HP 200/200", "01:05", "FIGHT!" }, texts);
        }

        // ------------------------------------------------------------------ the score strip

        /// One of the strip's drops: its box, how much of its height is full (0 to 1) and of which colour.
        sealed class ScoreDrop
        {
            public Rect Box;
            public float Full;
            public Color Water;
        }

        static Rect BoxOf(Vector2[] pts)
        {
            Vector2 a = pts[0], b = pts[0];
            foreach (Vector2 p in pts)
            {
                a = Vector2.Min(a, p);
                b = Vector2.Max(b, p);
            }
            return new Rect(a, b - a);
        }

        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 1e-4f;

        List<CanvasCall> Drawn()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            return canvas.Calls;
        }

        /// The drops as they are drawn, from the left: a drop is a closed line round it, before it (when it holds water) the water.
        List<ScoreDrop> Drops()
        {
            var drops = new List<ScoreDrop>();
            CanvasCall before = null;
            Rect strip = HUD.ScoreStrip(hud.Size, HudLayout.Unit(new GVec2(hud.Size.x, hud.Size.y)));
            foreach (CanvasCall c in Drawn())
            {
                if (c.Op == "draw_polyline" && c["points"] is Vector2[] line && line.Length > 12 && line[0] == line[line.Length - 1]
                    && strip.Overlaps(BoxOf(line)))
                {
                    var d = new ScoreDrop { Box = BoxOf(line) };
                    if (before != null && before.Op == "draw_colored_polygon" && ((Vector2[])before["points"]).Length > 2)
                    {
                        Rect water = BoxOf((Vector2[])before["points"]);
                        Assert.That(water.yMax, Is.EqualTo(d.Box.yMax).Within(0.01), "the water stands at the drop's foot");
                        d.Full = water.height / d.Box.height;
                        d.Water = (Color)before["color"];
                    }
                    drops.Add(d);
                }
                before = c;
            }
            drops.Sort((a, b) => a.Box.center.x.CompareTo(b.Box.center.x));
            return drops;
        }

        [TestCase(1280f, 720f)]
        [TestCase(1600f, 720f)]
        [TestCase(1680f, 720f)]
        [TestCase(1280f, 960f)]
        public void TheScoreStripIsOneStraightDarkPlateAtTheTop(float w, float h)
        {
            hud.Size = new Vector2(w, h);
            double u = HudLayout.Unit(new GVec2(w, h));
            Rect strip = HUD.ScoreStrip(new Vector2(w, h), u);
            Assert.That(strip.center.x, Is.EqualTo(w * 0.5f).Within(0.01), "in the middle");
            Assert.That(strip.x / w, Is.InRange(0.37f, 0.39f), "clear of the chat, which begins right of it");
            Assert.That(strip.xMax / w, Is.InRange(0.61f, 0.63f));
            Assert.That(strip.y / u, Is.EqualTo(0.004).Within(1e-4));
            Assert.That(strip.yMax / u, Is.EqualTo(0.07).Within(1e-4));
            Assert.That(hud.ScoreRect().Contains(strip.min) && hud.ScoreRect().Contains(strip.max - Vector2.one * 0.01f), "a tap on it opens the scoreboard");
            var plates = new List<Vector2[]>();
            foreach (CanvasCall c in Drawn())
                if (c.Op == "draw_colored_polygon" && c["points"] is Vector2[] p && p.Length == 5 && Same((Color)c["color"], UiKit.INK) && BoxOf(p).yMax < 0.1f * h)
                    plates.Add(p);
            Assert.That(plates.Count, Is.EqualTo(1), "one plate");
            Vector2[] plate = plates[0];
            Assert.That(Vector2.Distance(BoxOf(plate).min, strip.min) + Vector2.Distance(BoxOf(plate).max, strip.max), Is.LessThan(0.01f), "it fills its place");
            int slanted = 0;
            for (int i = 0; i < plate.Length; i++)
            {
                Vector2 e = plate[(i + 1) % plate.Length] - plate[i];
                if (Mathf.Abs(e.x) > 0.01f && Mathf.Abs(e.y) > 0.01f)
                    slanted++;
            }
            Assert.That(slanted, Is.EqualTo(1), "straight but for the cut corner");
            CollectionAssert.DoesNotContain(plate, new Vector2(strip.x, strip.y), "the upper left corner is the cut one");
        }

        [TestCase(5, 2, 1)]
        [TestCase(5, 0, 0)]
        [TestCase(3, 0, 2)]
        [TestCase(4, 4, 3)]
        [TestCase(7, 6, 6)]
        [TestCase(1, 0, 1)]
        public void EachSideHasADropForEachRoundTheMatchNeedsAndAWonRoundFillsOne(int goal, int mine, int theirs)
        {
            arena.RoundsToWinNow = goal;
            arena.ScorePlayerNow = mine;
            arena.ScoreBotNow = theirs;
            arena.StageLeftNow = 65f;
            foreach (float w in new[] { 1280f, 1600f })
            {
                hud.Size = new Vector2(w, 720f);
                Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
                List<ScoreDrop> drops = Drops();
                Assert.That(drops.Count, Is.EqualTo(goal * 2));
                float clock = 0f;
                foreach (CanvasCall c in Drawn())
                    if (c.Op == "draw_string" && (string)c["text"] == "01:05")
                        clock = 0.5f * (int)c["font_size"] * 5f;
                Assert.That(clock, Is.GreaterThan(0f));
                for (int i = 0; i < drops.Count; i++)
                {
                    ScoreDrop d = drops[i];
                    bool ours = i < goal;
                    int round = ours ? goal - i : i - goal + 1;         // (counted from the clock outwards)
                    string what = (ours ? "our" : "their") + " round " + round + " of " + goal + " at " + w;
                    bool won = round <= (ours ? mine : theirs);
                    Assert.That(d.Full, Is.EqualTo(won ? 1f : 0f).Within(0.001), what);
                    if (won)
                        Assert.That(Same(d.Water, ours ? HudDraw.BLUE : HudDraw.ORANGE), what + ": its side's colour");
                    Assert.That(d.Box.xMin > strip.xMin + 4f && d.Box.xMax < strip.xMax - 4f && d.Box.yMin > strip.yMin + 2f && d.Box.yMax < strip.yMax - 4f, what + ": inside the plate");
                    Assert.That(Mathf.Abs(d.Box.center.x - w * 0.5f) - d.Box.width * 0.5f, Is.GreaterThan(clock * 0.5f), what + ": clear of the clock");
                    Assert.That(d.Box.width, Is.GreaterThan(7f), what + ": big enough to see");
                    if (i > 0)
                        Assert.That(d.Box.xMin, Is.GreaterThan(drops[i - 1].Box.xMax), what + ": clear of its neighbour");
                }
            }
        }

        /// Between two rounds the hall is seen behind the score, a little darker; nearly black it is only while the graphics level
        /// goes down behind it (PerfGovernorTests says when).
        [Test]
        public void TheHallIsSeenBehindTheBreaksScore()
        {
            arena.PhaseNow = 3;
            hud.ShowBreak("ROUND WON", 3, 1, 1, 5, "NORTH");
            float darkest = 0f;
            for (double at = 0.0; at < RoundRules.BREAK_S; at += 0.1)
            {
                hud.Process(0.1f);
                foreach (CanvasCall c in Drawn())
                    if (c.Op == "draw_rect" && ((Rect)c["rect"]).width >= 1279f && ((Rect)c["rect"]).height >= 719f)
                        darkest = Mathf.Max(darkest, ((Color)c["color"]).a);
            }
            Assert.That(darkest, Is.EqualTo((float)HUD.BreakShade(false)).Within(0.001f));
            Assert.That(HUD.BreakShade(false), Is.LessThanOrEqualTo(0.3));
            Assert.That(HUD.BreakShade(true), Is.GreaterThan(0.9), "while the level goes down");
        }

        /// How a round or the match ended is told by the band's own colour (won, lost, neither), its words read on it before a white
        /// wall and a black one, and its lower edge is a line of waves.
        [TestCase("ROUND WON", "won")]
        [TestCase("VICTORY!", "won")]
        [TestCase("ROUND LOST", "lost")]
        [TestCase("DEFEAT", "lost")]
        [TestCase("DRAW", "level")]
        [TestCase("TIME UP", "level")]
        public void TheBandsColourTellsHowItEnded(string title, string how)
        {
            arena.PhaseNow = 3;
            hud.ShowBreak(title, 3, 1, 1, 5, "NORTH");
            hud.Process((float)RoundRules.BREAK_RESULT_AT + 0.6f);
            (Color plate, Color ink) = HUD.ResultColors(title);
            Assert.That(Same(plate, HUD.ResultColors(how == "won" ? "ROUND WON" : how == "lost" ? "ROUND LOST" : "DRAW").plate));
            foreach (string other in new[] { "ROUND WON", "ROUND LOST", "DRAW" })
                if (!Same(plate, HUD.ResultColors(other).plate))
                    Assert.That(HudTeamTests.Apart(plate, HUD.ResultColors(other).plate), Is.GreaterThan(0.12), "told from " + other + "'s at a glance");
            List<CanvasCall> calls = Drawn();
            CanvasCall band = calls.Find(c => c.Op == "draw_rect" && Same((Color)c["color"], plate) && ((Rect)c["rect"]).height > 60f);
            Assert.That(band, Is.Not.Null);
            Assert.That(((Color)band["color"]).a, Is.EqualTo(plate.a).Within(0.001f), "whole by then");
            var r = (Rect)band["rect"];
            Assert.That(r.center.x, Is.EqualTo(hud.Size.x * 0.5f).Within(0.5f));
            CanvasCall word = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == title);
            Assert.That(Same((Color)word["modulate"], ink));
            Assert.That(HudTeamTests.Contrast(ink, HudTeamTests.BeforeTheWorld(plate, Color.white)), Is.GreaterThan(3.0));
            Assert.That(HudTeamTests.Contrast(ink, HudTeamTests.BeforeTheWorld(plate, Color.black)), Is.GreaterThan(3.0));
            float[] under = calls.Where(c => c.Op == "draw_polygon").SelectMany(c => (Vector2[])c["points"])
                .Where(p => p.y > r.yMax + 0.05f && p.y < r.yMax + 20f && p.x > r.xMin && p.x < r.xMax).Select(p => p.y - r.yMax).ToArray();
            Assert.That(under.Max(), Is.EqualTo(720f * 6f / 960f).Within(0.01f), "the waves hang this deep");
            Assert.That(under.Length, Is.InRange(40, 200));
        }

        /// The next round's band: our colour and theirs meet in the middle, the round stands on both, and what is written smaller has
        /// a dark plate of its own.
        [TestCase("", "AREA: NORTH")]
        [TestCase("FINAL ROUND", "FINAL ROUND")]
        public void TheNextRoundsBandHasBothSidesColours(string sub, string under)
        {
            arena.PhaseNow = 3;
            hud.ShowBreak("ROUND WON", 3, 1, 1, 5, "NORTH", sub);
            hud.Process((float)RoundRules.BREAK_BAND_AT + 0.05f);
            Rect Side(Color side)
            {
                CanvasCall c = Drawn().Find(k => k.Op == "draw_rect" && Same((Color)k["color"], side) && ((Rect)k["rect"]).height > 80f);
                Assert.That(c, Is.Not.Null, "the band");
                return (Rect)c["rect"];
            }
            Assert.That(Side(HudDraw.BLUE).xMax, Is.LessThan(hud.Size.x * 0.5f - 5f), "it comes from the left");
            hud.Process(0.15f);
            Rect ours = Side(HudDraw.BLUE), theirs = Side(HudDraw.ORANGE);
            Assert.That(ours.xMax, Is.EqualTo(hud.Size.x * 0.5f).Within(0.1f), "and is there after 0.18 s");
            Assert.That(theirs.xMin, Is.EqualTo(ours.xMax).Within(0.1f));
            Assert.That(theirs.width, Is.EqualTo(ours.width).Within(0.1f));
            Assert.That(ours.yMin, Is.EqualTo(720f * 0.17f).Within(0.1f));
            List<CanvasCall> calls = Drawn();
            CanvasCall round = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "ROUND 5");
            Assert.That(Same((Color)round["modulate"], Color.white));
            CanvasCall rim = calls.Find(c => c.Op == "draw_string_outline" && (string)c["text"] == "ROUND 5");
            Assert.That((int)rim["size"] * Canvas2D.OUTLINE_RADIUS, Is.GreaterThanOrEqualTo(2f), "3 of 960: a strong edge");
            Assert.That(Same((Color)rim["modulate"], UiKit.INK));
            CanvasCall small = calls.Find(c => c.Op == "draw_string" && (string)c["text"] == under);
            Assert.That(Same((Color)small["modulate"], UiKit.TEXT));
            float half = 0.25f * (int)small["font_size"] * under.Length;
            Assert.That(calls.Exists(c => c.Op == "draw_rect" && Same((Color)c["color"], HUD.PLATE_INK) && ((Rect)c["rect"]).width >= half * 2f
                && ((Rect)c["rect"]).width < half * 2f + 20f && ((Rect)c["rect"]).yMax <= ours.yMax + 0.1f), "its plate");
        }

        /// The round counts in the picture it ends: its drop fills from then on and is full long before VICTORY stands there.
        [Test]
        public void TheRoundJustWonFillsItsDropFromTheRoundsEndOn()
        {
            arena.PhaseNow = 3;
            arena.ScorePlayerNow = 3;
            arena.ScoreBotNow = 1;
            hud.ShowBreak("ROUND WON", 3, 1, 1, 5, "NORTH");
            float Newest() => Drops()[2].Full;          // (five a side: the third from the clock)
            hud.Process(1f / 60f);
            Assert.That(Newest(), Is.GreaterThan(0f), "in the next picture");
            Assert.That(Drops()[3].Full, Is.EqualTo(1f), "the round won before");
            hud.Process((float)HUD.DROP_FILL_S * 0.5f - 1f / 60f);
            Assert.That(Newest(), Is.EqualTo(0.5f).Within(0.05), "half full");
            hud.Process((float)HUD.DROP_FILL_S);
            Assert.That(Newest(), Is.EqualTo(1f).Within(0.001), "full");
            Assert.That(HUD.DROP_FILL_S, Is.LessThan(RoundRules.BREAK_RESULT_AT));
            Assert.That(Drops()[5].Full, Is.EqualTo(1f), "theirs stay as they were");
            Assert.That(Drops()[6].Full, Is.EqualTo(0f));
        }

        int Clock()
        {
            foreach (CanvasCall c in Drawn())
                if (c.Op == "draw_string" && (int)c["font_size"] == (int)(0.044 * 720.0) && ((string)c["text"]).IndexOf(':') == 2)
                    return int.Parse(((string)c["text"]).Substring(0, 2)) * 60 + int.Parse(((string)c["text"]).Substring(3));
            Assert.Fail("no clock");
            return 0;
        }

        [TestCase(7f)]
        [TestCase(48f)]
        [TestCase(0f)]
        public void TheClockNeverGoesUpWhenARoundEnds(float left)
        {
            arena.StageLeftNow = left;
            hud.Process(1f / 60f);
            int was = Clock();
            Assert.That(was, Is.EqualTo((int)left));
            arena.PhaseNow = 3;
            hud.ShowBreak("ROUND WON", 1, 0, 1, 2, "NORTH");
            for (double at = 0.0; at < RoundRules.BREAK_S; at += 0.25)
            {
                arena.StageLeftNow = 90f;                   // (whatever the arena's own clock does meanwhile)
                int now = Clock();
                Assert.That(now, Is.LessThanOrEqualTo(was), "at " + at);
                was = now;
                hud.Process(0.25f);
            }
            Assert.That(was, Is.LessThanOrEqualTo(1), "it reaches the next prep");
            arena.PhaseNow = 0;
            arena.PrepLeftNow = 10f;
            hud.Process(1f / 60f);
            Assert.That(Clock(), Is.EqualTo(10), "the prep's own");
        }

        [Test]
        public void TheClockStandsWhenTheMatchIsOver()
        {
            arena.StageLeftNow = 33f;
            hud.Process(1f / 60f);
            arena.PhaseNow = 2;
            arena.StageLeftNow = 80f;
            hud.Process(1f / 60f);
            Assert.That(Clock(), Is.EqualTo(33));
        }

        [Test]
        public void TheBadgeOfMyKillNamesTheManIBeat()
        {
            player.FighterNow = new FakeFighter { Name = "Asha" };
            foreach (bool head in new[] { false, true })
            {
                hud.KillBanner("Bot Ghost", head);
                hud.Process(0.3f);
                List<string> texts = Texts();
                CollectionAssert.IsSubsetOf(new[] { head ? "HEADSHOT" : "ELIMINATED", "BOT GHOST" }, texts);
                CollectionAssert.DoesNotContain(texts, "ASHA");
            }
        }

        /// The badge drops onto its place in 0.18 s, gives once and stands still from 0.26 s on: 130, a headshot's 140 of 960.
        [Test]
        public void TheBadgeDropsOntoItsPlaceAndStandsStill([Values(false, true)] bool head)
        {
            float Wide()
            {
                Texture badge = HudDraw.Tex("badge_elim");
                return ((Rect)Drawn().Find(c => c.Op == "draw_texture_rect" && ReferenceEquals(c["texture"], badge))["rect"]).width;
            }

            float rest = (head ? 140f : 130f) * 0.75f;
            hud.KillBanner("Bot Ghost", head);
            hud.Process(0.09f);
            Assert.That(Wide(), Is.EqualTo(rest * 1.175f).Within(0.5f));
            hud.Process(0.21f);
            Assert.That(Wide(), Is.EqualTo(rest).Within(0.01f));
            Assert.That(hud.Badge.Life, Is.EqualTo(HUD.KILL_BANNER_TIME), "alone against one it stands longer");
        }

        /// One of a hit's wedges at the crosshair, in `mark`.
        bool Wedge(CanvasCall c, Color mark) => c.Op == "draw_colored_polygon" && ((Vector2[])c["points"]).Length == 3 && Same((Color)c["color"], mark)
            && Vector2.Distance(((Vector2[])c["points"])[0], hud.Size * 0.5f) < 90f;

        /// The red X's two lines (KILL_RED, over their dark ones).
        List<CanvasCall> KillX() => Drawn().FindAll(c => c.Op == "draw_line" && Same((Color)c["color"], HudDraw.KILL_RED));

        [Test]
        public void TheRedXStandsOnTheManInThePictureOfTheKill([Values(true, false)] bool theRoundEnds)
        {
            var eye = new GameObject("The eye", typeof(Camera));
            var glass = new RenderTexture(1280, 720, 0);
            try
            {
                player.CameraNow = eye.GetComponent<Camera>();
                player.CameraNow.targetTexture = glass;
                eye.transform.position = new Vector3(0f, HudFighters.CHEST_Y, 0f);
                var bot = new FakeFighter { Name = "BOT GHOST", At = new Vector3(0f, 0f, 9f) };
                arena.FightersNow.Add(bot);
                Assert.That(KillX(), Is.Empty);
                player.Hit(bot, 80f, false, new Vector3(0f, 1.3f, 9f), true);
                bot.AliveNow = false;
                hud.KillBanner(bot.Name, false);
                hud.MatchOver = theRoundEnds;
                List<CanvasCall> x = KillX();
                Assert.That(x.Count, Is.EqualTo(2));
                foreach (CanvasCall line in x)
                    Assert.That(Vector2.Distance(((Vector2)line["from"] + (Vector2)line["to"]) * 0.5f, hud.Size * 0.5f), Is.LessThan(2f), "on his chest");
                hud.Process((float)HUD.KILL_X_TIME);
                Assert.That(KillX(), Is.Empty);
            }
            finally
            {
                player.CameraNow = null;
                Object.DestroyImmediate(eye);
                Object.DestroyImmediate(glass);
            }
        }

        /// The X on a fallen man is no wider than his shoulders, but never under 20 of 960 each way, so that it is seen far off. It
        /// is whole for a quarter of a second, goes in a fifth and brings no mark back at the crosshair behind it.
        [Test]
        public void TheRedXIsAsWideAsTheManItStandsOn([Values(2f, 5f, 15f, 40f)] float metres)
        {
            player.CameraNow = HudTeamTests.MakeCamera(new Vector3(0f, HudFighters.CHEST_Y, 0f), out RenderTexture film);
            var man = new FakeFighter { At = new Vector3(0f, 0f, metres) };
            tick++;
            player.Hit(man, 80f, false, HudFighters.Chest(man), true);
            List<CanvasCall> x = KillX();
            Assert.That(x.Count, Is.EqualTo(2));
            float shoulders = Seen(HudFighters.Chest(man) + new Vector3(0.25f, 0f, 0f)).x - Seen(HudFighters.Chest(man) - new Vector3(0.25f, 0f, 0f)).x;
            foreach (CanvasCall line in x)
            {
                Vector2 from = (Vector2)line["from"], to = (Vector2)line["to"];
                float half = Vector2.Distance(from, to) * 0.5f;
                Assert.That(half, Is.InRange(0.020f * 720f - 0.01f, 0.040f * 720f + 0.01f));
                Assert.That(Mathf.Abs(to.x - from.x) <= shoulders || half < 0.020f * 720f + 0.01f, Is.True, half + " on shoulders of " + shoulders);
                Assert.That((float)line["width"], Is.GreaterThanOrEqualTo(2.99f), "4 of 960");
            }
            hud.Process(0.24f);
            Assert.That(((Color)KillX()[0]["color"]).a, Is.EqualTo(1f).Within(1e-3f), "whole");
            hud.Process(0.11f);
            Assert.That(((Color)KillX()[0]["color"]).a, Is.InRange(0.4f, 0.6f), "going");
            hud.Process(0.11f);
            Assert.That(KillX(), Is.Empty);
            Assert.That(hud.HitKind(), Is.EqualTo("kill"), "(its marks would still be there)");
            Assert.That(Drawn().Exists(c => Wedge(c, HudCross.HOT)), Is.False);
            HudTeamTests.Drop(player.CameraNow, film);
        }

        /// Two men may have one name, and mine: the X stands on the one who fell.
        [Test]
        public void TheRedXKnowsMenOfOneNameApart()
        {
            var fell = new FakeFighter { Name = "KING", At = new Vector3(0f, 0f, 9f), AliveNow = false };
            var stands = new FakeFighter { Name = "KING", At = new Vector3(4f, 0f, 9f) };
            var me = new FakeFighter { Name = "KING" };
            player.FighterNow = me;
            arena.FightersNow.AddRange(new[] { stands, fell, stands, me });
            hud.KillBanner("KING", false);
            Assert.AreEqual(HudFighters.Chest(fell), hud.KillXPos);
            hud.Process((float)HUD.KILL_X_TIME);
            var second = new FakeFighter { Name = "KING", At = new Vector3(-4f, 0f, 9f) };
            arena.FightersNow.Insert(0, second);
            player.Hit(second, 80f, false, second.At, true);
            second.AliveNow = false;
            hud.KillBanner("KING", false);
            Assert.AreEqual(HudFighters.Chest(second), hud.KillXPos, "where the hit was that beat him");
        }

        [Test]
        public void AShotOfMyOwnPutsNoSignOnTheScreen()
        {
            var me = new WatchingControls();
            hud.Bind(me, arena);
            int quiet = Drawn().Count;
            me.Shot = UiTime.TicksMs / 1000.0;
            Assert.That(Drawn().Count, Is.EqualTo(quiet));
        }

        [Test]
        public void TheTargetDummysPracticeCountsNoRounds()
        {
            arena.PracticeNow = true;
            Assert.That(Drops(), Is.Empty);
        }

        [Test]
        public void TheClockIsRedInTheLastTenSecondsOfAStageAndTheLastFiveBeforeARound()
        {
            Color Clock(string text)
            {
                foreach (CanvasCall c in Drawn())
                    if (c.Op == "draw_string" && (string)c["text"] == text && (int)c["font_size"] == (int)(0.044 * 720.0))
                        return (Color)c["modulate"];
                Assert.Fail("no clock with " + text);
                return default;
            }

            arena.StageLeftNow = 11f;
            Assert.That(Clock("00:11"), Is.EqualTo(UiKit.TEXT));
            arena.StageLeftNow = 9.5f;
            Assert.That(Clock("00:10"), Is.EqualTo(UiKit.BAD));
            arena.PhaseNow = 0;
            arena.PrepLeftNow = 4f;
            Assert.That(Clock("00:04"), Is.EqualTo(UiKit.BAD));
            arena.PrepLeftNow = 9f;
            Assert.That(Clock("00:09"), Is.EqualTo(UiKit.TEXT), "the gun is still being picked");
            arena.PrepLeftNow = 0f;
            Assert.That(Clock("00:00"), Is.EqualTo(UiKit.TEXT), "an online match waits for its players: nothing counts down yet");
        }

        [TestCase(65f, "01:05", 4.5)]
        [TestCase(8f, "00:08", 3.0)]        // (red, and more than 24 px high: large words read from 3 on)
        public void TheClockReadsWhateverStandsBehindTheStrip(float left, string text, double enough)
        {
            arena.StageLeftNow = left;
            Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
            Color plate = Color.clear, clock = Color.clear;
            int size = 0;
            foreach (CanvasCall c in Drawn())
            {
                if (c.Op == "draw_colored_polygon" && c["points"] is Vector2[] p && p.Length == 5 && BoxOf(p).width > strip.width * 0.9f && strip.Contains(BoxOf(p).center))
                    plate = (Color)c["color"];
                if (c.Op == "draw_string" && (string)c["text"] == text)
                    (clock, size) = ((Color)c["modulate"], (int)c["font_size"]);
            }
            Assert.That(size, Is.GreaterThan(24));
            foreach (Color wall in new[] { Color.white, Color.black })
                Assert.That(HudTeamTests.Contrast(clock, HudTeamTests.BeforeTheWorld(plate, wall)), Is.GreaterThanOrEqualTo(enough), "before " + wall);
        }

        [Test]
        public void EachSidesHpIsALineAtTheStripsFootThatShrinksTowardsTheClock()
        {
            Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
            Rect Line(Color of)
            {
                foreach (CanvasCall c in Drawn())
                    if (c.Op == "draw_rect" && Same((Color)c["color"], of) && strip.Contains(((Rect)c["rect"]).center))
                        return (Rect)c["rect"];
                return default;
            }

            arena.BotNow = new FakeFighter();
            Rect ours = Line(HudDraw.BLUE), theirs = Line(HudDraw.ORANGE);
            Assert.That(ours.width, Is.GreaterThan(90f));
            Assert.That(theirs.width, Is.EqualTo(ours.width).Within(0.01));
            Assert.That(theirs.xMin - ours.xMax, Is.GreaterThan(0.5f * 13f * "FLOOD RISING".Length), "the word under the clock stands free between them");
            player.HpNow = 100f;
            arena.BotNow = new FakeFighter { HpNow = 50f };
            Rect half = Line(HudDraw.BLUE), quarter = Line(HudDraw.ORANGE);
            Assert.That(half.width, Is.EqualTo(ours.width * 0.5f).Within(0.01));
            Assert.That(half.xMax, Is.EqualTo(ours.xMax).Within(0.01));
            Assert.That(quarter.width, Is.EqualTo(theirs.width * 0.25f).Within(0.01));
            Assert.That(quarter.xMin, Is.EqualTo(theirs.xMin).Within(0.01));
            player.HpNow = 0f;
            Assert.That(Line(HudDraw.BLUE).width, Is.EqualTo(0f), "none left");
        }

        [Test]
        public void TheStripHoldsTheClockWhatItCountsAndEachSidesNumber()
        {
            arena.ScorePlayerNow = 2;
            arena.ScoreBotNow = 1;
            arena.StageLeftNow = 65f;
            Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
            List<string> OnIt()
            {
                var texts = new List<string>();
                foreach (CanvasCall c in Drawn())
                    if (c.Op == "draw_string" && strip.Contains((Vector2)c["pos"]))
                        texts.Add((string)c["text"]);
                return texts;
            }

            CollectionAssert.AreEqual(new[] { "01:05", "RUN IN", "2", "1" }, OnIt());
            arena.StageNow = 2;
            arena.ZoneStateNow = "shrinking";
            CollectionAssert.AreEqual(new[] { "01:05", "FLOOD RISING", "2", "1" }, OnIt());
            arena.PhaseNow = 3;
            hud.ShowBreak("ROUND WON", 3, 1, 1, 5, "NORTH");
            Assert.That(OnIt(), Has.Member("FIRST TO 5").And.Member("3"));
            arena.PhaseNow = 0;
            arena.PrepLeftNow = 4f;
            hud.Process(1f / 60f);
            Assert.That(OnIt(), Has.Member("PREPARE"));
            arena.PracticeNow = true;
            Assert.That(OnIt().Count, Is.EqualTo(1), "the target dummy: the clock alone");
        }

        /// The numbers stand on tabs in the sides' colours beside the clock, and read there; the word under the clock fits its place.
        [TestCase(1280f)]
        [TestCase(1600f)]
        public void EachSidesNumberStandsOnItsTabBesideTheClock(float w)
        {
            hud.Size = new Vector2(w, 720f);
            arena.ScorePlayerNow = 3;
            arena.ScoreBotNow = 2;
            arena.StageLeftNow = 65f;
            arena.StageNow = 2;
            arena.ZoneStateNow = "shrinking";
            Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
            var tabs = new List<(Rect box, Color col)>();
            float word = 0f;
            var numbers = new Dictionary<string, Vector2>();
            foreach (CanvasCall c in Drawn())
            {
                if (c.Op == "draw_colored_polygon" && c["points"] is Vector2[] p && p.Length == 5 && strip.Contains(BoxOf(p).center) && BoxOf(p).width < 60f)
                    tabs.Add((BoxOf(p), (Color)c["color"]));
                if (c.Op == "draw_string" && strip.Contains((Vector2)c["pos"]))
                {
                    numbers[(string)c["text"]] = (Vector2)c["pos"];
                    if ((string)c["text"] == "FLOOD RISING")
                        word = 0.5f * (int)c["font_size"] * 12f;
                }
            }
            Assert.That(tabs.Count, Is.EqualTo(2));
            Assert.That(tabs[0].box.xMax, Is.LessThan(w * 0.5f - 40f), "left of the clock");
            Assert.That(tabs[1].box.xMin, Is.GreaterThan(w * 0.5f + 40f), "right of it");
            Assert.That(tabs[0].col.b, Is.GreaterThan(tabs[0].col.r), "ours is blue");
            Assert.That(tabs[1].col.r, Is.GreaterThan(tabs[1].col.b), "theirs is orange");
            Assert.That(numbers["3"].x, Is.InRange(tabs[0].box.xMin, tabs[0].box.xMax));
            Assert.That(numbers["2"].x, Is.InRange(tabs[1].box.xMin, tabs[1].box.xMax));
            foreach ((Rect _, Color col) in tabs)
                Assert.That(HudTeamTests.Contrast(UiKit.TEXT, col), Is.GreaterThan(3.0), "a large number reads on " + col);
            Assert.That(word, Is.InRange(40f, tabs[1].box.xMin - tabs[0].box.xMax), "the word fits between them");
        }

        /// A match point says whose it is: on the next round's band and again while the round is prepared.
        [TestCase(4, 2, "MATCH POINT: YOU")]
        [TestCase(1, 4, "MATCH POINT: BOT REX")]
        public void AMatchPointSaysWhoseItIs(int mine, int theirs, string words)
        {
            Color Said()
            {
                foreach (CanvasCall c in Drawn())
                    if (c.Op == "draw_string" && (string)c["text"] == words)
                    {
                        Assert.That(0.5f * (int)c["font_size"] * words.Length, Is.LessThanOrEqualTo(391f), "it fits its place");
                        return (Color)c["modulate"];
                    }
                return Color.clear;
            }

            arena.BotNow = new FakeFighter { Name = "Bot Rex" };
            arena.PhaseNow = 3;
            arena.ScorePlayerNow = mine;
            arena.ScoreBotNow = theirs;
            hud.ShowBreak("VICTORY", mine, theirs, 1, 7, "NORTH", "MATCH POINT!");
            hud.Process((float)RoundRules.BREAK_BAND_AT + 0.4f);
            Assert.That(Texts(), Has.No.Member("MATCH POINT!"));
            Assert.That(Same(Said(), UiKit.TEXT), "on a dark plate over the band of both sides' colours: " + Said());
            arena.PhaseNow = 0;
            arena.PrepLeftNow = 3f;
            hud.Process(1f / 60f);
            Color col = Said();
            Assert.That(col.a, Is.GreaterThan(0.9f), "on the prep's plate too");
            Assert.That(mine > theirs ? col.b > col.r : col.r > col.b, "there in its side's colour: " + col);
        }

        [Test]
        public void TheLastRoundIsCalledThatOnThePrepToo()
        {
            arena.PhaseNow = 3;
            arena.ScorePlayerNow = arena.ScoreBotNow = 4;
            hud.ShowBreak("DEFEAT", 4, 4, -1, 9, "NORTH", "FINAL ROUND");
            arena.PhaseNow = 0;
            arena.RoundNow = 9;
            arena.PrepLeftNow = 3f;
            hud.Process(1f / 60f);
            Assert.That(Texts(), Has.Member("FINAL ROUND"));
            arena.RoundNow = 1;                         // (another match)
            arena.ScorePlayerNow = arena.ScoreBotNow = 0;
            Assert.That(Texts(), Has.No.Member("FINAL ROUND"));
        }

        [Test]
        public void ThePrepShowsItsCountdownAndTheMatchUp()
        {
            arena.PhaseNow = 0;
            arena.PrepLeftNow = 2.4f;
            arena.BotNow = new FakeFighter { Name = "BOT REX" };
            List<string> texts = Texts();
            CollectionAssert.IsSubsetOf(new[] { "PREPARE", "3", "   VS   ", "BOT REX" }, texts);
        }

        [Test]
        public void TheEliminatedByCardNamesTheKillerAndTheDamage()
        {
            player.AliveNow = false;
            arena.PhaseNow = 2;
            arena.EliminatedByNow = new GDict { ["cause"] = "gun", ["name"] = "bot rex", ["gun"] = "AR", ["gun_id"] = "ar", ["damage"] = 180L };
            List<string> texts = Texts();
            CollectionAssert.IsSubsetOf(new[] { "TAKEN DOWN BY ", "BOT REX", "AR", "DAMAGE TAKEN ", "180" }, texts);
            CollectionAssert.DoesNotContain(texts, "HIS HP LEFT ", "online nobody told this phone");
            arena.EliminatedByNow["hp"] = 34L;
            CollectionAssert.IsSubsetOf(new[] { "TAKEN DOWN BY ", "BOT REX", "HIS HP LEFT ", "34" }, Texts());
            CollectionAssert.DoesNotContain(texts, "HP 200/200", "no HP block out of the round");
        }

        [Test]
        public void TheDeathCardEndsBeforeTheHpIconsOnEveryAspect()
        {
            // hud_feedback_unit.gd _test_death_card: from 16:10 to 22:9.
            var ci = new RecordingCanvas(new HalfEm());
            foreach (double aspect in new[] { 16.0 / 10.0, 16.0 / 9.0, 18.0 / 9.0, 19.5 / 9.0, 20.0 / 9.0, 22.0 / 9.0 })
            {
                var vs = new Vector2((float)System.Math.Round(720.0 * aspect), 720f);
                hud.Size = vs;
                double u = HudLayout.Unit(new GVec2(vs.x, vs.y));
                Rect card = hud.DeathCardRect(ci, vs, u);
                double iconX = hud.HpGeometry(ci, vs, u).X0;
                string at = "at " + GV.Str((long)vs.x) + " x 720: ";
                Assert.LessOrEqual(card.xMax, iconX - 0.01 * u + 0.01, at + "the card ends 0.01u before the HP icons");
                Assert.IsTrue(card.x >= 0f && card.width >= 0.2 * u, at + "the card keeps a usable width");
            }
        }

        sealed class WatchingControls : FakeControls, IHudPlayerView
        {
            public FakeFighter Watching;
            public IFighterView SpectatingNow() => Watching != null && Watching.AliveNow ? Watching : null;
            public GDict KitAtDeath => new GDict();
            public double Shot = -99.0;
            public double LastShotTime => Shot;
            public bool CanSee(Vector3 point) => true;
            public Vector3[] GrenadeArc() => new Vector3[0];
            public Vector3 ArcNormal => Vector3.up;
        }

        [Test]
        public void TheHpBlockIsThePlayersOrTheWatchedFightersOrNobodys()
        {
            // hud_feedback_unit.gd _test_death_card's second half.
            var me = new WatchingControls();
            hud.Bind(me, arena);
            Assert.IsTrue(hud.HpSubject(out IFighterView other) && other == null, "alive: the HP block is the player's");
            me.AliveNow = false;
            hud.MatchOver = true;
            Assert.IsFalse(hud.HpSubject(out other), "dead in the break: no HP block of the dead player");
            hud.MatchOver = false;
            var foe = new FakeFighter();
            me.Watching = foe;
            Assert.IsTrue(hud.HpSubject(out other) && other == foe, "spectating the killer: the killer's HP");
            foe.HpNow = 120f;
            Assert.AreEqual("HP 120/200", hud.HpLabel(), "the label reads the watched fighter's HP");
            foe.AliveNow = false;
            Assert.IsFalse(hud.HpSubject(out other), "nobody alive to watch: no HP block");
        }

        [Test]
        public void TheHealTextHasOneDecimal()
        {
            Assert.AreEqual("2.3s", HUD.HealText(2.34));
            Assert.AreEqual("0.0s", HUD.HealText(-1.0));
            Assert.AreSame(HUD.HealText(1.5), HUD.HealText(1.5));
        }

        // ------------------------------------------------------------------ Godot's pixels

        [Test]
        public void TheMinimapsRenderIsAdjustedAsGodotsAdjustBcs()
        {
            // Godot 4.7.2: Image RGBA8 set_pixel, adjust_bcs(0.6, 1.3, 1.25), get_pixel's r8 g8 b8.
            var px = new[]
            {
                new Color32(128, 128, 128, 255), new Color32(255, 0, 0, 255), new Color32(40, 120, 200, 255),
                new Color32(255, 255, 255, 255), new Color32(0, 0, 0, 255),
            };
            HudMinimap.AdjustBcs(px, 0.6f, 1.3f, 1.25f);
            var want = new[] { new Color32(61, 61, 61, 255), new Color32(193, 0, 0, 255), new Color32(0, 55, 133, 255),
                new Color32(160, 160, 160, 255), new Color32(0, 0, 0, 255) };
            for (int i = 0; i < px.Length; i++)
                Assert.AreEqual(want[i], px[i], "pixel " + i);
        }

        /// Round the scope's tube the picture is darkened, not covered: a man who comes from the side is seen. Its middle is a marigold
        /// bead, with an enemy in it a vermilion diamond.
        [Test]
        public void ThePictureGoesOnOutsideTheScope()
        {
            player.ScopedNow = true;
            List<CanvasCall> calls = Drawn();
            List<CanvasCall> shade = calls.FindAll(c => c.Op == "draw_polygon" && ((IReadOnlyList<Vector2>)c["points"]).Count == 4
                && ((IReadOnlyList<Color>)c["colors"]).Count == 4 && Mathf.Abs(((IReadOnlyList<Color>)c["colors"])[0].a - 0.55f) < 1e-3f);
            Assert.That(shade.Count, Is.EqualTo(48));
            Assert.That(((IReadOnlyList<Color>)shade[0]["colors"]).Max(x => x.a), Is.EqualTo(0.80f).Within(1e-3f));
            Vector2 mid = hud.Size * 0.5f;
            foreach (CanvasCall c in shade)
                foreach (Vector2 p in (IReadOnlyList<Vector2>)c["points"])
                    Assert.That(Vector2.Distance(p, mid), Is.GreaterThan(0.42f * 720f), "the lens itself is clear");
            // the lens's own shading fills it and ends under the tube: no square stands round the scope
            List<CanvasCall> lens = calls.FindAll(c => c.Op.StartsWith("draw_texture_rect") && ReferenceEquals(c["texture"], HUD.LensTexture()));
            foreach (Rect r in lens.Select(c => (Rect)c["rect"]))
                foreach (Vector2 p in new[] { r.min, r.max, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMin) })
                    Assert.That(Vector2.Distance(p, mid), Is.LessThan((0.42f + 44f / 960f) * 720f), "a corner of the shading beside the tube: " + r);
            for (int i = 0; i < 360; i++)
            {
                Vector2 at = mid + new Vector2(Mathf.Cos(i), Mathf.Sin(i)) * (0.42f * 720f * (i + 0.5f) / 360f);
                CanvasCall over = lens.Find(c => ((Rect)c["rect"]).Contains(at));
                Assert.That(over, Is.Not.Null, "the lens has its shading at " + at);
                var to = (Rect)over["rect"];
                var from = (Rect)over["src_rect"];
                Vector2 px = from.min + new Vector2((at.x - to.x) / to.width * from.width, (at.y - to.y) / to.height * from.height);
                Assert.That(Vector2.Distance(px, new Vector2(128f, 128f)), Is.EqualTo(128f * (i + 0.5f) / 360f).Within(0.05f), "as far from the middle in the picture");
            }
            bool Bead(Color col) => Drawn().Exists(c => c.Op == "draw_colored_polygon" && Same((Color)c["color"], col)
                && ((IReadOnlyList<Vector2>)c["points"]).All(p => Vector2.Distance(p, mid) < 12f));
            Assert.That(Bead(UiKit.GOLD), Is.True);
            player.OnTargetNow = true;
            Assert.That(Bead(HudCross.HOT), Is.True);
            Assert.That(Bead(UiKit.GOLD), Is.False);
        }

        /// GROZA and SKS are aimed through a sight of metal: its picture stands in the middle with the first frame, a little small, whole a
        /// tenth of a second later and then at rest, with a marigold nail in it and an enemy's diamond; the 1x guns keep their light ring.
        [TestCase("groza", true)]
        [TestCase("sks", true)]
        [TestCase("ar", false)]
        public void AGunWithA2xSightIsAimedThroughIt(string gun, bool has)
        {
            player.Kit[player.CurrentNow] = gun;
            player.ScopeNow = "reddot";
            Vector2 mid = hud.Size * 0.5f;
            Rect? Picture()
            {
                CanvasCall c = Drawn().Find(x => x.Op == "draw_texture_rect" && (x["texture"] as Texture2D)?.name == "sight_2x");
                return c == null ? (Rect?)null : (Rect)c["rect"];
            }
            Assert.That(Picture(), Is.Null, "from the hip");
            player.AdsNow = true;
            Rect? first = Picture();
            Assert.That(first.HasValue, Is.EqualTo(has));
            bool Ring() => Drawn().Exists(c => c.Op == "draw_arc" && Vector2.Distance((Vector2)c["center"], mid) < 1f
                && Mathf.Abs((float)System.Convert.ToDouble(c["radius"]) - 0.11f * 720f) < 1f);
            Assert.That(Ring(), Is.EqualTo(!has), "the 1x guns' light ring");
            if (!has)
                return;
            Assert.That(first.Value.height, Is.EqualTo(0.92f * 2f * 290f / 960f * 720f).Within(0.5f));
            Assert.That(Vector2.Distance(first.Value.center, mid), Is.LessThan(0.01f));
            for (int i = 0; i < 8; i++)
                hud.Process(1f / 60f);
            Assert.That(Picture().Value.height, Is.EqualTo(2f * 290f / 960f * 720f).Within(0.01f));
            bool Shows(Color col) => Drawn().Exists(c => c.Op == "draw_colored_polygon" && Same((Color)c["color"], col)
                && ((IReadOnlyList<Vector2>)c["points"]).Any(p => Vector2.Distance(p, mid) < 8f));
            Assert.That(Shows(UiKit.GOLD), Is.True, "the nail's point in the middle");
            Assert.That(Shows(HudCross.HOT), Is.False);
            player.OnTargetNow = true;
            Assert.That(Shows(HudCross.HOT) && Shows(UiKit.GOLD), Is.True);
            player.AliveNow = false;
            Assert.That(Picture(), Is.Null, "who is down looks through nothing");
        }

        [Test]
        public void TheScopesLensIsGodotsGradientTexture()
        {
            // Godot 4.7.2's GradientTexture2D (256 px, radial): alpha bytes at (128, 128), (0, 128), (0, 0), (200, 128),
            // (220, 100), (30, 60).
            Texture2D lens = HUD.LensTexture();
            Assert.AreEqual(256, lens.width);
            int[,] at = { { 128, 128, 0 }, { 0, 128, 217 }, { 0, 0, 217 }, { 200, 128, 8 }, { 220, 100, 27 }, { 30, 60, 107 } };
            Color32[] px = lens.GetPixels32();
            for (int i = 0; i < at.GetLength(0); i++)
                Assert.AreEqual(at[i, 2], px[at[i, 1] * 256 + at[i, 0]].a, "pixel " + at[i, 0] + ", " + at[i, 1]);
        }

        // ------------------------------------------------------------------ the minimap's view

        [Test]
        public void TheMinimapShowsASmallMapWholeAndABigOneAroundThePlayer()
        {
            Assert.AreEqual(63.0, HudMinimap.ViewM(new Rect(0f, 0f, 60f, 40f)), 1e-4);
            Assert.AreEqual(HudMinimap.VIEW_M, HudMinimap.ViewM(new Rect(0f, 0f, 100f, 40f)), 1e-9);
            var mr = new Rect(0f, 0f, 100f, 40f);
            Vector2 c = HudMinimap.ViewCenter(new Vector2(1f, 30f), mr, 28.0);
            Assert.AreEqual(14f - 2.8f, c.x, 1e-4, "moved in: at most 10 % of the view off the map");
            Assert.AreEqual(26f + 2.8f, c.y, 1e-4);
        }

        [Test]
        public void TheCargoCageIsShownWholeFromTheSpawn()
        {
            // hud_feedback_unit.gd _test_minimap_whole: the arena's map_rect (MapBuilder), a 200 px minimap, spawn A.
            var mr = new Rect(-27.6f, -15.6f, 55.2f, 31.2f);
            var spawn = new Vector2(-25f, 0f);
            double vm = HudMinimap.ViewM(mr);
            Assert.That(vm, Is.InRange(55.2, 60.0), "the view is the map's long side + 5 %");
            Transform2D xf = HudMinimap.ViewXform(spawn, 0.0, 200.0, mr, false);
            Rect shown = HudMinimap.ViewWorldRect(xf, 200.0);
            Assert.IsTrue(shown.xMin <= mr.xMin && shown.yMin <= mr.yMin && shown.xMax >= mr.xMax && shown.yMax >= mr.yMax,
                "north up at the spawn: the view covers map_rect (" + shown + ")");
            Transform2D xt = HudMinimap.ViewXform(spawn, System.Math.PI * 0.5, 200.0, mr, true);
            var box = new Rect(-0.5f, -0.5f, 201f, 201f);
            Assert.IsTrue(box.Contains(xt.Xform(new Vector2(mr.xMin, mr.center.y))) && box.Contains(xt.Xform(new Vector2(mr.xMax, mr.center.y))),
                "turned at the spawn: both short walls are on the minimap");
            var big = new Rect(-100f, -100f, 200f, 200f);
            Assert.Less(Vector2.Distance(HudMinimap.ViewCenter(spawn, big, 28.0), spawn), 0.01f, "on a big map the view follows the player");
            Assert.AreEqual(HudMinimap.VIEW_M, HudMinimap.ViewM(big), "a map too big to show whole has the 120 m window");
            Assert.Less(Vector2.Distance(shown.center, mr.center), 0.01f, "the map sits in the middle of the view");
        }

        [Test]
        public void ATurnedMinimapPutsTheViewUpAndNorthUpPutsNorthUp()
        {
            var mr = new Rect(-30f, -30f, 60f, 60f);
            double yaw = 0.9;
            var forward = new Vector2((float)-System.Math.Sin(yaw), (float)-System.Math.Cos(yaw));
            Transform2D turned = HudMinimap.ViewXform(new Vector2(3f, 4f), yaw, 200.0, mr, true);
            Vector2 up = HudMinimap.ViewDir(turned, forward);
            Assert.AreEqual(0f, up.x, 1e-5);
            Assert.AreEqual(-1f, up.y, 1e-5);
            Transform2D north = HudMinimap.ViewXform(new Vector2(3f, 4f), yaw, 200.0, mr, false);
            Vector2 n = HudMinimap.ViewDir(north, new Vector2(0f, -1f));
            Assert.AreEqual(new Vector2(0f, -1f), n);
            Vector2 mid = north.Xform(mr.center);
            Assert.AreEqual(100f, mid.x, 1e-3, "a map shown whole: its centre in the middle");
            Assert.AreEqual(100f, mid.y, 1e-3);
            Rect seen = HudMinimap.ViewWorldRect(turned, 200.0);
            Transform2D inv = turned.AffineInverse();
            Assert.IsTrue(seen.Contains(inv.Xform(new Vector2(200f, 200f)) * 0.999f + seen.center * 0.001f));
        }

        [Test]
        public void Transform2DComposesAndInvertsAsGodots()
        {
            var a = new Transform2D(0.7f, new Vector2(2f, 3f), 0.1f, new Vector2(5f, -4f));
            var b = new Transform2D(-1.2f, new Vector2(0.5f, 1.5f), 0f, new Vector2(-2f, 7f));
            var p = new Vector2(1.25f, -3.5f);
            Vector2 ab = (a * b).Xform(p), seq = a.Xform(b.Xform(p));
            Assert.AreEqual(seq.x, ab.x, 1e-4);
            Assert.AreEqual(seq.y, ab.y, 1e-4);
            Vector2 back = a.AffineInverse().Xform(a.Xform(p));
            Assert.AreEqual(p.x, back.x, 1e-4);
            Assert.AreEqual(p.y, back.y, 1e-4);
        }

        [Test]
        public void TheMinimapDrawsItsStandInWithoutAnArenaAndTheCageWithOne()
        {
            var map = new HudMinimap();
            map.Place(new Rect(1000f, 20f, 200f, 200f), 0.9);
            var canvas = new RecordingCanvas(new HalfEm());
            map.DrawOn(canvas);
            Assert.AreEqual("draw_rect", canvas.Calls[0].Op);
            Assert.AreEqual(new Rect(0f, 0f, 200f, 200f), (Rect)canvas.Calls[0]["rect"], "drawn in its own space");
            canvas.Clear();
            map.Bind(hud, arena);
            map.DrawOn(canvas);
            CanvasCall cage = canvas.Calls.Find(c => c.Op == "draw_polyline" && ((IReadOnlyList<Vector2>)c["points"]).Count == 5);
            Assert.IsNotNull(cage, "the cage's outline");
            map.Dispose();
        }
    }
}
