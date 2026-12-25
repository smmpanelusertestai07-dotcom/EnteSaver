// The finished things of the big map: all are there, light enough for a cheap phone, whole, and as big as they should be.
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayPropListTests
    {
        static readonly string[] Landmarks = { "cinema", "chimney", "tank", "signal", "clock", "bus", "stand", "pump", "teashed", "rack", "chilli", "banyan" };
        static BayPropList list;

        internal static byte[] Bytes(string name)
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            return File.ReadAllBytes(Path.Combine(dir, "Assets/WolfArena/Resources/Art/map/bay/props", name));
        }

        internal static BayPropList List() => list ??= new BayPropList(Bytes("things.bytes"));

        [Test]
        public void TheTwelveLargeThingsAreThereNearAndFar()
        {
            foreach (string name in Landmarks)
            {
                int i = List().Find(name);
                Assert.GreaterOrEqual(i, 0, name);
                BayThing t = List().Things[i];
                Assert.IsFalse(t.Plant, name);
                Assert.That(t.Near.Triangles, Is.InRange(200, 3000), name + " near");
                Assert.That(t.Far.Triangles, Is.InRange(30, 600), name + " far: a fifth of what the near form may have");
            }
            Assert.AreEqual(-1, List().Find("nothing"));
        }

        [Test]
        public void EveryThingIsLightAndWhole()
        {
            foreach (BayThing t in List().Things)
            {
                Assert.LessOrEqual(t.Near.Triangles, t.Plant ? 220 : 5000, t.Name);
                Assert.LessOrEqual(t.Far.Triangles, t.Plant ? 60 : 1650, t.Name);
                foreach (BayThingForm f in new[] { t.Near, t.Far })
                {
                    Assert.LessOrEqual(f.End, List().Data.Length, t.Name);
                    int most = 0;
                    for (int i = 0; i < f.Triangles * 3; i++)
                        most = Math.Max(most, List().Index(f, i));
                    Assert.Less(most, f.Corners, t.Name);
                    float light = 0f, low = 0f, high = 0f;
                    for (int i = 0; i < f.Corners; i++)
                    {
                        List().Corner(f, i, out GVec3 p, out GVec3 n, out _, out _, out _);
                        light = Math.Max(light, MathF.Abs(MathF.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z) - 1f));
                        low = Math.Min(low, p.y);
                        high = Math.Max(high, p.y);
                    }
                    Assert.Less(light, .02f, t.Name + " light");
                    Assert.Greater(low, -.4f, t.Name);
                    Assert.Less(high, 24f, t.Name);
                }
                Assert.AreEqual(List().Data.Length, List().Things.Last().Far.End, "nothing behind the last thing");
            }
        }

        [TestCase("chimney", 21f, 24f, 4.6f)]
        [TestCase("tank", 13f, 14.5f, 5.4f)]
        [TestCase("signal", 11f, 15f, 4f)]
        [TestCase("clock", 15f, 18f, 3.4f)]
        [TestCase("cinema", 15f, 17.5f, 13f)]
        [TestCase("bus", 3f, 3.8f, 8.8f)]
        [TestCase("stand", 4f, 5.3f, 12f)]
        public void ItIsAsBigAsItShouldBe(string name, float low, float high, float wide)
        {
            BayThing t = List().Things[List().Find(name)];
            Assert.That(t.MaxY, Is.InRange(low, high));
            Assert.That(t.MaxX - t.MinX, Is.InRange(wide - .1f, wide + 2.6f));
        }

        [Test]
        public void SolidBoxesLieInsideTheThing()
        {
            foreach (BayThing t in List().Things)
                foreach (BayThingBox b in t.Boxes)
                {
                    Assert.That(b.X - b.SizeX / 2, Is.GreaterThanOrEqualTo(t.MinX - .15f), t.Name);
                    Assert.That(b.X + b.SizeX / 2, Is.LessThanOrEqualTo(t.MaxX + .15f), t.Name);
                    Assert.That(b.Z - b.SizeZ / 2, Is.GreaterThanOrEqualTo(t.MinZ - .15f), t.Name);
                    Assert.That(b.Z + b.SizeZ / 2, Is.LessThanOrEqualTo(t.MaxZ + .15f), t.Name);
                    Assert.That(b.Y + b.SizeY / 2, Is.LessThanOrEqualTo(t.MaxY + .15f), t.Name);
                }
        }

        [Test]
        public void PlantsStandStillAtTheFootAndMoveAtTheTop()
        {
            int plants = 0;
            foreach (BayThing t in List().Things.Where(t => t.Plant))
            {
                plants++;
                int low = 255, high = 0;
                for (int i = 0; i < t.Near.Corners; i++)
                {
                    List().Corner(t.Near, i, out GVec3 p, out _, out byte sway, out _, out _);
                    if (p.y < .06f && t.Name != "lotus")
                        Assert.LessOrEqual(sway, 13, t.Name + " foot");
                    low = Math.Min(low, sway);
                    high = Math.Max(high, sway);
                }
                Assert.Less(low, 80, t.Name);
                Assert.Greater(high, 20, t.Name);
            }
            Assert.GreaterOrEqual(plants, 8);
        }
    }
}
