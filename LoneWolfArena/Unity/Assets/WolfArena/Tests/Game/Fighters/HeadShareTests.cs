// Brain lane: Assets/WolfArena/Tests/Game/Fighters/HeadShareTests.cs. tests/head_share_check.gd (main 63d87e2: its aim and
// bot parts as on b2353d6), its cases on the greybox's counted match (ArenaFightFixture), ticked here one physics tick and
// one frame at a time as Godot's headless run at 60 FPS goes, the target frozen 14 m ahead (_place's first spot) or where
// the case puts it:
// - FIRE held on the body with no drag (the assist on) lands on the body and finds the head only now and then, 10 to 16 m
//   away and 20 to 25 m away (_check_no_drag and its FAR run: player.gd's own kick, Feel.OldKick; UNITY ONLY: the same with
//   the match's kick)
// - the recoil, the assist off: every shot kicks the view, a burst climbs and comes back down (_check_recoil: player.gd's own
//   kick, Feel.OldKick); UNITY ONLY: the kick is the match's, shot by shot (PlayerRecoil)
// - held FIRE follows a strafing target on the body (_check_strafe)
// - every pickable gun's first shot of a press: no drag or a tiny or short flick the body, a right-sized flick with the
//   press or just before it a drag headshot, one far over not the head (_check_first_shots); UNITY ONLY: a sniper rifle's
//   flick finds no head, the aim help leaves it alone (AimHelp)
// - random thumb drags on FIRE sorted by the travel at the first shot: too little or too much is not the head, the right
//   amount is; a flick gives at most one drag headshot and bursts after a flick to the head stay off it (_check_drags)
// - small flicks in the middle of a burst fire no drag headshot, a right-sized one fires exactly one (_check_flick_bursts)
// - close up held FIRE never leaves the body (_check_near)
// - a body lying down, side-on, its head toward the player and away: held FIRE with no drag never takes the climb under 0
//   nor the aim's line under the chest, and the shots hit (_check_prone, _place_prone; [sp-zones] its zones on the
//   lying character model's bones, the model drawn every frame: FighterBase.PlaceZonesOnBones)
// - each bot level shooting at the player (standing, then strafing) puts its level's share of its hits on the head
//   (_check_bots, BOT_HEAD)
// The player's and the bot's generators are seeded (SEED, the drags' own 20261203, 7 + level) and the clock is the
// fixture's, so each case draws the same numbers every run (Godot's frames move with the machine's load; these do not).
// The look's drags are in screen heights on Godot's 1280 x 720 view (ViewHeight; the look's rates are per screen height).
// The head zone's fit to every outfit's head (_check_head_fit, _dress, head_fit) is HeadFitTests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game.Tests
{
    public sealed class HeadShareTests : ArenaFightFixture
    {
        const double Dt = FighterMotion.Dt;

        // head_share_check.gd's constants
        const ulong SEED = 20261205;
        static readonly string[] NoDragGuns = { "ar", "ak", "smg", "groza", "bizon" };
        static readonly double[] NoDragBurstS = { 0.6, 1.0, 1.4, 1.8 };
        const int NoDragBursts = 8;
        const double NoDragHeadMin = 0.0;               // (most guns do not climb: no bullet need reach the head)
        const double NoDragHeadMax = 0.10;
        const double NoDragGunMax = 0.15;
        const double StrafeOnMin = 0.8;
        const double StrafeHeadMax = 0.10;
        const float NearM = 6f;
        static readonly double[] NearBurstS = { 1.0, 2.0 };
        const double NearHeadMax = 0.02;
        const double BotGameS = 120.0;
        const float AimM = 14f;                         // _place's first spot: 10-16 m ahead in clear view
        static readonly string[] RecoilGuns = { "groza", "m1917", "sg" };          // (the ones whose kick climbs)
        const double RecoilClimbMin = 1.0;              // deg after a second of an automatic (the single shots: 0.5 x recoil_v)
        const double RecoilLeftMax = 0.15;
        // FIRST_UP: the first shot's flicks, screen heights x the gun's assist, in the order the check tries them
        static readonly string[] FirstTrials = { "still", "tiny", "short", "flick", "before", "over" };
        static readonly double[] FirstUp = { 0.0, 0.03, 0.05, 0.16, 0.16, 0.45 };
        const int Drags = 80;
        const ulong DragSeed = 20261203;                // the drags' own generator
        const double DragShort = 0.05;                  // the thumb's travel at the first shot, x the gun's assist
        const double DragRightLo = 0.11, DragRightHi = 0.245;
        const double DragLong = 0.36;
        const double DragFirstMin = 0.75;
        const double DragMissMax = 0.1;
        const int Bursts = 12;                          // quick right-sized flicks that stop on the head, each followed by
        const double BurstS = 1.0;                      // ... s of FIRE held
        const double BurstHeadMax = 0.5;
        static readonly string[] FlickGuns = { "ar", "ak", "smg", "pistol", "sidearm" };
        const int FlickBursts = 4;                      // bursts per gun: FIRE held FlickHoldS with no drag, then Flicks small flicks
        const double FlickHoldS = 0.8;
        const int Flicks = 7;
        const double FlickGunMax = 0.2;                 // one gun's own share with the flicks
        const int FlickRightBursts = 3;                 // bursts per gun: FIRE held FlickHoldS, then one right-sized flick
        const float ViewHeight = 720f;                  // get_viewport().get_visible_rect().size.y (the project's 1280 x 720)
        const float ProneM = 10f;                       // [sp-zones] PRONE_M: how far the lying body is
        static readonly string[] ProneGuns = { "smg", "ar", "ak" };
        const double ProneLowM = 0.02;                  // the hold keeps it within a few mm; a climb under 0 took it 5-16 cm under
        const double ProneHitMin = 0.95;
        // _place_prone's angles from straight ahead (deg), in the order it tries them
        static readonly double[] ProneAngles = { 0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 135.0, -135.0, 180.0 };

        const double DegToRad = Math.PI / 180.0;       // (Player's)

        static string N(double v, string format = "F1") => v.ToString(format, CultureInfo.InvariantCulture);

        // [sp-zones] the bot's character model drawn every frame too (its AnimationTree, then its skeleton: its zones on
        // the bones, FighterBase.PlaceZonesOnBones); off (the other checks): the stand-in's zones (StandInSkeleton)
        bool drawBot;

        // [sp-zones] Every check starts with the bot's model not drawn; only the lying body's check turns it on. NUnit
        // keeps one instance of the fixture for all its tests (in name order), so without this the checks after the
        // prone one would run on the model's bones.
        [SetUp]
        public void EveryCheckStartsOnTheStandIn() => drawBot = false;

        [TearDown]
        public void TheGameAsItIs() => Feel.All(false);

        // One physics tick (the player, then the bot, as Godot's tree has them) and one frame (player.gd _process: the
        // climb's recovery and the camera)
        void Frame(Player p, Bot b)
        {
            now += Dt;
            p.Tick();
            p.SpringTick();
            b.Tick();
            p.Draw(1f, (float)Dt);
            if (drawBot)
            {
                CharacterModel m = b.Model;
                m.Animate((float)Dt);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
        }

        // at.wait(s): the frames of `s` game seconds
        void Wait(Player p, Bot b, double s)
        {
            for (double t = 0.0; t < s; t += Dt)
                Frame(p, b);
        }

        // _ready_shot: the last burst's climb gone, aimed at the chest afresh (three times: the camera moves with the aim),
        // the gun full and ready
        void ReadyShot(Player p, Bot b)
        {
            // [sp-zones] the zones are where the check asks for them: the drawn model's bones, else the stand-in's
            Assert.That(b.ZonesOnBones, Is.EqualTo(drawBot), drawBot ? "the zones on the drawn model's bones"
                : "the stand-in's zones (the bot's model not drawn in this check)");
            p.Recoil.Pitch = 0.0;
            p.Recoil.Yaw = 0.0;
            for (int k = 0; k < 3; k++)
            {
                AimAt(p, b.ChestPosition());
                Frame(p, b);
            }
            WeaponState w = p.Weapon();
            w.CancelReload();
            w.Ammo = w.Def.Mag;
            w.Cooldown = 0.0;
            w.SinceShot = 99.0;
            w.Bloom = 0.0;
            w.Burst = 0;
        }

        // The player free to fire, the bot frozen `metres` ahead taking the hits (endless_hp: they count, its HP stays)
        Bot Target(float metres)
        {
            arena.Player.HoldFire = false;
            Bot b = BotAhead(metres);
            b.EndlessHp = true;
            b.Tick();
            return b;
        }

        // FIRST_UP[trial]
        static double FirstUpOf(string trial) => FirstUp[Array.IndexOf(FirstTrials, trial)];

        // _assist_k: the gun's assist (Player._assist_strength, at most 1): the drag regions' shares of the screen scale
        // with it, so the flicks of the checks do too
        static double AssistK(Player p) => Math.Min(Math.Max(p.AssistStrength(), 0.0), 1.0);

        // An upward look drag of `up` screen heights in `parts` equal moves (y down on the screen), `sideways` across
        static Vector2 Drag(double sideways, double up, int parts) =>
            new Vector2((float)(sideways * ViewHeight / parts), (float)(-up * ViewHeight / parts));

        // _aim_camera: the camera turned to the aim of this moment (Player._sync_aim_rig: the climb on it, not the drawn
        // punch), as the player turns it before every shot and assist tick; the next frame draws the punch again
        static void AimCamera(Player p)
        {
            p.Rig.PitchAdd = p.Recoil.Pitch * DegToRad;
            p.Rig.SyncAim(p.AimYaw + p.FreeOffset.x + p.Recoil.Yaw * DegToRad, p.AimPitch + p.FreeOffset.y);
        }

        // Player._aim_angles_for(point)'s pitch: the aim's pitch that puts the camera at `camera`, the climb on it, on `point`
        static double AimPitchFor(Player p, Vector3 point, Vector3 camera)
        {
            Vector3 d = (point - camera).normalized;
            return Math.Asin(Math.Max(-1.0, Math.Min(1.0, d.y))) - p.Recoil.Pitch * DegToRad;
        }

        // _aim_height: the aim's line on `b` (the camera without the drawn punch, the climb in it): 0 the chest, 1 the head
        // band's bottom
        static double AimHeight(Player p, Bot b)
        {
            AimCamera(p);
            p.Rig.CameraRay(out Vector3 camera, out _);
            double chest = AimPitchFor(p, b.ChestPosition(), camera);
            double lo = AimPitchFor(p, b.HeadPosition() - Vector3.up * (float)FighterRules.HEAD_RADIUS, camera);
            return (p.AimPitch - chest) / Math.Max(lo - chest, 1e-5);
        }

        // _expect(ok, what): a check's verdict, gathered so a test reports every one that failed
        static void Expect(List<string> failed, bool ok, string what)
        {
            if (!ok)
                failed.Add(what);
        }

        // what a trial of _check_first_shots wants of the first shot: still, tiny, short the body (a sniper's from the hip goes
        // anywhere in its wide cone, its crosshair stays on the body: `aim`, where it was at the shot); flick, before the head (a
        // sniper's goes where the thumb took the crosshair); over not the head
        static bool FirstShotWanted(string trial, string res, bool sniper, string aim)
        {
            switch (trial)
            {
                case "flick":
                case "before":
                    return sniper ? res != "none" : res == "head";
                case "over":
                    return res == "miss" || res == "body";
                default:
                    return sniper ? res != "none" && aim == "body" : res == "body";
            }
        }

        // --- _check_bots ------------------------------------------------------------------------------------------

        [TestCase(1, 0.03, 0.24)]
        [TestCase(2, 0.08, 0.42)]
        public void ABotLevelsShareOfItsHitsOnTheHeadIsInItsBand(int level, double lo, double hi)
        {
            Player p = arena.Player;
            p.EndlessHp = true;                          // the player takes the hits, its HP stays
            arena.Rng.Seed = 7;                          // (the arena's random navigation points)
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);                              // the fight; no more arena ticks: no zone, no clock, the round goes on
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Bot b = BotAhead(14f);
            b.EndlessHp = true;
            AimAt(p, b.ChestPosition());
            b.Configure(level, p);
            b.SeedRng((ulong)(7 + level));
            int[] still = new int[2], strafe = new int[2];
            int shots = 0;
            double distSum = 0.0;
            for (double t = 0.0; t < BotGameS; t += Dt)
            {
                b.Gun().Reserve = 300;
                bool moving = t >= BotGameS * 0.5;
                p.MoveDir = moving ? new Vector2(t % 1.2 < 0.6 ? 1f : -1f, 0f) : Vector2.zero;
                int s0 = b.Stats.Shots, h0 = b.Stats.Hits, hd0 = b.Stats.Headshots;
                now += Dt;
                p.Tick();
                b.Tick();
                int[] row = moving ? strafe : still;
                row[0] += b.Stats.Hits - h0;
                row[1] += b.Stats.Headshots - hd0;
                shots += b.Stats.Shots - s0;
                distSum += (b.Stats.Shots - s0) * Vector3.Distance(b.transform.position, p.transform.position);
            }
            p.MoveDir = Vector2.zero;
            int hits = still[0] + strafe[0];
            int heads = still[1] + strafe[1];
            double share = heads / (double)Math.Max(hits, 1);
            string name = new[] { "EASY", "NORMAL", "HARD" }[level];
            Debug.Log("WolfArena test: HEAD BOT " + name + ": " + heads + " of " + hits + " hits on the head (" + N(share * 100.0, "F0")
                + " %; standing " + still[1] + "/" + still[0] + ", strafing " + strafe[1] + "/" + strafe[0] + "; " + shots
                + " shots, " + N(distSum / Math.Max(shots, 1)) + " m away on average)");
            Assert.That(hits, Is.GreaterThanOrEqualTo(40), "a " + name + " bot's hits: at least 40");
            Assert.That(share, Is.InRange(lo, hi), "a " + name + " bot's hits on the head: " + N(share * 100.0, "F0") + " % (want "
                + N(lo * 100.0, "F0") + "-" + N(hi * 100.0, "F0") + " %)");
        }

        // --- _check_no_drag ---------------------------------------------------------------------------------------

        // player.gd's own kick (Feel.OldKick): a burst climbs far enough for a head now and then.
        [TestCase(14f, "")]
        [TestCase(23f, " FAR")]
        public void HeldFireWithNoDragLandsOnTheBodyAndFindsTheHeadOnlyNowAndThen(float metres, string tag)
        {
            Feel.OldKick = true;
            NoDrag(metres, tag, NoDragHeadMin);
        }

        // The match's kick, which a burst climbs less with: the body just the same, and a head may be missing altogether.
        [TestCase(14f, " MATCH KICK")]
        [TestCase(23f, " MATCH KICK FAR")]
        public void HeldFireWithNoDragLandsOnTheBodyWithTheMatchsKick(float metres, string tag) => NoDrag(metres, tag, 0.0);

        void NoDrag(float metres, string tag, double headMin)
        {
            Player p = arena.Player;
            Bot b = Target(metres);
            p.SeedRng(SEED);
            int hits = 0, heads = 0;
            double worst = 0.0;
            string worstGun = "";
            var rows = new List<string>();
            foreach (string gun in NoDragGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.5);
                int h0 = p.Stats.Hits, hd0 = p.Stats.Headshots, s0 = p.Stats.Shots;
                for (int i = 0; i < NoDragBursts; i++)
                {
                    ReadyShot(p, b);
                    p.SetFiring(true);
                    Wait(p, b, NoDragBurstS[i % NoDragBurstS.Length]);
                    p.SetFiring(false);
                    Wait(p, b, 0.35);
                }
                int gh = p.Stats.Hits - h0, ghd = p.Stats.Headshots - hd0;
                hits += gh;
                heads += ghd;
                double gunShare = ghd / (double)Math.Max(gh, 1);
                if (gunShare >= worst)
                {
                    worst = gunShare;
                    worstGun = gun;
                }
                rows.Add(gun + " " + ghd + "/" + gh + " (" + N(gunShare * 100.0) + " %) of " + (p.Stats.Shots - s0) + " shots");
            }
            double share = heads / (double)Math.Max(hits, 1);
            Debug.Log("WolfArena test: HEAD NO DRAG" + tag + " (" + N(metres) + " m): " + heads + " of " + hits + " hits on the head ("
                + N(share * 100.0) + " %; " + string.Join(", ", rows) + ")");
            Assert.That(hits, Is.GreaterThanOrEqualTo(100), "at least 100 hits");
            Assert.That(share, Is.InRange(headMin, NoDragHeadMax), "no drag, FIRE held on the body " + N(metres, "F0")
                + " m away: " + N(share * 100.0) + " % of the hits on the head (want " + N(headMin * 100.0, "F0") + "-10 %: now and then)");
            Assert.That(worst, Is.LessThanOrEqualTo(NoDragGunMax), worstGun + "'s " + N(worst * 100.0) + " %: no gun over 15 %");
        }

        // --- _check_recoil -----------------------------------------------------------------------------------------

        // Each of RECOIL_GUNS fires for a second at the chest with the assist off (a single-shot gun as fast as it goes):
        // the punch (the view's kick, drawn only) at its highest, the climb (recoil_pitch: the camera and the bullets'
        // line) at the end of an automatic's burst (a single shot's own climb: its highest), and what is left 0.6 s after.
        [Test]
        public void TheRecoilKicksTheViewClimbsAndComesBackDownWithTheAssistOff()
        {
            Feel.OldKick = true;
            Player p = arena.Player;
            Bot b = Target(AimM);
            p.AssistOn = false;
            p.SeedRng(SEED);
            var rows = new List<string>();
            bool ok = true;
            foreach (string gun in RecoilGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                ReadyShot(p, b);
                WeaponDef d = p.Weapon().Def;
                bool auto = d.Auto;
                double punch = 0.0, peak = 0.0;
                int s0 = p.Stats.Shots;
                p.SetFiring(true);
                for (double t = 0.0; t < 1.0; t += Dt)
                {
                    Frame(p, b);
                    punch = Math.Max(punch, p.Recoil.Punch);
                    peak = Math.Max(peak, p.Recoil.Pitch);
                    if (!auto && p.Stats.Shots > s0 && p.Weapon().Cooldown <= 0.0)
                    {
                        p.SetFiring(false);              // (a single-shot gun: the next press)
                        p.SetFiring(true);
                    }
                }
                int shots = p.Stats.Shots - s0;
                double end = p.Recoil.Pitch;
                p.SetFiring(false);
                Wait(p, b, 0.6);
                double climb = auto ? end : peak;
                double wantClimb = auto ? RecoilClimbMin : 0.5 * d.RecoilV;
                double left = p.Recoil.Pitch / Math.Max(peak, 1e-3);
                bool good = shots >= 2 && punch >= 0.6 * d.RecoilV && climb >= wantClimb && left <= RecoilLeftMax;
                ok = ok && good;
                rows.Add((good ? "" : "BAD ") + gun + " " + shots + " shots: punch " + N(punch, "F2") + ", climb " + N(climb, "F2")
                    + ", " + N(left * 100.0, "F0") + " % left");
            }
            p.AssistOn = true;
            Debug.Log("WolfArena test: HEAD RECOIL (deg, the assist off): " + string.Join("; ", rows));
            Assert.That(ok, Is.True, "recoil: every shot kicks the view (punch >= 0.6 x recoil_v), a burst climbs (an automatic >= "
                + N(RecoilClimbMin) + " deg in 1 s, a single shot >= 0.5 x recoil_v) and comes back (<= " + N(RecoilLeftMax * 100.0, "F0")
                + " % left 0.6 s after): " + string.Join("; ", rows));
        }

        // Each of them as the match server has it (combat.js applyRecoil, decayRecoil), from the gun's own numbers: a shot adds
        // 0.8 of its kick to the climb, which eases at 3.5 a second for 0.08 s after it and at 9 from there; nothing kicks the
        // picture alone, and hardly anything is left 0.6 s after the burst.
        [Test]
        public void TheKickOfEveryGunIsTheMatchsOwnWithTheAssistOff()
        {
            Player p = arena.Player;
            Bot b = Target(AimM);
            p.AssistOn = false;
            p.SeedRng(SEED);
            var rows = new List<string>();
            foreach (string gun in RecoilGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                ReadyShot(p, b);
                WeaponDef d = p.Weapon().Def;
                double want = 0.0, peak = 0.0, off = 0.0, punch = 0.0, aim = p.AimPitch, kept = 0.0;
                int shots = p.Stats.Shots;
                void One()
                {
                    Frame(p, b);
                    WeaponState w = p.Weapon();
                    if (p.Stats.Shots > shots)
                    {
                        shots = p.Stats.Shots;
                        double kick = d.RecoilV * (1.0 + d.RecoilRamp * Math.Min(w.Burst, 14));
                        want += 0.8 * kick;
                        kept += 0.2 * kick * DegToRad;
                    }
                    want *= Math.Exp(-(w.SinceShot > 0.08 ? 9.0 : 3.5) * (float)Dt);     // (as the picture has its time)
                    peak = Math.Max(peak, want);
                    off = Math.Max(off, Math.Abs(p.Recoil.Pitch - want));
                    punch = Math.Max(punch, p.Recoil.Punch);
                }
                p.SetFiring(true);
                for (double t = 0.0; t < 1.0; t += Dt)
                {
                    One();
                    if (!d.Auto && t + Dt < 1.0 && p.Weapon().SinceShot < 1.0 && p.Weapon().Cooldown <= 0.0)     // (a press in the last picture shoots after it)
                    {
                        p.SetFiring(false);              // (a single-shot gun: the next press)
                        p.SetFiring(true);
                    }
                }
                p.SetFiring(false);
                int fired = shots;
                for (double t = 0.0; t < 0.6; t += Dt)
                    One();
                string row = gun + ": climb " + N(peak, "F2") + ", " + N(p.Recoil.Pitch, "F3") + " left, at most " + N(off, "E1")
                    + " off, the aim up by " + N((p.AimPitch - aim) / DegToRad, "F3");
                rows.Add(row);
                Assert.That(shots, Is.EqualTo(fired), row + ": the trigger is up");
                Assert.That(off, Is.LessThan(1e-9), row);
                Assert.That(punch, Is.Zero, row);
                Assert.That(p.AimPitch - aim, Is.EqualTo(kept).Within(1e-9), row + ": the rest of each kick stays in the aim");
                Assert.That(p.Recoil.Pitch, Is.LessThanOrEqualTo(0.03 * peak), row);
            }
            p.AssistOn = true;
            Debug.Log("WolfArena test: HEAD KICK (deg, the assist off): " + string.Join("; ", rows));
        }

        // --- _check_strafe ----------------------------------------------------------------------------------------

        [Test]
        public void HeldFireFollowsAStrafingTargetOnTheBodyNotToItsHead()
        {
            Player p = arena.Player;
            Bot b = Target(13f);
            p.SeedRng(SEED);
            Vector3 home = map.SpawnA + Vector3.right * 13f;
            Vector3 side = arena.transform.InverseTransformDirection(camera.transform.right);
            side.y = 0f;
            side = side.normalized;
            int ticks = 0, on = 0, shots = 0, hits = 0, heads = 0;
            foreach (string gun in NoDragGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                for (int i = 0; i < 3; i++)
                {
                    double phase = i * 2.1;
                    b.Place(home + side * (float)(Math.Sin(phase) * 1.5));
                    ReadyShot(p, b);
                    int s0 = p.Stats.Shots, h0 = p.Stats.Hits, hd0 = p.Stats.Headshots;
                    p.SetFiring(true);
                    for (int k = 0; k < 72; k++)
                    {
                        b.Place(home + side * (float)(Math.Sin(phase + k / 60.0 * 3.5) * 1.5));
                        Physics.SyncTransforms();
                        Frame(p, b);
                        ticks++;
                        on += p.OnTarget ? 1 : 0;
                    }
                    p.SetFiring(false);
                    shots += p.Stats.Shots - s0;
                    hits += p.Stats.Hits - h0;
                    heads += p.Stats.Headshots - hd0;
                    Wait(p, b, 0.3);
                }
            }
            b.Place(home);
            double onShare = on / (double)Math.Max(ticks, 1);
            double headShare = heads / (double)Math.Max(hits, 1);
            Debug.Log("WolfArena test: HEAD STRAFE: on the target " + N(onShare * 100.0, "F0") + " % of " + ticks + " ticks; " + shots
                + " shots, " + hits + " hits, " + heads + " on the head (" + N(headShare * 100.0) + " % of the hits)");
            Assert.That(onShare, Is.GreaterThanOrEqualTo(StrafeOnMin), "held FIRE stays on a strafing target 80 % of the time");
            Assert.That(hits, Is.GreaterThanOrEqualTo(shots / 2), "half the shots or more hit");
            Assert.That(headShare, Is.LessThanOrEqualTo(StrafeHeadMax), "at most 10 % of the hits on the head");
        }

        // --- _check_first_shots ------------------------------------------------------------------------------------

        // The first shot of a press with each pickable gun (deterministic), the flicks FIRST_UP x the gun's assist: "still"
        // (no drag), "tiny" and "short" (with the press), "flick" (4 ticks with the press: the head's middle), "before"
        // (the same flick on the look area, then FIRE the next tick), "over" (on the look area in 4 ticks, then FIRE: far
        // over the head). Only "flick" and "before" fire a drag headshot. What it hit: "head", "body", "miss" or "none".
        [Test]
        public void EachGunsFirstShotFindsTheHeadOnlyWithARightSizedFlick()
        {
            Player p = arena.Player;
            Bot b = Target(AimM);
            var game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();
            game.Settings["hold_fire_scope"] = false;   // (a sniper's press fires from the hip)
            Services.Register(game);
            p.SeedRng(SEED);
            var bad = new List<string>();
            foreach (string gun in Weapons.PICKABLE)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                double k = AssistK(p);
                var got = new List<string>();
                bool ok = true;
                foreach (string trial in FirstTrials)
                {
                    ReadyShot(p, b);
                    int s0 = p.Stats.Shots, h0 = p.Stats.Hits, hd0 = p.Stats.Headshots, d0 = p.DragShots;
                    double up = FirstUpOf(trial) * k;
                    string aim = null;                   // where the crosshair was as the shot left
                    void One()
                    {
                        Frame(p, b);
                        if (aim == null && p.Stats.Shots > s0)
                            aim = p.AimZone;
                    }
                    if (trial == "before" || trial == "over")
                    {
                        p.LookBegin();
                        for (int i = 0; i < 4; i++)
                        {
                            p.AddLook(Drag(0.0, up, 4), false, ViewHeight);
                            One();
                        }
                        p.SetFiring(true);
                    }
                    else
                    {
                        p.SetFiring(true);
                        for (int i = 0; i < 4; i++)
                        {
                            if (up > 0.0)
                                p.AddLook(Drag(0.0, up, 4), true, ViewHeight);
                            One();
                        }
                    }
                    for (int i = 0; i < 40 && p.Stats.Shots <= s0; i++)
                        One();
                    p.SetFiring(false);
                    string res = "none";
                    if (p.Stats.Shots > s0)
                        res = p.Stats.Headshots > hd0 ? "head" : (p.Stats.Hits > h0 ? "body" : "miss");
                    bool dragged = p.DragShots > d0;
                    got.Add(trial + "=" + res + (dragged ? " (drag)" : ""));
                    bool sniper = p.Weapon().Def.Class == "SNIPER";
                    bool resOk = FirstShotWanted(trial, res, sniper, aim);
                    if ((trial == "tiny" || trial == "short") && p.Weapon().Def.Pellets > 1)
                        resOk = res != "none";           // (a shell's pellets spread from the upper chest to the head by themselves)
                    if (!resOk || dragged != (!sniper && (trial == "flick" || trial == "before")))
                        ok = false;
                    Wait(p, b, 0.15);
                }
                string line = gun + " first shot (flicks x " + N(k, "F2") + "): " + string.Join(", ", got);
                Debug.Log("WolfArena test: HEAD FIRST " + (ok ? "ok " : "FAIL ") + line);
                if (!ok)
                    bad.Add(line);
            }
            Assert.That(bad, Is.Empty, "want still, tiny, short = body; flick, before = a drag headshot; over = not the head");
        }

        // --- _check_drags -------------------------------------------------------------------------------------------

        // Random upward drags on FIRE from the chest, as thumbs make them (the AR, as the check runs them): the thumb's
        // travel when the first shot leaves (a drag longer than Player.DRAG_SHOT_WINDOW is still going on then) and what
        // that shot hit. Then quick right-sized flicks that stop on the head, FIRE held on: what the bullets of each burst
        // (the flick and BURST_S after it) hit.
        [Test]
        public void ARightSizedDragFindsTheHeadTooLittleOrTooMuchDoesNotAndItIsNoLastingLock()
        {
            Player p = arena.Player;
            Bot b = Target(AimM);
            p.SetLoadout("ar");
            var rng = new Pcg32(DragSeed);
            double k = AssistK(p);
            int[] shortDrags = new int[2], proper = new int[2], longDrags = new int[2];   // drags, first shot on the head
            int[] burst = new int[3];                    // the bursts after a flick to the head: shots, hits, headshots
            int burstFirsts = 0;                         // of them, the first shot on the head
            var byTravel = new SortedDictionary<int, int[]>();   // travel band (5 % steps, x the assist) -> drags, heads
            int[] flickHeads = new int[2];               // drag headshots of all the drags, the most in one drag
            p.SeedRng(SEED);
            for (int i = 0; i < Drags; i++)
            {
                double up = rng.RandfRange(0.02, 0.7);
                double sideways = up * rng.RandfRange(-0.4, 0.4);
                int ticks = (int)rng.RandiRange(3, 30);
                ReadyShot(p, b);
                int s0 = p.Stats.Shots, hd0 = p.Stats.Headshots, d0 = p.DragShots;
                string first = "";
                double travel = 0.0;                     // screen heights the thumb went up by the first shot
                p.SetFiring(true);
                for (int t = 0; t < ticks; t++)
                {
                    p.AddLook(Drag(sideways, up, ticks), true, ViewHeight);
                    if (first == "")
                        travel += up / ticks;
                    Frame(p, b);
                    if (first == "" && p.Stats.Shots > s0)
                        first = p.Stats.Headshots > hd0 ? "head" : "other";
                }
                for (double t = 0.0; t < 0.4; t += Dt)
                {
                    Frame(p, b);
                    if (first == "" && p.Stats.Shots > s0)
                        first = p.Stats.Headshots > hd0 ? "head" : "other";
                }
                p.SetFiring(false);
                flickHeads[0] += p.DragShots - d0;
                flickHeads[1] = Math.Max(flickHeads[1], p.DragShots - d0);
                double f = Math.Max(travel - LookTurn.UP_STILL, 0.0) / k;   // (the start of a drag turns nothing yet: LookTurn)
                int band = (int)(f / 0.05);
                if (!byTravel.TryGetValue(band, out int[] row))
                    byTravel[band] = row = new int[2];
                row[0]++;
                row[1] += first == "head" ? 1 : 0;
                int[] sort = f < DragShort ? shortDrags : (f > DragLong ? longDrags : (f >= DragRightLo && f <= DragRightHi ? proper : null));
                if (sort != null)
                {
                    sort[0]++;
                    sort[1] += first == "head" ? 1 : 0;
                }
                Wait(p, b, 0.1);
            }
            // The bursts: the thumb flicks up by a right-sized amount (spread evenly over DRAG_RIGHT, x the gun's assist) in
            // 4 to 9 ticks and stops on the head; FIRE stays held BURST_S after the flick.
            p.SeedRng(SEED);
            for (int i = 0; i < Bursts; i++)
            {
                double up = (DragRightLo + (DragRightHi - DragRightLo) * ((i + 0.5) / Bursts)) * k;     // lerpf
                int ticks = 4 + i % 6;
                ReadyShot(p, b);
                int s0 = p.Stats.Shots, h0 = p.Stats.Hits, hd0 = p.Stats.Headshots, d0 = p.DragShots;
                string first = "";
                p.SetFiring(true);
                double t = 0.0;
                int n = 0;
                while (n < ticks || t < BurstS)
                {
                    if (n < ticks)
                    {
                        p.AddLook(Drag(0.0, up, ticks), true, ViewHeight);
                        n++;
                    }
                    else
                        t += Dt;
                    Frame(p, b);
                    if (first == "" && p.Stats.Shots > s0)
                        first = p.Stats.Headshots > hd0 ? "head" : "other";
                }
                p.SetFiring(false);
                flickHeads[0] += p.DragShots - d0;
                flickHeads[1] = Math.Max(flickHeads[1], p.DragShots - d0);
                burstFirsts += first == "head" ? 1 : 0;
                burst[0] += p.Stats.Shots - s0;
                burst[1] += p.Stats.Hits - h0;
                burst[2] += p.Stats.Headshots - hd0;
                Wait(p, b, 0.1);
            }
            var bands = new List<string>();
            foreach (KeyValuePair<int, int[]> e in byTravel)
                bands.Add((e.Key * 5) + "-" + (e.Key * 5 + 5) + "%: " + e.Value[1] + "/" + e.Value[0]);
            Func<int[], double> share = r => r[1] / (double)Math.Max(r[0], 1);
            double burstShare = burst[2] / (double)Math.Max(burst[1], 1);
            Debug.Log("WolfArena test: HEAD DRAGS (x " + N(k, "F2") + ", the gun's assist): the thumb's travel at the first shot under "
                + N(DragShort * 100.0, "F0") + " %: " + shortDrags[1] + " of " + shortDrags[0] + " on the head; " + N(DragRightLo * 100.0, "F0")
                + "-" + N(DragRightHi * 100.0, "F0") + " %: " + proper[1] + " of " + proper[0] + " (" + N(share(proper) * 100.0, "F0")
                + " %); over " + N(DragLong * 100.0, "F0") + " %: " + longDrags[1] + " of " + longDrags[0]);
            Debug.Log("WolfArena test: HEAD DRAGS by the travel at the first shot / the assist (first shot on the head / drags): "
                + string.Join(", ", bands));
            Debug.Log("WolfArena test: HEAD DRAGS: " + Bursts + " right-sized flicks that stop on the head, FIRE held " + N(BurstS)
                + " s after: first shot on the head " + burstFirsts + " times; " + burst[0] + " shots, " + burst[1] + " hits, " + burst[2]
                + " on the head (" + N(burstShare * 100.0, "F0") + " % of the hits); " + flickHeads[0] + " drag headshots in "
                + (Drags + Bursts) + " drags and flicks, at most " + flickHeads[1] + " in one");
            var failed = new List<string>();
            Expect(failed, shortDrags[0] >= 10 && share(shortDrags) <= DragMissMax, "too little drag stays on the body: the first shot "
                + "on the head " + N(share(shortDrags) * 100.0, "F0") + " % of " + shortDrags[0] + " drags (want at most "
                + N(DragMissMax * 100.0, "F0") + " %, of at least 10)");
            Expect(failed, proper[0] >= 10 && share(proper) >= DragFirstMin, "a right-sized drag's first shot is a headshot "
                + N(share(proper) * 100.0, "F0") + " % of " + proper[0] + " drags (want at least " + N(DragFirstMin * 100.0, "F0")
                + " %, of at least 10)");
            Expect(failed, longDrags[0] >= 10 && share(longDrags) <= DragMissMax, "too much drag goes over the head: the first shot "
                + "on the head " + N(share(longDrags) * 100.0, "F0") + " % of " + longDrags[0] + " drags (want at most "
                + N(DragMissMax * 100.0, "F0") + " %, of at least 10)");
            Expect(failed, flickHeads[1] <= 1, "a flick gives at most one drag headshot (" + flickHeads[1] + " at most)");
            Expect(failed, burst[1] >= 50 && burstShare <= BurstHeadMax, "no lasting head lock: " + N(burstShare * 100.0, "F0")
                + " % of the " + burst[1] + " hits of the bursts after a flick to the head on the head (want at most "
                + N(BurstHeadMax * 100.0, "F0") + " %, of at least 50 hits)");
            Assert.That(failed, Is.Empty);
        }

        // --- _check_flick_bursts ------------------------------------------------------------------------------------

        // In the middle of a burst: FIRE held FLICK_HOLD_S on the chest with no drag (the climb up near the head), then
        // FLICKS small flicks with FIRE still held, each in 3 ticks, one every 0.25 s, FIRST_UP tiny and short in turn (x the
        // gun's assist: too little for the head at the press); FLICK_BURSTS bursts of each of FLICK_GUNS (a single-shot gun
        // fires on while FIRE is held). None fires a drag headshot, the head's share stays in the no-drag band and no gun's
        // goes over FLICK_GUN_MAX. Then, for each gun that fires again within Player.DRAG_HEAD_WINDOW of a flick,
        // FLICK_RIGHT_BURSTS bursts of FIRE held FLICK_HOLD_S and one right-sized flick (FIRST_UP flick, in 4 ticks): each
        // fires exactly one drag headshot.
        [Test]
        public void SmallFlicksInABurstFireNoDragHeadshotAndARightSizedFlickFiresOne()
        {
            Player p = arena.Player;
            Bot b = Target(AimM);
            p.SeedRng(SEED);
            int hits = 0, heads = 0, drags = 0;
            double worst = 0.0;
            string worstGun = "";
            var rows = new List<string>();
            int[] right = new int[2];                    // the right-sized flicks in the middle of a burst: flicks, with one drag headshot
            foreach (string gun in FlickGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                double k = AssistK(p);
                int h0 = p.Stats.Hits, hd0 = p.Stats.Headshots, s0 = p.Stats.Shots, d0 = p.DragShots;
                double top = double.NegativeInfinity;
                for (int i = 0; i < FlickBursts; i++)
                {
                    ReadyShot(p, b);
                    p.SetFiring(true);
                    for (double t = 0.0; t < FlickHoldS; t += Dt)
                        Frame(p, b);
                    for (int f = 0; f < Flicks; f++)
                    {
                        double up = FirstUpOf(f % 2 == 0 ? "tiny" : "short") * k;
                        int n = 0;
                        for (double t = 0.0; t < 0.25; t += Dt)
                        {
                            if (n < 3)
                            {
                                p.AddLook(Drag(0.0, up, 3), true, ViewHeight);
                                n++;
                            }
                            Frame(p, b);
                            top = Math.Max(top, AimHeight(p, b));
                        }
                    }
                    p.SetFiring(false);
                    Wait(p, b, 0.35);
                }
                int gh = p.Stats.Hits - h0, ghd = p.Stats.Headshots - hd0;
                hits += gh;
                heads += ghd;
                drags += p.DragShots - d0;
                double gunShare = ghd / (double)Math.Max(gh, 1);
                if (gunShare >= worst)
                {
                    worst = gunShare;
                    worstGun = gun;
                }
                string row = gun + " " + ghd + "/" + gh + " (" + N(gunShare * 100.0) + " %) of " + (p.Stats.Shots - s0) + " shots, "
                    + (p.DragShots - d0) + " drag headshots, the line at most " + N(top, "F2") + " of the way to the head";
                // The right-sized flick after FLICK_HOLD_S (its bullets are not in the numbers above).
                if (p.Weapon().Def.Interval < AimAssist.DRAG_HEAD_WINDOW)
                {
                    int got = 0;
                    for (int i = 0; i < FlickRightBursts; i++)
                    {
                        ReadyShot(p, b);
                        p.SetFiring(true);
                        for (double t = 0.0; t < FlickHoldS; t += Dt)
                            Frame(p, b);
                        int d1 = p.DragShots;
                        double up = FirstUpOf("flick") * k;
                        int n = 0;
                        for (double t = 0.0; t < 0.3; t += Dt)
                        {
                            if (n < 4)
                            {
                                p.AddLook(Drag(0.0, up, 4), true, ViewHeight);
                                n++;
                            }
                            Frame(p, b);
                        }
                        p.SetFiring(false);
                        got += p.DragShots - d1 == 1 ? 1 : 0;
                        Wait(p, b, 0.35);
                    }
                    right[0] += FlickRightBursts;
                    right[1] += got;
                    row += ", a right-sized flick " + got + " of " + FlickRightBursts + " times one drag headshot";
                }
                rows.Add(row);
            }
            double share = heads / (double)Math.Max(hits, 1);
            Debug.Log("WolfArena test: HEAD FLICKS IN A BURST: " + heads + " of " + hits + " hits on the head (" + N(share * 100.0) + " %), "
                + drags + " drag headshots (" + string.Join("; ", rows) + ")");
            var failed = new List<string>();
            Expect(failed, hits >= 100 && drags == 0 && share <= NoDragHeadMax && worst <= FlickGunMax, "flicks too small for the head "
                + "in the middle of a burst: " + drags + " drag headshots (want none), " + N(share * 100.0) + " % of the " + hits
                + " hits on the head, " + worstGun + "'s " + N(worst * 100.0) + " % the most of a gun (want at most "
                + N(NoDragHeadMax * 100.0, "F0") + " %, no gun over " + N(FlickGunMax * 100.0, "F0") + " %, of at least 100 hits)");
            Expect(failed, right[0] >= FlickRightBursts && right[1] == right[0], "a right-sized flick in the middle of a burst takes "
                + "the head: " + right[1] + " of " + right[0] + " fired exactly one drag headshot (want all)");
            Assert.That(failed, Is.Empty);
        }

        // --- _check_near ------------------------------------------------------------------------------------------

        [Test]
        public void CloseUpHeldFireNeverLeavesTheBody()
        {
            Player p = arena.Player;
            Bot b = Target(NearM);
            p.SeedRng(SEED);
            int ticks = 0, off = 0, hits = 0, heads = 0;
            var rows = new List<string>();
            foreach (string gun in NoDragGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                int h0 = p.Stats.Hits, hd0 = p.Stats.Headshots;
                double top = double.NegativeInfinity;
                for (int i = 0; i < 4; i++)
                {
                    ReadyShot(p, b);
                    p.SetFiring(true);
                    for (double t = 0.0; t < NearBurstS[i % NearBurstS.Length]; t += Dt)
                    {
                        Frame(p, b);
                        ticks++;
                        off += p.AimZone == "body" ? 0 : 1;
                        top = Math.Max(top, AimHeight(p, b));
                    }
                    p.SetFiring(false);
                    Wait(p, b, 0.35);
                }
                hits += p.Stats.Hits - h0;
                heads += p.Stats.Headshots - hd0;
                rows.Add(gun + " " + (p.Stats.Headshots - hd0) + "/" + (p.Stats.Hits - h0) + ", the aim's line at most " + N(top, "F2")
                    + " of the way to the head");
            }
            double share = heads / (double)Math.Max(hits, 1);
            Debug.Log("WolfArena test: HEAD NEAR: " + heads + " of " + hits + " hits on the head (" + string.Join("; ", rows) + "); "
                + off + " of " + ticks + " ticks off the body");
            Assert.That(hits, Is.GreaterThanOrEqualTo(100), "at least 100 hits");
            Assert.That(off, Is.Zero, "6 m, no drag: the aim never leaves the body");
            Assert.That(share, Is.LessThanOrEqualTo(NearHeadMax), N(share * 100.0) + " % of the hits on the head (want at most 2 %)");
        }

        // --- _check_prone ------------------------------------------------------------------------------------------

        // _ray_hits: aimed at `point` (twice, a frame after each), the crosshair's ray (Player._shot_ray) meets `b` first;
        // `first` names what it meets ("" when it is `b`)
        bool RayHits(Player p, Bot b, Vector3 point, out string first)
        {
            for (int k = 0; k < 2; k++)
            {
                AimAt(p, point);
                Frame(p, b);
            }
            Physics.SyncTransforms();                   // (as a shot does: the zones moved since the last physics step)
            p.ShotRay(out Vector3 start, out Vector3 fwd);
            if (!p.Trace(start, fwd, 60f, Layers.HitscanMask, out RaycastHit hit))
            {
                first = "nothing";
                return false;
            }
            first = HitZone.OwnerOf(hit.collider) == b ? "" : hit.collider.name;
            return first == "";
        }

        // _place_prone: the bot lying down about PRONE_M ahead (each of PRONE_ANGLES from straight ahead in turn; the
        // greybox has no navigation mesh, so closest_nav_point's answer is the point itself), its head toward the player,
        // away or side-on (`facing`: the yaw that faces the player, and PI or PI / 2 more), 0.8 s to lie down, where the
        // player's eye and the crosshair's ray see its chest and its head. "" when placed, else why not at each angle.
        string PlaceProne(Player p, Bot b, string facing)
        {
            var why = new List<string>();
            double ahead = map.SpawnAYaw;                // (p.aim_yaw: the player at spawn A looks into the hall)
            foreach (double ang in ProneAngles)
            {
                b.TakeStance(MotionStance.Stand);
                double t = ahead + ang * DegToRad;
                b.Place(map.SpawnA + new Vector3((float)-Math.Sin(t), 0f, (float)Math.Cos(t)) * ProneM);
                Wait(p, b, 0.25);
                Vector3 toP = map.SpawnA - b.transform.localPosition;
                b.AimYaw = Math.Atan2(-toP.x, toP.z) + (facing == "away" ? Math.PI : facing == "side" ? Math.PI * 0.5 : 0.0);
                if (!b.TakeStance(MotionStance.Prone))
                {
                    why.Add(N(ang, "F0") + " deg: no room to lie down");
                    continue;
                }
                Wait(p, b, 0.8);
                Vector3 chest = b.ChestPosition(), head = b.HeadPosition();
                string no = !p.CanSee(chest) ? "the eye does not see its chest " + chest.ToString("F2")
                    : !p.CanSee(head) ? "the eye does not see its head " + head.ToString("F2")
                    : !RayHits(p, b, chest, out string first) ? "the crosshair's ray meets " + first + " first" : "";
                if (no == "")
                {
                    Debug.Log("WolfArena test: HEAD PRONE placed the target lying " + facing + " "
                        + N(Vector3.Distance(map.SpawnA, b.transform.localPosition)) + " m away, " + N(ang, "F0")
                        + " deg from straight ahead" + (why.Count > 0 ? " (" + string.Join("; ", why) + ")" : ""));
                    return "";
                }
                why.Add(N(ang, "F0") + " deg: " + no);
            }
            b.TakeStance(MotionStance.Stand);
            return string.Join("; ", why);
        }

        // A body lying down (prone, as every knocked fighter lies) PRONE_M (10 m) away, side-on, its head toward the player
        // and away (_place_prone): FIRE held on it with no drag (smg, ar, ak, three bursts of 1 s each) never takes the climb
        // under 0, never the aim's line more than PRONE_LOW_M (0.02 m) under the chest, and at least PRONE_HIT_MIN (95 %)
        // of the shots hit. [sp-zones] Its zones are the lying character model's bones (the model drawn every frame); one
        // case per facing (the check's rows), each on a fresh arena with the player's generator seeded as the check does.
        [TestCase("side")]
        [TestCase("toward")]
        [TestCase("away")]
        public void HeldFireOnABodyLyingDownNeverPullsTheLineUnderTheChest(string facing)
        {
            Player p = arena.Player;
            Bot b = Target(ProneM);
            Assert.That(b.Model, Is.Not.Null, "the bot drawn as the character model");
            drawBot = true;
            string why = PlaceProne(p, b, facing);
            Assert.That(why, Is.Empty, "found a spot " + N(ProneM, "F0") + " m ahead for a body lying " + facing + " in clear view");
            Assert.That(b.ZonesOnBones, Is.True, "the lying model's zones");
            float dist = Vector3.Distance(p.transform.position, b.transform.position);
            p.SeedRng(SEED);
            int shots = 0, hits = 0;
            double climbMin = double.PositiveInfinity;
            double low = double.PositiveInfinity;      // the aim's line over the chest at its lowest (m at the chest)
            foreach (string gun in ProneGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                int s0 = p.Stats.Shots, h0 = p.Stats.Hits;
                for (int i = 0; i < 3; i++)
                {
                    ReadyShot(p, b);
                    p.SetFiring(true);
                    for (double t = 0.0; t < 1.0; t += Dt)
                    {
                        Frame(p, b);
                        climbMin = Math.Min(climbMin, p.Recoil.Pitch);
                        AimCamera(p);
                        p.Rig.CameraRay(out Vector3 camera, out _);
                        Vector3 chest = b.ChestPosition();
                        low = Math.Min(low, (p.AimPitch - AimPitchFor(p, chest, camera)) * Vector3.Distance(camera, chest));
                    }
                    p.SetFiring(false);
                    Wait(p, b, 0.35);
                }
                shots += p.Stats.Shots - s0;
                hits += p.Stats.Hits - h0;
            }
            Debug.Log("WolfArena test: HEAD PRONE (no drag): " + facing + " " + N(dist) + " m: " + hits + " of " + shots
                + " shots hit, the climb at least " + N(climbMin, "+0.00;-0.00") + " deg, the line at least "
                + N(low, "+0.000;-0.000") + " m from the chest");
            Assert.That(climbMin, Is.GreaterThanOrEqualTo(-1e-4), "the climb never under 0");
            Assert.That(low, Is.GreaterThanOrEqualTo(-ProneLowM), "the aim's line never more than " + N(ProneLowM, "F2")
                + " m under the chest");
            Assert.That(shots, Is.GreaterThanOrEqualTo(40), "at least 40 shots");
            Assert.That(hits, Is.GreaterThanOrEqualTo(ProneHitMin * shots), "at least " + N(ProneHitMin * 100.0, "F0")
                + " % of the shots hit");
        }
    }
}
