// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchWallBoxesTests.cs. THE SHIELD WALL THE PHONE'S FIGHTER WALKS
// AGAINST IS THE ROOM'S: Goldens/Match/wall_boxes.json, made by wall_boxes.mjs from the match server's own world (its head
// says how): walls at the values their WALL events carry, box by box, against the boxes MatchPrediction.WallUp puts into its
// world for the same event. A corner a few mm off is another corner: the run that passes it here is stopped there. The
// same steps in single precision on both sides; what may differ is the last place of the turn (each machine's own
// single-precision arc tangent, sine and cosine: LookAtBasis) and with it of a place, under 2 um on the map.
// [Category("Golden")]: it reads the goldens.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public sealed class MatchWallBoxesTests
    {
        // units in the last place: of the turn (up to pi) for the axes, of the place for a centre
        const int LastPlaces = 2;

        [Test]
        public void ThePredictionsWallIsTheRoomsBoxByBox()
        {
            Dictionary<string, object> root = MatchVectors.Obj(MatchVectors.Load("wall_boxes.json"));
            List<object> half = MatchVectors.Arr(root["half"]), rows = MatchVectors.Arr(root["rows"]);
            int same = 0, all = 0;
            double most = 0;
            var bad = new List<string>();
            foreach (object row in rows)
            {
                List<object> r = MatchVectors.Arr(row);
                float V(int i) => (float)MatchVectors.D(r[i]);
                var world = new MotionWorld();
                var p = new MatchPrediction(world);
                p.WallUp(7, MatchQuant.PosOf16((short)V(0)), MatchQuant.PosOf16((short)V(1)), MatchQuant.PosOf16((short)V(2)),
                    MatchQuant.YawOf16((ushort)V(3)));
                for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
                {
                    world.GetBox(k, out GVec3 c, out GVec3 h, out GVec3 x, out GVec3 y, out GVec3 z, out int layer);
                    int at = 4 + k * 7;
                    Assert.That(layer, Is.EqualTo(MotionWorld.LayerShield));
                    Assert.That((h.x, h.y, h.z), Is.EqualTo(((float)MatchVectors.D(half[0]), (float)MatchVectors.D(half[1]), (float)MatchVectors.D(half[2]))));
                    Assert.That((x.y, y.x, y.y, y.z, z.y), Is.EqualTo((0f, 0f, 1f, 0f, 0f)));
                    foreach ((float mine, int i) in new[] { (c.x, at), (c.y, at + 1), (c.z, at + 2), (x.x, at + 3), (x.z, at + 4), (z.x, at + 5), (z.z, at + 6) })
                    {
                        all++;
                        double off = Math.Abs((double)mine - V(i));
                        most = Math.Max(most, off);
                        if (mine == V(i)) same++;
                        else if (off > LastPlaces * Math.Pow(2, Math.Floor(Math.Log(Math.Max(Math.Abs(V(i)), 2), 2)) - 23))
                            bad.Add(string.Format(CultureInfo.InvariantCulture, "wall ({0}, {1}, {2}, {3}), box {4}, number {5}: {6:R} for {7:R}",
                                V(0), V(1), V(2), V(3), k, i - at, mine, V(i)));
                    }
                }
                p.WallGone(7);
                for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
                    Assert.Throws<ArgumentException>(() => world.IsSolid(k), "a wall that went leaves no box");
            }
            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} walls: {1} of {2} numbers the same to the bit, the others at most {3:0.0000000} off",
                rows.Count, same, all, most));
            if (bad.Count > 6) bad.RemoveRange(6, bad.Count - 6);
            Assert.That(bad, Is.Empty);
            Assert.That(rows.Count, Is.EqualTo(120));
            Assert.That(same, Is.GreaterThan(all * 3 / 4), "most of them to the bit");
        }
    }
}
