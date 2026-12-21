// The qa lane (STEP 3): AIM LAB end to end (tests/aim_lab.gd, pin 0f78631: AimLab.cs), run as a script test runs (the
// app started as an automated run, its boot, then the lab under the harness's verdict): its refusals (exit 2: the JSON
// lines inside the project, a start it does not know, a gun that is no weapon) and tools/qa/run_checks.sh's step
// aim_lab_repeat: the smg at 13 m, standing and strafing, the assist on and off, one press of each family and one
// timed kill of each kind, every cell played again in reverse order after the others meets the same presses (Godot
// runs it with --fixed-fps 60: here AutoTour.FixedFps 60, one physics tick a frame). PlayMode (the app's scenes);
// the refusals come before the arena and pass in this base (the gun check reads the weapon ids from MatchProtocol until
// the combat lane's Weapons is in: LabGaps.IsWeapon), the repeat (standing and strafing targets: Tests/Tour/LabGaps.cs,
// TourGaps.cs) too. And tools/qa/aim_lab.sh, the lab gun by gun, each in its own run, when asked (EveryGunInItsOwnRun:
// LW_AIM_LAB_DIR; its default targets crouch too, which waits for the brain lane: [Category] Needs.*). The unit side:
// AimLabRulesTests, ThumbCoreTests, ThumbGoldenTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public class AimLabTests
    {
        const string Lab = "res://tests/aim_lab.gd";
        const int RefusalMs = 120000;
        const int RepeatMs = 1800000;                // (run_checks.sh gives every step its own time; the cells are slow)
        const int GunByGunMs = int.MaxValue;         // (each gun has LW_LAB_TIMEOUT; uwrun test's UW_TIMEOUT is the run's)

        static readonly string[] Options =
        {
            "LW_LAB_GUNS", "LW_LAB_DISTS", "LW_LAB_TARGETS", "LW_LAB_ASSIST", "LW_LAB_REPS", "LW_LAB_KILLS", "LW_LAB_SEED",
            "LW_LAB_OUT", "LW_LAB_PRACTICE", "LW_LAB_START", "LW_LAB_GESTURES", "LW_LAB_REPEAT", "LW_ROUNDS_TO_WIN",
            "LW_LAB_TIMEOUT", OutDirVar, GunsVar,
        };

        /// <summary>tools/qa/aim_lab.sh's arguments (EveryGunInItsOwnRun): &lt;out_dir&gt; and [gun ...].</summary>
        const string OutDirVar = "LW_AIM_LAB_DIR";
        const string GunsVar = "LW_AIM_LAB_GUNS";

        readonly Dictionary<string, string> optionsWere = new Dictionary<string, string>();
        AutoTour at;
        string shots;
        string folder;
        int captureWas;
        int fixedFps;                                // (Godot's --fixed-fps for the next RunLab: AutoTour.FixedFps)

        [SetUp]
        public void Prepare()
        {
            foreach (string key in Options)
            {
                optionsWere[key] = Environment.GetEnvironmentVariable(key);
                Environment.SetEnvironmentVariable(key, null);
            }
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
            folder = Path.Combine(Path.GetTempPath(), "wolfarena-aim-lab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            captureWas = Time.captureFramerate;
            fixedFps = 0;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            Time.captureFramerate = captureWas;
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
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + Lab, shots) { FixedFps = fixedFps };
            yield return at.Run();
        }

        bool Logged(string pattern) => at.LogLines.Any(l => Regex.IsMatch(l, pattern));

        /// <summary>The run exited `code` with no SCRIPT ERROR in its log (run_checks.sh's last scan).</summary>
        void AssertExit(int code)
        {
            Assert.That(at.ExitCode, Is.EqualTo(code), Lab + " exited " + at.ExitCode + ":\n" + at.OutputText);
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
        }

        /// <summary>_place's p.global_position and p.velocity: LabGaps.PlacePlayer moves the body and stills it, and keeps
        /// the rest of the player (its look) as it was.</summary>
        [Test]
        public void PlacingThePlayerMovesOnlyItsBody()
        {
            var parent = new GameObject("AimLabTests: the arena");
            var camera = new GameObject("AimLabTests: the camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                var world = new MotionWorld();
                world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(40f, 0.5f, 40f), 0f);     // a floor, its top at y = 0
                Player player = Player.Create(parent.transform, camera, world);
                player.AimYaw = 0.5;
                player.AimPitch = -0.2;
                var to = new Vector3(3f, 0f, 4f);
                LabGaps.PlacePlayer(player, to);
                Assert.That(player.transform.localPosition, Is.EqualTo(to));
                Assert.That(player.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(to)));
                Assert.That(player.Motion.Velocity, Is.EqualTo(new GVec3(0f, 0f, 0f)));
                Assert.That(player.AimYaw, Is.EqualTo(0.5));
                Assert.That(player.AimPitch, Is.EqualTo(-0.2), "the look as it was (a round's reset levels it)");
            }
            finally
            {
                foreach (Renderer r in parent.GetComponentsInChildren<Renderer>())
                    UnityEngine.Object.DestroyImmediate(r.sharedMaterial);
                UnityEngine.Object.DestroyImmediate(parent);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        /// <summary>_drive_target's b.velocity.x / .z: LabGaps.SetBotVelocity sets the bot's run and keeps its fall, and
        /// its next tick starts from it: eased as fighter.gd's _physics_process eases a frozen bot's (toward 0 by
        /// ACCEL_FLOOR a second on the floor), the body moved by what is left.</summary>
        [Test]
        public void TheBotsSetVelocityIsWhatItsNextTickStartsFrom()
        {
            var parent = new GameObject("AimLabTests: the arena");
            try
            {
                var world = new MotionWorld();
                world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(40f, 0.5f, 40f), 0f);     // a floor, its top at y = 0
                Bot bot = Bot.Create(parent.transform, world);
                bot.Frozen = true;                          // (the lab's targets: frozen, the lab moves them)
                for (int i = 0; i < 10 && !bot.Motion.OnFloor; i++)
                    bot.Tick();
                Assert.That(bot.Motion.OnFloor, Is.True, "it stands on the floor");
                float fall = bot.Motion.Velocity.y;
                LabGaps.SetBotVelocity(bot, 4.0, -3.0);
                Assert.That(bot.Motion.Velocity, Is.EqualTo(new GVec3(4f, fall, -3f)), "the run set, the fall as it was");
                GVec3 from = bot.Motion.Position;
                bot.Tick();
                double ease = FighterMotion.ACCEL_FLOOR * FighterMotion.Dt;
                Assert.That(bot.Motion.Velocity.x, Is.EqualTo(4.0 - ease).Within(1e-5), "move_toward(4, 0, 38 / 60)");
                Assert.That(bot.Motion.Velocity.z, Is.EqualTo(-3.0 + ease).Within(1e-5));
                Assert.That(bot.Motion.Position.x - from.x, Is.EqualTo((4.0 - ease) * FighterMotion.Dt).Within(1e-4), "moved");
                Assert.That(bot.Motion.Position.z - from.z, Is.EqualTo((-3.0 + ease) * FighterMotion.Dt).Within(1e-4));
            }
            finally
            {
                foreach (Renderer r in parent.GetComponentsInChildren<Renderer>())
                    UnityEngine.Object.DestroyImmediate(r.sharedMaterial);
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator AStartItDoesNotKnowIsRefused()
        {
            yield return RunLab(("LW_LAB_START", "head"));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(AimLabRules.BAD_SETUP_LINE), at.OutputText);
            Assert.That(at.Tour, Is.InstanceOf<AimLab>());
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator TheJsonLinesNeverGoIntoTheProject()
        {
            yield return RunLab(("LW_LAB_OUT", "res://aim_lab.jsonl"));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(AimLabRules.BAD_SETUP_LINE), at.OutputText);
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator AGunThatIsNoWeaponIsRefused()
        {
            yield return RunLab(("LW_LAB_GUNS", "smg,laser"), ("LW_LAB_TARGETS", "stand,prone"));
            AssertExit(2);
            Assert.That(Logged(@"^AIM LAB: no gun laser, target prone \(LW_LAB_GUNS takes weapon ids: [a-z0-9_,]+; LW_LAB_DISTS metres; " +
                               @"LW_LAB_TARGETS stand,crouch,strafe; LW_LAB_ASSIST on, off\)$"), Is.True, at.OutputText);
        }

        [UnityTest, Timeout(RefusalMs)]
        public IEnumerator AFolderThatIsNotThereCannotBeWritten()
        {
            string path = Path.Combine(folder, "no_such_folder", "aim_lab.jsonl");
            yield return RunLab(("LW_LAB_GUNS", "smg"), ("LW_LAB_OUT", path));
            AssertExit(2);
            Assert.That(at.LogLines, Has.Some.EqualTo(AimLabRules.CannotWriteLine(path)), at.OutputText);
        }

        /// <summary>run_checks.sh's step aim_lab_repeat.</summary>
        [UnityTest, Timeout(RepeatMs)]
        public IEnumerator EveryCellPlayedAgainMeetsTheSamePresses()
        {
            fixedFps = 60;                                 // (--fixed-fps 60)
            string jsonl = Path.Combine(folder, "aim_lab_repeat.jsonl");
            yield return RunLab(("LW_LAB_GUNS", "smg"), ("LW_LAB_DISTS", "13"), ("LW_LAB_TARGETS", "stand,strafe"),
                ("LW_LAB_ASSIST", "on,off"), ("LW_LAB_REPS", "1"), ("LW_LAB_KILLS", "1"), ("LW_LAB_REPEAT", "1"), ("LW_LAB_OUT", jsonl),
                ("LW_ROUNDS_TO_WIN", "1"));          // (run_checks.sh: every step's one-round matches)
            string log = at.OutputText;
            Assert.That(Time.captureFramerate, Is.EqualTo(captureWas), "the run's fixed frames end with it");
            AssertExit(0);
            Assert.That(Logged(@"^AIM LAB guns=smg dists=13 targets=stand,strafe assist=on,off reps=1 kills=1 seed=1 start=chest " +
                               @"practice=false gestures=false repeat=true screen [0-9]+x[0-9]+$"), Is.True, log);
            Assert.That(Logged(@"^AIM LAB placed the target [0-9]+\.[0-9] m away \(wanted 13\)$"), Is.True, log);
            Assert.That(at.LogLines.Count(l => l.StartsWith("LAB smg 13m(", StringComparison.Ordinal)), Is.EqualTo(4), log);
            Assert.That(at.LogLines.Count(l => Regex.IsMatch(l, @"^LAB REPEAT smg 13m (stand|strafe) assist=(on|off): the same 11 presses; ")),
                Is.EqualTo(4), "each cell's 9 family presses (the sloppy twice) and its 2 timed kills, met again:\n" + log);
            Assert.That(Logged("MISMATCH"), Is.False, log);
            Assert.That(at.LogLines.Last(l => l.StartsWith("AIM LAB DONE", StringComparison.Ordinal)),
                Is.EqualTo("AIM LAB DONE cells=4 bad=0 repeats=4 mismatched=0"), log);
            string[] lines = File.ReadAllLines(jsonl);
            Assert.That(lines.Length, Is.EqualTo(4), "a JSON line a cell (not the repeats')");
            foreach (string line in lines)
            {
                var row = GodotJson.ParseString(line) as GDict;
                Assert.That(row, Is.Not.Null, line);
                Assert.That(row["gun"], Is.EqualTo("smg"));
                Assert.That(row["dist"], Is.EqualTo(13.0));
                Assert.That(((List<object>)row["fp"]).Count, Is.EqualTo(11), line);
                foreach (string key in new[] { "all", "fam", "ttk", "kill_fail", "theory", "speed", "game_s", "k", "interval", "auto", "real_d" })
                    Assert.That(row.Has(key), Is.True, key + " in " + line);
            }
        }

        /// <summary>
        /// tools/qa/aim_lab.sh &lt;out_dir&gt; [gun ...], a measuring tool, so only when asked: LW_AIM_LAB_DIR=&lt;out_dir&gt;
        /// (an absolute folder: uwrun runs the Editor in its own copy of the project) and LW_AIM_LAB_GUNS="gun ..."
        /// (default: every pickable gun). Each gun in its own run (--fixed-fps 60: AutoTour.FixedFps; at most
        /// LW_LAB_TIMEOUT, default 3600 s: AutoTour.TimeLimitS, exit 124), the lab's own options (LW_LAB_DISTS ...
        /// LW_LAB_REPEAT) passing through; its log &lt;out_dir&gt;/&lt;gun&gt;.log (the lines the run printed), its JSON
        /// lines &lt;out_dir&gt;/&lt;gun&gt;.jsonl, the script's line for it; it fails as the script does, on a run that
        /// breaks, never on the numbers. The tables: tools/qa/aim_lab_report.py over the JSON lines (the Godot tree's
        /// tool: the last line says how). LW_LAB_WRAP (a wrapper of each game's command line) has no counterpart here.
        /// </summary>
        [Category(Needs.Brain)]
        [UnityTest, Timeout(GunByGunMs)]
        public IEnumerator EveryGunInItsOwnRun()
        {
            string dir = optionsWere.TryGetValue(OutDirVar, out string given) ? given : null;
            if (string.IsNullOrEmpty(dir))
                Assert.Ignore("tools/qa/aim_lab.sh, a measuring tool: " + OutDirVar + "=<absolute out_dir> [" + GunsVar
                    + "=\"gun ...\"], the lab's LW_LAB_* options and LW_LAB_TIMEOUT as the script takes them");
            Assert.That(Path.IsPathRooted(dir), Is.True, OutDirVar + " must be an absolute folder: " + dir);
            double? limit = AimLabSh.Timeout(optionsWere["LW_LAB_TIMEOUT"]);
            Assert.That(limit, Is.Not.Null, "LW_LAB_TIMEOUT=" + optionsWere["LW_LAB_TIMEOUT"]
                + ": no duration timeout(1) takes (seconds, or a number with s, m, h or d)");
            Directory.CreateDirectory(dir);
            var said = new List<string>();
            bool fail = false;
            foreach (string gun in AimLabSh.Guns(optionsWere[GunsVar], LabGaps.Pickable()))
            {
                foreach (KeyValuePair<string, string> kv in optionsWere)
                    Environment.SetEnvironmentVariable(kv.Key, kv.Value);         // (the caller's options, as the script's)
                Environment.SetEnvironmentVariable("LW_LAB_GUNS", gun);
                Environment.SetEnvironmentVariable("LW_LAB_OUT", Path.Combine(dir, gun + ".jsonl"));
                double started = Time.realtimeSinceStartupAsDouble;
                at = new AutoTour(AutoTour.SCRIPT_PREFIX + Lab, shots) { FixedFps = 60, TimeLimitS = limit.Value };
                yield return at.Run();
                File.WriteAllLines(Path.Combine(dir, gun + ".log"), at.Output);
                int errs = AimLabSh.ScriptErrors(at.Output);
                string done = AimLabSh.DoneLine(at.Output);
                said.Add(AimLabSh.GunLine(gun, at.ExitCode, errs, done, (long)(Time.realtimeSinceStartupAsDouble - started)));
                Debug.Log(said[said.Count - 1]);
                if (AimLabSh.Broke(at.ExitCode, errs, done))
                    fail = true;
                if (AimLabSh.NoCell(done))
                {
                    said.Add(AimLabSh.NoCellLine(gun));
                    Debug.Log(said[said.Count - 1]);
                    fail = true;
                }
                at = null;                                                       // (the run closed itself)
            }
            bool rows = Directory.GetFiles(dir, "*.jsonl").Length > 0;
            said.Add(AimLabSh.ReportLine(dir, rows));
            Debug.Log(said[said.Count - 1]);
            Assert.That(!fail && rows, Is.True, "aim_lab.sh's exit 1:\n" + string.Join("\n", said));
        }
    }
}
