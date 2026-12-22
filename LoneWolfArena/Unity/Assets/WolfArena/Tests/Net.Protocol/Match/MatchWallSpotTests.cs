// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchWallSpotTests.cs. WHERE THE ROOM WILL PUT A SHIELD WALL
// DOWN (MatchWallSpot, the ghost of the wall in hand): Goldens/Match/wall_spot.json, made by wall_spot.mjs from the match
// server's own wallSpot (its head says how): a thrower standing, crouched and lying (its body along the aim, across it
// and turned round), looking down to up, in the open, before walls near and far, a low box and a shield wall, with
// fighters in the way: the phone's spot is the room's, and none where the room puts none.
// [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class MatchWallSpotTests
    {
        const double Most = 0.00002;    // m: the file's rounding, and the phone's single precision

        [Test]
        public void TheGhostStandsWhereTheRoomPutsTheWall()
        {
            Dictionary<string, object> root = MatchVectors.Obj(MatchVectors.Load("wall_spot.json"));
            List<object> lists = MatchVectors.Arr(root["others"]), rows = MatchVectors.Arr(root["rows"]);
            var spot = new MatchWallSpot();
            var bad = new List<string>();
            int put = 0, none = 0, lying = 0;
            double most = 0;
            foreach (object row in rows)
            {
                List<object> r = MatchVectors.Arr(row);
                double V(int i) => MatchVectors.D(r[i]);
                Near(spot, MatchVectors.Arr(lists[(int)V(1)]));
                var stance = (MatchStance)(int)V(2);
                var feet = new GVec3((float)V(3), (float)V(4), (float)V(5));
                bool got = spot.Of(feet, stance, V(8), V(6), V(7), V(9), out GVec3 at);
                bool want = V(10) > 0;
                if (want) put++;
                else none++;
                if (stance == MatchStance.Prone) lying++;
                double off = got && want
                    ? Math.Max(Math.Abs(at.x - V(11)), Math.Max(Math.Abs(at.y - V(12)), Math.Abs(at.z - V(13)))) : 0;
                most = Math.Max(most, off);
                if (got != want || off > Most)
                    bad.Add(string.Format(CultureInfo.InvariantCulture, "world {0}, others {1}, {2}, yaw {3:0.00}, pitch {4:0.00}, lies {5:0.00}: {6} for {7}, {8:0.00000} off",
                        V(0), V(1), stance, V(6), V(7), V(8), got ? "a wall" : "none", want ? "a wall" : "none", off));
            }
            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0} spots, {1} times none, {2} of them lying: at most {3:0.000000} m off", put, none, lying, most));
            if (bad.Count > 6) bad.RemoveRange(6, bad.Count - 6);
            Assert.That(bad, Is.Empty);
            Assert.That(put, Is.GreaterThan(2000));
            Assert.That(none, Is.GreaterThan(400));
        }

        static void Near(MatchWallSpot spot, List<object> list)
        {
            spot.Clear();
            foreach (object o in list)
            {
                List<object> f = MatchVectors.Arr(o);
                double V(int i) => MatchVectors.D(f[i]);
                if (V(6) > 0)       // (the caller tells the living ones)
                    spot.Other(V(1), V(2), V(3), (MatchStance)(int)V(0), V(0) == 2 ? V(5) : V(4));
            }
        }

        // A fighter that went away is in nobody's way, and one that comes back is; more of them than a match has fighters
        // are left out, not thrown at.
        [Test]
        public void TheFightersNearAreThoseToldSinceTheLastClear()
        {
            var spot = new MatchWallSpot();
            var feet = new GVec3(1f, 0f, 2f);
            Assert.That(spot.Of(feet, MatchStance.Stand, 0, 0, 0, MatchWallSpot.Reach, out GVec3 at), Is.True);
            Assert.That(at.z, Is.EqualTo(2 - 2.2).Within(1e-5));
            spot.Other(1, 0, 2 - 1.8, MatchStance.Stand, 0);
            Assert.That(spot.Of(feet, MatchStance.Stand, 0, 0, 0, MatchWallSpot.Reach, out at), Is.True);
            Assert.That(at.z, Is.GreaterThan(2 - 1.6f), "in front of the one in the way");
            spot.Clear();
            Assert.That(spot.Of(feet, MatchStance.Stand, 0, 0, 0, MatchWallSpot.Reach, out at), Is.True);
            Assert.That(at.z, Is.EqualTo(2 - 2.2).Within(1e-5), "gone");
            for (int i = 0; i < 40; i++)
                spot.Other(1, 0, 2 - 0.9, MatchStance.Stand, 0);
            Assert.That(spot.Of(feet, MatchStance.Stand, 0, 0, 0, MatchWallSpot.Reach, out _), Is.False, "right in front: no wall");
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocated()
        {
            var spot = new MatchWallSpot();
            void Once()
            {
                spot.Clear();
                spot.Other(1, 0, -1.8, MatchStance.Stand, 0);
                spot.Other(3, 0, -1.8, MatchStance.Prone, 1);
                spot.Of(new GVec3(1f, 0f, 0f), MatchStance.Prone, 0.3, 0.1, -0.2, MatchWallSpot.Reach, out _);
            }
            Once();
            Once();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) Once();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }
    }
}
