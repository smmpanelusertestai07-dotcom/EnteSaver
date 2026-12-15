// Brain lane: WolfArena.Core.Rules.BotNavAgent against Goldens/Bot/nav_agent.json, which Goldens/Bot/make_nav_agent.gd
// wrote with Godot 4.7.2's own NavigationAgent3D (scripts/bot.gd's settings: path_desired_distance 0.7,
// target_desired_distance 0.9, avoidance off) on a hand-made mesh: eleven scenarios (a straight walk, the way round a
// hole, a target off the mesh, one already near, a new target on the way, a stray far off the path, a target on the
// floor under the mesh, standing still, a new target after the first was reached, a push back along the path, and
// frames on which nothing asks the node). Each is replayed frame by frame through a new BotNavAgent whose path query
// gives the path Godot's query gave on that frame; what the node answered (finished, the next point bit for bit, the
// index, reached, reachable, and whether it asked for a path, from where to where) must match on every frame.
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
    public sealed class BotNavAgentGoldenTests
    {
        const string FILE = "nav_agent.json";

        static readonly string[] Scenarios =
        {
            "straight", "around", "off_mesh", "near_target", "retarget", "stray", "floor_target", "stand_still",
            "again_after_finish", "pushed_back", "quiet",
        };

        static Dictionary<string, object> top;

        static Dictionary<string, object> Top => top ?? (top = Load());

        // Goldens/Bot: the first folder up from the working folder (the project folder in Unity), the test assembly's
        // folder (its bin folder under dotnet) or the app's own folder that has it (RulesGolden's search).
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

        static List<object> Rows(string name)
        {
            foreach (object node in (List<object>)Top["scenarios"])
            {
                var scenario = (Dictionary<string, object>)node;
                if (string.Equals((string)scenario["name"], name, StringComparison.Ordinal))
                    return (List<object>)scenario["rows"];
            }
            throw new KeyNotFoundException(name);
        }

        static GVec3 V3(object node)
        {
            var a = (List<object>)node;
            return new GVec3((float)RulesGolden.Bits(a[0]), (float)RulesGolden.Bits(a[1]), (float)RulesGolden.Bits(a[2]));
        }

        [Test]
        public void TheGoldenHoldsEveryScenarioAndNoOther()
        {
            var names = new List<string>();
            foreach (object node in (List<object>)Top["scenarios"])
                names.Add((string)((Dictionary<string, object>)node)["name"]);
            Assert.That(names, Is.EqualTo(Scenarios));
            Assert.That((string)Top["godot"], Does.StartWith("4.7.2-stable"));
        }

        [TestCaseSource(nameof(Scenarios))]
        public void TheAgentAnswersAsGodotsNodeOnEveryFrame(string name)
        {
            List<object> rows = Rows(name);
            List<object> pathNow = null;
            GVec3 askedFrom = default, askedTo = default;
            var agent = new BotNavAgent((from, to, into) =>
            {
                askedFrom = from;
                askedTo = to;
                if (pathNow == null)
                    return; // Godot asked nothing on this frame: the mismatch on the count says so
                foreach (object p in pathNow)
                    into.Add(V3(p));
            });
            var bad = new RulesMismatches(FILE + " " + name);
            for (int f = 0; f < rows.Count; f++)
            {
                var row = (List<object>)rows[f];
                string label = name + " frame " + f.ToString(CultureInfo.InvariantCulture);
                GVec3 origin = V3(row[0]);
                if (row[1] != null)
                    agent.SetTarget(V3(row[1]));
                pathNow = row[8] == null ? null : (List<object>)row[8];
                int queries = agent.Queries;
                if (row[2] == null)
                {
                    // a quiet frame: only the index and reached, which ask nothing of the node
                    bad.Value(label, "index", (long)row[4], (long)agent.PathIndex);
                    bad.Value(label, "reached", (bool)row[5], agent.TargetReached);
                    bad.Value(label, "queries", (long)row[7], (long)(agent.Queries - queries));
                    continue;
                }
                long frame = f + 1; // Engine.get_physics_frames() counts from 1
                bool finished = agent.IsNavigationFinished(origin, frame);
                GVec3 next = agent.NextPathPosition(origin, frame);
                bad.Value(label, "finished", (bool)row[2], finished);
                bad.Value(label, "next", V3(row[3]), next);
                bad.Value(label, "index", (long)row[4], (long)agent.PathIndex);
                bad.Value(label, "reached", (bool)row[5], agent.TargetReached);
                bad.Value(label, "reachable", (bool)row[6], agent.IsTargetReachable());
                bad.Value(label, "queries", (long)row[7], (long)(agent.Queries - queries));
                if (pathNow != null && agent.Queries > queries)
                {
                    bad.Value(label, "asked from", origin, askedFrom);
                    bad.Value(label, "asked to", agent.TargetPosition, askedTo);
                    var path = new List<object>();
                    foreach (GVec3 p in agent.Path)
                        path.Add(p);
                    var want = new List<object>();
                    foreach (object p in pathNow)
                        want.Add(V3(p));
                    bad.Value(label, "path", want, path);
                }
            }
            bad.AssertNone(rows.Count, rows.Count);
        }
    }
}
