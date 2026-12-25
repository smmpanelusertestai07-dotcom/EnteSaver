using System;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// The map slot (mapslot lane): the maps this game has by their number (Maps), what each one says of itself (MapData),
    /// and the movement's world made of each map's own boxes, with its own barriers (MapWorld). Engine-free: dotnet and the
    /// Editor alike.
    /// </summary>
    public sealed class MapsTests
    {
        // a yard of a floor, a wall and two barriers, the barriers not last
        static MapData Yard(int id = 250)
        {
            MapBox Box(int i, double x, double y, double z, double hx, double hy, double hz, bool barrier = false) =>
                new MapBox(i, x, y, z, hx, hy, hz, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, false, barrier);
            return new MapData(id, "YARD", 30f, 12f, new GVec3(-28f, 0f, 1f), -1f, new GVec3(28f, 0f, -1f), 1f, new GVec3(0f, 0f, 2f), 40f,
                new GRect2(-30f, -15f, 60f, 30f), new[]
                {
                    Box(0, 0, -0.5, 0, 40, 0.5, 40), Box(1, -26, 2, 0, 0.15, 2, 3, true), Box(2, 26, 2, 0, 0.15, 2, 3, true), Box(3, 0, 1.5, 0, 2, 1.5, 2),
                });
        }

        [Test]
        public void TheFirstArenaIsCargoCageAsTheMatchServerHasIt()
        {
            Assert.That(Maps.First, Is.EqualTo(1).And.EqualTo(Maps.CargoCage), "WELCOME's 1");
            Assert.That(Maps.Ids[0], Is.EqualTo(Maps.First));
            MapData cargo = Maps.Of(Maps.CargoCage);
            Assert.That(cargo.Name, Is.EqualTo("CARGO CAGE"));
            // server/match/src/core/gen/map_cargo.js: constants, spawn_a, spawn_b, zone_center, zone_start_radius, map_rect
            Assert.That(new[] { cargo.HX, cargo.HZ }, Is.EqualTo(new[] { 21f, 15f }));
            Assert.That(cargo.SpawnA, Is.EqualTo(new GVec3(-23f, 0f, 0f)));
            Assert.That(cargo.SpawnB, Is.EqualTo(new GVec3(23f, 0f, 0f)));
            Assert.That(new[] { cargo.SpawnAYaw, cargo.SpawnBYaw }, Is.EqualTo(new[] { -1.5707963267948966, 1.5707963267948966 }));
            Assert.That(cargo.ZoneCenter, Is.EqualTo(new GVec3(0f, 0f, 0f)));
            Assert.That(cargo.ZoneStartRadius, Is.EqualTo(47f));
            Assert.That(cargo.Rect, Is.EqualTo(new GRect2((float)-27.600000381469727, (float)-15.600000381469727, (float)55.20000076293945, (float)31.200000762939453)));
            Assert.That(cargo.Boxes.Length, Is.EqualTo(MapColliders.COUNT));
            Assert.That(cargo.Barriers.ToArray(), Is.EqualTo(Enumerable.Range(MapColliders.COUNT - MapColliders.BARRIER_COUNT, MapColliders.BARRIER_COUNT)));
        }

        [Test]
        public void EveryMapHasItsOwnNumberAndNameAndAFairStart()
        {
            Assert.That(Maps.Ids, Is.Unique);
            Assert.That(Maps.Ids.Select(id => Maps.Of(id).Name), Is.Unique);
            foreach (int id in Maps.Ids)
            {
                MapData map = Maps.Of(id);
                Assert.That(map.Id, Is.EqualTo(id));
                Assert.That(Maps.Has(id), Is.True);
                Assert.That(map.Barriers.Length, Is.EqualTo(2), map.Name + ": one at each start");
                Assert.That(map.SpawnB, Is.EqualTo(new GVec3(-map.SpawnA.x, map.SpawnA.y, -map.SpawnA.z)), map.Name + ": the starts turned by half a turn");
                Assert.That(Math.Abs(map.SpawnBYaw - map.SpawnAYaw), Is.EqualTo(Math.PI).Within(1e-12), map.Name + ": and their looks");
            }
            Assert.That(Maps.Has(0), Is.False);
            Assert.That(Maps.Of(255), Is.Null, "a map this game has not got");
            Assert.That(Maps.OrFirst(255), Is.SameAs(Maps.Of(Maps.First)));
        }

        /// Where the closing zone starts in each hall: the floors of its own boxes, start rooms and all, are dry until stage 2
        /// begins, and the water reaches the farthest of them within a few seconds of the horn, in teams (120 s) too.
        [Test]
        public void TheFloodStartsJustBeyondEachHallsFarthestFloor()
        {
            foreach (int id in Maps.Ids)
            {
                MapData map = Maps.Of(id);
                double far = 0.0;
                foreach (MapBox b in map.Boxes)
                {
                    double top = b.Cy + Math.Abs(b.Xy) * b.Hx + Math.Abs(b.Yy) * b.Hy + Math.Abs(b.Zy) * b.Hz;
                    if (b.Barrier || Math.Abs(top) > 0.1)
                        continue;                       // (a floor: its top at height 0)
                    double x = Math.Abs(b.Cx) + Math.Abs(b.Xx) * b.Hx + Math.Abs(b.Yx) * b.Hy + Math.Abs(b.Zx) * b.Hz;
                    double z = Math.Abs(b.Cz) + Math.Abs(b.Xz) * b.Hx + Math.Abs(b.Yz) * b.Hy + Math.Abs(b.Zz) * b.Hz;
                    far = Math.Max(far, Math.Sqrt(x * x + z * z));
                }
                Assert.That(map.FarthestFloor, Is.EqualTo(far).Within(0.6), map.Name + ": as its boxes have it (each floor goes a little under its walls)");
                double start = RoundRules.ZoneStartFor(map.Rect, map.ZoneStartRadius, false, map.FarthestFloor);
                Assert.That(start, Is.InRange(far + 1.0, far + 2.0), map.Name);
                Assert.That(start, Is.LessThan(map.ZoneStartRadius));
                foreach (double stage2 in new[] { RoundRules.STAGE2_S, RoundRules.SQUAD_STAGE2_S })
                {
                    Assert.That(RoundRules.ZoneRadiusAt(RoundRules.STAGE1_S, start, stage2), Is.GreaterThan(far), map.Name + ": dry until the horn");
                    Assert.That(RoundRules.ZoneRadiusAt(RoundRules.STAGE1_S + 8.0, start, stage2), Is.LessThan(far), map.Name + ": water 8 s after it");
                }
            }
        }

        [Test]
        public void ATestsOwnMapIsThereUntilItIsDisposed()
        {
            int before = Maps.Ids.Count;
            MapData yard = Yard();
            using (Maps.WithForTests(yard))
            {
                Assert.That(Maps.Of(250), Is.SameAs(yard));
                Assert.That(Maps.Ids.Count, Is.EqualTo(before + 1));
                Assert.That(Maps.Ids, Has.Member(250));
                Assert.That(Maps.Of(Maps.First).Name, Is.EqualTo("CARGO CAGE"));
            }
            Assert.That(Maps.Has(250), Is.False);
            Assert.That(Maps.Ids.Count, Is.EqualTo(before));
        }

        [Test]
        public void AMapsWorldIsItsOwnBoxesAndSwitchesItsOwnBarriers()
        {
            MapData yard = Yard();
            using (Maps.WithForTests(yard))
            {
                MotionWorld world = MapWorld.Build(yard);
                Assert.That(world.Map, Is.EqualTo(250));
                Assert.That(world.Count, Is.EqualTo(4));
                world.GetBox(3, out GVec3 c, out GVec3 h, out _, out _, out _, out int layer);
                Assert.That(c, Is.EqualTo(new GVec3(0f, 1.5f, 0f)));
                Assert.That(h, Is.EqualTo(new GVec3(2f, 1.5f, 2f)));
                Assert.That(layer, Is.EqualTo(MotionWorld.LayerWorld));
                foreach (bool on in new[] { false, true, false })
                {
                    MapWorld.SetBarriers(world, on);
                    Assert.That(MapWorld.BarriersOn(world), Is.EqualTo(on));
                    Assert.That(Enumerable.Range(0, 4).Select(world.IsSolid), Is.EqualTo(new[] { true, on, on, true }));
                }
                Assert.That(MapWorld.BarriersOn(MapWorld.Build(yard, true)), Is.True);

                // the first arena's beside it
                MotionWorld cargo = MapWorld.Build();
                Assert.That(cargo.Map, Is.EqualTo(Maps.CargoCage));
                MapWorld.SetBarriers(cargo, true);
                Assert.That(MapWorld.BarriersOn(cargo), Is.True);
                Assert.That(MapWorld.BarriersOn(world), Is.False, "each world its own");
            }
            var own = new MotionWorld();
            own.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(5f, 0.5f, 5f), 0f);
            Assert.That(own.Map, Is.Zero, "a world of no map");
            MapWorld.SetBarriers(own, true);
            Assert.That(MapWorld.BarriersOn(own), Is.False, "which has no barriers");
            Assert.Throws<ArgumentNullException>(() => MapWorld.Build(null, false));
        }

        [Test]
        public void EveryMapsPalletsHaveTheirLowSteps()
        {
            foreach (int id in Maps.Ids)
            {
                MapData map = Maps.Of(id);
                Assert.That(map.Steps.ToArray().Select(s => s.Index), Is.EqualTo(Enumerable.Range(map.Boxes.Length, map.Steps.Length)), map.Name);
                Assert.That(MapWorld.Build(map).Count, Is.EqualTo(MapWorld.CountOf(map)), map.Name);
                Assert.That(MapWorld.Build(map, false, false).Count, Is.EqualTo(map.Boxes.Length), map.Name + " without them");
            }
            // a hall with one pallet of 0.144 m on its floor: one step, 0.17 m wider on every side and half as high
            MapBox B(int k, double cy, double hx, double hy, double hz) =>
                new MapBox(k, 0.0, cy, 0.0, hx, hy, hz, 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, false, false);
            var hall = new MapData(251, "HALL", 9f, 9f, new GVec3(-8f, 0f, 0f), 0.0, new GVec3(8f, 0f, 0f), 0.0, new GVec3(0f, 0f, 0f), 20f,
                new GRect2(-9f, -9f, 18f, 18f), new[] { B(0, -0.5, 9.0, 0.5, 9.0), B(1, 0.072, 0.6, 0.072, 0.5) });
            Assert.That(hall.Steps.Length, Is.EqualTo(1));
            MotionWorld world = MapWorld.Build(hall);
            Assert.That(world.Count, Is.EqualTo(3));
            world.GetBox(2, out GVec3 c, out GVec3 h, out _, out _, out _, out int layer);
            Assert.That(layer, Is.EqualTo(MotionWorld.LayerStep), "under the feet alone");
            Assert.That(h.x, Is.EqualTo(0.77f).Within(1e-6f));
            Assert.That(h.z, Is.EqualTo(0.67f).Within(1e-6f));
            Assert.That(c.y + h.y, Is.EqualTo(0.072f).Within(1e-6f), "half the pallet's height");
        }

        [Test]
        public void AMapsBoxesStandAtTheirOwnPlacesAndItsNumberIsAByte()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Yard(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Yard(256));
            var wrong = new[] { new MapBox(1, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, false, false) };
            Assert.Throws<ArgumentException>(() => new MapData(9, "WRONG", 1f, 1f, default, 0f, default, 0f, default, 1f, default, wrong));
        }

        [Test]
        public void ARoomIsPlayedOnTheMapItsRulesNameWhenThisGameHasIt()
        {
            Assert.That(new[] { Maps.OfRoom(null), Maps.OfRoom(new GDict()), Maps.OfRoom(RoomRules.Classic(2)) }, Is.All.EqualTo(Maps.First));
            GDict rules = RoomRules.Classic(2);
            rules[RoomRules.MAP] = (long)Maps.CoachShed;
            Assert.That(Maps.OfRoom(RoomRules.Parse(RoomRules.Text(rules))), Is.EqualTo(Maps.CoachShed));
            rules[RoomRules.MAP] = 77L;
            Assert.That(Maps.OfRoom(rules), Is.EqualTo(Maps.First), "a newer game's");
        }
    }
}
