// mapslot lane, tests only: COACH SHED, the game's own arena, as data (Core.Rules.Map.CoachShed): the rules every map of the
// game keeps. Both sides play the same map (turned by half a turn it is the same list); no start sees the other and no line of
// sight on foot is longer than the map's guns want; both start rooms hold a full side behind their barrier; and the last
// circle of any match lies on free floor, or on the platform's middle when no free spot was drawn.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests.Map
{
    [Category("Golden")]
    public class CoachShedTests
    {
        const double Body = 0.36;               // a standing body's radius; it is 1.8 m tall
        const double Tall = 1.8;
        const double LongestLine = 45.0;        // m, eye to eye on foot: past it only a rifle's scope is any use

        static MapData Map => Maps.Of(Maps.CoachShed);

        static string At(double x, double z) => "(" + GStr.Num(x, 2) + ", " + GStr.Num(z, 2) + ")";

        // ------------------------------------------------------------------------------------------- the list

        [Test]
        public void ItIsMapTwoAndItsNameIsCoachShed()
        {
            Assert.That(Maps.CoachShed, Is.EqualTo(2), "WELCOME's 2");
            Assert.That(Map, Is.Not.Null);
            Assert.That(Map.Name, Is.EqualTo("COACH SHED"));
            Assert.That(Map.Boxes.Length, Is.EqualTo(85), "83 boxes and the two spawn barriers");
            Assert.That(Map.Barriers.ToArray(), Is.EqualTo(new[] { 83, 84 }), "the barriers last, as the match server keeps them");
            Assert.That(CoachShed.Pieces.Length, Is.EqualTo(Map.Boxes.Length));
        }

        [Test]
        public void TurnedByHalfATurnItIsTheSameMap()
        {
            var left = new HashSet<string>(Map.Boxes.ToArray().Select(b => Key(b, CoachShed.Pieces[b.Index], 1)));
            Assert.That(left, Has.Count.EqualTo(Map.Boxes.Length), "no box twice");
            foreach (MapBox b in Map.Boxes)
                Assert.That(left.Contains(Key(b, CoachShed.Pieces[b.Index], -1)), Is.True, "box " + b.Index + " (" + CoachShed.Pieces[b.Index] + ") has no copy");
            var grounds = new HashSet<string>(Map.Obstacles.ToArray().Select(r => Ground(r, 1)));
            foreach (GRect2 r in Map.Obstacles)
                Assert.That(grounds.Contains(Ground(r, -1)), Is.True, "a cover's ground at " + At(r.position.x, r.position.y));
            Assert.That(Map.SpawnB, Is.EqualTo(new GVec3(-Map.SpawnA.x, Map.SpawnA.y, -Map.SpawnA.z)));
        }

        // a box by its place, size and the way it leans, turned by half a turn when `turn` is -1. (Its axes' signs are left out:
        // a box turned by half a turn about its own height is the same box; a lean is its Y axis.)
        static string Key(in MapBox b, ShedPiece piece, int turn) => piece + " " + Text(b.Cx * turn) + " " + Text(b.Cy) + " " + Text(b.Cz * turn) + " "
            + Text(Extent(b, 0)) + " " + Text(Extent(b, 1)) + " " + Text(Extent(b, 2)) + " " + Text(b.Yx * turn) + " " + Text(b.Yy) + " " + Text(b.Yz * turn)
            + (b.Barrier ? " barrier" : "");

        static string Ground(GRect2 r, int turn) => Text((r.position.x + r.size.x * 0.5f) * turn) + " " + Text((r.position.y + r.size.y * 0.5f) * turn) + " "
            + Text(r.size.x) + " " + Text(r.size.y);

        static string Text(double v) => GStr.Num(v + 0.0, 5) == "-0" ? "0" : GStr.Num(v + 0.0, 5);

        // half the box's extent along world axis k
        static double Extent(in MapBox b, int k)
        {
            double x = k == 0 ? b.Xx : k == 1 ? b.Xy : b.Xz, y = k == 0 ? b.Yx : k == 1 ? b.Yy : b.Yz, z = k == 0 ? b.Zx : k == 1 ? b.Zy : b.Zz;
            return Math.Abs(x) * b.Hx + Math.Abs(y) * b.Hy + Math.Abs(z) * b.Hz;
        }

        [Test]
        public void EveryBoxHasSquareAxesOfLengthOneAndSizes()
        {
            foreach (MapBox b in Map.Boxes)
            {
                double[][] a = { new[] { b.Xx, b.Xy, b.Xz }, new[] { b.Yx, b.Yy, b.Yz }, new[] { b.Zx, b.Zy, b.Zz } };
                double Dot(int i, int j) => a[i][0] * a[j][0] + a[i][1] * a[j][1] + a[i][2] * a[j][2];
                for (int i = 0; i < 3; i++)
                {
                    Assert.That(Dot(i, i), Is.EqualTo(1.0).Within(1e-6), "box " + b.Index);
                    Assert.That(Dot(i, (i + 1) % 3), Is.EqualTo(0.0).Within(1e-6), "box " + b.Index);
                }
                // right-handed: X x Y is Z
                Assert.That((b.Xy * b.Yz - b.Xz * b.Yy) * b.Zx + (b.Xz * b.Yx - b.Xx * b.Yz) * b.Zy + (b.Xx * b.Yy - b.Xy * b.Yx) * b.Zz, Is.EqualTo(1.0).Within(1e-6));
                Assert.That(Math.Min(b.Hx, Math.Min(b.Hy, b.Hz)), Is.GreaterThan(0.0));
                Assert.That(b.Tilted, Is.EqualTo(CoachShed.Pieces[b.Index] == ShedPiece.Ramp), "box " + b.Index + ": only the ramps lean");
                Assert.That(b.Zy, Is.EqualTo(0.0), "box " + b.Index);
            }
        }

        // ------------------------------------------------------------------------------------------- the ground

        // whether a standing body fits at (x, z) with its feet at y (0.02 m of room), and something carries it there
        static bool Stands(double x, double y, double z)
        {
            bool carried = false;
            foreach (MapBox b in Map.Boxes)
            {
                if (b.Barrier)
                    continue;
                double dx = Math.Abs(x - b.Cx) - Extent(b, 0), dz = Math.Abs(z - b.Cz) - Extent(b, 2);
                double low = b.Cy - Extent(b, 1), high = b.Cy + Extent(b, 1);
                if (b.Tilted ? dx < Body && dz < Body && high > y + 0.02 : dx < Body && dz < Body && low < y + Tall && high > y + 0.02)
                    return false;
                carried |= !b.Tilted && dx <= 0.0 && dz <= 0.0 && Math.Abs(high - y) < 0.001;
            }
            return carried;
        }

        static bool StandsWithin(GVec3 c, double reach)
        {
            foreach (double y in new[] { 0.0, CoachShed.DECK })
                for (int k = 0; k <= 8; k++)
                {
                    double r = k == 8 ? 0.0 : reach, turn = k * Math.PI / 4.0;
                    if (Stands(c.x + r * Math.Cos(turn), y, c.z + r * Math.Sin(turn)))
                        return true;
                }
            return false;
        }

        // every spot of a metre's grid where somebody can stand: the floor, the platform, the coaches and their decks
        static List<GVec3> Spots()
        {
            var spots = new List<GVec3>();
            for (double x = -26.5; x <= 26.5; x += 1.0)
                for (double z = -13.5; z <= 13.5; z += 1.0)
                    foreach (double y in new[] { 0.0, CoachShed.DECK })
                        if (Stands(x, y, z))
                            spots.Add(new GVec3((float)x, (float)y, (float)z));
            return spots;
        }

        [Test]
        public void NoStartSeesTheOtherAndNoLineOnFootIsLongerThanTheMapsLimit()
        {
            MotionWorld world = MapWorld.Build(Map);
            List<GVec3> spots = Spots();
            Assert.That(spots.Count, Is.InRange(850, 1150), "m2 to stand on");
            List<GVec3> a = spots.Where(p => p.x < -21f).ToList(), b = spots.Where(p => p.x > 21f).ToList();
            Assert.That(a, Has.Count.InRange(25, 42));
            Assert.That(b, Has.Count.EqualTo(a.Count));
            foreach (GVec3 p in a)
                foreach (GVec3 q in b)
                    foreach (float eye in new[] { 0.4f, 1.12f, 1.6f })
                        Assert.That(Sees(world, p, eye, q, 1.6f), Is.False, "start A " + At(p.x, p.z) + " sees start B " + At(q.x, q.z));
            double longest = 0.0;
            for (int i = 0; i < spots.Count; i++)
                for (int k = i + 1; k < spots.Count; k++)
                {
                    double far = Math.Sqrt(Math.Pow(spots[i].x - spots[k].x, 2) + Math.Pow(spots[i].z - spots[k].z, 2));
                    if (far <= longest || far < 38.0 || !Sees(world, spots[i], 1.6f, spots[k], 1.6f))
                        continue;
                    longest = far;
                    Assert.That(far, Is.LessThanOrEqualTo(LongestLine), At(spots[i].x, spots[i].z) + " sees " + At(spots[k].x, spots[k].z));
                }
            Assert.That(longest, Is.GreaterThan(38.0), "the long lanes are long");
        }

        static bool Sees(MotionWorld world, GVec3 p, float eye, GVec3 q, float head) =>
            !world.RayHits(new GVec3(p.x, p.y + eye, p.z), new GVec3(q.x, q.y + head, q.z), MotionWorld.LayerWorld);

        [Test]
        public void EachStartHoldsAFullSideBehindItsBarrier()
        {
            foreach ((GVec3 at, double yaw) in new[] { (Map.SpawnA, Map.SpawnAYaw), (Map.SpawnB, Map.SpawnBYaw) })
                for (int i = -1; i < 4; i++)
                {
                    // the 1 vs 1's place, and a side of four
                    GVec3 p = i < 0 ? at : TeamRules.SpawnSpot(at, yaw, i);
                    Assert.That(Stands(p.x, 0.0, p.z), Is.True, At(p.x, p.z));
                    Assert.That(Math.Abs(p.x), Is.GreaterThan(CoachShed.HX + Body), "behind the barrier");
                }
            foreach (int i in Map.Barriers)
            {
                MapBox b = Map.Boxes[i];
                Assert.That(Math.Abs(b.Cx) + b.Hx, Is.EqualTo(CoachShed.HX + 0.05).Within(1e-5), "the barrier's face to the start room");
                Assert.That(b.Hz, Is.EqualTo((double)CoachShed.AL_HW), "it closes the whole mouth");
                Assert.That(b.Cy + b.Hy, Is.EqualTo((double)CoachShed.AL_H).Within(1e-5), "up to the lintel");
            }
        }

        [Test]
        public void TheHallAndItsStartRoomsAreClosedOnEverySide()
        {
            MotionWorld world = MapWorld.Build(Map);
            var rng = new Pcg32(7);
            for (int i = 0; i < 30000; i++)
            {
                double x = rng.RandfRange(-CoachShed.HX + 0.05, CoachShed.HX - 0.05), z = rng.RandfRange(-CoachShed.HZ + 0.05, CoachShed.HZ - 0.05);
                double y = rng.RandfRange(0.05, 11.2);
                if (i % 5 == 0)
                {
                    // a start room
                    double side = i % 10 == 0 ? 1.0 : -1.0;
                    x = side * (CoachShed.HX + rng.RandfRange(0.0, CoachShed.AL_D - 0.05));
                    z = -side * rng.RandfRange(CoachShed.AL_Z - CoachShed.AL_HW + 0.05, CoachShed.AL_Z + CoachShed.AL_HW - 0.05);
                    y = rng.RandfRange(0.05, CoachShed.AL_H - 0.05);
                }
                double up = rng.RandfRange(-1.0, 1.0), turn = rng.RandfRange(0.0, Math.PI * 2.0), flat = 90.0 * Math.Sqrt(1.0 - up * up);
                var from = new GVec3((float)x, (float)y, (float)z);
                var to = new GVec3((float)(x + flat * Math.Cos(turn)), (float)(y + 90.0 * up), (float)(z + flat * Math.Sin(turn)));
                Assert.That(world.RayHits(from, to, MotionWorld.LayerWorld), Is.True, At(x, z) + " at " + GStr.Num(y, 2) + " m sees out of the hall");
            }
        }

        // ------------------------------------------------------------------------------------------- the last circle

        [Test]
        public void TenThousandLastCirclesLieOnFreeFloorOrInTheMiddle()
        {
            GRect2[] covers = Map.Obstacles.ToArray();
            int middle = 0, onPlatform = 0;
            for (long seed = 0; seed < 10000; seed++)
            {
                GVec3 c = ArenaRules.ZoneFinalFor(seed * 7919 + 13, Map.HX, Map.HZ, covers, Map.ZoneCenter);
                if (c.x == 0f && c.z == 0f)
                {
                    middle++;
                    continue;
                }
                Assert.That(Math.Abs(c.x), Is.LessThanOrEqualTo(Map.HX - ArenaRules.ZONE_EDGE - 1.0), "off the short walls");
                Assert.That(Math.Abs(c.z), Is.LessThanOrEqualTo(Map.HZ - ArenaRules.ZONE_EDGE - 1.0), "off the long walls");
                double y = Math.Abs(c.x) <= 10.0 && Math.Abs(c.z) <= 2.6 ? CoachShed.DECK : 0.0;
                onPlatform += y > 0.0 ? 1 : 0;
                foreach (MapBox b in Map.Boxes)
                {
                    ShedPiece piece = CoachShed.Pieces[b.Index];
                    if (piece == ShedPiece.Floor || piece == ShedPiece.Platform || b.Barrier)
                        continue;
                    // (a ramp's box runs on inside the platform: what a circle meets of it is its ground, in the list of covers)
                    if (piece == ShedPiece.Ramp)
                        continue;
                    double dx = Math.Max(0.0, Math.Abs(c.x - b.Cx) - b.Hx), dz = Math.Max(0.0, Math.Abs(c.z - b.Cz) - b.Hz);
                    bool over = b.Cy - b.Hy >= y + 2.5;
                    Assert.That(over || Math.Max(dx, dz) >= 1.0 - 1e-4, Is.True, "circle " + At(c.x, c.z) + " in " + piece);
                }
                Assert.That(StandsWithin(c, 0.5), Is.True, "somebody can stand in its middle: " + At(c.x, c.z));
            }
            Assert.That(middle, Is.LessThan(40), "of 10,000 the middle of the platform");
            Assert.That(onPlatform, Is.InRange(500, 6000), "the platform is floor to it");
            Assert.That(Stands(0.0, CoachShed.DECK, 0.0), Is.True, "and the middle is free");
        }
    }
}
