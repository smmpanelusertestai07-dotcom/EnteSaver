using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// The map's boxes as the movement's world (MapWorld, unity/arena STEP 2b): MapColliders' every box at its own index on
    /// LayerWorld with Godot's floats, the spawn barriers off as Godot builds them and switched by SetBarriers alone, and a
    /// fighter run from spawn A into the hall stopped at the barrier's face while it is on (the PREP) and through the
    /// alcove's mouth once it is off. Engine-free: dotnet and the Editor alike.
    /// </summary>
    [Category("Golden")]
    public sealed class MapWorldTests
    {
        // map_builder.gd spawn_a: Vector3(-HX - 2, 0, 0) facing +X (spawn A's yaw -PI / 2), into the hall
        static readonly GVec3 SpawnA = new GVec3(-23f, 0f, 0f);
        const double SpawnAYaw = -Math.PI * 0.5;

        [Test]
        public void EveryBoxOfTheMapIsInTheWorldAtItsIndexWithGodotsFloats()
        {
            MotionWorld world = MapWorld.Build();
            Assert.That(world.Count, Is.EqualTo(MapWorld.Count), "and the steps after them (MapStepsTests)");
            Assert.That(MapWorld.Build(false, false).Count, Is.EqualTo(MapColliders.COUNT), "the map as Godot has it");
            ReadOnlySpan<MapBox> boxes = MapColliders.Boxes;
            int barriers = 0;
            for (int i = 0; i < boxes.Length; i++)
            {
                MapBox b = boxes[i];
                world.GetBox(b.Index, out GVec3 c, out GVec3 h, out GVec3 x, out GVec3 y, out GVec3 z, out int layer);
                string what = "box " + b.Index;
                Assert.That(c, Is.EqualTo(new GVec3((float)b.Cx, (float)b.Cy, (float)b.Cz)), what + ": the centre");
                Assert.That(h, Is.EqualTo(new GVec3((float)b.Hx, (float)b.Hy, (float)b.Hz)), what + ": the half size");
                Assert.That(x, Is.EqualTo(new GVec3((float)b.Xx, (float)b.Xy, (float)b.Xz)), what + ": its X axis");
                Assert.That(y, Is.EqualTo(new GVec3((float)b.Yx, (float)b.Yy, (float)b.Yz)), what + ": its Y axis");
                Assert.That(z, Is.EqualTo(new GVec3((float)b.Zx, (float)b.Zy, (float)b.Zz)), what + ": its Z axis");
                Assert.That(layer, Is.EqualTo(MotionWorld.LayerWorld), what + ": Fighter.LAYER_WORLD");
                Assert.That(world.IsSolid(b.Index), Is.EqualTo(!b.Barrier), what + ": solid but for a barrier, built off");
                if (b.Barrier)
                    barriers++;
            }
            Assert.That(barriers, Is.EqualTo(MapColliders.BARRIER_COUNT));
            Assert.That(MapWorld.BarriersOn(world), Is.False);
            Assert.That(MapWorld.BarriersOn(MapWorld.Build(true)), Is.True, "built with the barriers on");
        }

        [Test]
        public void SetBarriersSwitchesTheBarriersAlone()
        {
            MotionWorld world = MapWorld.Build();
            ReadOnlySpan<MapBox> boxes = MapColliders.Boxes;
            foreach (bool on in new[] { true, false, true })
            {
                MapWorld.SetBarriers(world, on);
                Assert.That(MapWorld.BarriersOn(world), Is.EqualTo(on));
                for (int i = 0; i < boxes.Length; i++)
                    Assert.That(world.IsSolid(boxes[i].Index), Is.EqualTo(boxes[i].Solid(on)), "box " + boxes[i].Index);
            }
            Assert.Throws<ArgumentNullException>(() => MapWorld.SetBarriers(null, true));
        }

        [Test]
        public void TheBarrierHoldsARunFromSpawnAWhileItIsOn()
        {
            // the barrier at the alcove's mouth: its face toward the alcove, where a body's capsule stops
            MapBox barrier = default;
            foreach (MapBox b in MapColliders.Boxes)
                if (b.Barrier && b.Cx < 0.0)
                    barrier = b;
            Assert.That(barrier.Barrier, Is.True, "spawn A's barrier");
            double face = barrier.Cx - Math.Abs(barrier.Xx) * barrier.Hx - Math.Abs(barrier.Zx) * barrier.Hz;

            FighterMotionState held = RunIntoTheHall(true);
            Assert.That(held.Position.x, Is.EqualTo(face - FighterMotion.STAND_RADIUS).Within(0.01),
                "the barrier stops the body at its face");
            Assert.That(held.OnFloor, Is.True);
            Assert.That(held.OnWall, Is.True, "against it");

            FighterMotionState free = RunIntoTheHall(false);
            Assert.That(free.Position.x, Is.GreaterThan(face + 1.0), "off, the body runs out of the alcove");
            Assert.That(free.OnFloor, Is.True);
        }

        // two seconds of the stick forward from spawn A, the barriers on or off
        static FighterMotionState RunIntoTheHall(bool barriersOn)
        {
            MotionWorld world = MapWorld.Build(barriersOn);
            FighterMotionState s = FighterMotion.Spawn(SpawnA, SpawnAYaw, world);
            for (int t = 0; t < 10; t++)
                s = FighterMotion.Step(s, world);
            Assert.That(s.OnFloor, Is.True, "settled on the alcove's floor");
            s.MoveDir = new GVec2(0f, 1f);
            for (int t = 0; t < 120; t++)
                s = FighterMotion.Step(s, world);
            return s;
        }
    }
}
