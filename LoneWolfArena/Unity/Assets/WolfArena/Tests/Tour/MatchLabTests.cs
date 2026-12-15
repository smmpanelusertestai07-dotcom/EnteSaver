// The qa lane (STEP 4): MATCH LAB end to end (tests/match_lab.gd, pin 0f78631: MatchLab.cs), run as a script test runs
// (the app started as an automated run, its boot, then the lab under the harness's verdict): its refusals (exit 2: a
// mode it does not know, a gun no player can pick, the JSON lines inside the project or in a folder that is not there)
// and one whole 1 v 1 played to its result (one round to win), its MATCH line and its JSON row as
// tools/qa/match_lab_report.py reads it. PlayMode (the app's scenes); the refusals pass in this base, the match once the
// lanes it needs are in (combat, brain, hud2, squad for DUO and SQUAD: [Category] Needs.*, Tests/Tour/MatchGaps.cs,
// LabGaps.cs, TourGaps.cs). The unit side: MatchLabRulesTests, MatchBookTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine.TestTools;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class MatchLabTests
    {
        const string Lab = "res://tests/match_lab.gd";
        const int RefusalMs = 120000;
        const int MatchMs = 1200000;                 // (a match at the game's own pace: up to LW_MATCH_MAX_S of the wall clock)

        static readonly string[] Options =
        {
            "LW_MATCH_MODE", "LW_MATCH_LEVEL", "LW_MATCH_GUN", "LW_MATCH_MATCHES", "LW_MATCH_SEED", "LW_MATCH_OUT", "LW_MATCH_MAX_S",
            "LW_MATCH_TRACE", "LW_ROUNDS_TO_WIN",
        };

        readonly Dictionary<string, string> optionsWere = new Dictionary<string, string>();
        AutoTour at;
        string shots;
        string folder;

        [SetUp]
        public void Prepare()
        {
            foreach (string key in Options)
            {
                optionsWere[key] = Environment.GetEnvironmentVariable(key);
                Environment.SetEnvironmentVariable(key, null);
            }
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
            folder = Path.Combine(Path.GetTempPath(), "wolfarena-match-lab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            foreach (KeyValuePair<string, string> kv in optionsWere)
                Environment.SetEnvironmentVariable(kv.Key, kv.Value);
            foreach (string dir in new[] { shots, folder })
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
        }

        IEnumerator RunLab(params (string key, string value)[] options)
        {
            foreach ((string key, string value) in options)
                Environment.SetEnvironmentVariable(key, value);
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + Lab, shots);
            yield return at.Run();
        }

        bool Logged(string pattern) => at.LogLines.Any(l => Regex.IsMatch(l, pattern));

        /// <summary>The run exited `code` with no SCRIPT ERROR in its log.</summary>
        void AssertExit(int code)
        {
            Assert.That(at.ExitCode, Is.EqualTo(code), Lab + " exited " + at.ExitCode + ":\n" + at.OutputText);
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator AModeItDoesNotKnowIsRefused()
        {
            yield return RunLab(("LW_MATCH_MODE", "trio"));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(MatchLabRules.BAD_SETUP_LINE), at.OutputText);
            Assert.That(at.Tour, Is.InstanceOf<MatchLab>());
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator AGunNoPlayerCanPickIsRefused()
        {
            yield return RunLab(("LW_MATCH_GUN", "laser"));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(MatchLabRules.BAD_SETUP_LINE), at.OutputText);
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator TheJsonLinesNeverGoIntoTheProject()
        {
            yield return RunLab(("LW_MATCH_OUT", "res://match_lab.jsonl"));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(MatchLabRules.BAD_SETUP_LINE), at.OutputText);
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator AFolderThatIsNotThereCannotBeWritten()
        {
            string path = Path.Combine(folder, "no_such_folder", "match_lab.jsonl");
            yield return RunLab(("LW_MATCH_OUT", path));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(MatchLabRules.CannotWriteLine(path)), at.OutputText);
            Assert.That(Logged("^MATCH LAB mode="), Is.False, "no match before the JSON lines can be written:\n" + at.OutputText);
        }

        /// <summary>One TRAINING GROUND match, first to one round, the smg in both hands, played to its result.</summary>
        [Category(Needs.Combat), Category(Needs.Brain), Category(Needs.Hud2)]
        [UnityTest, Timeout(MatchMs)]
        public IEnumerator ASoloMatchIsPlayedToItsResult()
        {
            string jsonl = Path.Combine(folder, "match_lab.jsonl");
            yield return RunLab(("LW_MATCH_MODE", "solo"), ("LW_MATCH_GUN", "smg"), ("LW_ROUNDS_TO_WIN", "1"), ("LW_MATCH_MAX_S", "600"),
                ("LW_MATCH_TRACE", "1"), ("LW_MATCH_OUT", jsonl));
            string log = at.OutputText;
            AssertExit(0);
            Assert.That(at.LogLines, Has.Some.EqualTo("MATCH LAB mode=solo level=1 gun=smg matches=1 seed=1 rounds_to_win=1"), log);
            Assert.That(Logged(@"^MATCH t=[0-9]+\.[0-9]{2} sees "), Is.True, "the pilot met the bot:\n" + log);
            Assert.That(Logged(@"^MATCH t=[0-9]+\.[0-9]{2} press [a-z_]+"), Is.True, "and pressed FIRE:\n" + log);
            Assert.That(Logged(@"^MATCH solo level 1 #0: (WON|LOST) \[[0-9]+, [0-9]+\] in [0-9]+ s \(x[0-9]+\.[0-9]{2}\); rounds (smg[+=-] ?)+; "
                               + @"player [0-9]+ shots [0-9]+ hits [0-9]+ head \("), Is.True, log);
            // the lab's last line, then the harness's own for a script test
            Assert.That(at.LogLines.Count, Is.GreaterThanOrEqualTo(2), log);
            Assert.That(at.LogLines[at.LogLines.Count - 2], Is.EqualTo("MATCH LAB DONE matches=1 bad=0"), log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(Lab + ": exit 0 (run() gave 0, no script error)"), log);
            string[] lines = File.ReadAllLines(jsonl);
            Assert.That(lines.Length, Is.EqualTo(1), "a JSON line a match");
            var row = GodotJson.ParseString(lines[0]) as GDict;
            Assert.That(row, Is.Not.Null, lines[0]);
            Assert.That(row["mode"], Is.EqualTo("solo"));
            Assert.That(row["gun"], Is.EqualTo("smg"));
            Assert.That(row["ended"], Is.EqualTo(true), lines[0]);
            foreach (string key in new[] { "level", "match", "won", "score", "rounds", "game_s", "wall_s", "speed", "player", "all", "fam", "ttk",
                         "ttd", "allies", "enemies" })
                Assert.That(row.Has(key), Is.True, key + " in " + lines[0]);
            Assert.That(((List<object>)row["rounds"]).Count, Is.GreaterThanOrEqualTo(1), lines[0]);
            Assert.That(GV.Int(((GDict)row["all"])["shots"]), Is.GreaterThan(0), "the pilot fired:\n" + lines[0]);
        }
    }
}
