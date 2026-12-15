// The qa lane (STEP 3): AimLabRules' unit tests, the engine-free half of AIM LAB (tests/aim_lab.gd pin 0f78631): its
// options and refusals, its lines byte for byte, the seeds and the order of a cell's presses, the strafing target, the
// numbers before a press, a cell's row (_summarise, _blank, _theory) and the repeat check's verdict. ThumbGoldenTests
// checks the seeds and the order against Godot's own. Engine-free: dotnet runs them (Dotnet/WolfArena.Tour.Tests, also
// under de-DE), Unity too (WolfArena.Tour.Tests). The run itself: AimLabTests (PlayMode).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class AimLabRulesTests
    {
        static readonly string[] Pickable = { "ar", "smg", "shotgun", "sniper" };

        static Func<string, string> Env(params (string key, string value)[] vars)
        {
            var map = vars.ToDictionary(v => v.key, v => v.value);
            return key => map.TryGetValue(key, out string v) ? v : "";
        }

        // ------------------------------------------------------------------ the options

        [Test]
        public void TheOptionsDefaultAsTheLabsDo()
        {
            AimLabRules.Options o = AimLabRules.Read(Env(), Pickable);
            Assert.That(o.Guns, Is.EqualTo(Pickable));
            Assert.That(o.Dists, Is.EqualTo(new[] { "5", "13", "25" }));
            Assert.That(o.Targets, Is.EqualTo(new[] { "stand", "crouch", "strafe" }));
            Assert.That(o.Assists, Is.EqualTo(new[] { "on", "off" }));
            Assert.That(o.Reps, Is.EqualTo(3));
            Assert.That(o.Gestures, Is.False);
            Assert.That(o.Kills, Is.EqualTo(2));
            Assert.That(o.SeedBase, Is.EqualTo(1));
            Assert.That(o.OutPath, Is.EqualTo("user://aim_lab.jsonl"));
            Assert.That(o.Practice, Is.False);
            Assert.That(o.Repeat, Is.False);
            Assert.That(o.Start, Is.EqualTo("chest"));
            Assert.That(AimLabRules.BadSetup(o), Is.False);
            AimLabRules.Options practice = AimLabRules.Read(Env(("LW_LAB_PRACTICE", "1"), ("LW_LAB_GESTURES", "1")), Pickable);
            Assert.That(practice.Start, Is.EqualTo("look"), "the practice starts with a look drag");
            Assert.That(practice.Kills, Is.EqualTo(0), "gestures: no kills unless asked");
        }

        [Test]
        public void TheOptionsAreReadAsGodotReadsThem()
        {
            AimLabRules.Options o = AimLabRules.Read(Env(("LW_LAB_GUNS", " smg,,sniper "), ("LW_LAB_DISTS", "13, 7"),
                ("LW_LAB_REPS", "0"), ("LW_LAB_KILLS", "-4"), ("LW_LAB_SEED", " 77 "), ("LW_LAB_TARGETS", "stand, ,strafe")), Pickable);
            Assert.That(o.Guns, Is.EqualTo(new[] { "smg", "sniper" }), "split at commas, no empty parts, edges stripped");
            Assert.That(o.Dists, Is.EqualTo(new[] { "13", "7" }));
            Assert.That(o.Targets, Is.EqualTo(new[] { "stand", "", "strafe" }), "a blank part is no empty part: stripped after");
            Assert.That(o.Reps, Is.EqualTo(1), "at least one");
            Assert.That(o.Kills, Is.EqualTo(0));
            Assert.That(o.SeedBase, Is.EqualTo(77));
            Assert.That(AimLabRules.Read(Env(("LW_LAB_REPS", "two")), Pickable).Reps, Is.EqualTo(1), "int(\"two\") is 0");
        }

        [Test]
        public void ABadSetupIsRefused()
        {
            Assert.That(AimLabRules.BadSetup(AimLabRules.Read(Env(("LW_LAB_OUT", "res://lab.jsonl")), Pickable)), Is.True,
                "the JSON lines never go into the project");
            Assert.That(AimLabRules.BadSetup(AimLabRules.Read(Env(("LW_LAB_START", "head")), Pickable)), Is.True);
            Assert.That(AimLabRules.BadSetup(AimLabRules.Read(Env(("LW_LAB_GUNS", ",")), Pickable)), Is.True, "no gun");
            Assert.That(AimLabRules.BAD_SETUP_LINE, Is.EqualTo(
                "AIM LAB: LW_LAB_OUT must be outside the project, LW_LAB_START chest, look or upper, LW_LAB_GUNS a gun"));
        }

        [Test]
        public void WhatTheLabDoesNotKnowIsNamed()
        {
            AimLabRules.Options o = AimLabRules.Read(Env(("LW_LAB_GUNS", "ar,laser"), ("LW_LAB_DISTS", "13,0,far"),
                ("LW_LAB_TARGETS", "stand,prone"), ("LW_LAB_ASSIST", "on,maybe")), Pickable);
            string line = AimLabRules.UnknownLine(o, g => Pickable.Contains(g), new[] { "ar", "smg", "knife" });
            Assert.That(line, Is.EqualTo("AIM LAB: no gun laser, distance 0, distance far, target prone, assist maybe " +
                                         "(LW_LAB_GUNS takes weapon ids: ar,smg,knife; LW_LAB_DISTS metres; " +
                                         "LW_LAB_TARGETS stand,crouch,strafe; LW_LAB_ASSIST on, off)"));
            o.Practice = true;
            Assert.That(AimLabRules.UnknownLine(o, g => Pickable.Contains(g), Pickable), Does.Not.Contain("distance"),
                "the practice has no distances");
            AimLabRules.Options good = AimLabRules.Read(Env(), Pickable);
            Assert.That(AimLabRules.UnknownLine(good, g => Pickable.Contains(g), Pickable), Is.Null);
        }

        // ------------------------------------------------------------------ the lines

        [Test]
        public void TheLinesAreTheLabsByteForByte()
        {
            AimLabRules.Options o = AimLabRules.Read(Env(("LW_LAB_GUNS", "smg"), ("LW_LAB_REPEAT", "1")), Pickable);
            Assert.That(AimLabRules.HeaderLine(o, o.Targets, 2400, 1280), Is.EqualTo(
                "AIM LAB guns=smg dists=5,13,25 targets=stand,crouch,strafe assist=on,off reps=3 kills=2 seed=1 start=chest " +
                "practice=false gestures=false repeat=true screen 2400x1280"));
            o.Practice = true;
            Assert.That(AimLabRules.HeaderLine(o, new[] { "stand" }, 1280, 1280), Does.Contain(" dists=dummy targets=stand "));
            Assert.That(AimLabRules.NavLateLine(), Is.EqualTo("AIM LAB: the navigation map was not ready after 60 s"));
            Assert.That(AimLabRules.NavReadyLine(1234), Is.EqualTo("AIM LAB the navigation map was ready (waited 1234 ms)"));
            Assert.That(AimLabRules.NoSpotLine(25.0), Is.EqualTo("AIM LAB: no clear spot 25 m ahead"));
            Assert.That(AimLabRules.PlacedLine(12.74, 13.0), Is.EqualTo("AIM LAB placed the target 12.7 m away (wanted 13)"));
            Assert.That(AimLabRules.DummyLine(10.04, new GVec3(1.26f, 0f, -9.43f), new GVec3(0f, 0f, 0.5f)), Is.EqualTo(
                "AIM LAB the target dummy stands 10.0 m away (at (1.3, 0.0, -9.400001), the player at (0.0, 0.0, 0.5))"),
                "(as Godot 4.7.2 prints it: snapped in float32)");
            Assert.That(AimLabRules.PracticeDist(9.6), Is.EqualTo("10"));
            Assert.That(AimLabRules.DoneLine(12, 1, false, 0, 0), Is.EqualTo("AIM LAB DONE cells=12 bad=1"));
            Assert.That(AimLabRules.DoneLine(4, 0, true, 4, 0), Is.EqualTo("AIM LAB DONE cells=4 bad=0 repeats=4 mismatched=0"));
            Assert.That(AimLabRules.CannotWriteLine("/nowhere/x.jsonl"), Is.EqualTo("AIM LAB: cannot write /nowhere/x.jsonl"));
        }

        // ------------------------------------------------------------------ the seeds and the order

        [Test]
        public void EachPressIsSeededFromItsCellAndNumber()
        {
            Assert.That(AimLabRules.CellSeed(1, "ar", "5", "stand", "on"), Is.EqualTo(4287662280L));
            Assert.That(AimLabRules.PressSeed(12345, 0), Is.EqualTo(811254935L));
            Assert.That(AimLabRules.StrafeSeed(12345, 0), Is.EqualTo(1972658279L));
            long cell = AimLabRules.CellSeed(1, "smg", "13", "strafe", "off");
            var seeds = new HashSet<long> { AimLabRules.PressSeed(cell, 0), AimLabRules.PressSeed(cell, 1), AimLabRules.StrafeSeed(cell, 0),
                AimLabRules.RunSeed(cell, 0), AimLabRules.SpreadSeed(cell, 0) };
            Assert.That(seeds.Count, Is.EqualTo(5), "each its own numbers");
        }

        [Test]
        public void ACellsPressesAreEveryFamilyRepsTimesShuffled()
        {
            List<string> order = AimLabRules.Order(new Pcg32(42), false, 3);
            Assert.That(order.Count, Is.EqualTo(ThumbCore.FAMILIES.Count * 3 + 3), "the sloppy drags twice as often");
            Assert.That(order.Count(f => f == "sloppy"), Is.EqualTo(6));
            Assert.That(order.Count(f => f == "tap"), Is.EqualTo(3));
            Assert.That(order, Is.Not.EqualTo(order.OrderBy(f => ThumbCore.FAMILIES.IndexOf(f)).ToList()), "shuffled");
            Assert.That(AimLabRules.Order(new Pcg32(42), false, 3), Is.EqualTo(order), "the same seed, the same order");
            List<string> gestures = AimLabRules.Order(new Pcg32(42), true, 2);
            Assert.That(gestures.Count, Is.EqualTo(ThumbCore.GESTURES.Count * 2));
        }

        // ------------------------------------------------------------------ the target

        [Test]
        public void AStrafingTargetStartsAtASeededPointOfItsRun()
        {
            var side = new GVec3(1f, 0f, 0f);
            var spot = new GVec3(2f, 0.5f, -13f);
            var strafe = new AimLabRules.Strafe();
            var rng = new Pcg32(11);
            GVec3 stand = strafe.Reset(rng, "stand", spot, side, p => p);
            Assert.That(stand, Is.EqualTo(spot), "standing: on its spot");
            Assert.That(strafe.Dir, Is.EqualTo(1.0).Or.EqualTo(-1.0));
            Assert.That(strafe.Left, Is.EqualTo(0.0));
            GVec3 run = strafe.Reset(new Pcg32(11), "strafe", spot, side, p => p);
            Assert.That(run.z, Is.EqualTo(spot.z));
            Assert.That(Math.Abs(run.x - spot.x), Is.LessThanOrEqualTo(AimLabRules.STRAFE_M + 1e-6));
            Assert.That(strafe.Reset(new Pcg32(11), "strafe", spot, side, p => p), Is.EqualTo(run), "seeded");
            GVec3 off = strafe.Reset(new Pcg32(11), "strafe", spot, side, p => p + new GVec3(0f, 0.5f, 0f));
            Assert.That(off, Is.EqualTo(spot), "no floor there on its own level: its spot");
            GVec3 away = strafe.Reset(new Pcg32(11), "strafe", spot, side, p => p + new GVec3(0.4f, 0f, 0f));
            Assert.That(away, Is.EqualTo(spot), "the floor 0.4 m off: its spot");
        }

        [Test]
        public void AStrafingTargetRunsSideToSideWithinItsRun()
        {
            var side = new GVec3(0f, 0f, 1f);
            var strafe = new AimLabRules.Strafe();
            var rng = new Pcg32(5);
            strafe.Drive(rng, 0.0, side, 4.6, 1.0, out double vx, out double vz);
            Assert.That(strafe.Left, Is.InRange(0.35 - AimLabRules.TICK, 1.2));
            Assert.That(vx, Is.EqualTo(0.0));
            Assert.That(Math.Abs(vz), Is.EqualTo(4.6 + 38.0 / 60.0).Within(1e-5), "the run's speed and what a frozen fighter loses");
            strafe.Drive(rng, AimLabRules.STRAFE_M + 0.1, side, 4.6, 0.9, out vx, out vz);
            Assert.That(strafe.Dir, Is.EqualTo(-1.0), "past its run: back");
            Assert.That(vz, Is.EqualTo(-(4.6 * 0.9 + 38.0 / 60.0)).Within(1e-5), "the gun's move_mult");
            strafe.Drive(rng, -AimLabRules.STRAFE_M - 0.1, side, 4.6, 1.0, out vx, out vz);
            Assert.That(strafe.Dir, Is.EqualTo(1.0));
            strafe.Clear();
            Assert.That(strafe.Dir, Is.EqualTo(1.0));
            Assert.That(strafe.Left, Is.EqualTo(0.0));
            Assert.That(AimLabRules.FaceYaw(new GVec3(0f, 0f, -10f), GVec3.ZERO), Is.EqualTo(Math.PI).Within(1e-9).Or.EqualTo(-Math.PI).Within(1e-9),
                "facing the player: +z");
            GVec3 s = AimLabRules.SideOf(new GVec3(0f, 0f, -10f), GVec3.ZERO);
            Assert.That(s.x, Is.EqualTo(-1f).Within(1e-6f), "UP x the way to the target");
            List<object> start = AimLabRules.TargetStart(new GVec3(1.23456f, 0f, -10f), new GVec3(0f, 0f, -10f), new GVec3(1f, 0f, 0f), -1.0);
            Assert.That((double)start[0], Is.EqualTo(1.235).Within(1e-9));
            Assert.That((double)start[1], Is.EqualTo(-1.0));
        }

        // ------------------------------------------------------------------ before a press

        [Test]
        public void ThePressStartsNearTheChest()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                Assert.That(AimLabRules.PauseTicks(new Pcg32(seed)), Is.InRange(24, 33), "a 0.4-0.55 s pause");
                var right = new GVec3(1f, 0f, 0f);
                var a = new Pcg32(seed);
                GVec3 off = AimLabRules.ChestError(a, right, "chest");
                Assert.That(Math.Abs(off.x), Is.LessThanOrEqualTo(0.12f + 1e-6f));
                Assert.That(off.y, Is.InRange(-0.2f - 1e-6f, 0.12f + 1e-6f), "down to 0.2, up to 0.12");
                var b = new Pcg32(seed);
                Assert.That(AimLabRules.ChestError(b, right, "look"), Is.EqualTo(GVec3.ZERO));
                Assert.That(b.State, Is.EqualTo(a.State), "the numbers drawn all the same");
                AimLabRules.LookAway(new Pcg32(seed), out double yaw, out double pitch);
                Assert.That(Math.Abs(GMath.RadToDeg(yaw)), Is.InRange(5.0, 20.0));
                Assert.That(Math.Abs(GMath.RadToDeg(pitch)), Is.LessThanOrEqualTo(5.0));
            }
            GVec3 r = AimLabRules.RightOf(new GVec3(0f, 1.3f, -10f), new GVec3(0f, 1.8f, 2f));
            Assert.That(r.x, Is.EqualTo(1f).Within(1e-6f), "looking down -z, right is +x");
        }

        [Test]
        public void TheViewsRiseIsInPixelsOfThePhonesScreen()
        {
            Assert.That(AimLabRules.RisePx(75.0, 0.3, 0.3), Is.EqualTo(0.0));
            double half = AimLabRules.RisePx(90.0, Math.PI / 4.0, 0.0);
            Assert.That(half, Is.EqualTo(AimLabRules.PHONE_H * 0.5).Within(1e-9), "half the fov up: the screen's top edge");
            Assert.That(AimLabRules.RisePx(75.0, -0.01, 0.0), Is.LessThan(0.0));
            Assert.That(AimLabRules.ViewPitch(0.1, 2.0, 1.0), Is.EqualTo(0.1 + GMath.DegToRad(3.0)).Within(1e-15));
        }

        // ------------------------------------------------------------------ the shots and a cell's numbers

        [Test]
        public void AShotRecordsWhereTheCrosshairsRayPassedTheHead()
        {
            var head = new GVec3(0f, 1.62f, -10f);
            AimLabRules.Shot on = AimLabRules.ShotOf("tap", 3, 0, 77, 60.0, 0.0, new GVec3(0f, 1.62f, 0f), new GVec3(0f, 0f, -1f), head);
            Assert.That(on.Z, Is.EqualTo("head"));
            Assert.That(on.D, Is.EqualTo(60.0));
            Assert.That(on.X, Is.EqualTo(0.0).Within(1e-6));
            AimLabRules.Shot over = AimLabRules.ShotOf("tap", 3, 1, 80, 0.0, 25.0, new GVec3(0f, 1.72f, 0f), new GVec3(0f, 0f, -1f), head);
            Assert.That(over.Z, Is.EqualTo("body"));
            Assert.That(over.Y, Is.EqualTo(0.1).Within(1e-5), "m over the head's middle");
            Assert.That(over.X, Is.EqualTo(0.1).Within(1e-5));
            Assert.That(AimLabRules.ShotOf("tap", 3, 2, 81, 0.0, 0.0, GVec3.ZERO, new GVec3(0f, 0f, -1f), head).Z, Is.EqualTo("miss"));
        }

        static AimLabRules.Shot Shot(string family, long press, long index, string zone, double dmg, double x = 0.0, bool drag = false) =>
            new AimLabRules.Shot { F = family, P = press, I = index, T = 10 * press + index, Z = zone, D = dmg, X = x, G = drag };

        [Test]
        public void ACellsRowSumsItsPressesByFamily()
        {
            var cell = new AimLabRules.Cell();
            cell.Presses.Add(new KeyValuePair<long, string>(1, "tap"));
            cell.Presses.Add(new KeyValuePair<long, string>(2, "sloppy"));
            cell.Presses.Add(new KeyValuePair<long, string>(3, "sloppy"));
            cell.Sizes[1] = 0.0;
            cell.Sizes[2] = 0.17;
            cell.Sizes[3] = 0.19;
            cell.Shots.Add(Shot("tap", 1, 0, "head", 60.0, 0.05));
            cell.Shots.Add(Shot("sloppy", 2, 0, "body", 25.0));
            cell.Shots.Add(Shot("sloppy", 2, 1, "head", 60.0, 0.3));          // the spread took it
            cell.Shots.Add(Shot("sloppy", 2, 2, "head", 60.0, 0.4, true));    // a drag headshot
            cell.Shots.Add(Shot("hold", 4, 0, "body", 25.0));                 // a timed kill: not among the presses
            GDict row = AimLabRules.Summarise(cell, "smg", "13", 12.96, "stand", "on", AimLabRules.RowK(true, 1.3), 0.08, true);
            Assert.That(row["gun"], Is.EqualTo("smg"));
            Assert.That(row["dist"], Is.EqualTo(13.0));
            Assert.That((double)row["real_d"], Is.EqualTo(13.0).Within(1e-9));
            Assert.That(row["k"], Is.EqualTo(1.0), "the strength clamped");
            var all = (GDict)row["all"];
            Assert.That(all["presses"], Is.EqualTo(3L));
            Assert.That(all["shots"], Is.EqualTo(4L), "the kill's shot apart");
            Assert.That(all["hits"], Is.EqualTo(4L));
            Assert.That(all["heads"], Is.EqualTo(3L));
            Assert.That(all["drag_heads"], Is.EqualTo(1L));
            Assert.That(all["heads_aim"], Is.EqualTo(1L));
            Assert.That(all["heads_off"], Is.EqualTo(1L));
            Assert.That(all["first_shots"], Is.EqualTo(2L));
            Assert.That(all["later_heads"], Is.EqualTo(2L));
            Assert.That(all["head1"], Is.EqualTo(2L));
            Assert.That(all["max_heads"], Is.EqualTo(2L));
            Assert.That(GV.Str(all["hist"]), Is.EqualTo("[1, 1, 1, 0]"));
            Assert.That((double)all["dealt"], Is.EqualTo(205.0));
            var fam = (GDict)row["fam"];
            Assert.That(fam.Keys(), Is.EqualTo(new[] { "tap", "sloppy", "hold" }), "only the families that played");
            var sloppy = (GDict)fam["sloppy"];
            Assert.That(sloppy["presses"], Is.EqualTo(2L));
            Assert.That(GV.Str(((GDict)sloppy["bands"])["15"]), Is.EqualTo("[2, 1, 2]"), "both drags 0.15-0.2: one with heads");
            var hold = (GDict)fam["hold"];
            Assert.That(hold["presses"], Is.EqualTo(1L), "a kill counts as its family's press");
            Assert.That(hold["shots"], Is.EqualTo(1L));
            Assert.That(AimLabRules.JsonLine(row), Does.StartWith("{\"all\":{\"bands\":{},\"dealt\":205.0,"));
        }

        [Test]
        public void TheBandsAreFiveHundredthsOfTheScreen()
        {
            Assert.That(AimLabRules.BandKey(0.04), Is.EqualTo("0"));
            Assert.That(AimLabRules.BandKey(0.17), Is.EqualTo("15"));
            Assert.That(AimLabRules.BandKey(0.449), Is.EqualTo("40"));
            Assert.That(AimLabRules.RowK(false, 0.9), Is.EqualTo(0.0));
            Assert.That(AimLabRules.Blank().Keys().Count, Is.EqualTo(19));
        }

        [Test]
        public void TheTheoryIsTheFewestShotsThroughTheArmour()
        {
            AimLabRules.TheoryZone(30.0, 1.0, 1.0, 0.25, 1, 30, 0.1, 2.0, out long shots, out double seconds, out double dmg);
            Assert.That(dmg, Is.EqualTo(23.0), "roundf(22.5): away from zero");
            Assert.That(shots, Is.EqualTo(9));
            Assert.That(seconds, Is.EqualTo(0.8).Within(1e-12));
            AimLabRules.TheoryZone(12.0, 1.0, 1.0, 0.35, 8, 5, 0.9, 3.0, out shots, out seconds, out dmg);
            Assert.That(dmg, Is.EqualTo(64.0), "a shell's pellets all on");
            Assert.That(shots, Is.EqualTo(4));
            Assert.That(seconds, Is.EqualTo(2.7).Within(1e-12));
            AimLabRules.TheoryZone(20.0, 1.0, 1.0, 0.0, 1, 3, 0.5, 2.0, out shots, out seconds, out dmg);
            Assert.That(shots, Is.EqualTo(10));
            Assert.That(seconds, Is.EqualTo(9 * 0.5 + 3 * 2.0).Within(1e-12), "a reload after each magazine of 3");
            GDict theory = AimLabRules.Theory(9, 0.8, 23.0, 3, 0.2, 80.0);
            Assert.That(GodotJson.Stringify(theory), Is.EqualTo(
                "{\"body_dmg\":23.0,\"body_s\":0.8,\"body_shots\":9,\"head_dmg\":80.0,\"head_s\":0.2,\"head_shots\":3}"));
            Assert.That(AimLabRules.KillTime(100, 161), Is.EqualTo(1.017).Within(1e-12));
            Assert.That(AimLabRules.Speed(10.0, 2.0), Is.EqualTo(5.0));
            Assert.That(AimLabRules.Speed(10.0, 0.0), Is.EqualTo(10000.0));
        }

        [Test]
        public void TheLabLineSumsTheRowUp()
        {
            var cell = new AimLabRules.Cell();
            cell.Presses.Add(new KeyValuePair<long, string>(1, "sloppy"));
            cell.Shots.Add(Shot("sloppy", 1, 0, "head", 60.0));
            cell.Shots.Add(Shot("sloppy", 1, 1, "body", 25.0));
            GDict row = AimLabRules.Summarise(cell, "ar", "25", 24.95, "strafe", "off", 0.0, 0.1, true);
            row["ttk"] = new GDict { { "hold", new List<object> { 1.2, 0.95 } }, { "drag", new List<object>() } };
            row["theory"] = AimLabRules.Theory(9, 0.8, 23.0, 3, 0.2, 80.0);
            row["speed"] = 3.25;
            Assert.That(AimLabRules.LabLine(row, "25", 24.95, 2), Is.EqualTo(
                "LAB ar 25m(24.9) strafe assist=off: 2 shots 2 hits 1 head (50.0 %); first 1/1 head, later 0/1 hits (0.0 %); " +
                "sloppy >=1 head 1/1, 1.00 head/press; drag headshots 0; ttk hold [1.2, 0.95] drag [] (kills 2/2, 0/2); " +
                "theory body 0.80 s head 0.20 s; speed x3.2"));
        }

        // ------------------------------------------------------------------ the repeat check

        static List<object> Fp(params List<object>[] presses) => presses.Cast<object>().ToList();

        [Test]
        public void ARepeatedCellMustMeetTheSamePresses()
        {
            List<object> a = Fp(AimLabRules.FpEntry(0, "tap", 123, new List<object> { 0.0, 1.0 }, 1),
                AimLabRules.FpEntry(1, "spray", 456, new List<object> { 0.5, -1.0 }, 12));
            List<object> same = Fp(AimLabRules.FpEntry(0, "tap", 123, new List<object> { 0.0, 1.0 }, 1),
                AimLabRules.FpEntry(1, "spray", 456, new List<object> { 0.5, -1.0 }, 11));
            AimLabRules.Compare(a, same, out int diff, out int shotsDiff);
            Assert.That(diff, Is.EqualTo(-1), "the outcome may differ");
            Assert.That(shotsDiff, Is.EqualTo(1));
            List<object> other = Fp(AimLabRules.FpEntry(0, "tap", 123, new List<object> { 0.0, 1.0 }, 1),
                AimLabRules.FpEntry(1, "spray", 457, new List<object> { 0.5, -1.0 }, 12));
            AimLabRules.Compare(a, other, out diff, out shotsDiff);
            Assert.That(diff, Is.EqualTo(1), "another plan");
            AimLabRules.Compare(a, Fp(AimLabRules.FpEntry(0, "tap", 123, new List<object> { 0.0, 1.0 }, 1)), out diff, out shotsDiff);
            Assert.That(diff, Is.EqualTo(1), "a press missing");
            Assert.That(AimLabRules.MismatchLine(1, a, other), Is.EqualTo(
                "LAB REPEAT MISMATCH press 1: first [1, \"spray\", 456, 0.5, -1.0, 12], again [1, \"spray\", 457, 0.5, -1.0, 12]"));
            Assert.That(AimLabRules.MismatchLine(2, a, Fp()), Is.EqualTo("LAB REPEAT MISMATCH press 2: first -, again -"));
            var first = new GDict
            {
                { "all", new GDict { { "shots", 13L }, { "hits", 9L }, { "heads", 2L } } },
                { "ttk", new GDict { { "hold", new List<object> { 1.5 } }, { "drag", new List<object>() } } },
            };
            var again = new GDict
            {
                { "all", new GDict { { "shots", 12L }, { "hits", 9L }, { "heads", 2L } } },
                { "ttk", new GDict { { "hold", new List<object> { 1.5 } }, { "drag", new List<object>() } } },
            };
            Assert.That(AimLabRules.RepeatLine("smg", "13", "stand", "on", 2, -1, 1, first, again), Is.EqualTo(
                "LAB REPEAT smg 13m stand assist=on: the same 2 presses; presses with other shots 1; shots 13/12 hits 9/9 head 2/2; " +
                "ttk hold [1.5]/[1.5] drag []/[]"));
            Assert.That(AimLabRules.RepeatLine("smg", "13", "stand", "on", 2, 1, 0, first, again), Does.Contain(": PRESS 1 DIFFERS;"));
        }

        // ------------------------------------------------------------------ tools/qa/aim_lab.sh, gun by gun

        [Test]
        public void TheGunsAreTheOnesGivenElseEveryPickableOne()
        {
            Assert.That(AimLabSh.Guns(null, Pickable), Is.EqualTo(Pickable));
            Assert.That(AimLabSh.Guns("", Pickable), Is.EqualTo(Pickable));
            Assert.That(AimLabSh.Guns("  ", Pickable), Is.EqualTo(Pickable));
            Assert.That(AimLabSh.Guns("smg  sniper", Pickable), Is.EqualTo(new[] { "smg", "sniper" }));
            Assert.That(AimLabSh.Guns("laser", Pickable), Is.EqualTo(new[] { "laser" }), "the lab refuses it in its own run");
        }

        [Test]
        public void TheTimeLimitIsTimeoutsDuration()
        {
            Assert.That(AimLabSh.Timeout(null), Is.EqualTo(3600.0));
            Assert.That(AimLabSh.Timeout(""), Is.EqualTo(3600.0));
            Assert.That(AimLabSh.Timeout("90"), Is.EqualTo(90.0));
            Assert.That(AimLabSh.Timeout("1.5"), Is.EqualTo(1.5), "a dot, whatever the language");
            Assert.That(AimLabSh.Timeout("2m"), Is.EqualTo(120.0));
            Assert.That(AimLabSh.Timeout("1h"), Is.EqualTo(3600.0));
            Assert.That(AimLabSh.Timeout("1d"), Is.EqualTo(86400.0));
            Assert.That(AimLabSh.Timeout("30s"), Is.EqualTo(30.0));
            Assert.That(AimLabSh.Timeout("0"), Is.EqualTo(0.0), "no limit");
            Assert.That(AimLabSh.Timeout("soon"), Is.Null);
            Assert.That(AimLabSh.Timeout("-5"), Is.Null);
            Assert.That(AimLabSh.Timeout("m"), Is.Null);
        }

        [Test]
        public void EachGunHasItsLineAsTheScriptPrintsIt()
        {
            string[] log =
            {
                "[autotest] AIM LAB guns=smg dists=5,13,25 ...",
                "[autotest] AIM LAB DONE cells=8 bad=0",
                "[autotest] AIM LAB DONE cells=9 bad=1",
                "[autotest] res://tests/aim_lab.gd: exit 1 (run() gave 1, no script error)",
            };
            string done = AimLabSh.DoneLine(log);
            Assert.That(done, Is.EqualTo("AIM LAB DONE cells=9 bad=1"), "grep -o from the match on, the last one");
            Assert.That(AimLabSh.ScriptErrors(log), Is.EqualTo(0));
            Assert.That(AimLabSh.GunLine("smg", 1, 0, done, 312), Is.EqualTo("smg: exit=1 script_errors=0 AIM LAB DONE cells=9 bad=1 (312 s)"));
            Assert.That(AimLabSh.Broke(1, 0, done), Is.True, "its exit code is its bad cells");
            Assert.That(AimLabSh.Broke(0, 0, "AIM LAB DONE cells=8 bad=0"), Is.False);
            Assert.That(AimLabSh.NoCell(done), Is.False);
        }

        [Test]
        public void ARunThatBreaksFailsItsGun()
        {
            string[] log =
            {
                "SCRIPT ERROR: NotSupportedException: WolfArena: Weapons.damage_at() comes with the combat lane",
                "FAIL  SCRIPT ERROR at Assets/WolfArena/Tests/Tour/AimLab.cs:500 in Theory: NotSupportedException: ...",
            };
            Assert.That(AimLabSh.ScriptErrors(log), Is.EqualTo(2), "grep -c: the lines that hold it");
            Assert.That(AimLabSh.DoneLine(log), Is.Null);
            Assert.That(AimLabSh.GunLine("ar", 101, 2, null, 40), Is.EqualTo("ar: exit=101 script_errors=2 NO DONE LINE (40 s)"));
            Assert.That(AimLabSh.Broke(101, 2, null), Is.True);
            Assert.That(AimLabSh.Broke(0, 1, "AIM LAB DONE cells=1 bad=0"), Is.True, "a SCRIPT ERROR alone");
            Assert.That(AimLabSh.Broke(124, 0, null), Is.True, "past LW_LAB_TIMEOUT");
            Assert.That(AimLabSh.NoCell("AIM LAB DONE cells=0 bad=0"), Is.True);
            Assert.That(AimLabSh.NoCell("AIM LAB DONE cells=10 bad=0"), Is.False);
            Assert.That(AimLabSh.NoCell(null), Is.False);
            Assert.That(AimLabSh.NoCellLine("ar"), Is.EqualTo("ar: no cell measured"));
            Assert.That(AimLabSh.ReportLine("out", false), Is.EqualTo("report: none (no gun wrote a row)"));
            Assert.That(AimLabSh.ReportLine("out", true), Does.StartWith("report: out/report.txt ("));
        }
    }
}
