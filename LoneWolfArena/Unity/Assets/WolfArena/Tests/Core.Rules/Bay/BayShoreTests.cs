// The shore of the big map: where each boat comes to rest, and where one stands after the hop off it.
using System;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayShoreTests
    {
        static BayMap Map => BayMapTests.Map();

        static float Way(GVec3 a, GVec3 b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

        [Test]
        public void OffTheBoatOneStandsDryAndRunsUpTheStairs()
        {
            MotionWorld world = Map.NewWorld();
            float river = (float)BayWater.River(BayTown.BOATS_S + 0.2);
            for (int i = 0; i < Map.Landings.Length; i++)
            {
                BaySpot l = Map.Landings[i];
                string where = string.Format(CultureInfo.InvariantCulture, "landing {0} at {1:0}, {2:0}", i, l.X, l.Z);
                GVec3 on = BayPlaces.Ashore(l);
                var s = FighterMotion.Spawn(on, l.Yaw + Math.PI, world);
                for (int t = 0; t < 12; t++)
                    s = FighterMotion.Step(s, world);
                Assert.Greater(s.Position.y - river, 0.3f, where + ": he stands in the river");
                Assert.IsTrue(s.OnFloor, where + ": he stands on nothing");
                Assert.Less(Way(s.Position, on), 0.05f, where + ": something pushes him away");
                for (int t = 0; t < 180; t++)
                {
                    s.MoveDir = new GVec2(0f, 1f);
                    FighterMotion.SetSprint(ref s, false, false);
                    s = FighterMotion.Step(s, world);
                }
                Assert.Greater(Way(s.Position, on), 10f, where + ": three seconds of the stick bring him nowhere");
                Assert.Greater(s.Position.y, on.y + 1f, where + ": he does not go up");
            }
        }

        [Test]
        public void EachBoatRestsWithItsBowAtTheBankAndStandsInNothing()
        {
            MotionWorld world = Map.NewWorld();
            float river = (float)BayWater.River(BayTown.BOATS_S);
            int atTheBank = 0;
            for (int i = 0; i < Map.Landings.Length; i++)
            {
                BaySpot l = Map.Landings[i];
                GVec3 way = BayPlaces.Out(l), aside = new GVec3(way.z, 0f, -way.x);
                float far = BayPlaces.BoatEnd(l, world, river);
                string where = string.Format(CultureInfo.InvariantCulture, "landing {0}: its boat {1:0.0} m out", i, far);
                Assert.That(far, Is.InRange(BayPlaces.BOW + 1f, 11f), where);
                GVec3 At(float along, float side, float y) => new GVec3(l.X + way.x * along + aside.x * side, y, l.Z + way.z * along + aside.z * side);
                for (float along = far - BayPlaces.BOW; along < far + BayPlaces.STERN; along += 0.5f)
                {
                    GVec3 mid = At(along, 0f, river + 0.3f);
                    if (Math.Max(Math.Abs(mid.x), Math.Abs(mid.z)) > BayMap.HALF - 0.8f)
                        break;                                   // (the river runs on beyond the map's edge)
                    foreach (float up in new[] { 0.05f, 0.4f, 0.8f })
                        Assert.IsFalse(world.RayHits(At(along, -0.7f, river + up), At(along, 0.7f, river + up), MotionWorld.LayerWorld), where + " stands in something, " + along);
                }
                GVec3 bank = At(far - BayPlaces.BOW - 0.6f, 0f, 3.2f);
                atTheBank += world.RayHits(bank, new GVec3(bank.x, river + 0.3f, bank.z), MotionWorld.LayerWorld) ? 1 : 0;
            }
            Assert.GreaterOrEqual(atTheBank, Map.Landings.Length - 2, "boats that stop out on the water");
        }
    }
}
