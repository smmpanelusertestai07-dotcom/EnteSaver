// Brain lane: Assets/WolfArena/Tests/Game/Fighters/HeadShareTests.cs. tests/head_share_check.gd (main b2353d6), its bot
// and aim-assist cases on the greybox's counted match (ArenaFightFixture), ticked here one physics tick and one frame at a
// time as Godot's headless run at 60 FPS goes: each bot level shooting at the player (standing, then strafing) puts its
// level's share of its hits on the head (_check_bots, BOT_HEAD); FIRE held on the body with no drag (the assist on)
// lands on the body and finds the head only now and then, 10 to 16 m away and 20 to 25 m away (_check_no_drag and its
// FAR run), follows a strafing target on the body (_check_strafe) and close up never leaves the body (_check_near). The
// player's and the bot's generators are seeded (SEED, 7 + level) and the clock is the fixture's, so each case draws the
// same numbers every run (Godot's frames move with the machine's load; these do not). Left out: the head zone's fit
// to the mesh (_check_head_fit, _dress: TODO(chars), the character bodies) and a lying body's (_check_prone: TODO(chars),
// its zones are the lying model's bones); the recoil, first-shot, drag and flick checks are the player's (the combat
// lane's PlayerAimAssistTests hold the flick and drag basics).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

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
        const double NoDragHeadMin = 0.01;
        const double NoDragHeadMax = 0.10;
        const double NoDragGunMax = 0.15;
        const double StrafeOnMin = 0.8;
        const double StrafeHeadMax = 0.10;
        const float NearM = 6f;
        static readonly double[] NearBurstS = { 1.0, 2.0 };
        const double NearHeadMax = 0.02;
        const double BotGameS = 120.0;

        static string N(double v, string format = "F1") => v.ToString(format, CultureInfo.InvariantCulture);

        // p.rng.seed = seed (fighter.gd's own generator: the spread and the kick)
        static void SeedFighter(FighterBase f, ulong seed)
        {
            FieldInfo rng = typeof(FighterBase).GetField("rng", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(rng, Is.Not.Null, "FighterBase's generator");
            ((Pcg32)rng.GetValue(f)).Seed = seed;
        }

        // One physics tick (the player, then the bot, as Godot's tree has them) and one frame (player.gd _process: the
        // climb's recovery and the camera)
        void Frame(Player p, Bot b)
        {
            now += Dt;
            p.Tick();
            p.SpringTick();
            b.Tick();
            p.Draw(1f, (float)Dt);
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

        [TestCase(14f, "")]
        [TestCase(23f, " FAR")]
        public void HeldFireWithNoDragLandsOnTheBodyAndFindsTheHeadOnlyNowAndThen(float metres, string tag)
        {
            Player p = arena.Player;
            Bot b = Target(metres);
            SeedFighter(p, SEED);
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
            Assert.That(share, Is.InRange(NoDragHeadMin, NoDragHeadMax), "no drag, FIRE held on the body " + N(metres, "F0")
                + " m away: " + N(share * 100.0) + " % of the hits on the head (want 1-10 %: now and then)");
            Assert.That(worst, Is.LessThanOrEqualTo(NoDragGunMax), worstGun + "'s " + N(worst * 100.0) + " %: no gun over 15 %");
        }

        // --- _check_strafe ----------------------------------------------------------------------------------------

        [Test]
        public void HeldFireFollowsAStrafingTargetOnTheBodyNotToItsHead()
        {
            Player p = arena.Player;
            Bot b = Target(13f);
            SeedFighter(p, SEED);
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
                        on += p.CrosshairOnTarget ? 1 : 0;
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

        // --- _check_near ------------------------------------------------------------------------------------------

        [Test]
        public void CloseUpHeldFireNeverLeavesTheBody()
        {
            Player p = arena.Player;
            Bot b = Target(NearM);
            SeedFighter(p, SEED);
            int ticks = 0, off = 0, hits = 0, heads = 0;
            var rows = new List<string>();
            foreach (string gun in NoDragGuns)
            {
                p.SetLoadout(gun);
                Wait(p, b, 0.4);
                int h0 = p.Stats.Hits, hd0 = p.Stats.Headshots;
                for (int i = 0; i < 4; i++)
                {
                    ReadyShot(p, b);
                    p.SetFiring(true);
                    for (double t = 0.0; t < NearBurstS[i % NearBurstS.Length]; t += Dt)
                    {
                        Frame(p, b);
                        ticks++;
                        off += p.AimZone == "body" ? 0 : 1;
                    }
                    p.SetFiring(false);
                    Wait(p, b, 0.35);
                }
                hits += p.Stats.Hits - h0;
                heads += p.Stats.Headshots - hd0;
                rows.Add(gun + " " + (p.Stats.Headshots - hd0) + "/" + (p.Stats.Hits - h0));
            }
            double share = heads / (double)Math.Max(hits, 1);
            Debug.Log("WolfArena test: HEAD NEAR: " + heads + " of " + hits + " hits on the head (" + string.Join("; ", rows) + "); "
                + off + " of " + ticks + " ticks off the body");
            Assert.That(hits, Is.GreaterThanOrEqualTo(100), "at least 100 hits");
            Assert.That(off, Is.Zero, "6 m, no drag: the aim never leaves the body");
            Assert.That(share, Is.LessThanOrEqualTo(NearHeadMax), N(share * 100.0) + " % of the hits on the head (want at most 2 %)");
        }
    }
}
