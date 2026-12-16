// The tours lane (STEP 2): the MENUS tour end to end (tests/shots_menus.gd, main 8dca1cd: MenusTour.cs), run as a script
// test runs (the app started as an automated run, its boot, then the tour under the harness's verdict). On this base it
// runs to its end: one last line, its exit code the count of its failed checks, its PNGs (saved or skipped) in the Godot
// tour's order and names, the parts of the lanes not on this base skipped by lane, the match card's test switches off
// after it. It passes (no failed check, nothing skipped) once those lanes are in and the lobby's back reaches the open
// SETTINGS ([Category] marks). LW_MENUS_STOP=lobby stops it after m02_lobby. PlayMode (the app's scenes). The unit side:
// MenusRulesTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public class MenusTourTests
    {
        const string Menus = MenusRules.SCRIPT;
        const int TourMs = 900000;
        const int QuickLookMs = 300000;
        const string Saved = "saved ";

        // The lanes whose parts the tour skips on this base (MenusRules.LANES), as [Category] marks in Needs' form.
        const string NeedsSmallui = "Needs.smallui";
        const string NeedsWardrobe = "Needs.wardrobe";
        const string NeedsSocial = "Needs.social";
        const string NeedsLineup = "Needs.lineup";
        const string NeedsMatchmake = "Needs.matchmake";
        const string NeedsDuelnet = "Needs.duelnet";

        AutoTour at;
        string shots;
        string stopWas;
        bool holdWas;
        string topicWas;
        Func<(string opponent, bool local)?> sessionWas;

        [SetUp]
        public void Prepare()
        {
            stopWas = Environment.GetEnvironmentVariable(MenusRules.STOP_ENV);
            Environment.SetEnvironmentVariable(MenusRules.STOP_ENV, null);
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
            holdWas = Loading.HoldForTest;
            topicWas = Loading.TopicForTest;
            sessionWas = Loading.Session;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            Loading.HoldForTest = holdWas;
            Loading.TopicForTest = topicWas;
            Loading.Session = sessionWas;
            Environment.SetEnvironmentVariable(MenusRules.STOP_ENV, stopWas);
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        IEnumerator RunTour()
        {
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + Menus, shots);
            yield return at.Run();
        }

        static bool NoRenderer => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        int FailLines() => at.LogLines.Count(l => l.StartsWith("FAIL ", StringComparison.Ordinal));

        void AssertNoScriptError() =>
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));

        /// <summary>The run's PNGs in the log's order: each saved one ("saved &lt;path&gt;") and each skipped one.</summary>
        List<string> Pngs()
        {
            var names = new List<string>();
            foreach (string l in at.LogLines)
            {
                if (l.StartsWith(Saved, StringComparison.Ordinal))
                    names.Add(Path.GetFileNameWithoutExtension(l.Substring(Saved.Length)));
                else if (SkippedShot(l) is string shot)
                    names.Add(shot);
            }
            return names;
        }

        /// <summary>A MenusRules.SkippedShot line's PNG name (without .png); null for any other line.</summary>
        static string SkippedShot(string line)
        {
            if (!MenusRules.IsSkip(line, out string lane))
                return null;
            string rest = line.Substring(MenusRules.SKIP_PREFIX.Length + lane.Length + 2);
            int end = rest.IndexOf(".png: ", StringComparison.Ordinal);
            return end > 0 ? rest.Substring(0, end) : null;
        }

        /// <summary>The whole tour on this base: to its end, its verdict the count of its failed checks, its PNGs in the
        /// Godot tour's order and names.</summary>
        [UnityTest, Timeout(TourMs)]
        public IEnumerator TheMenusTourRunsToItsEnd()
        {
            yield return RunTour();
            string log = at.OutputText;
            Assert.That(at.Tour, Is.InstanceOf<MenusTour>(), log);
            AssertNoScriptError();
            List<string> done = at.LogLines.Where(l => MenusRules.IsDoneLine(l, out _)).ToList();
            Assert.That(done.Count, Is.EqualTo(1), "one last line:\n" + log);
            MenusRules.IsDoneLine(done[0], out long n);
            int fails = (int)n;
            Assert.That(FailLines(), Is.EqualTo(fails), "the last line counts the FAIL lines:\n" + log);
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.ScriptExitCode(fails, 0)), log);
            Assert.That(at.LogLines.Count, Is.GreaterThanOrEqualTo(2), log);
            Assert.That(at.LogLines[at.LogLines.Count - 2], Is.EqualTo(done[0]), "the tour's last line, then the harness's:\n" + log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(AutoTour.ScriptSummary(Menus, at.ExitCode, fails, 0)), log);
            Assert.That(at.LogLines.Count(l => l.StartsWith("ok   ", StringComparison.Ordinal)), Is.GreaterThan(0), "checks that pass:\n" + log);

            List<string> pngs = Pngs();
            Assert.That(MenusRules.InOrder(pngs), Is.True, "the PNGs, saved or skipped, in the tour's order:\n" + string.Join("\n", pngs));
            int saved = at.LogLines.Count(l => l.StartsWith(Saved, StringComparison.Ordinal));
            if (NoRenderer)
            {
                Assert.That(at.LogLines.Count(l => l == MenusRules.NO_RENDERER), Is.EqualTo(1), log);
                Assert.That(saved, Is.EqualTo(0), log);
            }
            else
            {
                Assert.That(at.LogLines, Has.None.EqualTo(MenusRules.NO_RENDERER), log);
                Assert.That(pngs, Is.SupersetOf(new[] { "m01_loading", "m02_lobby", "m16_results_victory", "m16b_results_online_tables" }), log);
                foreach (string l in at.LogLines.Where(l => l.StartsWith(Saved, StringComparison.Ordinal)))
                    Assert.That(File.Exists(l.Substring(Saved.Length)), Is.True, l);
            }
            foreach (string l in at.LogLines)
                if (MenusRules.IsSkip(l, out string lane))
                    Assert.That(MenusRules.LANES, Does.Contain(lane), "a skipped part names a lane not on this base: " + l);

            Assert.That(Loading.HoldForTest, Is.False, "the boot screen's hold off after the tour");
            Assert.That(Loading.TopicForTest, Is.EqualTo(""), "the match card's topic off after the tour");
            Assert.That(Loading.Session, Is.EqualTo(sessionWas), "the match card's session as it was");
        }

        /// <summary>
        /// The tour passes: no failed check, nothing skipped. Not on this base: the lanes whose parts it skips
        /// (MenusRules.LANES) are not in, and the lobby's back opens the quit dialog over the open SETTINGS (Lobby.GoBack:
        /// SettingsPanel.Covered() counts the search layer the lobby keeps on top of it; MenusRules.StrayQuit).
        /// </summary>
        [Category(Needs.Lobby), Category(NeedsSmallui), Category(NeedsWardrobe), Category(NeedsSocial), Category(NeedsLineup),
         Category(NeedsMatchmake), Category(NeedsDuelnet)]
        [UnityTest, Timeout(TourMs)]
        public IEnumerator TheMenusTourPasses()
        {
            yield return RunTour();
            string log = at.OutputText;
            AssertNoScriptError();
            Assert.That(at.LogLines.Where(l => MenusRules.IsSkip(l, out _)), Is.Empty, "parts skipped:\n" + log);
            Assert.That(at.LogLines.Where(l => l.StartsWith("FAIL ", StringComparison.Ordinal)), Is.Empty, log);
            Assert.That(at.ExitCode, Is.EqualTo(0), Menus + " exited " + at.ExitCode + ":\n" + log);
            Assert.That(at.LogLines, Has.Some.EqualTo(MenusRules.DoneLine(0)), log);
        }

        /// <summary>LW_MENUS_STOP=lobby ("quick look while tuning the stage"): the boot screen, the first start and the
        /// lobby's PNG, then the end: no last line, nothing after m02_lobby.</summary>
        [UnityTest, Timeout(QuickLookMs)]
        public IEnumerator TheQuickLookStopsAtTheLobby()
        {
            Environment.SetEnvironmentVariable(MenusRules.STOP_ENV, MenusRules.STOP_AT_LOBBY);
            yield return RunTour();
            string log = at.OutputText;
            AssertNoScriptError();
            Assert.That(at.LogLines.Where(l => MenusRules.IsDoneLine(l, out _)), Is.Empty, "no last line:\n" + log);
            int fails = FailLines();
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.ScriptExitCode(fails, 0)), log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(AutoTour.ScriptSummary(Menus, at.ExitCode, fails, 0)), log);
            List<string> pngs = Pngs();
            Assert.That(MenusRules.InOrder(pngs), Is.True, string.Join("\n", pngs));
            int lobbyAt = MenusRules.SHOTS.IndexOf("m02_lobby");
            Assert.That(pngs.Where(p => MenusRules.SHOTS.IndexOf(p) > lobbyAt), Is.Empty, "nothing after the lobby:\n" + log);
            if (NoRenderer)
                Assert.That(at.LogLines, Has.Some.EqualTo(MenusRules.NO_RENDERER), log);
            else
                Assert.That(pngs.LastOrDefault(), Is.EqualTo("m02_lobby"), log);
            Assert.That(Loading.HoldForTest, Is.False, "the boot screen's hold off once the lobby is up");
        }
    }
}
