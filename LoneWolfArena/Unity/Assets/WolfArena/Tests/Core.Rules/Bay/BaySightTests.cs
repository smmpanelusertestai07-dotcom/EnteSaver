// What a head of the big map asks before it fires: does anything stand between two points. The cells of the ground give the same
// answer as every box asked one after the other, with nothing sorted and nothing left behind.
using System;
using System.Diagnostics;
using NUnit.Framework;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BaySightTests
    {
        [Test]
        public void TheCellsGiveTheSameLinesOfSightAsAskingEveryBox()
        {
            BayMap map = BayMapTests.Map();
            MotionWorld with = map.NewWorld(), without = map.NewWorld(null, false);
            var dice = new Random(26);
            var from = new GVec3[3000];
            var to = new GVec3[from.Length];
            for (int i = 0; i < from.Length; i++)
            {
                double way = dice.NextDouble() * Math.PI * 2.0, far = 5.0 + dice.NextDouble() * 115.0;
                from[i] = new GVec3((float)(dice.NextDouble() * 360.0 - 180.0), (float)(1.0 + dice.NextDouble() * 12.0), (float)(dice.NextDouble() * 360.0 - 180.0));
                to[i] = from[i] + new GVec3((float)(Math.Cos(way) * far), (float)(dice.NextDouble() * 6.0 - 3.0), (float)(Math.Sin(way) * far));
            }
            const int mask = MotionWorld.LayerWorld | MotionWorld.LayerShield;
            int blocked = 0, other = 0;
            var clock = Stopwatch.StartNew();
            var said = new bool[from.Length];
            for (int i = 0; i < from.Length; i++)
                blocked += (said[i] = with.RayHits(from[i], to[i], mask)) ? 1 : 0;
            double us = clock.Elapsed.TotalMilliseconds * 1000.0 / from.Length;
            for (int i = 0; i < from.Length; i++)
                other += said[i] != without.RayHits(from[i], to[i], mask) ? 1 : 0;
            TestContext.WriteLine(from.Length + " lines, " + blocked + " blocked, " + us.ToString("0.0") + " us each");
            Assert.AreEqual(0, other, "lines on which the cells say something else");
            Assert.That(blocked, Is.InRange(from.Length / 10, from.Length * 9 / 10), "the lines prove little");
        }
    }
}
