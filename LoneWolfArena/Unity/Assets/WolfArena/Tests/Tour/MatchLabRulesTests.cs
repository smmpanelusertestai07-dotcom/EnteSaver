// The qa lane (STEP 4): MatchLabRules' unit tests, the engine-free half of MATCH LAB (tests/match_lab.gd pin 0f78631):
// its options and refusals, its lines byte for byte, the seeds of its matches, the pilot's dice (how many numbers each
// choice draws, in Godot's order: the thumb draws from the same generator), its choices (the enemy it fights, the
// knocked teammate it goes to, where it walks, the prep's pick) and a match's line. Engine-free: dotnet runs them
// (Dotnet/WolfArena.Tour.Tests, also under de-DE), Unity too (WolfArena.Tour.Tests). The numbers: MatchBookTests; the
// run itself: MatchLabTests (PlayMode).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class MatchLabRulesTests
    {
        static readonly string[] Pickable = { "ar", "smg", "shotgun", "sniper" };

        static Func<string, string> Env(params (string key, string value)[] vars)
        {
            var map = vars.ToDictionary(v => v.key, v => v.value);
            return key => map.TryGetValue(key, out string v) ? v : "";
        }

        /// <summary>A generator seeded with the first seed from 1 up whose first randf() meets `want` (the dice's cases).</summary>
        static ulong SeedWhereFirst(Func<double, bool> want)
        {
            for (ulong s = 1; s < 100000; s++)
                if (want(new Pcg32(s).Randf()))
                    return s;
            throw new InvalidOperationException("no such seed");
        }

        // ------------------------------------------------------------------ the options

        [Test]
        public void TheOptionsDefaultAsTheLabsDo()
        {
            MatchLabRules.Options o = MatchLabRules.Read(Env());
            Assert.That(o.Mode, Is.EqualTo("solo"));
            Assert.That(o.Level, Is.EqualTo(1));
            Assert.That(o.Gun, Is.EqualTo(""));
            Assert.That(o.Matches, Is.EqualTo(1));
            Assert.That(o.SeedBase, Is.EqualTo(1));
            Assert.That(o.MaxS, Is.EqualTo(900.0));
            Assert.That(o.OutPath, Is.EqualTo("user://match_lab.jsonl"));
            Assert.That(o.Trace, Is.False);
            Assert.That(MatchLabRules.BadSetup(o, Pickable), Is.False);
        }

        [Test]
        public void TheOptionsAreReadAsGodotReadsThem()
        {
            MatchLabRules.Options o = MatchLabRules.Read(Env(("LW_MATCH_MODE", " squad "), ("LW_MATCH_LEVEL", "7"), ("LW_MATCH_GUN", " smg"),
                ("LW_MATCH_MATCHES", "0"), ("LW_MATCH_SEED", " 42 "), ("LW_MATCH_MAX_S", "12.5"), ("LW_MATCH_TRACE", " 1 ")));
            Assert.That(o.Mode, Is.EqualTo("squad"), "edges stripped");
            Assert.That(o.Level, Is.EqualTo(2), "clamped to HARD");
            Assert.That(o.Gun, Is.EqualTo("smg"));
            Assert.That(o.Matches, Is.EqualTo(1), "at least one");
            Assert.That(o.SeedBase, Is.EqualTo(42));
            Assert.That(o.MaxS, Is.EqualTo(12.5));
            Assert.That(o.Trace, Is.True);
            Assert.That(MatchLabRules.Read(Env(("LW_MATCH_LEVEL", "-3"))).Level, Is.EqualTo(0), "clamped to EASY");
            Assert.That(MatchLabRules.Read(Env(("LW_MATCH_MATCHES", "three"))).Matches, Is.EqualTo(1), "int(\"three\") is 0");
            Assert.That(MatchLabRules.Read(Env(("LW_MATCH_TRACE", "yes"))).Trace, Is.False, "only 1 traces");
        }

        [Test]
        public void ABadSetupIsRefused()
        {
            Assert.That(MatchLabRules.BadSetup(MatchLabRules.Read(Env(("LW_MATCH_MODE", "duel"))), Pickable), Is.True, "no such mode");
            Assert.That(MatchLabRules.BadSetup(MatchLabRules.Read(Env(("LW_MATCH_GUN", "laser"))), Pickable), Is.True, "no gun a player picks");
            Assert.That(MatchLabRules.BadSetup(MatchLabRules.Read(Env(("LW_MATCH_GUN", "SMG"))), Pickable), Is.True, "ids are exact");
            Assert.That(MatchLabRules.BadSetup(MatchLabRules.Read(Env(("LW_MATCH_GUN", "sniper"), ("LW_MATCH_MODE", "duo"))), Pickable), Is.False);
            Assert.That(MatchLabRules.BadSetup(MatchLabRules.Read(Env(("LW_MATCH_OUT", "res://lab.jsonl"))), Pickable), Is.True,
                "the JSON lines never go into the project");
            Assert.That(MatchLabRules.BadSetup(MatchLabRules.Read(Env(("LW_MATCH_OUT", "/somewhere/lab.jsonl"))), Pickable), Is.False);
            Assert.That(MatchLabRules.BAD_SETUP_LINE, Is.EqualTo(
                "MATCH LAB: LW_MATCH_MODE solo, duo or squad; LW_MATCH_GUN a pickable gun; LW_MATCH_OUT outside the project"));
            Assert.That(MatchLabRules.CannotWriteLine("user://x.jsonl"), Is.EqualTo("MATCH LAB: cannot write user://x.jsonl"));
        }

        [Test]
        public void TheModesAreTeamSizes()
        {
            Assert.That(MatchLabRules.ModeSize("solo"), Is.EqualTo(0));
            Assert.That(MatchLabRules.ModeSize("duo"), Is.EqualTo(2));
            Assert.That(MatchLabRules.ModeSize("squad"), Is.EqualTo(4));
            Assert.Throws<KeyNotFoundException>(() => MatchLabRules.ModeSize("trio"));
        }

        // ------------------------------------------------------------------ the lines

        [Test]
        public void TheLinesAreGodots()
        {
            MatchLabRules.Options o = MatchLabRules.Read(Env(("LW_MATCH_MATCHES", "3"), ("LW_MATCH_SEED", "9")));
            Assert.That(MatchLabRules.HeaderLine(o, 2), Is.EqualTo("MATCH LAB mode=solo level=1 gun=picked matches=3 seed=9 rounds_to_win=2"));
            o.Gun = "ar";
            Assert.That(MatchLabRules.HeaderLine(o, 1), Is.EqualTo("MATCH LAB mode=solo level=1 gun=ar matches=3 seed=9 rounds_to_win=1"));
            Assert.That(MatchLabRules.DoneLine(3, 1), Is.EqualTo("MATCH LAB DONE matches=3 bad=1"));
            Assert.That(MatchLabRules.NoArenaLine(2), Is.EqualTo("MATCH 2: no arena"));
            Assert.That(MatchLabRules.WentAwayLine(0), Is.EqualTo("MATCH 0: the arena went away"));
            Assert.That(MatchLabRules.NoResultLine(1, 900.0), Is.EqualTo("MATCH 1: no result after 900 game s"));
            Assert.That(MatchLabRules.TraceLine(125, MatchLabRules.LOSES_SIGHT), Is.EqualTo("MATCH t=2.08 loses sight"));
            Assert.That(MatchLabRules.SeesWhat("Bot", 12.34, false, 187.4), Is.EqualTo("sees Bot 12.3 m, hp 187"));
            Assert.That(MatchLabRules.SeesWhat("Bot2", 3.0, true, 200.0), Is.EqualTo("sees Bot2 3.0 m (knocked), hp 200"));
            Assert.That(MatchLabRules.PressWhat("spray", true, -1.0, 2.04), Is.EqualTo("press spray crouched strafing, 2.0 deg off"));
            Assert.That(MatchLabRules.PressWhat("flick", false, 0.0, 0.0), Is.EqualTo("press flick, 0.0 deg off"));
            Assert.That(MatchLabRules.PressOverWhat(7, 2), Is.EqualTo("press over: 7 shots, 2 on the head"));
            Assert.That(MatchLabRules.HealsWhat(96.2), Is.EqualTo("heals at 96 hp"));
            Assert.That(MatchLabRules.HitByWhat("Bot", 31.0, true, 169.0), Is.EqualTo("hit by Bot for 31 (head), hp 169"));
            Assert.That(MatchLabRules.HitByWhat("Bot", 9.4, false, 0.0), Is.EqualTo("hit by Bot for 9, hp 0"));
        }

        [Test]
        public void AMatchsSeedIsTheHashOfItsSeedArray()
        {
            MatchLabRules.Options o = MatchLabRules.Read(Env(("LW_MATCH_GUN", "smg"), ("LW_MATCH_SEED", "5")));
            Assert.That(MatchLabRules.MatchSeed(o, 2), Is.EqualTo(GodotVariant.Hash(new List<object> { 5L, "solo", 1L, "smg", 2L })));
            // (Godot 4.7.2 headless: hash([5, "solo", 1, "smg", 2]) and hash([1, "solo", 1, "", 0]), the defaults' first match)
            Assert.That(MatchLabRules.MatchSeed(o, 2), Is.EqualTo(80616744L));
            Assert.That(MatchLabRules.MatchSeed(MatchLabRules.Read(Env()), 0), Is.EqualTo(1213173964L));
            Assert.That(MatchLabRules.MatchSeed(o, 0), Is.Not.EqualTo(MatchLabRules.MatchSeed(o, 1)), "each match its own numbers");
            Assert.That(MatchLabRules.MatchSeed(o, 0), Is.InRange(0L, (long)uint.MaxValue), "hash() is 32 bits");
        }

        // ------------------------------------------------------------------ the dice

        [Test]
        public void AFamilyIsPickedByItsWeightWithOneNumber()
        {
            var rng = new Pcg32(77);
            var same = new Pcg32(77);
            var seen = new Dictionary<string, int>();
            for (int i = 0; i < 2000; i++)
            {
                string fam = MatchLabRules.PickFamily(rng);
                long x = same.RandiRange(1, 100);
                string want = x <= 30 ? "spray" : x <= 50 ? "burst" : x <= 65 ? "through" : x <= 80 ? "sloppy" : x <= 90 ? "flick" : "fire_drag";
                Assert.That(fam, Is.EqualTo(want), "draw " + i);
                seen[fam] = seen.TryGetValue(fam, out int n) ? n + 1 : 1;
            }
            Assert.That(rng.State, Is.EqualTo(same.State), "one number a pick");
            Assert.That(seen.Keys, Is.EquivalentTo(MatchLabRules.WEIGHTED));
            Assert.That(seen["spray"], Is.GreaterThan(seen["flick"]));
            Assert.That(MatchLabRules.WEIGHTS.Sum(), Is.EqualTo(100));
        }

        [Test]
        public void ThePrepsGunIsDrawnOnce()
        {
            var rng = new Pcg32(3);
            var same = new Pcg32(3);
            for (int i = 0; i < 50; i++)
                Assert.That(MatchLabRules.AnyGun(rng, Pickable), Is.EqualTo(Pickable[same.Randi() % 4]));
            Assert.That(rng.State, Is.EqualTo(same.State));
        }

        [Test]
        public void TheCrouchDrawsOneNumber()
        {
            ulong low = SeedWhereFirst(x => x < 0.15);
            ulong mid = SeedWhereFirst(x => x >= 0.15 && x < 0.5);
            ulong high = SeedWhereFirst(x => x >= 0.5);
            var asked = new List<bool>();
            Func<bool, bool> setStance(bool result) => crouch =>
            {
                asked.Add(crouch);
                return result;
            };
            // standing: now and then it crouches (as far as the stance goes)
            Assert.That(MatchLabRules.CrouchDraw(new Pcg32(low), false, setStance(true)), Is.True);
            Assert.That(MatchLabRules.CrouchDraw(new Pcg32(low), false, setStance(false)), Is.False, "no room to crouch");
            Assert.That(asked, Is.EqualTo(new[] { true, true }));
            asked.Clear();
            Assert.That(MatchLabRules.CrouchDraw(new Pcg32(mid), false, setStance(true)), Is.False);
            Assert.That(asked, Is.Empty, "standing on");
            // crouched: half the time it stands up (crouched still when it cannot)
            Assert.That(MatchLabRules.CrouchDraw(new Pcg32(mid), true, setStance(true)), Is.False);
            Assert.That(MatchLabRules.CrouchDraw(new Pcg32(mid), true, setStance(false)), Is.True, "no head room");
            Assert.That(asked, Is.EqualTo(new[] { false, false }));
            asked.Clear();
            Assert.That(MatchLabRules.CrouchDraw(new Pcg32(high), true, setStance(true)), Is.True);
            Assert.That(asked, Is.Empty);
            foreach (ulong seed in new[] { low, mid, high })
            {
                foreach (bool crouched in new[] { false, true })
                {
                    var rng = new Pcg32(seed);
                    var same = new Pcg32(seed);
                    MatchLabRules.CrouchDraw(rng, crouched, c => true);
                    same.Randf();
                    Assert.That(rng.State, Is.EqualTo(same.State), "one number, seed " + seed + (crouched ? " crouched" : " standing"));
                }
            }
        }

        [Test]
        public void TheStrafeDrawsOneOrTwoNumbers()
        {
            ulong still = SeedWhereFirst(x => x < 0.35);
            var rng = new Pcg32(still);
            var same = new Pcg32(still);
            Assert.That(MatchLabRules.StrafeDraw(rng), Is.EqualTo(0.0));
            same.Randf();
            Assert.That(rng.State, Is.EqualTo(same.State), "no strafe: one number");
            ulong moving = SeedWhereFirst(x => x >= 0.35);
            rng = new Pcg32(moving);
            same = new Pcg32(moving);
            double strafe = MatchLabRules.StrafeDraw(rng);
            same.Randf();
            Assert.That(strafe, Is.EqualTo(same.Randf() < 0.5 ? 1.0 : -1.0));
            Assert.That(rng.State, Is.EqualTo(same.State), "a strafe: two numbers");
            double t = MatchLabRules.StrafeTime(rng);
            Assert.That(t, Is.EqualTo(same.RandfRange(0.35, 1.2)));
            Assert.That(t, Is.InRange(0.35, 1.2));
        }

        [Test]
        public void TheStrafeTurnsAtItsTime()
        {
            var rng = new Pcg32(11);
            var same = new Pcg32(11);
            double strafe = 0.0;
            double left = 0.01;
            Assert.That(MatchLabRules.StrafeTick(rng, ref strafe, ref left), Is.EqualTo(0.0));
            Assert.That(left, Is.EqualTo(0.01), "no strafe: no clock");
            Assert.That(rng.State, Is.EqualTo(same.State), "and no number");
            strafe = 1.0;
            left = 0.5;
            Assert.That(MatchLabRules.StrafeTick(rng, ref strafe, ref left), Is.EqualTo(1.0));
            Assert.That(left, Is.EqualTo(0.5 - MatchLabRules.TICK).Within(1e-12));
            Assert.That(rng.State, Is.EqualTo(same.State), "before its time: no number");
            left = 0.01;
            double was = strafe;
            MatchLabRules.StrafeTick(rng, ref strafe, ref left);
            Assert.That(left, Is.EqualTo(same.RandfRange(0.35, 1.2)));
            Assert.That(strafe, Is.EqualTo(same.Randf() < 0.7 ? -was : was));
            Assert.That(rng.State, Is.EqualTo(same.State), "a turn: two numbers");
        }

        [Test]
        public void TheGapsAreDrawnInTheirRanges()
        {
            var rng = new Pcg32(5);
            var same = new Pcg32(5);
            Assert.That(MatchLabRules.ReactTime(rng, false), Is.EqualTo(same.RandfRange(0.25, 0.4)));
            Assert.That(MatchLabRules.ReactTime(rng, true), Is.EqualTo(same.RandfRange(0.12, 0.2)));
            Assert.That(MatchLabRules.AimGap(rng), Is.EqualTo(same.RandfRange(0.05, 0.15)));
            Assert.That(MatchLabRules.PressGap(rng), Is.EqualTo(same.RandfRange(0.05, 0.25)));
            Assert.That(rng.State, Is.EqualTo(same.State));
        }

        // ------------------------------------------------------------------ the prep

        [Test]
        public void ThePrepPicksOnThePlayersTurns()
        {
            int asked = 0;
            Func<bool> iPick(bool mine) => () =>
            {
                asked++;
                return mine;
            };
            Assert.That(MatchLabRules.Prep("solo", 1, "smg", iPick(false)), Is.EqualTo(MatchLabRules.PrepMove.PlayerPicks));
            Assert.That(asked, Is.EqualTo(0), "a gun named: the arena is not asked whose turn it is");
            Assert.That(MatchLabRules.Prep("solo", 1, "", iPick(true)), Is.EqualTo(MatchLabRules.PrepMove.PlayerPicks));
            Assert.That(MatchLabRules.Prep("solo", 3, "", iPick(false)), Is.EqualTo(MatchLabRules.PrepMove.BotPicks));
            Assert.That(asked, Is.EqualTo(2));
            Assert.That(MatchLabRules.Prep("solo", 2, "", iPick(true)), Is.EqualTo(MatchLabRules.PrepMove.None), "even rounds: no pick");
            Assert.That(MatchLabRules.Prep("solo", 4, "ar", iPick(true)), Is.EqualTo(MatchLabRules.PrepMove.None));
            Assert.That(asked, Is.EqualTo(2));
            Assert.That(MatchLabRules.Prep("duo", 2, "", iPick(false)), Is.EqualTo(MatchLabRules.PrepMove.TeamPick));
            Assert.That(MatchLabRules.Prep("squad", 1, "ar", iPick(false)), Is.EqualTo(MatchLabRules.PrepMove.TeamPick));
            Assert.That(asked, Is.EqualTo(2));
        }

        // ------------------------------------------------------------------ the choices

        sealed class Fake
        {
            public string Name;
            public double D;
            public bool Up = true;
            public bool Seen = true;
            public bool Knocked;
            public bool Mate;
            public bool Free = true;
            public GVec3 At;

            public override string ToString() => Name;
        }

        static Fake VisibleFoe(List<Fake> all, Fake current, List<Fake> asked = null) =>
            MatchLabRules.VisibleFoe(all, current, f => f.Up, f => f.D, f =>
            {
                asked?.Add(f);
                return f.Seen;
            }, f => f.Knocked);

        [Test]
        public void ThePilotFightsTheNearestEnemyInSight()
        {
            var far = new Fake { Name = "far", D = 30.0 };
            var near = new Fake { Name = "near", D = 10.0 };
            var hidden = new Fake { Name = "hidden", D = 5.0, Seen = false };
            var dead = new Fake { Name = "dead", D = 2.0, Up = false };
            var beyond = new Fake { Name = "beyond", D = 70.5 };
            var asked = new List<Fake>();
            Assert.That(VisibleFoe(new List<Fake> { far, near, hidden, dead, beyond }, null, asked), Is.SameAs(near));
            Assert.That(asked, Is.EqualTo(new[] { far, near, hidden }), "sight is asked only of the enemies up within SEE_M");
            Assert.That(VisibleFoe(new List<Fake> { near, far }, far), Is.SameAs(far), "the one already fought while it stays in sight");
            far.Knocked = true;
            Assert.That(VisibleFoe(new List<Fake> { near, far }, far), Is.SameAs(near), "a knocked one is no longer the fight");
            near.Seen = false;
            Assert.That(VisibleFoe(new List<Fake> { near, far }, null), Is.SameAs(far), "else the nearest knocked one");
            Assert.That(VisibleFoe(new List<Fake> { near, hidden }, null), Is.Null);
            var edge = new Fake { Name = "edge", D = 70.0 };
            Assert.That(VisibleFoe(new List<Fake> { edge }, null), Is.Null, "nearer than SEE_M, strictly");
        }

        [Test]
        public void ThePilotGoesToTheNearestKnockedTeammateNobodyRevives()
        {
            var a = new Fake { Name = "a", D = 20.0, Mate = true, Knocked = true };
            var b = new Fake { Name = "b", D = 8.0, Mate = true, Knocked = true, Free = false };
            var c = new Fake { Name = "c", D = 12.0, Mate = true, Knocked = true };
            var d = new Fake { Name = "d", D = 3.0, Mate = true };
            var e = new Fake { Name = "e", D = 2.0, Knocked = true };
            var f = new Fake { Name = "f", D = 30.0, Mate = true, Knocked = true };
            Fake Mate(List<Fake> all) =>
                MatchLabRules.KnockedMate(all, x => x.Mate, x => x.Up, x => x.Knocked, x => x.Free, x => x.D);
            Assert.That(Mate(new List<Fake> { a, b, c, d, e }), Is.SameAs(c));
            Assert.That(Mate(new List<Fake> { a, f }), Is.SameAs(a));
            Assert.That(Mate(new List<Fake> { f, b, d, e }), Is.Null, "beyond REVIVE_GO_M, revived by another, up or an enemy");
        }

        [Test]
        public void ThePilotWalksIntoTheZoneThenTowardTheNearestEnemy()
        {
            var a = new Fake { Name = "a", At = new GVec3(10f, 0f, 0f) };
            var b = new Fake { Name = "b", At = new GVec3(0f, 0f, -4f) };
            var c = new Fake { Name = "c", At = new GVec3(1f, 0f, 1f), Up = false };
            var zone = new GVec3(5f, 0f, 5f);
            var all = new List<Fake> { a, b, c };
            Assert.That(MatchLabRules.RoamGoal(all, zone, false, GVec3.ZERO, f => f.Up, f => f.At), Is.EqualTo(zone));
            Assert.That(MatchLabRules.RoamGoal(all, zone, true, GVec3.ZERO, f => f.Up, f => f.At), Is.EqualTo(b.At));
            Assert.That(MatchLabRules.RoamGoal(new List<Fake> { c }, zone, true, GVec3.ZERO, f => f.Up, f => f.At), Is.EqualTo(zone));
        }

        [Test]
        public void TheWalkPassesTheCornersItReached()
        {
            var path = new List<GVec3> { new GVec3(0.1f, 0f, 0.1f), new GVec3(0.5f, 3f, -0.5f), new GVec3(4f, 0f, -3f) };
            int i = 0;
            Assert.That(MatchLabRules.NextCorner(path, ref i, GVec3.ZERO, out GVec3 to), Is.True);
            Assert.That(i, Is.EqualTo(2), "the corners within 0.8 m across (the height aside) are passed");
            Assert.That(to, Is.EqualTo(new GVec3(4f, 0f, -3f)));
            Assert.That(MatchLabRules.NextCorner(path, ref i, new GVec3(3.6f, 0f, -2.6f), out to), Is.False);
            Assert.That(i, Is.EqualTo(3));
            Assert.That(to, Is.EqualTo(GVec3.ZERO));
            i = 0;
            Assert.That(MatchLabRules.NextCorner(new List<GVec3>(), ref i, GVec3.ZERO, out _), Is.False, "no path");
        }

        [Test]
        public void TheWalkTurnsTheViewTowardTheWayAhead()
        {
            // straight ahead is -Z (yaw 0); the turn takes the short way round
            Assert.That(MatchLabRules.WalkYaw(0.0, new GVec3(0f, 0f, -5f)), Is.EqualTo(0.0));
            Assert.That(MatchLabRules.WalkYaw(0.0, new GVec3(-5f, 0f, 0f)), Is.EqualTo(0.15 * Math.PI / 2.0).Within(1e-12));
            double back = MatchLabRules.WalkYaw(3.0, new GVec3(0.5f, 0f, 5f));
            double target = Math.Atan2(-0.5, -5.0);
            Assert.That(back, Is.EqualTo(3.0 + 0.15 * GMath.AngleDifference(3.0, target)).Within(1e-12));
            Assert.That(back, Is.GreaterThan(3.0), "through PI, not back round through 0");
            Assert.That(MatchLabRules.WalkPitch(0.5), Is.EqualTo(0.45).Within(1e-12));
        }

        [Test]
        public void ARoundIsWonByTheSideWhoseScoreWentUp()
        {
            Assert.That(MatchLabRules.RoundWon(new long[] { 1, 0 }, new long[] { 0, 0 }), Is.EqualTo(1));
            Assert.That(MatchLabRules.RoundWon(new long[] { 1, 1 }, new long[] { 1, 0 }), Is.EqualTo(-1));
            Assert.That(MatchLabRules.RoundWon(new long[] { 1, 1 }, new long[] { 1, 1 }), Is.EqualTo(0), "a draw");
        }

        // ------------------------------------------------------------------ a match's line

        [Test]
        public void AMatchsLineSumsItsRow()
        {
            var book = new MatchBook();
            book.RoundBegins(0, new long[] { 0, 0 });
            book.PressStarted("sloppy");
            book.OnHit(10, "bot", false, 30.0, true, () => 170.0);
            book.OnFired();
            book.PressEnded();
            book.PressStarted("spray");
            book.OnFired();
            book.OnHit(20, "bot", false, 25.0, false, () => 145.0);
            book.OnFired();
            book.PressEnded();
            book.OnFoeDown(60, "bot", true, true, () => "smg", () => 12.0, () => false);
            book.OnHurt(30, 40.0, true, false, () => 160.0);
            book.OnPlayerDown(90, true, false, () => "ar");
            book.RoundEnds(1, 1200, new long[] { 1, 0 }, "smg", new List<object> { "ar" }, true);
            book.RoundBegins(1300, new long[] { 1, 0 });
            book.RoundEnds(2, 2400, new long[] { 1, 1 }, "ar", new List<object> { "ar" }, false);
            GDict enemies = MatchBook.Side();
            MatchBook.AddTo(enemies, 40, 10, 3, 300.5);
            GDict row = book.Row("solo", 1, "", 0, true, 62.04, 61.0, new long[] { 2, 1 },
                MatchBook.PlayerRow(3, 2, 1, 55.0, 1, 0, 0, 40.0, 0.0), MatchBook.Side(), enemies);
            Assert.That(MatchLabRules.MatchLine(row), Is.EqualTo(
                "MATCH solo level 1 #0: WON [2, 1] in 62 s (x1.02); rounds smg+ ar-; player 3 shots 2 hits 1 head (50.0 % of hits), " +
                "sloppy 1/1 with a head hit; ttk 0.83h; killed in 1.00; enemies 40 shots 10 hits 3 head (30.0 %)"));
            var none = new MatchBook();
            GDict empty = none.Row("duo", 0, "ar", 1, false, 900.0, 300.0, new long[] { 0, 0 }, MatchBook.PlayerRow(0, 0, 0, 0, 0, 0, 0, 0, 0),
                MatchBook.Side(), MatchBook.Side());
            Assert.That(MatchLabRules.MatchLine(empty), Is.EqualTo(
                "MATCH duo level 0 #1: LOST [0, 0] in 900 s (x3.00); rounds ; player 0 shots 0 hits 0 head (0.0 % of hits), " +
                "sloppy 0/0 with a head hit; ttk ; killed in ; enemies 0 shots 0 hits 0 head (0.0 %)"));
        }
    }
}
