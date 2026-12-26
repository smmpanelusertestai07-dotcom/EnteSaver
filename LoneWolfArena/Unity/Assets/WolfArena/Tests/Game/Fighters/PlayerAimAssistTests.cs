using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The aim assist and the drag headshot (combat lane STEP 2: player.gd _update_aim_assist, _update_drag_head,
    /// _drag_head_dir, add_look's drag regions, on main 041233d) against the bot 12 m ahead in the greybox's counted
    /// match, as autotest.gd's AIM checks drive Godot's: the red crosshair and the zone the crosshair is on; and FIRE's
    /// own drag from the chest over six ticks (the thumbs of "AIM thumbs"): a normal flick (0.15 of the screen) takes ONE
    /// drag headshot (the helmet's 76) and firing then holds the body; a short one (0.045) stays on the body without one.
    /// The bot takes the hits without going down (endless_hp: "hits count, HP stays"). Both ways of the help (Feel.OldHelp); then the
    /// aim help's own on the player: nothing turns the view before FIRE, FIRE turns it onto him and holds him, a tap waits for that.
    /// </summary>
    public class PlayerAimAssistTests : ArenaFightFixture
    {
        const float ViewHeight = 1280f;           // (the headless window's, as Godot's checks ran)
        const double Deg = Math.PI / 180.0;

        [TearDown]
        public void TheGamesOwnWay() => Feel.All(false);

        [Test]
        public void TheCrosshairTurnsRedOnTheBodyAndTheHead([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            SettleAimAt(p, b.ChestPosition);
            p.Tick();
            Assert.That(p.CrosshairOnTarget, Is.True, "red on the chest");
            Assert.That(p.AssistTarget, Is.SameAs(b));
            Assert.That(p.AimZone, Is.EqualTo("body"));
            Assert.That(p.CrosshairMeets(b), Is.True, "its line meets the bot");
            SettleAimAt(p, b.HeadPosition);
            p.Tick();
            Assert.That(p.AimZone, Is.EqualTo("head"));
            Assert.That(p.CrosshairOnTarget, Is.True);
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 1.2f);
            p.Tick();
            Assert.That(p.OnTarget, Is.False, "1.2 m beside it: a shot now would miss");
            Assert.That(p.CrosshairOnTarget, Is.EqualTo(!oldHelp), "red when FIRE would turn the view onto it");
            Assert.That(p.AimZone, Is.EqualTo(""));
            Assert.That(p.AssistTarget, Is.SameAs(b), "still within the help's reach (the old one's cone: 7.5 degrees at 12 m)");
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 12f);
            p.Tick();
            Assert.That(p.AssistTarget, Is.Null, "far off: no target");
            Assert.That(p.CrosshairOnTarget, Is.False);
        }

        [Test]
        public void WhileThePrepHoldsFireBackItTurnsNothing()
        {
            Player p = arena.Player;
            Bot b = BotAhead(12f);
            Assert.That(p.HoldFire, Is.True, "the prep of round 1");
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 1.2f);
            p.Tick();
            double yaw = p.AimYaw;
            p.SetFiring(true);
            for (int i = 0; i < 20; i++)
                p.Tick();
            Assert.That(p.AimYaw, Is.EqualTo(yaw));
            Assert.That(p.CrosshairOnTarget, Is.False, "FIRE catches nobody yet");
            p.HoldFire = false;                                     // the fight begins with FIRE down
            for (int i = 0; i < 20; i++)
                p.Tick();
            Assert.That(p.OnTarget, Is.True, "and he is caught");
            Assert.That(p.Stats.Hits, Is.GreaterThan(0));
        }

        [Test]
        public void OverTheHeadOfOneWhoLiesIsHisBackNotTheAir()
        {
            // he lies toward the player and a hit throws his head down: on the screen his chest is over it
            Vector3 camera = new Vector3(0.7f, 2.3f, -3.15f), chest = new Vector3(-0.05f, 0.2f, 10.1f), head = new Vector3(-0.2f, 0.15f, 9.6f);
            Vector3 fwd = (chest - camera).normalized;
            Assert.That(Player.Lies(chest, head), Is.True);
            Assert.That(Player.ZoneAt(head, 0.0, camera, fwd, true), Is.EqualTo("body"));
            Assert.That(Player.ZoneAt(head, 0.0, camera, fwd), Is.EqualTo(""), "over the head of one who stands");
            Assert.That(Player.ZoneAt(head, 0.0, camera, (head - camera).normalized, true), Is.EqualTo("head"));
            Assert.That(Player.ZoneAt(head, 0.1, camera, fwd, true), Is.EqualTo(""), "beside him");
            Assert.That(Player.Lies(new Vector3(0f, 1.1f, 10f), new Vector3(0.1f, 1.5f, 9.7f)), Is.False, "on his feet, leaning");
        }

        // autotest.gd "AIM thumbs": aimed at the chest, FIRE down, the drag over six ticks (`up` screen heights), half a
        // second on; the zone the crosshair is on then, and the drag headshots taken.
        string Thumb(Player p, Bot b, float up, out int dragShots)
        {
            SettleAimAt(p, b.ChestPosition);
            p.Tick();
            int before = p.DragShots;
            p.SetFiring(true);
            for (int i = 0; i < 6; i++)
            {
                p.AddLook(new Vector2(0f, -up * ViewHeight / 6f), true, ViewHeight);
                p.Tick();
            }
            for (int i = 0; i < 30; i++)
                p.Tick();
            string zone = p.AimZone;
            p.SetFiring(false);
            dragShots = p.DragShots - before;
            return zone;
        }

        [Test]
        public void ANormalFlickAtThePressTakesOneDragHeadshotThenFiringHoldsTheBody([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            var hits = RecordHits();
            string zone = Thumb(p, b, 0.15f, out int dragShots);
            Assert.That(dragShots, Is.EqualTo(1), "one drag headshot a flick");
            Assert.That(hits.Count(h => h.Head && h.Amount == 76f), Is.GreaterThanOrEqualTo(1), "the head through the helmet");
            Assert.That(hits[0].Head, Is.True, "the press's first shot is the drag headshot");
            Assert.That(zone, Is.EqualTo("body"), "then the body again (no lasting head lock)");
            Assert.That(p.Stats.Shots, Is.GreaterThan(1));
        }

        [Test]
        public void AShortFlickStaysOnTheBody([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            string zone = Thumb(p, b, 0.045f, out int dragShots);
            Assert.That(dragShots, Is.Zero, "too little for the head");
            Assert.That(zone, Is.EqualTo("body"));
        }

        [Test]
        public void ManualAimHasNoDragHeadshot([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            Player p = arena.Player;
            p.HoldFire = false;
            p.AssistOn = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            Thumb(p, b, 0.15f, out int dragShots);
            Assert.That(dragShots, Is.Zero);
            Assert.That(p.AssistActive(), Is.False);
            Assert.That(AimAssist.Allowed(2, false), Is.False, "Aim precision 2: fully manual");
        }

        // degrees between the crosshair and the bot's middle, to the side, as the camera sees it
        static double Beside(Player p, Bot b)
        {
            p.SpringTick();
            p.Rig.CameraRay(out Vector3 at, out Vector3 fwd);
            Vector3 d = b.ChestPosition() - at;
            return Math.Abs(GMath.Wrapf(Math.Atan2(-d.x, d.z) - Math.Atan2(-fwd.x, fwd.z), -Math.PI, Math.PI)) / Deg;
        }

        [Test]
        public void BeforeFireNothingTurnsTheViewAndFireTurnsItOntoHimAndHoldsHim()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            Vector3 home = b.transform.localPosition;
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 1f);
            p.Tick();
            double yaw = p.AimYaw, pitch = p.AimPitch;
            for (int i = 0; i < 60; i++)
            {
                b.Place(home + Vector3.forward * (3f * i / 60f));       // he walks through the crosshair
                p.Tick();
            }
            Assert.That(p.AimYaw, Is.EqualTo(yaw), "not by a hair");
            Assert.That(p.AimPitch, Is.EqualTo(pitch));

            b.Place(home);
            p.Tick();
            double off = Beside(p, b);
            Assert.That(off, Is.InRange(3.0, 5.0));
            p.SetFiring(true);
            p.Tick();
            p.Tick();
            Assert.That(1.0 - Beside(p, b) / off, Is.EqualTo(1.0 - Math.Exp(-57.0 / 30.0)).Within(0.03), "85 % of the way in a thirtieth of a second");
            for (int i = 0; i < 20; i++)
                p.Tick();
            Assert.That(p.Help.Caught, Is.SameAs(b));
            Assert.That(p.Anchor, Is.EqualTo("body"));
            Assert.That(p.Stats.Hits, Is.GreaterThan(0));
            for (int i = 0; i < 60; i++)
            {
                b.Place(home + Vector3.forward * (3f * i / 60f));
                p.Tick();
                Assert.That(p.OnTarget, Is.True, "tick " + i);
            }
            p.SetFiring(false);
            p.Tick();
            yaw = p.AimYaw;
            for (int i = 0; i < 20; i++)
            {
                b.Place(home + Vector3.forward * (3f - 3f * i / 60f));
                p.Tick();
            }
            Assert.That(p.AimYaw, Is.EqualTo(yaw), "FIRE up: free again");
        }

        [Test]
        public void WithFireDownSomebodyWhoComesOutBesideTheCrosshairIsCaughtAMomentLater()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 1f);
            var wall = new GameObject("wall (test)") { layer = Layers.World };
            wall.transform.SetParent(parent.transform, false);
            wall.transform.position = b.ChestPosition() + Vector3.left * 1f;
            wall.AddComponent<BoxCollider>().size = new Vector3(0.2f, 3f, 1f);
            Physics.SyncTransforms();
            p.SetFiring(true);
            for (int i = 0; i < 30; i++)
                p.Tick();
            Assert.That(p.Help.Caught, Is.Null, "behind the wall");
            UnityEngine.Object.DestroyImmediate(wall);
            Physics.SyncTransforms();
            for (int i = 0; i < 9; i++)
            {
                p.Tick();
                Assert.That(p.Help.Caught, Is.Null, "nobody has seen him yet");
                Assert.That(p.CrosshairOnTarget, Is.False);
            }
            for (int i = 0; i < 12; i++)
                p.Tick();
            Assert.That(p.Help.Caught, Is.SameAs(b));
            Assert.That(p.OnTarget, Is.True);
        }

        [Test]
        public void ACrosshairOnTheHeadStaysThereWhileFiring()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            SettleAimAt(p, b.HeadPosition);
            p.Tick();
            p.SetFiring(true);
            int on = 0;
            for (int i = 0; i < 60; i++)
            {
                p.Tick();
                on += p.AimZone == "head" ? 1 : 0;
            }
            Assert.That(p.Anchor, Is.EqualTo("head"));
            Assert.That(on, Is.GreaterThanOrEqualTo(57), "of 60 ticks");
            Assert.That(p.Stats.Headshots, Is.GreaterThan(p.Stats.Hits / 2));
            Assert.That(p.DragShots, Is.Zero, "by the crosshair alone");
        }

        [Test]
        public void ATapBesideHimFiresItsOneShotOnceTheCrosshairIsOnHim()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 1.2f);
            p.Tick();
            p.SetFiring(true);
            p.SetFiring(false);
            Assert.That(p.Stats.Shots, Is.Zero, "the crosshair is not on him yet");
            int ticks = 0;
            for (; ticks < 10 && p.Stats.Shots == 0; ticks++)
                p.Tick();
            Assert.That(ticks, Is.LessThanOrEqualTo(6), "a tenth of a second at most");
            Assert.That(p.Stats.Hits, Is.EqualTo(1));
            for (int i = 0; i < 20; i++)
                p.Tick();
            Assert.That(p.Stats.Shots, Is.EqualTo(1), "one tap, one shot");
        }

        [Test]
        public void InASnipersScopeTheSignIsRedWhereTheBulletHits([Values(15f, 40f, 80f)] float metres, [Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            foreach (Collider c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.gameObject.layer == Layers.World)
                    c.enabled = false;                              // (the hall is not that long)
            Player p = arena.Player;
            p.HoldFire = false;
            p.SetLoadout("sniper");
            Bot b = BotAhead(metres);
            for (int f = 0; f < 60; f++)                            // (drawn: the sign asks the man in the picture)
            {
                b.Model.Tick(GVec2.ZERO, WolfArena.Core.Rules.Motion.Stance.Stand, true, false, false, 1.0 / 60.0);
                b.Model.Animate(1f / 60f);
                b.Model.EvaluateGraph();
                b.Model.UpdateSkeleton();
            }
            Assert.That(b.ZonesOnBones, Is.True);
            Physics.SyncTransforms();
            p.ToggleAds();
            SettleAimAt(p, b.HeadPosition);
            p.Tick();
            Assert.That(p.IsScoped(), Is.True);
            Assert.That(p.CrosshairOnTarget, Is.True, "his head");
            const int Side = 24;
            const float Step = 0.025f;                              // m: 0.6 m to each side of him
            var on = new bool[2 * Side + 1];
            var hits = new bool[2 * Side + 1];
            Vector3 leg = Vector3.zero;
            foreach (float up in new[] { 0f, -0.75f })              // over his chest, and over his knees
            {
                for (int i = 0; i < on.Length; i++)
                {
                    Vector3 at = b.ChestPosition() + new Vector3(0f, up, (i - Side) * Step);
                    SettleAimAt(p, () => at);
                    p.Tick();
                    on[i] = p.CrosshairOnTarget;
                    hits[i] = p.CrosshairMeets(b);
                    if (hits[i])
                        leg = at;
                }
                Assert.That(hits, Does.Contain(true));
                Assert.That(hits, Does.Contain(false));
                for (int i = 0; i < on.Length; i++)
                {
                    string at = $"{up} m from his chest, {(i - Side) * Step:0.000} m to the side";
                    if (hits[i])
                        Assert.That(on[i], Is.True, "the bullet hits: " + at);
                    bool near = false;
                    for (int k = Math.Max(i - 2, 0); k <= Math.Min(i + 2, on.Length - 1); k++)
                        near |= hits[k];
                    if (!near)
                        Assert.That(on[i], Is.False, "it misses: " + at);
                }
            }
            // something stands before his legs: there the bullet ends
            SettleAimAt(p, () => leg);
            p.Tick();
            Assert.That(p.CrosshairOnTarget, Is.True);
            var crate = new GameObject("a crate (test)", typeof(BoxCollider)) { layer = Layers.World };
            crate.transform.SetParent(parent.transform, false);
            crate.transform.position = b.transform.position + new Vector3(-2f, 0.4f, 0f);
            crate.transform.localScale = new Vector3(0.4f, 0.8f, 4f);
            Physics.SyncTransforms();
            p.Tick();
            Assert.That(p.CrosshairMeets(b), Is.False);
            Assert.That(p.CrosshairOnTarget, Is.False, "behind a crate");
            SettleAimAt(p, b.ChestPosition);
            p.Tick();
            Assert.That(p.CrosshairOnTarget, Is.True, "over it");
            // the help's own margin beside him is what the spread asks, and the crosshair from the hip
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * (0.45f + metres * 0.01f));
            p.Tick();
            Assert.That(p.OnTarget, Is.True);
            Assert.That(p.CrosshairOnTarget, Is.False, "beside him");
            p.ToggleAds();
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * (0.45f + metres * 0.01f));
            p.Tick();
            Assert.That(p.CrosshairOnTarget, Is.True, "from the hip as ever");
        }

        [Test]
        public void ASightThatOpensTurnsOntoHimOnceAndASniperRiflesDoesNot()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            foreach (string gun in new[] { "ar", "sniper" })
            {
                p.SetLoadout(gun);
                SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 0.8f);
                p.Tick();
                double yaw = p.AimYaw, off = Beside(p, b);
                p.ToggleAds();
                for (int i = 0; i < 10; i++)
                    p.Tick();
                if (gun == "sniper")
                    Assert.That(p.AimYaw, Is.EqualTo(yaw));
                else
                    Assert.That(Beside(p, b), Is.LessThan(off * 0.1));
                yaw = p.AimYaw;
                Vector3 home = b.transform.localPosition;
                for (int i = 0; i < 20; i++)
                {
                    b.Place(home + Vector3.forward * (i / 60f));
                    p.Tick();
                }
                Assert.That(p.AimYaw, Is.EqualTo(yaw), "he walks on, the view stays");
                b.Place(home);
                p.ToggleAds();
                p.Tick();
            }
        }
    }
}
