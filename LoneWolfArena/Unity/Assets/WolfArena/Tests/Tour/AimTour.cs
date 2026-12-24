// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_aim, the aim-assist checks (--autotest=aim, headless;
// tools/qa/run_checks.sh's step "aim"): a frozen bot stands 10-16 m in front of the player where both see each other
// clearly; then 1. the pull onto the body while firing, 2. a drag sweep up from the chest (the body, the head band,
// over the head), real thumbs while firing, slow and uneven thumbs, the first bullet after a drag, 3. tracking a
// strafing bot with and without assist, 4. the red crosshair, 5. red just beside the body, 6. the look response in free
// air. AIM lines, one each; exit 1 if a check failed. Tick by tick where Godot's awaits physics frames (TourTicks). The
// drags are in pixels of the canvas (player.gd add_look reads the viewport's visible height: AutoTour.ViewSize). Its
// tables, readings, verdicts and lines: AimRules (engine-free); the fighters' parts: TourGaps (TODO(combat)).
// UNITY ONLY: they are player.gd's numbers, so the run plays the ways the game had from it (Core.Rules/Combat/Feel.cs, all on).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.Tour.Tests
{
    public static class AimTour
    {
        /// <summary>The fight is waited for 300 times 0.1 s at most.</summary>
        public const int FIGHT_TRIES = 300;

        public static IEnumerator Run(AutoTour at)
        {
            Feel.All(true);
            try
            {
                IEnumerator checks = Checks(at);
                while (checks.MoveNext())
                    yield return checks.Current;
            }
            finally
            {
                Feel.All(false);
            }
        }

        static IEnumerator Checks(AutoTour at)
        {
            yield return at.GotoArena();
            Arena arena = null;
            yield return at.WaitForFight(FIGHT_TRIES, a => arena = a);
            Player p = arena.Player;
            Bot b = arena.Bot;
            b.Frozen = true;
            TourGaps.SetInvulnerable(b, true);
            TourGaps.SetInvulnerable(p, true);
            // Same gun every run (the map keeps changing).
            TourGaps.SetLoadout(p, "ar");
            TourGaps.SetLoadout(b, "ar");
            // Stand the bot 10-16 m from the player where the player's eye and gun see its head and chest and the
            // crosshair ray (from the shoulder camera) reaches both (cover moves with map work).
            bool placed = false;
            foreach (double dist in AimRules.PLACE_DISTS)
            {
                foreach (double ang in AimRules.PLACE_ANGLES)
                {
                    Vector3 dir = arena.transform.TransformDirection(GodotSpace.ToUnity(AimRules.PlaceDir(p.AimYaw, ang)));
                    b.Place(AutoTour.ClosestNavPoint(arena, p.Position + dir * (float)dist));   // (and velocity = ZERO)
                    yield return at.Wait(AimRules.PLACE_SETTLE_S);  // let it settle on the floor before judging the view
                    if (AimRules.AtDistance(Vector3.Distance(p.Position, b.Position), dist)
                        && TourGaps.CanSee(p, TourGaps.ChestPosition(b)) && TourGaps.CanSee(p, TourGaps.HeadPosition(b))
                        && TourGaps.CanSee(p, TourGaps.ChestPosition(b), TourGaps.MuzzlePosition(p))
                        && TourGaps.CanSee(p, TourGaps.HeadPosition(b), TourGaps.MuzzlePosition(p)))
                    {
                        bool chest = false;
                        bool head = false;
                        yield return at.CrosshairHits(p, b, TourGaps.ChestPosition(b), hit => chest = hit);
                        if (chest)
                            yield return at.CrosshairHits(p, b, TourGaps.HeadPosition(b), hit => head = hit);
                        if (chest && head)
                        {
                            placed = true;
                            break;
                        }
                    }
                }
                if (placed)
                    break;
            }
            at.Log(AimRules.SetupLine(Vector3.Distance(p.Position, b.Position), placed));
            yield return at.Wait(0.5);
            int fails = placed ? 0 : 1;

            // 1. pull onto the body while firing
            at.AimAt(p, TourGaps.ChestPosition(b));
            p.AimYaw += GMath.DegToRad(AimRules.PULL_OFF_DEG);
            p.SetFiring(true);
            double acquired = -1.0;
            for (int i = 0; i < AimRules.PULL_TICKS; i++)
            {
                yield return AutoTour.PhysicsFrame;
                // (a tick's state shows from the next tick on: tick 0 still shows the aim before the offset)
                acquired = AimRules.Acquire(acquired, i, i > 0 && p.CrosshairOnTarget);
            }
            p.SetFiring(false);
            at.Log(AimRules.PullLine(acquired));
            if (AimRules.PullFails(acquired))
                fails += 1;

            // 2. drag sweep from the chest in small steps: the body for a while (a small drag does not take the head),
            //    then the head band (a stop you can find, not a lock: 15-20 % of the screen), then over the head
            double vh = AutoTour.ViewSize().y;
            double stepPx = AimRules.StepPx(vh);
            yield return at.Wait(0.3);
            yield return ReAim(at, p, b);
            var zones = new List<string>();
            for (int i = 0; i < AimRules.SWEEP_TICKS; i++)
            {
                p.AddLook(new Vector2(0f, (float)-stepPx), true, (float)vh);
                yield return AutoTour.PhysicsFrame;
                zones.Add(AimRules.Zone(TourGaps.AimZone(p)));
                if (AimRules.SweepDone(zones))
                    break;
            }
            AimRules.Sweep sweep = AimRules.Analyse(zones, stepPx, vh);
            at.Log(AimRules.SweepLine(sweep));
            if (AimRules.SweepFails(sweep))
                fails += 1;
            TourGaps.SetInvulnerable(b, false);
            b.EndlessHp = true;             // hits count, HP stays

            // 2b. real thumbs while firing (AimRules.THUMBS: [name, up, sideways, zone after, drag headshot])
            var got = new List<string>();
            foreach (AimRules.ThumbCase c in AimRules.THUMBS)
            {
                yield return at.Wait(0.5);
                yield return ReAim(at, p, b);
                ReadyGun(p, AimRules.THUMB_AMMO);
                long dragged0 = TourGaps.DragShots(p);
                p.SetFiring(true);
                if (c.Name == "jitter")
                {
                    for (int i = 0; i < AimRules.JITTER_TICKS; i++)
                    {
                        (double x, double y) = AimRules.Jitter(i);
                        p.AddLook(new Vector2((float)x, (float)y), true, (float)vh);
                        yield return AutoTour.PhysicsFrame;
                    }
                }
                else
                {
                    for (int i = 0; i < AimRules.FLICK_MOVES; i++)
                    {
                        (double x, double y) = AimRules.Flick(c, vh);
                        p.AddLook(new Vector2((float)x, (float)y), true, (float)vh);
                        yield return AutoTour.PhysicsFrame;
                    }
                    yield return at.Wait(AimRules.FLICK_SETTLE_S);
                }
                string zone = TourGaps.AimZone(p);
                p.SetFiring(false);
                bool dragHit = TourGaps.DragShots(p) > dragged0;
                got.Add(AimRules.ThumbResult(c.Name, zone, dragHit));
                if (AimRules.ThumbFails(c, zone, dragHit))
                    fails += 1;
            }
            at.Log(AimRules.ThumbsLine(got));

            // 2b2. slow and uneven thumbs while firing; the height is the hold's: the crosshair less the gun's climb it
            //      lets show (Player recoil)
            var slow = new List<string>();
            foreach (AimRules.SlowCase sc in AimRules.SLOW)
            {
                yield return at.Wait(0.5);
                yield return ReAim(at, p, b);
                ReadyGun(p, AimRules.THUMB_AMMO);
                p.SetFiring(true);
                foreach (AimRules.SlowStep step in AimRules.SlowSteps(sc, vh))
                {
                    if (step.Px != 0.0)
                        p.AddLook(new Vector2(0f, (float)step.Px), true, (float)vh);
                    for (int k = 0; k < step.Ticks; k++)
                        yield return AutoTour.PhysicsFrame;
                }
                yield return at.Wait(0.5);
                string zone = TourGaps.AimZone(p);
                double height = at.AimHeight(p, b, true);
                p.SetFiring(false);
                slow.Add(AimRules.SlowResult(sc.Name, zone, height, at.AimHeight(p, b)));
                if (AimRules.SlowFails(sc, zone, height))
                    fails += 1;
            }
            at.Log(AimRules.SlowLine(slow));

            // 2c. the first bullet goes where the drag that began with the press stopped, through the head's middle
            //     (an aiming stance holds the head off to one side of the chest)
            var first = new Dictionary<string, string>(StringComparer.Ordinal);
            double sideOff = AimRules.SIDE_OFF_NONE;           // (written by the shot's hook below)
            foreach (string trial in AimRules.FIRST_TRIALS)
            {
                yield return at.Wait(0.5);
                yield return ReAim(at, p, b);                  // the camera sits on the shoulder: re-aim once it has moved
                ReadyGun(p, AimRules.FIRST_AMMO);
                ShotCount before = TourGaps.Stats(p);
                var landed = new List<string>();
                Action<IFighterView, float, bool, Vector3, bool> onHit = (target, amount, headHit, pos, killed) =>
                {
                    if (landed.Count == 0)
                        landed.Add(AimRules.Landed(headHit, pos.y - TourGaps.HeadPosition(b).y));
                };
                Action onFired = () =>
                {
                    if (trial == "drag" && sideOff >= 1.0)
                    {
                        TourGaps.ShotRay(p, out Vector3 o, out Vector3 dv);
                        sideOff = AimRules.SideOff(GodotSpace.ToGodot(o), GodotSpace.ToGodot(dv), GodotSpace.ToGodot(TourGaps.HeadPosition(b)));
                    }
                };
                p.HitLanded += onHit;
                TourGaps.ConnectFired(p, onFired);
                p.SetFiring(true);
                if (trial == "drag")
                {
                    for (int i = 0; i < AimRules.FIRST_FLICK_MOVES; i++)   // a quick flick of 14.4 % with the press
                    {
                        p.AddLook(new Vector2(0f, (float)(-AimRules.FIRST_FLICK_SHARE * vh)), true, (float)vh);
                        yield return AutoTour.PhysicsFrame;
                    }
                }
                for (int i = 0; i < AimRules.FIRST_SHOT_TICKS; i++)
                {
                    yield return AutoTour.PhysicsFrame;
                    if (TourGaps.Stats(p).Shots > before.Shots)
                        break;
                }
                first[trial] = AimRules.FirstOutcome(before, TourGaps.Stats(p));
                p.SetFiring(false);
                p.HitLanded -= onHit;
                TourGaps.DisconnectFired(p, onFired);
                if (landed.Count > 0)
                    at.Log(AimRules.LandedLine(trial, landed[0]));
            }
            at.Log(AimRules.FirstLine(first["drag"], first["still"], sideOff));
            if (AimRules.FirstFails(first["drag"], first["still"], sideOff))
                fails += 1;
            b.EndlessHp = false;
            TourGaps.SetInvulnerable(b, true);

            // 3. strafing target, with and without assist
            var on = new Dictionary<bool, double>();
            foreach (bool assist in new[] { false, true })
            {
                TourGaps.SetAssistOn(p, assist);
                yield return at.Wait(0.3);
                at.AimAt(p, TourGaps.ChestPosition(b));
                Vector3 basePos = arena.transform.InverseTransformPoint(b.Position);
                int hits = 0;
                for (int i = 0; i < AimRules.TRACK_TICKS; i++)
                {
                    // global_position = base + p.camera.global_basis.x * sin(i / 60.0 * 5.0) * 1.2
                    Vector3 across = arena.transform.InverseTransformDirection(p.Camera.transform.right);
                    b.Place(basePos + across * (float)AimRules.Strafe(i) * AimRules.STRAFE_M);
                    yield return AutoTour.PhysicsFrame;
                    if (p.CrosshairOnTarget)
                        hits += 1;
                }
                b.Place(basePos);
                on[assist] = hits / (double)AimRules.TRACK_TICKS;
            }
            at.Log(AimRules.TrackingLine(on[true], on[false]));
            if (AimRules.TrackingFails(on[true], on[false]))
                fails += 1;

            // 4. red crosshair flag
            TourGaps.SetAssistOn(p, true);
            yield return ReAim(at, p, b);                      // the camera sits on the shoulder, so re-aim once it has moved
            bool redOn = p.CrosshairOnTarget;
            p.AimYaw += GMath.DegToRad(AimRules.RED_OFF_DEG);
            yield return AutoTour.PhysicsFrame;
            yield return AutoTour.PhysicsFrame;
            bool redOff = p.CrosshairOnTarget;
            at.Log(AimRules.RedLine(redOn, redOff));
            if (AimRules.RedFails(redOn, redOff))
                fails += 1;

            // 5. red just beside the body (the crosshair's ray misses it): a shot there still hits the body
            TourGaps.SetInvulnerable(b, false);                // (hits on an invulnerable target do not count)
            b.EndlessHp = true;
            string beside = AimRules.BESIDE_NONE;
            foreach (double off in AimRules.BESIDE_OFFS)
            {
                yield return ReAim(at, p, b);
                p.AimYaw += GMath.DegToRad(off);
                yield return AutoTour.PhysicsFrame;
                yield return AutoTour.PhysicsFrame;
                if (p.CrosshairOnTarget && !TourGaps.CrosshairMeets(p, b))
                {
                    ReadyGun(p, AimRules.FIRST_AMMO);
                    long hits0 = TourGaps.Stats(p).Hits;
                    TourGaps.TryFire(p);
                    yield return AutoTour.PhysicsFrame;
                    beside = AimRules.BesideResult(off, TourGaps.Stats(p).Hits > hits0);
                    break;
                }
            }
            b.EndlessHp = false;
            TourGaps.SetInvulnerable(b, true);
            at.Log(AimRules.BesideLine(beside));
            if (AimRules.BesideFails(beside))
                fails += 1;

            // 6. the look response in free air (Player.LOOK): one stroke of each length from where the finger goes
            // down, in pixels of a 720 high screen, at the default General sensitivity; bringing the finger back to
            // where it went down turns the view back.
            TourGaps.SetAssistOn(p, false);
            GameState game = at.Game;
            long sensWas = GV.Int(game.Settings["sens_general"]);
            game.Settings["sens_general"] = GV.Int(GameState.DEFAULT_SETTINGS["sens_general"]);
            var look = new List<string>();
            bool lookOk = true;
            foreach ((double px, double deg) want in AimRules.LOOK_WANTS)
            {
                double turned = 0.0;
                double lastYaw = p.AimYaw;
                p.LookBegin();
                foreach (double step in AimRules.LookMoves(want.px, vh))   // a finger's worth of small moves
                {
                    p.AddLook(new Vector2((float)step, 0f), false, (float)vh);
                    turned += AimRules.TurnDeg(lastYaw, p.AimYaw);
                    lastYaw = p.AimYaw;
                }
                look.Add(AimRules.LookItem(want.px, turned));
                if (AimRules.LookMiss(turned, want.deg))
                    lookOk = false;
            }
            double yaw1 = p.AimYaw;
            p.LookBegin();
            p.AddLook(new Vector2((float)(AimRules.OUT_PX * vh / 720.0), 0f), false, (float)vh);   // one big move out, small ones back
            for (int i = 0; i < AimRules.BACK_MOVES; i++)
                p.AddLook(new Vector2((float)(-AimRules.BACK_PX * vh / 720.0), 0f), false, (float)vh);
            double back = AimRules.SignedTurnDeg(yaw1, p.AimYaw);
            double pitch0 = p.AimPitch;
            p.LookBegin(false, true);
            p.AddLook(new Vector2(0f, (float)(-AimRules.UP_PX * vh / 720.0)), false, (float)vh);
            double up = GMath.RadToDeg(p.AimPitch - pitch0);
            game.Settings["sens_general"] = sensWas;
            TourGaps.SetAssistOn(p, true);
            at.Log(AimRules.LookLine(look, back, up));
            if (AimRules.LookFails(lookOk, back, up))
                fails += 1;
            at.Log(AimRules.ResultLine(fails));
            at.Quit(AimRules.ExitCode(fails));
        }

        /// <summary>`for k in 3: _aim_at(p, b.chest_position()); await process_frame; await physics_frame`: aimed at the
        /// chest again until the shoulder camera has settled.</summary>
        static IEnumerator ReAim(AutoTour at, Player p, Bot b)
        {
            for (int k = 0; k < 3; k++)
            {
                at.AimAt(p, TourGaps.ChestPosition(b));
                yield return null;
                yield return AutoTour.PhysicsFrame;
            }
        }

        /// <summary>The gun made ready: p.weapon().cancel_reload(); ammo = n; cooldown = 0.0.</summary>
        static void ReadyGun(Player p, int ammo)
        {
            TourGaps.CancelReload(p);
            TourGaps.SetAmmo(p, ammo);
            TourGaps.SetCooldown(p, 0.0);
        }
    }
}
