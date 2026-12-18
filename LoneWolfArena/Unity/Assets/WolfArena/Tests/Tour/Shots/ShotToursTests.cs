// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): the RESULTS tour
// (tests/shots_results.gd: ResultsTour) and the SETTINGS tour (tests/shots_settings.gd: SettingsTour) end to end, each
// run as a script test runs (the app started as an automated run, its boot, then the tour under the harness's verdict):
// every check passes, the last line counts none failed, and with a renderer every PNG is saved under the Godot tour's
// name in its order (the Unity half of each screenshot pair); without one (the Editor under -nographics) none is saved
// and one line says so. Also: the tours' copies of the game's values are the game's (TABS, PREVIEW_TABS,
// HUD.LEFT_FIRE_OFF, the key art), the harness finds each tour by its Godot path, and a tour's first stage keeps the
// Test Framework's runner (AutoTour.KeepRunner: a tour run first in a filtered PlayMode run never ended before it).
// PlayMode (the app's scenes). The engine-free side: ShotToursRulesTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.Tour.Tests
{
    public class ShotToursTests
    {
        const int TourMs = 600000;
        const string Saved = "saved ";

        AutoTour at;
        string shots;

        [SetUp]
        public void Prepare()
        {
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-shottours-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        IEnumerator RunTour(string script)
        {
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + script, shots);
            yield return at.Run();
        }

        static bool NoRenderer => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        int Lines(string prefix) => at.LogLines.Count(l => l.StartsWith(prefix, StringComparison.Ordinal));

        /// <summary>The run's saved PNGs in the log's order ("saved &lt;path&gt;"), without .png.</summary>
        List<string> SavedPngs() => at.LogLines.Where(l => l.StartsWith(Saved, StringComparison.Ordinal))
            .Select(l => Path.GetFileNameWithoutExtension(l.Substring(Saved.Length))).ToList();

        /// <summary>No SCRIPT ERROR, no FAIL line, `oks` checks passed, the tour's last line `done` once and then the
        /// harness's summary of a run that gave `result`; the PNGs `pngs` in their order with a renderer (none without one,
        /// and the tour's `noRenderer` line once).</summary>
        void AssertPassed(string script, int oks, string done, object result, IReadOnlyList<string> pngs, string noRenderer)
        {
            string log = at.OutputText;
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
            Assert.That(Lines("FAIL "), Is.EqualTo(0), log);
            Assert.That(Lines("ok   "), Is.EqualTo(oks), log);
            Assert.That(at.LogLines.Count(l => l == done), Is.EqualTo(1), log);
            Assert.That(at.LogLines.Count, Is.GreaterThanOrEqualTo(2), log);
            Assert.That(at.LogLines[at.LogLines.Count - 2], Is.EqualTo(done), "the tour's last line, then the harness's:\n" + log);
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.ScriptExitCode(result, 0)), log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(AutoTour.ScriptSummary(script, at.ExitCode, result, 0)), log);
            List<string> saved = SavedPngs();
            if (NoRenderer)
            {
                Assert.That(saved, Is.Empty, log);
                Assert.That(at.LogLines.Count(l => l == noRenderer), Is.EqualTo(1), log);
                return;
            }
            Assert.That(at.LogLines, Has.None.EqualTo(noRenderer), log);
            Assert.That(saved, Is.EqualTo(pngs), "the Unity halves of the screenshot pairs, the Godot tour's names in its order");
            foreach (string l in at.LogLines.Where(l => l.StartsWith(Saved, StringComparison.Ordinal)))
                Assert.That(File.Exists(l.Substring(Saved.Length)), Is.True, l);
        }

        /// <summary>tests/shots_results.gd: the six results, both pages each; page 1 with the player's character model
        /// (ModelHeroView), CONTINUE and no LOBBY; CONTINUE turns to page 2 with LOBBY and two side names; back turns
        /// back to page 1 and stays in the results' scene. Six checks a kind.</summary>
        [UnityTest, Timeout(TourMs)]
        public IEnumerator TheResultsTourPasses()
        {
            yield return RunTour(ResultsTourRules.SCRIPT);
            Assert.That(at.Tour, Is.InstanceOf<ResultsTour>(), at.OutputText);
            AssertPassed(ResultsTourRules.SCRIPT, 6 * ResultsTourRules.KINDS.Count, ResultsTourRules.DoneLine(0), 0,
                ResultsTourRules.SHOTS, ResultsTourRules.NO_RENDERER);
            Assert.That(at.LogLines.Count(l => l == ResultsTourRules.NO_RENDERER_HERO), Is.EqualTo(NoRenderer ? 1 : 0), at.OutputText);
        }

        /// <summary>tests/shots_settings.gd: every page of the lobby's settings, nothing past the right edge, the preview
        /// pages' pictures, and the HUD page's picture of a layout saved while it shows (MY HUD).</summary>
        [UnityTest, Timeout(TourMs)]
        public IEnumerator TheSettingsTourPasses()
        {
            yield return RunTour(SettingsTourRules.SCRIPT);
            Assert.That(at.Tour, Is.InstanceOf<SettingsTour>(), at.OutputText);
            AssertPassed(SettingsTourRules.SCRIPT, SettingsTourRules.Checks, SettingsTourRules.DoneLine(0), 0,
                SettingsTourRules.SHOTS, SettingsTourRules.NO_RENDERER);
        }

        [Test]
        public void TheToursCopiesOfTheGamesValuesAreTheGames()
        {
            Assert.That(SettingsTourRules.TABS, Is.EqualTo(SettingsPanel.TABS));
            Assert.That(SettingsTourRules.PREVIEW_PAGES, Is.EqualTo(SettingsPanel.PREVIEW_TABS));
            Assert.That(SettingsTourRules.LEFT_FIRE_OFF, Is.EqualTo((long)HUD.LEFT_FIRE_OFF));
            Assert.That(ResultsTourRules.ART, Is.EqualTo(MenusRules.RESULTS_ART));
            Assert.That(ResultsTourRules.PLAYER, Is.EqualTo("ROOKIE"));
        }

        [Test]
        public void TheHarnessFindsEachTourByItsGodotPath()
        {
            Assert.That(ScriptTour.Load(ResultsTourRules.SCRIPT), Is.InstanceOf<ResultsTour>());
            Assert.That(ScriptTour.Load(SettingsTourRules.SCRIPT), Is.InstanceOf<SettingsTour>());
            Assert.That(new ResultsTour().ScriptPath, Is.EqualTo(ResultsTourRules.SCRIPT));
            Assert.That(new SettingsTour().SourceFile, Does.EndWith("Tests/Tour/Shots/SettingsTour.cs"));
        }

        /// <summary>Why AutoTour.KeepRunner is there: unloading a scene destroys its HideFlags.DontSave roots (a single
        /// load keeps them), and the Test Framework's runner is such a root of the scene a PlayMode run starts in.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator AnUnloadTakesItsScenesDontSaveRootsWithIt()
        {
            Scene s = SceneManager.CreateScene("ShotToursTests unload " + Guid.NewGuid().ToString("N"));
            var root = new GameObject("dont save") { hideFlags = HideFlags.DontSave };
            SceneManager.MoveGameObjectToScene(root, s);
            try
            {
                yield return SceneManager.UnloadSceneAsync(s);
                Assert.That(root == null, Is.True, "the unload destroyed the scene's DontSave root");
            }
            finally
            {
                if (root != null)
                    UnityEngine.Object.Destroy(root);
            }
        }

        /// <summary>AutoTour.KeepRunner (ClearStage, before each unload): the scene's DontSave roots go to
        /// DontDestroyOnLoad, as a single load keeps them; its other roots are unloaded with it.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator AStageKeepsWhatASingleLoadKeeps()
        {
            Scene s = SceneManager.CreateScene("ShotToursTests keep " + Guid.NewGuid().ToString("N"));
            var kept = new GameObject("dont save") { hideFlags = HideFlags.DontSave };
            var gone = new GameObject("saved");
            SceneManager.MoveGameObjectToScene(kept, s);
            SceneManager.MoveGameObjectToScene(gone, s);
            try
            {
                AutoTour.KeepRunner(s);
                yield return SceneManager.UnloadSceneAsync(s);
                Assert.That(kept != null, Is.True, "the DontSave root outlived its scene");
                Assert.That(kept.scene.name, Is.EqualTo("DontDestroyOnLoad"));
                Assert.That(gone == null, Is.True, "the scene's other root went with it");
            }
            finally
            {
                if (kept != null)
                    UnityEngine.Object.Destroy(kept);
                if (gone != null)
                    UnityEngine.Object.Destroy(gone);
            }
        }
    }
}
