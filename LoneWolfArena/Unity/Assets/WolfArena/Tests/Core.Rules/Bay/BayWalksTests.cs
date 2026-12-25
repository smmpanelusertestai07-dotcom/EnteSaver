// FOUR HUNDRED WALKS ON THE BIG MAP by the phone's own movement, for the match server to be held to them
// (server/match/test/bay_map.test.mjs walks the same ones): where both end at another place a fighter would be pulled
// back in an online match. Goldens/Match/bay_walks.json: "of" names the map file they were walked on (as gen/map_bay.js does),
// walks[i] = [x, y, z, yaw, way of going, then x, y, z after every fiftieth tick]. After a change of the map:
//
//   node LoneWolfArena/tools/match/bay_map.mjs
//   cd LoneWolfArena/Unity && WA_WRITE_FROM_UNITY=1 dotnet test Dotnet/WolfArena.Core.Rules.Tests/*.csproj --filter "FullyQualifiedName~BayWalks"
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayWalksTests
    {
        const int WALKS = 400, TICKS = 150, EVERY = 50;

        static string Root()
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            return dir;
        }

        /// <summary>Tick t's way of going: 0 a sprint, 1 a run in a bow, 2 a run with jumps, 3 crouched and slanting, 4 a sprint that turns round.</summary>
        static FighterMotionState Tick(FighterMotionState s, int how, int t, MotionWorld world)
        {
            s.MoveDir = how == 3 ? new GVec2(0.6f, 0.8f) : new GVec2(0f, 1f);
            if (how == 1)
                s.AimYaw += 0.015625;
            if (how == 4 && t == 75)
                s.AimYaw += 2.5;
            if (how == 3 && t == 1)
                FighterMotion.SetStance(ref s, Stance.Crouch, world);
            FighterMotion.SetSprint(ref s, how == 0 || how == 4, false);
            if (how == 2 && t % 40 == 0)
                FighterMotion.DoJump(ref s);
            return FighterMotion.Step(s, world);
        }

        static string Walk(BayMap m, MotionWorld world, int i)
        {
            // the first from where people land, the others from where things lie, each a little aside
            BaySpot l = i < m.Landings.Length ? m.Landings[i] : m.Loot[i * 7 % m.Loot.Length];
            int how = i % 5;
            double yaw = i * 0.75 - Math.Floor(i * 0.75 / 6.25) * 6.25;
            var from = new GVec3(l.X, l.Y + 0.0625f, l.Z);
            var line = new StringBuilder("[");
            void Put(float v) => line.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            Put(from.x); Put(from.y); Put(from.z);
            line.Append(yaw.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(how).Append(',');
            FighterMotionState s = FighterMotion.Spawn(from, yaw, world);
            for (int t = 1; t <= TICKS; t++)
            {
                s = Tick(s, how, t, world);
                if (t % EVERY != 0)
                    continue;
                Put(s.Position.x); Put(s.Position.y); Put(s.Position.z);
            }
            line[line.Length - 1] = ']';
            return line.ToString();
        }

        [Test]
        public void TheWalksTheServerIsHeldToAreThePhones()
        {
            string dir = Root(), file = Path.Combine(dir, "Goldens/Match/bay_walks.json");
            BayMap m = BayMapTests.Map();
            string of;
            using (var sha = SHA256.Create())
                of = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(dir, "Assets/WolfArena/Resources/Art/map/bay/bay.bytes")))).Replace("-", "").ToLowerInvariant().Substring(0, 16);
            MotionWorld world = m.NewWorld();
            var text = new StringBuilder("{\"of\":\"" + of + "\",\"walks\":[\n");
            for (int i = 0; i < WALKS; i++)
                text.Append(Walk(m, world, i)).Append(i < WALKS - 1 ? ",\n" : "\n");
            text.Append("]}\n");
            if (Environment.GetEnvironmentVariable("WA_WRITE_FROM_UNITY") == "1")
                File.WriteAllText(file, text.ToString());
            string kept = File.ReadAllText(file);
            Assert.That(kept, Does.Contain("\"of\":\"" + of + "\""), "the big map changed: walk them again (this file's head)");
            string[] mine = text.ToString().Split('\n'), theirs = kept.Split('\n');
            Assert.That(theirs.Length, Is.EqualTo(mine.Length));
            for (int i = 0; i < mine.Length; i++)
                Assert.That(mine[i], Is.EqualTo(theirs[i]), "walk " + (i - 1));
        }
    }
}
