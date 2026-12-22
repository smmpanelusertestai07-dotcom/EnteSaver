// The LAN duel's shield walls, tests only: where a wall the other phone put down stands on this one (ShieldWallBoxes.
// ClearSpot, which Arena.Net asks) against Goldens/Duel/wall_spot.json: shield_wall.gd's own clear_spot over seeded places
// of the fighters round it (Goldens/Duel/make_opponent.gd).
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.DuelGolden;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class WallSpotGoldenTests
    {
        const float Within = 5e-5f;             // m: the places are 300 m out, where a float32's step is 3e-5

        static GDict Golden => OpponentGolden.Load("wall_spot.json");

        [Test]
        public void TheConstantsAreTheGames()
        {
            GDict c = Obj(Golden["constants"]);
            Assert.That(D(c["SHIFT_MAX"]), Is.EqualTo(ShieldWallBoxes.SHIFT_MAX));
            Assert.That(D(c["BEND"]), Is.EqualTo(ShieldWallBoxes.BEND));
            Assert.That(D(c["THICK"]), Is.EqualTo(ShieldWallBoxes.THICK));
            List<object> size = List(c["SIZE"]);
            Assert.That(new GVec3(F(size[0]), F(size[1]), F(size[2])), Is.EqualTo(ShieldWallBoxes.SIZE));
            Assert.That(L(c["LAYER_WORLD"]) | L(c["LAYER_SHIELD"]), Is.EqualTo(MotionWorld.RoomMask));
        }

        [Test]
        public void AWallFromTheOtherPhoneStandsWhereGodotsDoes()
        {
            var stages = new List<MotionWorld>();
            foreach (object stage in List(Golden["stages"]))
            {
                var world = new MotionWorld();
                foreach (object o in List(stage))
                {
                    List<object> b = List(o);
                    world.AddBox(new GVec3(F(b[0]), F(b[1]), F(b[2])), new GVec3(F(b[3]) * 0.5f, F(b[4]) * 0.5f, F(b[5]) * 0.5f),
                        F(b[6]), (int)L(b[7]));
                }
                stages.Add(world);
            }
            int none = 0, moved = 0, asSent = 0, n = 0;
            float worst = 0f;
            var report = new StringBuilder();
            foreach (object o in List(Golden["cases"]))
            {
                string[] c = ((string)o).Split(new[] { " | " }, StringSplitOptions.None);
                Assert.That(c.Length, Is.EqualTo(4));
                MotionWorld world = stages[int.Parse(c[0], System.Globalization.CultureInfo.InvariantCulture)];
                string[] sent = c[1].Split(' ');
                GVec3 pos = OpponentGolden.Vec(sent, 0);
                double yaw = OpponentGolden.F64(sent[3]);
                var fwd = new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));      // (as Arena.Net's NetWallAt)
                var ids = new List<int>();
                foreach (string told in c[2].Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] f = told.Split(' ');
                    var s = new FighterMotionState
                    {
                        BodyId = world.Bodies.Add(), BodiesOn = true, Stance = (Stance)(f[0][0] - '0'), Alive = f[1] == "1",
                        Position = OpponentGolden.Vec(f, 3), ProneYaw = OpponentGolden.F64(f[6]),
                        ProneTilt = new GVec3(OpponentGolden.F32(f[7]), 0f, OpponentGolden.F32(f[8])),
                    };
                    world.Bodies.Publish(s);
                    world.Bodies.SetPlacedByNet(s.BodyId, f[2] == "1");
                    ids.Add(s.BodyId);
                }
                bool stands = ShieldWallBoxes.ClearSpot(world, pos, fwd, out GVec3 at);
                foreach (int id in ids)
                    world.Bodies.Remove(id);
                if (stands != (c[3] != "none"))
                    report.Append("case " + GStr.Num(n) + ": " + (stands ? "a wall at " + at : "no wall") + ", Godot " + c[3] + "\n");
                else if (stands)
                {
                    float off = at.DistanceTo(OpponentGolden.Vec(c[3].Split(' '), 0));
                    worst = Math.Max(worst, off);
                    if (off > Within)
                        report.Append("case " + GStr.Num(n) + ": " + off + " m off Godot's\n");
                    if (at.Equals(pos))
                        asSent++;
                    else
                        moved++;
                }
                else
                    none++;
                n++;
            }
            TestContext.WriteLine(n + " walls: " + asSent + " where they were put, " + moved + " moved, " + none + " not put up; off Godot's by at most " + worst + " m");
            Assert.That(report.ToString(), Is.Empty);
            Assert.That(asSent, Is.GreaterThan(20));
            Assert.That(moved, Is.GreaterThan(20));
            Assert.That(none, Is.GreaterThan(20));
        }

        [Test]
        public void OnlyALivingBodyRunHereMovesIt()
        {
            var world = new MotionWorld();
            var s = new FighterMotionState { BodyId = world.Bodies.Add(), Stance = Stance.Stand, Alive = true, Position = new GVec3(0.1f, 0f, -0.05f) };
            world.Bodies.Publish(s);
            var fwd = new GVec3(0f, 0f, -1f);
            Assert.That(ShieldWallBoxes.ClearSpot(world, GVec3.ZERO, fwd, out GVec3 at), Is.True);
            Assert.That(at.z, Is.EqualTo(0.54f).Within(0.01f), "back toward the one who put it down, clear of the body by 5 cm");
            world.Bodies.SetPlacedByNet(s.BodyId, true);
            Assert.That(ShieldWallBoxes.ClearSpot(world, GVec3.ZERO, fwd, out at), Is.True);
            Assert.That(at, Is.EqualTo(GVec3.ZERO), "its own phone's fighter: where it put it");
            world.Bodies.SetPlacedByNet(s.BodyId, false);
            s.Alive = false;
            world.Bodies.Publish(s);
            Assert.That(ShieldWallBoxes.ClearSpot(world, GVec3.ZERO, fwd, out at), Is.True);
            Assert.That(at, Is.EqualTo(GVec3.ZERO), "an eliminated one is no body");
        }
    }
}
