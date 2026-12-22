// EditMode tests of the HUD's info widgets and hits (hud lane; hud.gd main: _on_hit_landed, _add_float_number,
// confirm_kill, _on_damaged, add_damage_dir, gun_alert_alpha, the HP bar's lag, hit_kind, hp_label, feed_verb,
// solo_feed_y, the kill feed's parts, _draw's texts; hud_minimap.gd's view; Image.adjust_bcs and the scope's lens as
// Godot 4.7.2 makes them, checked against its own output). The HUD has no canvas: it draws on a RecordingCanvas whose
// text is half an em wide per character.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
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
            Assert.That(PickHeader(), Is.EqualTo("PICK YOUR WEAPON"), "_last_round: an arena without last_round");
            hud.CloseWeaponPick();

            var rounds = new RoundsArena { RoundNow = 1 };          // (as the online match's: no Arena)
            hud.Bind(player, rounds);
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK FOR ROUNDS 1-2"));
            hud.CloseWeaponPick();
            rounds.RoundNow = 3;
            hud.WatchWeaponPick(guns, 10f, "Mate");
            Assert.That(PickHeader(), Is.EqualTo("WAITING FOR MATE TO PICK FOR ROUNDS 3-4"));
            hud.CloseWeaponPick();
            rounds.RoundNow = 5;
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK FOR ROUND 5"), "a pair cut short by the last round");
            hud.CloseWeaponPick();
            rounds.PracticeNow = true;
            hud.OpenWeaponPick(guns, "ar", 10f, _ => { });
            Assert.That(PickHeader(), Is.EqualTo("PICK YOUR WEAPON"), "the target dummy");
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

        // ------------------------------------------------------------------ hits

        [Test]
        public void AShotsPartsOfOneKindInOnePhysicsFrameAddUpAndARunTakesTheLanes()
        {
            var bot = new FakeFighter();
            player.Hit(bot, 30f, false, new Vector3(0f, 1f, 5f), false);
            player.Hit(bot, 25f, false, new Vector3(0f, 1.1f, 5f), false);      // the same shell's next pellet
            Assert.AreEqual(1, hud.DamageNumbers.Count);
            Assert.AreEqual(55.0, hud.DamageNumbers[0].Amount, 1e-9);
            player.Hit(bot, 40f, true, new Vector3(0f, 1.6f, 5f), false);       // the shot's head part: its own number
            Assert.AreEqual(2, hud.DamageNumbers.Count);
            Assert.AreEqual(1, hud.DamageNumbers[1].Lane, "a hit within FLOAT_RUN continues the run");
            tick++;
            hud.Process(0.1f);
            player.Hit(bot, 30f, false, new Vector3(0f, 1f, 5f), false);
            Assert.AreEqual(2, hud.DamageNumbers[2].Lane);
            hud.Process(0.5f);
            tick++;
            player.Hit(bot, 30f, false, new Vector3(0f, 1f, 5f), false);
            Assert.AreEqual(0, hud.DamageNumbers[hud.DamageNumbers.Count - 1].Lane, "past FLOAT_RUN a new run starts");
            hud.Process((float)HudHits.FLOAT_LIFE);
            Assert.AreEqual(0, hud.DamageNumbers.Count, "a number lives FLOAT_LIFE");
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

        [Test]
        public void TheMarkerShowsTheNewestOfAKillAHeadshotOrAHit()
        {
            Assert.AreEqual("", hud.HitKind());
            player.Hit(new FakeFighter(), 30f, false, Vector3.zero, false);
            Assert.AreEqual("body", hud.HitKind());
            player.Hit(new FakeFighter(), 30f, true, Vector3.zero, false);
            Assert.AreEqual("head", hud.HitKind());
            hud.Process((float)HUD.HIT_T + 0.01f);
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
            hud.Process(0.2f);
            Assert.AreEqual(200.0, HpLagDrawn(canvas), 1e-3, "held for 0.35 s after the drop");
            hud.Process(0.2f);
            Assert.AreEqual(200.0 - 200.0 * 0.6 * 0.2, HpLagDrawn(canvas), 1e-3, "then falls hp_max x 0.6 per second");
            hud.Process(0.5f);
            Assert.AreEqual(200.0 - 200.0 * 0.6 * 0.7, HpLagDrawn(canvas), 1e-3);
            hud.Process(1f);
            Assert.AreEqual(100.0, HpLagDrawn(canvas), 1e-3, "never under the HP");
        }

        // The lag bar's end, in HP: its rect (Color(0.95, 0.25, 0.2, 0.85)) after the HP fill's start.
        double HpLagDrawn(RecordingCanvas canvas)
        {
            canvas.Clear();
            hud.DrawOn(canvas);
            Rect? track = null, lag = null;
            foreach (CanvasCall c in canvas.Calls)
            {
                if (c.Op != "draw_rect")
                    continue;
                var col = (Color)c["color"];
                var r = (Rect)c["rect"];
                if (track == null && col == new Color(0f, 0f, 0f, 0.4f) && Mathf.Abs(r.center.y - 720f * 0.948f) < 0.01f)
                    track = r;
                else if (col == new Color(0.95f, 0.25f, 0.2f, 0.85f))
                    lag = r;
            }
            Assert.IsNotNull(track, "the HP bar's track");
            if (lag == null)
                return player.HpNow;
            return (lag.Value.xMax - track.Value.x) / track.Value.width * 200.0;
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
            CollectionAssert.IsSubsetOf(new[] { "WOLF  ", "Headshot  ", "BOT REX", "  (AR)" }, texts);
            hud.AddTeamFeed("A", true, "B", false, "AR", "weapon_ar", false, false, "REVIVED");
            Assert.AreEqual(3, hud.KillFeed[0].Parts.Length, "REVIVED names no gun");
            Assert.AreEqual(HUD.BLUE_TEXT, hud.KillFeed[0].Parts[0].Color);
            Assert.AreEqual(HUD.ORANGE_TEXT, hud.KillFeed[0].Parts[2].Color);
        }

        [Test]
        public void TheScoreBarHpBlockAndCentreTextAreDrawn()
        {
            arena.ScorePlayerNow = 2;
            arena.ScoreBotNow = 1;
            arena.StageLeftNow = 65f;
            hud.ShowCenter("fight!", 2f);
            List<string> texts = Texts();
            CollectionAssert.IsSubsetOf(new[] { "HP 200/200", "2", "1", "01:05", "Objective: ", "5", "FIGHT!" }, texts);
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
            CollectionAssert.IsSubsetOf(new[] { "ELIMINATED BY ", "BOT REX", "AR", "DMG ", "180" }, texts);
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
            public double LastShotTime => -99.0;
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
            Assert.AreEqual(HudMinimap.VIEW_M, HudMinimap.ViewM(big), "a map too big to show whole keeps the 28 m window");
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
