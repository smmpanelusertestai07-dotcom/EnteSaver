using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: what the bootstrap's Awake sets before the app's services start, and in which order. Godot applies
    /// project.godot's settings first, then runs the autoloads, whose game.gd _ready applies the saved settings
    /// (apply_settings: Engine.max_fps = settings.fps). Held on its own screen, without the live server call.
    /// </summary>
    public class BootstrapStartTests
    {
        Action startApp;

        [SetUp]
        public void Prepare()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
            Bootstrap.HandOff = false;
            startApp = Bootstrap.StartApp;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;   // Unity's default: the phone's screen timeout
            Application.targetFrameRate = -1;                   // Unity's default
        }

        [TearDown]
        public void Restore()
        {
            Bootstrap.StartApp = startApp;
            Bootstrap.HandOff = true;
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
        }

        /// <summary>
        /// Two frames: the bootstrap's Start has read HandOff (false) before the teardown turns it back on, so it
        /// never hands over in a later test.
        /// </summary>
        static IEnumerator HeldUntilItsStart()
        {
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheScreenStaysOnAndTheGameAsksForItsFrameRate()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Bootstrap, LoadSceneMode.Single);
            yield return HeldUntilItsStart();
            // display/window/energy_saving/keep_screen_on: true in Godot 4.7.2, and the game keeps it.
            Assert.That(Screen.sleepTimeout, Is.EqualTo(SleepTimeout.NeverSleep), "the screen never dims or locks");
            Assert.That(Application.targetFrameRate, Is.EqualTo(60), "game.gd DEFAULT_SETTINGS.fps");
            Assert.That(Bootstrap.TargetFps, Is.EqualTo(60));
        }

        [UnityTest]
        public IEnumerator ASavedFrameRateAppliedAsTheAppStartsStays()
        {
            // A lane's register step applying the player's saved FPS (30, 60, 90 or 120), as game.gd _ready does at
            // autoload time, comes after the engine's defaults: the bootstrap must not set 60 over it.
            bool started = false;
            Bootstrap.StartApp = () =>
            {
                startApp();
                Application.targetFrameRate = 90;
                started = true;
            };
            yield return SceneManager.LoadSceneAsync(SceneNames.Bootstrap, LoadSceneMode.Single);
            yield return HeldUntilItsStart();
            Assert.That(started, Is.True, "the bootstrap's Awake started the app");
            Assert.That(Application.targetFrameRate, Is.EqualTo(90), "the saved 90 FPS, not the default 60");
            Assert.That(Screen.sleepTimeout, Is.EqualTo(SleepTimeout.NeverSleep));
        }
    }
}
