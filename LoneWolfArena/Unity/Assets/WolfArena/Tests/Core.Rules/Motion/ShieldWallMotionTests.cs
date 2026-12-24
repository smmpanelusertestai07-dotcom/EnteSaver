using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.MotionGolden;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// A body meeting a shield wall (shield_wall.gd's three boxes on LAYER_SHIELD, which a fighter's body collides with)
    /// as Godot's does: Goldens/Arena/shield_wall.json's walks, made by make_shield.gd with the real Player walking into a
    /// wall put down as fighter.gd deploy_shield puts one (into its hollow side, along its curve past its end, into its
    /// back, sprinting at its end), replayed by FighterMotion against the same boxes within FighterMotionTests' bounds
    /// (under .NET the first and the third to the bit), but for the two in Partings (WidePartings in the Editor's Mono),
    /// held as they part from Godot's: known divergences, which the match server's and the net's ports of fighter.gd's
    /// movement share; ShieldWallBoxes standing the wall where Godot's look_at and physics space stand it (its basis
    /// and its three boxes to the bit: the golden's placed wall and the walks' stage), and the wall's boxes taken out of
    /// the world again (MotionWorld.RemoveBox, as a wall that breaks or melts away leaves the physics space). A golden
    /// suite (PLAN 3.6), as FighterMotionTests.
    /// </summary>
    [Category("Golden")]
    public sealed class ShieldWallMotionTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        const string File = "shield_wall.json";

        static GDict golden;

        static GDict Golden => golden ??= Load(File);

        static GDict Walks => Obj(Golden["walks"]);

        // The walks that part from Godot's for good, each held as it parts: the tick it parts at (every tick before it
        // within FighterMotionTests' bounds), then over the whole run the most it parts from Godot's position (m) and
        // velocity (m/s) and how far its body sinks below the floor's top (m). Both press the wall's end box while on the
        // floor. A move's rest contacts there are the floor's shallow one and the box's two deeper ones, and Godot's
        // _rest_cbk_result (FighterMotion's too) keeps the floor's only when it comes after the box's. Godot's broadphase
        // hands a move the boxes in an order that changes from move to move (its cull drops the fighter's own body and
        // hit areas by moving the last result into their place); FighterMotion takes them in the order they were added
        // (MotionWorld.Cull: here the floor first), the same order in every port of the movement. Without the floor's
        // contact the move snaps to the floor, and the snap's GJK (which gives up at a support point within 1 cm of one
        // it had) lets the capsule into the floor; the recovery lifts it out over the next ticks. Godot's own body sinks
        // so whenever its order puts the floor's contact first. No fixed order replays Godot's: with the floor taken
        // last, along_the_curve keeps Godot's path along the floor within 3 micrometres but none of Godot's own dips (24
        // mm apart), sprint_at_its_end comes within 0.7 mm, and the other goldens' runs part from Godot's (up to 0.8 mm)
        // where this order replays them to the bit.
        static readonly Dictionary<string, (int ticks, double position, double velocity, double sinks)> Partings =
            new Dictionary<string, (int ticks, double position, double velocity, double sinks)>
            {
                // along its curve into the joint of its last two boxes. Godot's body leaves the floor's top at ticks 27
                // to 32 (0.4 mm into it at tick 29), at 55 (3.5 mm into it) and from 76 to the run's end at 89 (23 mm
                // and 2 mm into it by turns), FighterMotion's with it, to the bit, through tick 32. From tick 33
                // FighterMotion drops the floor's contact where Godot keeps it (0.6 mm apart), and at tick 38 its body
                // stops dead in the joint, 27 mm short of where Godot's stops at tick 42 (0.53 m/s apart), then sits
                // 0.3, 1.6 and 8.7 mm into the floor by turns to the end. The most: 35.6 mm at tick 86 (the 27 mm and
                // Godot's own dip).
                { "along_the_curve", (38, 0.036, 0.54, 0.009) },
                // round the wall's end: from tick 36 the body dips up to 1.9 mm into the floor where Godot's stays on
                // it (2.8 mm apart at most, 0.4 mm along the floor; the velocity within 4 mm/s)
                { "sprint_at_its_end", (40, 0.003, FighterMotionTests.VelocityBound, 0.002) },
            };

        // The same in Unity's Editor (Mono: FighterMotionTests.WideFloatSums), where wider float sums part the walks
        // sooner (a port that works its floats out in doubles may part so too).
        static readonly Dictionary<string, (int ticks, double position, double velocity, double sinks)> WidePartings =
            new Dictionary<string, (int ticks, double position, double velocity, double sinks)>
            {
                // at tick 29, where Godot's body dips 0.4 mm into the floor, FighterMotion's dips 3.0 mm; over the run
                // 16 mm and 0.29 m/s at most, its body down to 7.7 mm into the floor
                { "along_the_curve", (29, 0.017, 0.29, 0.008) },
                // for good (no whole-run bound): at tick 33 the snap lets the capsule 2.1 cm into the floor (Godot's
                // stays on it), and from tick 35 it rests in the joint of the end box and the floor, 1.9 mm down and
                // still: a recovery that short is under move_and_collide's margin and precision (2 mm), and its
                // cancel_sliding drops it, tick after tick, while Godot's body (and FighterMotion's under .NET, single
                // precision as IL2CPP's on the phone) slides round the end, 3.7 m on by the run's end. In the Editor's
                // play a body can catch on a wall's end so.
                { "sprint_at_its_end", (33, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity) },
            };

        public static IEnumerable<string> WalkNames()
        {
            foreach (object run in List(Walks["runs"]))
                yield return S(Obj(run)["name"]);
        }

        [Test]
        public void TheStageIsTheFloorAndTheWallsThreeShieldBoxes()
        {
            var constants = Obj(Golden["constants"]);
            Assert.That(D(constants["LAYER_SHIELD"]), Is.EqualTo(MotionWorld.LayerShield));
            Assert.That(D(constants["LAYER_WORLD"]), Is.EqualTo(MotionWorld.LayerWorld));
            Assert.That(MotionWorld.BodyMask & MotionWorld.LayerShield, Is.Not.Zero, "a body collides with shield walls");
            Assert.That(D(Walks["settle"]), Is.EqualTo(10.0), "make_motion.gd's SETTLE");
            var stage = List(Walks["stage"]);
            Assert.That(stage.Count, Is.EqualTo(4));
            Assert.That(D(Obj(stage[0])["layer"]), Is.EqualTo(MotionWorld.LayerWorld), "the floor");
            for (int i = 1; i < 4; i++)
                Assert.That(D(Obj(stage[i])["layer"]), Is.EqualTo(MotionWorld.LayerShield), "the wall's box " + i);
            Assert.That(WalkNames(), Is.EqualTo(new[] { "into_hollow", "along_the_curve", "into_its_back", "sprint_at_its_end" }));
            foreach (string name in Partings.Keys)
                FighterMotionTests.Named(Walks, name);
            foreach (string name in WidePartings.Keys)
                FighterMotionTests.Named(Walks, name);
        }

        [TestCaseSource(nameof(WalkNames))]
        public void AWalkMeetsTheWallAsGodots(string name)
        {
            double position = FighterMotionTests.PositionBound, velocity = FighterMotionTests.VelocityBound;
            if (!(FighterMotionTests.WideFloatSums ? WidePartings : Partings).TryGetValue(name, out var parting))
            {
                FighterMotionTests.Replay(Walks, name, position, velocity);
                return;
            }
            // Godot's, within the common bounds, up to the tick it parts at
            FighterMotionTests.Replay(Walks, name, position, velocity, parting.ticks);
            if (double.IsPositiveInfinity(parting.position))
                return;
            // and as it parts: from that tick, no further from Godot's over the whole run, its body no deeper in the
            // floor (a change to any of these is a change to the record above, and to what the ports are told)
            var run = FighterMotionTests.Replay(Walks, name, parting.position, parting.velocity);
            Assert.That(run.partsAt, Is.EqualTo(parting.ticks), name + ": the tick it parts at");
            Assert.That(run.lowest, Is.GreaterThanOrEqualTo(-parting.sinks), name + ": how far its body sinks into the floor");
        }

        [Test]
        public void TheWallStandsWhereGodotPutsItDown()
        {
            var placed = Obj(Golden["placed"]);
            GVec3 at = FighterMotionTests.Vec(placed["at"]);
            GVec3 fwd = FighterMotionTests.Vec(placed["fwd"]);
            var constants = Obj(Golden["constants"]);
            Assert.That(Bits(ShieldWallBoxes.SIZE), Is.EqualTo(Bits(FighterMotionTests.Vec(constants["SIZE"]))));
            Assert.That(ShieldWallBoxes.BEND, Is.EqualTo(D(constants["BEND"])));
            Assert.That(ShieldWallBoxes.THICK, Is.EqualTo(D(constants["THICK"])));
            // look_at: the wall's basis (by its columns) as the engine keeps it, to the bit
            ShieldWallBoxes.LookAtBasis(at, fwd, out GVec3 x, out GVec3 y, out GVec3 z, out float yaw);
            var axes = List(placed["axes"]);
            Assert.That(new[] { Bits(x), Bits(y), Bits(z) },
                Is.EqualTo(new[] { Bits(FighterMotionTests.Vec(axes[0])), Bits(FighterMotionTests.Vec(axes[1])), Bits(FighterMotionTests.Vec(axes[2])) }),
                "the wall's basis");
            Assert.That(yaw, Is.EqualTo(MathF.Atan2(-fwd.x, -fwd.z)).Within(1e-6f), "its -Z along the facing");
            Assert.That(D(placed["collision_layer"]), Is.EqualTo(MotionWorld.LayerShield));
            Assert.That(D(placed["collision_mask"]), Is.Zero);
            // its three box shapes: _ready's place and turn, and where the physics space holds them, to the bit
            var shapes = List(placed["shapes"]);
            var stage = List(Walks["stage"]);
            Assert.That(shapes.Count, Is.EqualTo(ShieldWallBoxes.SHAPES));
            for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
            {
                var shape = Obj(shapes[k]);
                ShieldWallBoxes.ShapeOf(k, out GVec3 local, out float turn, out GVec3 size);
                Assert.That(Bits(local), Is.EqualTo(Bits(FighterMotionTests.Vec(shape["local_origin"]))), "shape " + k + "'s place");
                Assert.That(turn, Is.EqualTo(F(shape["local_rotation_y"])), "shape " + k + "'s turn");
                Assert.That(Bits(size), Is.EqualTo(Bits(FighterMotionTests.Vec(shape["size"]))), "shape " + k + "'s size");
                ShieldWallBoxes.BoxOf(k, at, fwd, out GVec3 center, out GVec3 half, out GVec3 bx, out GVec3 by, out GVec3 bz);
                var shapeAxes = List(shape["axes"]);
                Assert.That(Bits(center), Is.EqualTo(Bits(FighterMotionTests.Vec(shape["origin"]))), "shape " + k + "'s centre");
                Assert.That(new[] { Bits(bx), Bits(by), Bits(bz) },
                    Is.EqualTo(new[] { Bits(FighterMotionTests.Vec(shapeAxes[0])), Bits(FighterMotionTests.Vec(shapeAxes[1])), Bits(FighterMotionTests.Vec(shapeAxes[2])) }),
                    "shape " + k + "'s basis");
                Assert.That(Bits(half), Is.EqualTo(Bits(new GVec3(size.x * 0.5f, size.y * 0.5f, size.z * 0.5f))), "BoxShape3D: half its size");
                // the walks' stage is the same wall: the boxes the body met
                var row = Obj(stage[k + 1]);
                Assert.That(Bits(center), Is.EqualTo(Bits(FighterMotionTests.Vec(row["center"]))), "stage box " + (k + 1));
                Assert.That(Bits(size), Is.EqualTo(Bits(FighterMotionTests.Vec(row["size"]))), "stage box " + (k + 1) + "'s size");
            }
            // the curve's middle shape stands on the wall's own place
            Assert.That(Bits(FighterMotionTests.Vec(Obj(shapes[1])["origin"])), Is.EqualTo(Bits(new GVec3(at.x, 1f, at.z))));
        }

        [Test]
        public void AddPutsTheStagesBoxesIntoTheWorld()
        {
            var placed = Obj(Golden["placed"]);
            GVec3 at = FighterMotionTests.Vec(placed["at"]);
            GVec3 fwd = FighterMotionTests.Vec(placed["fwd"]);
            MotionWorld stage = FighterMotionTests.Stage(Walks);
            var world = new MotionWorld();
            // the floor as the stage holds it (on the engine's own axes: a yaw of 0 would give -0 in its X axis)
            var floor = Obj(List(Walks["stage"])[0]);
            GVec3 floorSize = FighterMotionTests.Vec(floor["size"]);
            var floorAxes = List(floor["axes"]);
            world.AddBox(FighterMotionTests.Vec(floor["center"]), new GVec3(floorSize.x * 0.5f, floorSize.y * 0.5f, floorSize.z * 0.5f),
                FighterMotionTests.Vec(floorAxes[0]), FighterMotionTests.Vec(floorAxes[1]), FighterMotionTests.Vec(floorAxes[2]),
                MotionWorld.LayerWorld);
            int[] boxes = ShieldWallBoxes.Add(world, at, fwd);
            Assert.That(boxes, Is.EqualTo(new[] { 1, 2, 3 }), "the wall's boxes, from its -X end, after the floor");
            for (int i = 0; i < 4; i++)
            {
                stage.GetBox(i, out GVec3 c0, out GVec3 h0, out GVec3 x0, out GVec3 y0, out GVec3 z0, out int l0);
                world.GetBox(i, out GVec3 c1, out GVec3 h1, out GVec3 x1, out GVec3 y1, out GVec3 z1, out int l1);
                Assert.That(new[] { Bits(c1), Bits(h1), Bits(x1), Bits(y1), Bits(z1) },
                    Is.EqualTo(new[] { Bits(c0), Bits(h0), Bits(x0), Bits(y0), Bits(z0) }), "box " + i + " as the walks' stage holds it");
                Assert.That(l1, Is.EqualTo(l0), "box " + i + "'s layer");
            }
            // so the body meets the wall Add put there as it meets the golden's: the walk into the hollow, to the bit
            var run = FighterMotionTests.Named(Walks, "into_hollow");
            GVec3 viaAdd = Walk(world, run);
            GVec3 viaStage = Walk(stage, run);
            Assert.That(Bits(viaAdd), Is.EqualTo(Bits(viaStage)));
            Assert.That(Along(viaAdd, at, fwd), Is.LessThan(-0.3), "stopped on the hollow side");
            // and the wall's boxes go as it goes
            foreach (int box in boxes)
                world.RemoveBox(box);
            Assert.That(Along(Walk(world, run), at, fwd), Is.GreaterThan(0.3), "with the wall gone the walk goes on through");
        }

        [Test]
        public void ALookAtGodotRefusesStandsNoWall()
        {
            var world = new MotionWorld();
            var at = new GVec3(1f, 0f, 2f);
            Assert.Throws<ArgumentException>(() => ShieldWallBoxes.Add(world, at, new GVec3(0f, 0f, 0f)), "no facing");
            Assert.Throws<ArgumentException>(() => ShieldWallBoxes.Add(world, at, new GVec3(0.000001f, 0f, 0f)), "a facing too short for look_at");
            Assert.Throws<ArgumentException>(() => ShieldWallBoxes.Add(world, at, new GVec3(0.6f, 0.1f, -0.8f)), "a wall stands upright");
            Assert.Throws<ArgumentException>(() => ShieldWallBoxes.Add(world, new GVec3(float.NaN, 0f, 0f), new GVec3(0f, 0f, -1f)));
            Assert.Throws<ArgumentException>(() => ShieldWallBoxes.Add(world, at, new GVec3(float.PositiveInfinity, 0f, 0f)));
            Assert.That(world.Count, Is.Zero, "nothing was added");
            Assert.Throws<ArgumentNullException>(() => ShieldWallBoxes.Add(null, at, new GVec3(0f, 0f, -1f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => ShieldWallBoxes.ShapeOf(3, out _, out _, out _));
            // a facing look_at takes (its length does not matter): the wall turned to it
            ShieldWallBoxes.LookAtBasis(at, new GVec3(0f, 0f, -5f), out GVec3 x, out _, out GVec3 z, out float yaw);
            Assert.That(new[] { x.x, x.z, z.x, z.z, yaw }, Is.EqualTo(new[] { 1f, 0f, 0f, 1f, 0f }), "facing -Z: unturned");
            ShieldWallBoxes.LookAtBasis(at, new GVec3(2f, 0f, 0f), out x, out _, out z, out yaw);
            Assert.That(yaw, Is.EqualTo(-MathF.PI / 2f).Within(1e-6f), "facing +X: a quarter turn right");
            Assert.That(z.x, Is.EqualTo(-1f).Within(1e-6f), "its +Z (toward the thrower) along -X");
        }

        static (int, int, int) Bits(GVec3 v) =>
            (BitConverter.SingleToInt32Bits(v.x), BitConverter.SingleToInt32Bits(v.y), BitConverter.SingleToInt32Bits(v.z));

        [Test]
        public void WithTheWallGoneTheWalkGoesThrough()
        {
            var run = FighterMotionTests.Named(Walks, "into_hollow");
            MotionWorld world = FighterMotionTests.Stage(Walks);
            var fwd = FighterMotionTests.Vec(Obj(Golden["placed"])["fwd"]);
            var at = FighterMotionTests.Vec(Obj(Golden["placed"])["at"]);
            Assert.That(Along(Walk(world, run), at, fwd), Is.LessThan(-0.3), "the wall stops the body on its hollow side");
            for (int i = 3; i >= 1; i--)
                world.RemoveBox(i);
            Assert.That(world.Count, Is.EqualTo(4), "the slots stay, free");
            double through = Along(Walk(world, run), at, fwd);
            Assert.That(through, Is.GreaterThan(0.3), "without the wall's boxes the body walks on past its line");
            // the next boxes added take the freed slots again, the last freed first
            var half = new GVec3(0.5f, 0.5f, 0.5f);
            Assert.That(world.AddBox(new GVec3(0f, 5f, 0f), half, 0f, MotionWorld.LayerShield), Is.EqualTo(1));
            Assert.That(world.AddBox(new GVec3(0f, 7f, 0f), half, 0f, MotionWorld.LayerShield), Is.EqualTo(2));
            Assert.That(world.AddBox(new GVec3(0f, 9f, 0f), half, 0f, MotionWorld.LayerShield), Is.EqualTo(3));
            Assert.That(world.AddBox(new GVec3(0f, 11f, 0f), half, 0f, MotionWorld.LayerShield), Is.EqualTo(4));
            Assert.That(world.Count, Is.EqualTo(5));
        }

        [Test]
        public void ARemovedBoxIsNoBoxAnyMore()
        {
            var world = new MotionWorld();
            var floor = world.AddBox(new GVec3(0f, -1f, 0f), new GVec3(50f, 1f, 50f), 0f);
            int wall = world.AddBox(new GVec3(0f, 1f, -3f), new GVec3(1f, 1f, 0.2f), new GVec3(0.8f, 0f, 0.6f),
                new GVec3(0f, 1f, 0f), new GVec3(-0.6f, 0f, 0.8f), MotionWorld.LayerShield);
            world.GetBox(wall, out GVec3 center, out GVec3 half, out GVec3 x, out GVec3 y, out GVec3 z, out int layer);
            Assert.That(new[] { center.x, center.y, center.z, half.x, half.y, half.z }, Is.EqualTo(new[] { 0f, 1f, -3f, 1f, 1f, 0.2f }));
            Assert.That(new[] { x.x, x.z, y.y, z.x, z.z }, Is.EqualTo(new[] { 0.8f, 0.6f, 1f, -0.6f, 0.8f }));
            Assert.That(layer, Is.EqualTo(MotionWorld.LayerShield));
            var from = new GVec3(0f, 1f, 0f);
            var to = new GVec3(0f, 1f, -6f);
            Assert.That(world.RayHits(from, to, MotionWorld.LayerShield), Is.True);
            Assert.That(world.RayHits(from, to, MotionWorld.LayerWorld), Is.False, "the ray asks for the map's layer only");
            world.RemoveBox(wall);
            Assert.That(world.RayHits(from, to, MotionWorld.BodyMask), Is.False, "a removed wall blocks nothing");
            Assert.That(world.IsSolid(floor), Is.True);
            Assert.Throws<ArgumentException>(() => world.IsSolid(wall));
            Assert.Throws<ArgumentException>(() => world.SetSolid(wall, true), "a removed box is not turned on again");
            Assert.Throws<ArgumentException>(() => world.RemoveBox(wall), "nor removed twice");
            Assert.Throws<ArgumentException>(() => world.GetBox(wall, out _, out _, out _, out _, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.RemoveBox(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.IsSolid(-1));
        }

        // The run's start and inputs through `world` (as FighterMotionTests.Replay steps it): where the body ends.
        static GVec3 Walk(MotionWorld world, GDict run)
        {
            var s = FighterMotion.Spawn(FighterMotionTests.Vec(run["start"]), D(run["yaw"]), world);
            for (int i = 0; i < D(Walks["settle"]); i++)
                s = FighterMotion.Step(s, world);
            var ticks = List(run["ticks"]);
            foreach (object e in List(run["inputs"]))
            {
                var input = List(e);
                Assert.That(D(input[0]), Is.Zero);
                if (S(input[1]) == "move")
                    s.MoveDir = new GVec2(F(input[2]), F(input[3]));
            }
            for (int t = 0; t < ticks.Count; t++)
                s = FighterMotion.Step(s, world);
            return s.Position;
        }

        // How far `p` is past the wall's place along its facing, on the ground (make_shield.gd's end_along_fwd).
        static double Along(GVec3 p, GVec3 at, GVec3 fwd) => (p.x - at.x) * (double)fwd.x + (p.z - at.z) * (double)fwd.z;
    }
}
