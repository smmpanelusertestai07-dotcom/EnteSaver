// Brain lane: WolfArena.Core.Rules.BotFight's aim sums against Goldens/Bot/bot_fight.json, which
// Goldens/Bot/make_bot_fight.gd wrote by running scripts/bot.gd's own _aim_and_shoot lines in Godot 4.7.2: 600 cases
// (the three levels' error and random ones, tracking from 0, still and moving targets, some crouching, the eyes on the
// aim point and far off, the head and the chest at every level), each err_deg, the next aim_err, the goal and the bot
// generator's state after its four draws, bit for bit.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotFightGoldenTests
    {
        const string FILE = "bot_fight.json";

        static Dictionary<string, object> top;

        static Dictionary<string, object> Top => top ?? (top = Load());

        // Goldens/Bot: the first folder up from the working folder, the test folder or the app's that has the file
        static Dictionary<string, object> Load()
        {
            var starts = new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory, AppContext.BaseDirectory };
            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start))
                    continue;
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    string file = Path.Combine(dir.FullName, "Goldens", "Bot", FILE);
                    if (File.Exists(file))
                        return (Dictionary<string, object>)RulesJson.Parse(File.ReadAllText(file, new UTF8Encoding(false, true)));
                }
            }
            throw new FileNotFoundException("Goldens/Bot/" + FILE + " is not above the working folder or the test folder");
        }

        static GVec3 V3(object node)
        {
            var a = (List<object>)node;
            return new GVec3((float)RulesGolden.Bits(a[0]), (float)RulesGolden.Bits(a[1]), (float)RulesGolden.Bits(a[2]));
        }

        [Test]
        public void TheGoldenHoldsEveryCase()
        {
            Assert.That(((List<object>)Top["cases"]).Count, Is.EqualTo(600));
            Assert.That((string)Top["godot"], Does.StartWith("4.7.2-stable"));
        }

        [Test]
        public void TheAimSumsAreGodotsBitForBit()
        {
            var cases = (List<object>)Top["cases"];
            var bad = new RulesMismatches(FILE);
            for (int i = 0; i < cases.Count; i++)
            {
                var c = (List<object>)cases[i];
                string label = "case " + i.ToString(CultureInfo.InvariantCulture);
                double error = RulesGolden.Bits(c[0]);
                double trackTime = RulesGolden.Bits(c[1]);
                GVec3 velocity = V3(c[2]);
                bool crouching = (bool)c[3];
                GVec3 aimPoint = V3(c[4]);
                GVec3 eye = V3(c[5]);
                GVec3 aimErr = V3(c[6]);
                long difficulty = (long)c[7];
                bool aimHead = (bool)c[8];
                ulong seed = ulong.Parse((string)c[9], CultureInfo.InvariantCulture);
                var rng = new Pcg32(seed);
                double tv = new GVec2(velocity.x, velocity.z).Length();
                double errDeg = BotFight.ErrorDeg(error, trackTime, tv, crouching);
                GVec3 next = BotFight.NextAimErr(aimErr, errDeg, eye.DistanceTo(aimPoint), rng);
                GVec3 goal = BotFight.AimGoal(aimPoint, next, difficulty, aimHead);
                bad.Value(label, "err_deg", RulesGolden.Bits(c[10]), errDeg);
                bad.Value(label, "aim_err", V3(c[11]), next);
                bad.Value(label, "goal", V3(c[12]), goal);
                bad.Value(label, "rng.state", (string)c[13], unchecked((long)rng.State).ToString(CultureInfo.InvariantCulture));
            }
            bad.AssertNone(cases.Count, cases.Count);
        }
    }
}
