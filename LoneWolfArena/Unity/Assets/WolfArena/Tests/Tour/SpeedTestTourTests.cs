// The speed test of a test build (App/SpeedTest; the Godot game has none) in the app itself: started from the lobby as the
// row on SETTINGS starts it, through its steps in a match of 4 against 4, to its page and back; and left in the middle by
// BACK and by the app going to the background. Every setting it touches is as it was each time, in memory and in the
// settings' file. A run of the harness (AutoTour: the app started as an automated run, no live server, nothing kept) under
// its verdict; the steps' time runs faster. PlayMode.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.Tour.Tests
{
    public class SpeedTestTourTests
    {
        AutoTour at;
        string shots;

        [SetUp]
        public void Prepare()
        {
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-speedtest-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            SpeedTest.FasterForTests = 1.0;
            if (at != null)
                yield return at.Close();
            at = null;
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheSpeedTestMeasuresEveryStepAndLeavesEverythingAsItWas()
        {
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + SpeedTestTour.SCRIPT, shots);
            yield return at.Run();
            string log = at.OutputText;
            Assert.That(at.LogLines.Count(l => l.StartsWith("FAIL ", StringComparison.Ordinal)), Is.Zero, log);
            Assert.That(at.LogLines, Has.Member(SpeedTestTour.DONE), log);
            Assert.That(at.ExitCode, Is.Zero, log);
        }
    }

    /// <summary>The walk (the file's head).</summary>
    [GodotScript(SCRIPT)]
    public sealed class SpeedTestTour : ScriptTour
    {
        /// <summary>The harness finds a tour by a path of Godot's tests; this one is the port's own, with no script there.</summary>
        public const string SCRIPT = "res://tests/unity_speed_test.gd";
        public const string DONE = "SPEED TEST DONE";

        /// <summary>A phone that gets very hot in the test and cools down after it: PhoneHost would take the graphics a level
        /// down after 5 s of it.</summary>
        sealed class HotPhone : IPhoneCalls
        {
            public int Asked;

            public int ThermalStatus()
            {
                if (!SpeedTest.Measuring)
                    return 0;
                Asked++;
                return HeatSteps.SEVERE;
            }

            public long SinceBootMs() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
            public NetSample Net(NetKind kind) => NetSample.Up(kind);
            public int AudioMode() => 0;
            public bool PowerSave() => false;
            public long FreeBytes() => -1;
            public void AskMemory() { }

            public bool MemoryTold(out PhoneMemory memory)
            {
                memory = default;
                return false;
            }

            public bool OpenAppSettings() => false;
            public bool ShouldExplain(string permission) => false;
        }

        const double WAIT_S = 120.0;

        readonly HotPhone phone = new HotPhone();

        AutoTour at;
        int fails;

        void Check(bool ok, string what)
        {
            if (ok)
                return;
            fails++;
            at.LogLine("FAIL  " + what);
        }

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            at.Game.Profile["name_set"] = true;             // (no name asked for over the lobby)
            at.Game.Settings["fps"] = 30L;                  // (a limit that would hide what the phone can do)
            at.Game.SaveSettings();
            at.Game.TrainingMap = Maps.CoachShed;           // (the player's pick for practice: the test runs in the first hall all the same)
            Check(Application.targetFrameRate == 30, "the player's own limit");
            PhoneHost.Ensure(Services.Get<IClock>(), Services.Get<ILog>(), phone).ServeTheApp();
            SpeedTest.FasterForTests = 6.0;
            Check(SettingsPanel.SpeedTest != null, "SETTINGS has the row");
            yield return WholeTest();
            yield return LeftInTheMiddle("BACK", 5, t => t.Match.OpenPause());
            yield return LeftInTheMiddle("the home button", 4, t => t.SendMessage("OnApplicationPause", true));
            yield return LeftInTheMiddle("the home button while the hall opens", -1, t => t.SendMessage("OnApplicationPause", true));
            at.LogLine(DONE);
            yield return Gave(fails);
        }

        // ------------------------------------------------------------------ as it was

        /// <summary>Everything the test touches, as text (`lobby`: also what a match has its own of, by its level).</summary>
        string Now(bool lobby)
        {
            var auto = Services.Get<AutoGraphics>();
            var lines = new List<string>();
            foreach (KeyValuePair<string, object> s in at.Game.Settings)
                lines.Add(s.Key + "=" + Convert.ToString(s.Value, CultureInfo.InvariantCulture));
            lines.Sort(StringComparer.Ordinal);
            foreach (string key in new[] { "matches", "wins", "kills", "xp", "coins" })
                lines.Add(key + "=" + Convert.ToString(at.Game.Profile.Get(key, 0L), CultureInfo.InvariantCulture));
            lines.Add("history=" + (at.Game.Profile.Get("history") is ICollection h ? h.Count : 0).ToString(CultureInfo.InvariantCulture));
            lines.Add("team match=" + at.Game.TeamMatch.Count.ToString(CultureInfo.InvariantCulture) + " practice=" + at.Game.Practice + " online=" + at.Game.Online
                + " hall=" + at.Game.TrainingMap.ToString(CultureInfo.InvariantCulture));
            lines.Add("autotest=" + auto.Autotest + " pending=" + auto.AutoGraphicsPending);
            lines.Add("rate=" + Application.targetFrameRate.ToString(CultureInfo.InvariantCulture));
            lines.Add("glow=" + GlowPass.Enabled);
            if (lobby)
            {
                lines.Add("lights=" + Effects.LightsEnabled + " size=" + GraphicsLevels.Scale3D.ToString(CultureInfo.InvariantCulture)
                    + " smooth=" + GraphicsLevels.Msaa.ToString(CultureInfo.InvariantCulture)
                    + " level=" + QualitySettings.GetQualityLevel().ToString(CultureInfo.InvariantCulture));
            }
            string saved = Services.Get<IFileStore>().ReadText("user://settings.json");
            lines.Add("file=" + saved);
            return string.Join("\n", lines);
        }

        void Same(string before, bool lobby, string when)
        {
            string now = Now(lobby);
            if (string.Equals(before, now, StringComparison.Ordinal))
                return;
            string[] a = before.Split('\n'), b = now.Split('\n');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                string x = i < a.Length ? a[i] : "", y = i < b.Length ? b[i] : "";
                if (!string.Equals(x, y, StringComparison.Ordinal))
                    Check(false, when + ": \"" + y + "\" was \"" + x + "\"");
            }
        }

        IEnumerator Until(Func<bool> yes, string what)
        {
            double end = Time.realtimeSinceStartupAsDouble + WAIT_S;
            while (!yes() && Time.realtimeSinceStartupAsDouble < end)
                yield return null;
            Check(yes(), what);
        }

        static bool InTheLobby() => SceneManager.GetActiveScene().name == SceneNames.Lobby;

        /// <summary>The lobby once more, after the hall (the scene `from` is gone: a hall that was still loading comes and goes
        /// first), and settled.</summary>
        IEnumerator BackInTheLobby(Scene from, string what)
        {
            yield return Until(() => SceneManager.GetActiveScene() != from && InTheLobby() && AutoTour.CurrentArena() == null, what);
            for (int i = 0; i < 5; i++)
                yield return null;
        }

        // ------------------------------------------------------------------ the whole test

        IEnumerator WholeTest()
        {
            string before = Now(false), lobby = Now(true);
            Scene from = SceneManager.GetActiveScene();
            var logged = new List<string>();
            void Hear(string line, string stack, LogType type)
            {
                if (line.StartsWith(SpeedTestReport.TAG, StringComparison.Ordinal) || line.StartsWith(SlowFrameRules.TAG + " sum", StringComparison.Ordinal))
                    logged.Add(line);
            }
            Application.logMessageReceived += Hear;
            Check(SettingsPanel.SpeedTest() == "", "it starts from the lobby");
            SpeedTest test = SpeedTest.Current;
            Check(test != null && SpeedTest.Measuring, "it is on");
            Check(SpeedTest.Begin() == "" && SpeedTest.Current == test, "a second tap starts no second one");
            yield return Until(() => test.Step == 0, "the first step begins");
            Arena arena = test.Match;
            Check(arena.IsTeamArena && arena.Fighters.Count == 2 * SpeedTest.SIDE, "4 against 4");
            Check(GameMaps.DataOf(arena.Map)?.Id == Maps.First, "in the first hall");
            var map = (MapBuilder)arena.Map;
            var hud = (HUD)arena.Hud;
            var body = ((Component)arena.Fighters[1]).GetComponentInChildren<Renderer>(true);
            var yaws = new HashSet<int>();
            for (int i = 0; i < SpeedTestRules.STEPS.Count; i++)
            {
                int k = i;
                yield return Until(() => test.Step >= k, "step " + k);
                Check(test.Step == i, "step " + i + " is seen (it is " + test.Step + ")");
                SpeedStep s = SpeedTestRules.STEPS[i];
                string name = "step " + s.Name + ": ";
                Check(GV.Int(at.Game.Settings["graphics"]) == s.Level && QualitySettings.GetQualityLevel() == s.Level, name + "the level");
                Check(hud.Visible == (s.Off != SpeedOff.Hud) && hud.enabled == (s.Off != SpeedOff.Hud), name + "the HUD");
                Check((map.Sun.shadows != LightShadows.None) == (s.Level >= 1 && s.Off != SpeedOff.SunShadow), name + "the sun's shadow");
                Check(GlowPass.Enabled == (s.Off != SpeedOff.Glow), name + "the glow");
                Check(GraphicsLevels.Msaa == (s.Off == SpeedOff.EdgeSmoothing ? 1 : 0), name + "the smooth edges");
                Check(s.Off != SpeedOff.ExtraLamps || !map.Fill.enabled && !Effects.LightsEnabled, name + "the lamps");
                Check(s.Off == SpeedOff.ExtraLamps || map.Fill.enabled == !WorldShort.Draws(s.Level), name + "the second lamp is on where the long way draws");
                float size = ArenaLookRules.Scale3D(s.Level) * (s.Off == SpeedOff.HalfSize ? 0.5f : 1f);
                Check(Mathf.Abs(GraphicsLevels.Scale3D - size) < 1e-4f, name + "the 3D size " + GraphicsLevels.Scale3D);
                Check(Application.targetFrameRate == SpeedTest.RATE, name + "the limit is " + Application.targetFrameRate);
                Check(body == null || body.forceRenderingOff == (s.Off == SpeedOff.Fighters), name + "the fighters");
                Check(arena.Phase == ArenaPhase.Fight && arena.Fighters.All(f => f.Alive), name + "everyone fights on");
                Vector3 from1 = arena.Player.transform.position;
                var gun = arena.Player.Weapon();
                int rounds = gun.Ammo, walls = arena.Player.Shields, grenades = arena.Player.Grenades;
                float ran = 0f;
                bool fired = false;
                while (test.Step == i)
                {
                    if (s.Run)
                    {
                        Vector3 on = arena.Player.transform.position;
                        ran += Vector3.Distance(from1, on);
                        from1 = on;
                        fired |= gun.Ammo < rounds;
                        yield return null;
                        continue;
                    }
                    yaws.Add((int)Math.Round(arena.Player.AimYaw / (GMath.TAU / SpeedTestRules.VIEWS)));
                    yield return null;
                }
                Check(!s.Run || ran > 5f && fired, name + "he ran " + ran + " m and fired: " + fired);
                Check(!s.Run || arena.Player.Shields < walls && arena.Player.Grenades < grenades, name + "a wall and a grenade");
            }
            Check(yaws.Count == SpeedTestRules.VIEWS, "the view looks in eight directions (" + yaws.Count + ")");
            yield return Until(() => test.BayStep >= 0, "the big map opens after the hall");
            BayMatch bay = test.Bay;
            Check(bay != null && bay.AliveCount == BayTown.MEN && !bay.InBoats, "twenty on the big map, all ashore");
            Check(!BayStart.Wanted && BayStart.Seed == 0, "the next match is any match again");
            var places = new List<Vector3>();
            for (int i = 0; bay != null && i < SpeedTestRules.BAY_LEVELS.Count * BayMatch.SPEED_SPOTS; i++)
            {
                int k = i;
                yield return Until(() => test.BayStep >= k || test.Page != null, "the big map's step " + k);
                Check(test.BayStep == i, "the big map's step " + i + " is seen (it is " + test.BayStep + ")");
                Check(QualitySettings.GetQualityLevel() == i / BayMatch.SPEED_SPOTS, "the big map's step " + i + ": the level");
                Vector3 stands = bay.You.transform.localPosition;
                Check(places.TrueForAll(p => i >= BayMatch.SPEED_SPOTS || Vector3.Distance(p, stands) > 20f), "the big map's step " + i + ": a place of its own");
                places.Add(stands);
                Check(i < BayMatch.SPEED_SPOTS || Vector3.Distance(places[i % BayMatch.SPEED_SPOTS], stands) < 3f, "the big map's step " + i + ": the same place on each level");
                Check(bay.AliveCount == BayTown.MEN, "nobody goes out on the big map");
            }
            yield return Until(() => test.Page != null, "the page shows");
            Check(!SpeedTest.Measuring, "the steps are over");
            Check(phone.Asked > 1, "the phone said meanwhile how hot it is (" + phone.Asked + " times), and no level went down for it");
            Same(before, false, "under the page");
            SpeedTestPage page = test.Page;
            Check(page.Table.childCount == 1 + SpeedTestRules.STEPS.Count + SpeedTestRules.BAY_LEVELS.Count, "a line a step, and one for each level of the big map");
            Check(page.Facts.childCount == 9, "the phone's facts");
            Check(page.SlowLine.text.StartsWith("SLOW PART: ", StringComparison.Ordinal), page.SlowLine.text);
            Check(page.BestLine.text.StartsWith("BEST LEVEL FOR THIS PHONE: ", StringComparison.Ordinal), page.BestLine.text);
            Check(page.Root.Query<Label>().ToList().Any(l => l.text == SpeedTestPage.PROMPT), "what to do with it");
            for (int i = 0; i < SpeedTestRules.STEPS.Count; i++)
            {
                string start = "SPEEDTEST " + (i + 1) + "/12 " + SpeedTestRules.STEPS[i].Name + ": fps ";
                Check(logged.Count(l => l.StartsWith(start, StringComparison.Ordinal)) == 1, "the log has step " + (i + 1));
            }
            Check(logged.Count(l => l.StartsWith("SPEEDTEST SLOW PART: ", StringComparison.Ordinal)) == 1, "the log has the words");
            foreach (string level in SpeedTestRules.BAY_LEVELS)
                Check(logged.Count(l => l.StartsWith("SPEEDTEST " + level + ": ", StringComparison.Ordinal)) == 1
                    && logged.Count(l => l.Contains(level + ", PLACE ")) == BayMatch.SPEED_SPOTS, "the log has " + level + " and its places");
            yield return Fits(page);
            SpeedTest.FasterForTests = 20.0;
            page.AgainButton.EmitPressed();
            Check(SpeedTest.Current == test && SpeedTest.Measuring && test.Page == null, "AGAIN starts it once more");
            yield return Until(() => test.Step == 0, "AGAIN: the first step");
            Check(test.Match != null && test.Match != arena && test.Match.Phase == ArenaPhase.Fight, "AGAIN: in a new match");
            yield return Until(() => test.Page != null, "AGAIN: the page");
            Same(before, false, "under the page of AGAIN");
            SpeedTest.FasterForTests = 6.0;
            test.Page.DoneButton.EmitPressed();
            Check(SpeedTest.Current == null, "DONE ends it");
            yield return BackInTheLobby(from, "and goes back to the lobby");
            Check(Time.timeScale == 1f, "time goes on");
            Same(lobby, true, "after DONE");
            Application.logMessageReceived -= Hear;
            Check(logged.Count(l => l.StartsWith("SLOWFRAME sum TeamArena: ", StringComparison.Ordinal)) == 2, "the watch sums up each match");
        }

        /// <summary>The page on the narrowest canvas (1280 x 720): nothing of it is cut, no line lies over another.</summary>
        IEnumerator Fits(SpeedTestPage shown)
        {
            var host = new GameObject("Speed test page");
            RenderTexture screen = UiCompositor.MakeTarget(1280, 720);
            PanelSettings settings = UiRoot.MakePanelSettings();
            settings.targetTexture = screen;
            UIDocument doc = UiRoot.Create(host.transform);
            doc.panelSettings = settings;
            var rows = new SpeedRow[SpeedTestRules.STEPS.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new SpeedRow
                {
                    Name = SpeedTestRules.STEPS[i].Name, Fps = 118.8 - i, Ms = 108.4, WorstMs = 1888.0, Long = 288, Main = 108.8, Draw = 108.8,
                    Gpu = 108.8 - 10 * i, Garbage = 88,
                };
            }
            var facts = new SpeedPhone
            {
                Model = "MANUFACTURER MODEL-NUMBER 5G", Android = "14", Chip = "Manufacturer CHIP-NUMBER 1234AB", Cores = 8,
                GraphicsChip = "Graphics-Chip G610 MC4", Interface = "OpenGLES3", MemoryMb = 7488, FreeMb = 2488, AppMb = 1088, EngineMb = 688,
                DriverMb = 488, MemoryLow = true, Width = 2400, Height = 1080, Hz = 120, LimitFps = 120, HeatBefore = 0, HeatAfter = 3,
                Build = BuildInfo.UnityVersionName + " (" + BuildInfo.UnityVersionCode + ")",
            };
            var bay = new SpeedRow[SpeedTestRules.BAY_LEVELS.Count];
            for (int i = 0; i < bay.Length; i++)
                bay[i] = new SpeedRow { Name = SpeedTestRules.BAY_LEVELS[i], Fps = 118.8, Ms = 108.4, WorstMs = 1888.0, Long = 288, Main = 108.8, Draw = 108.8, Gpu = 108.8, Garbage = 88 };
            var page = new SpeedTestPage(doc, facts, rows, () => { }, () => { }, bay);
            for (int i = 0; i < 4; i++)
                yield return null;
            var all = new Rect(0f, 0f, 1280f, 720f);
            List<Label> texts = page.Root.Query<Label>().ToList().Where(l => !string.IsNullOrWhiteSpace(l.text)).ToList();
            Check(texts.Count > 100, "the page has its texts (" + texts.Count + ")");
            foreach (Label l in texts)
            {
                Rect r = l.worldBound;
                Check(r.xMin >= all.xMin - 0.5f && r.xMax <= all.xMax + 0.5f && r.yMin >= all.yMin - 0.5f && r.yMax <= all.yMax + 0.5f,
                    "\"" + l.text + "\" is on the page: " + r);
                Vector2 needs = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                Check(l.style.whiteSpace == WhiteSpace.Normal || needs.x <= l.contentRect.width + 1f, "\"" + l.text + "\" has room for its text: "
                    + needs.x + " in " + l.contentRect.width);
            }
            for (int i = 0; i < texts.Count; i++)
            {
                for (int j = i + 1; j < texts.Count; j++)
                {
                    Rect a = Inner(texts[i].worldBound), b = Inner(texts[j].worldBound);
                    Check(!a.Overlaps(b), "\"" + texts[i].text + "\" lies over \"" + texts[j].text + "\"");
                }
            }
            Rect done = page.DoneButton.worldBound, again = page.AgainButton.worldBound;
            Check(done.width >= 200f && done.xMax <= 1280f && done.yMax <= 720f && !done.Overlaps(again), "DONE " + done + " and AGAIN " + again);
            UnityEngine.Object.Destroy(host);
            UnityEngine.Object.Destroy(settings);
            screen.Release();
            UnityEngine.Object.Destroy(screen);
        }

        static Rect Inner(Rect r) => new Rect(r.x + 1f, r.y + 1f, Mathf.Max(0f, r.width - 2f), Mathf.Max(0f, r.height - 2f));

        // ------------------------------------------------------------------ left in the middle

        /// <summary>`leave` while step `at` is on (-1: before the hall is there).</summary>
        IEnumerator LeftInTheMiddle(string by, int during, Action<SpeedTest> leave)
        {
            string before = Now(false), lobby = Now(true);
            Scene from = SceneManager.GetActiveScene();
            Check(SpeedTest.Begin() == "", by + ": it starts again");
            SpeedTest test = SpeedTest.Current;
            if (during >= 0)
                yield return Until(() => test.Step == during, by + ": step " + during);
            leave(test);
            yield return Until(() => SpeedTest.Current == null, by + ": it ends");
            Same(before, false, by);
            yield return BackInTheLobby(from, by + ": back in the lobby");
            Same(lobby, true, by + ", in the lobby");
            Check(AutoTour.Find<SpeedTest>() == null, by + ": nothing of it is left");
            Check(Time.timeScale == 1f, by + ": time goes on");
        }
    }
}
