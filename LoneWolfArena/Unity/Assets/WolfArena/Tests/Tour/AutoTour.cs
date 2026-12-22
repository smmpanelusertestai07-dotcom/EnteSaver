// The qa lane (STEP 1): scripts/autotest.gd (pin f469903), the harness of the game's automated runs, in a PlayMode
// test assembly: nothing of it ships. Godot starts it with `godot --path . -- --autotest=MODE --shots=DIR` (game.gd
// reads both; never in an exported build); here a PlayMode test makes an AutoTour with the same MODE and DIR and
// yields its Run() (AutoTourEntry reads them from LW_AUTOTEST and LW_SHOTS; uwrun test runs it). A run starts the app
// as an automated run (the default settings and profile, nothing kept: a folder of its own for the game's files; no
// live server: tools/qa/run_checks.sh's closed local ports; the studio mark skipped; AUTO graphics at a fixed level;
// the boot goes on to the lobby), waits until the boot screen has handed over, then runs the mode: a script test
// (MODE "script:res://tests/<name>.gd": the C# port of that script, a ScriptTour) with the verdict of
// AutoTour.Verdict.cs, or one of the harness's own runs (screens, sim, death, pose, victory, perf, aim: AutoTour.Runs.cs
// and ScreensTour.cs ... AimTour.cs, the qa lane's STEP 2). get_tree().quit(code) is ExitCode, which the test checks.
// The verdict and the SCRIPT ERROR logger are engine-free (AutoTour.Verdict.cs, AutoTour.ScriptErrors.cs, dotnet
// tests); a tour's coroutines run under TourDriver (GDScript's await) and TourTicks (Godot's physics_frame:
// AutoTour.Ticks.cs).
// Helpers for the tours, as autotest.gd's: Shot(name), Wait(sec), Touch(index, pos, pressed), Drag(index, pos,
// rel), Win(canvasPos), LogLine(t), WaitForPhase(arena, want, timeout); and the aim helpers of its aim checks:
// AimAt, AimHeight, CrosshairHits (their combat parts: TourGaps, TODO(combat)).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.Tour.Tests
{
    public sealed partial class AutoTour
    {
        /// <summary>The server an automated run talks to unless LW_SERVER_URL names one: a closed local port
        /// (tools/qa/run_checks.sh's), so nothing reaches a live server.</summary>
        public const string RUN_SERVER_URL = "http://127.0.0.1:9";

        /// <summary>The relay likewise (LW_MQTT_URL, run_checks.sh's).</summary>
        public const string RUN_RELAY_URL = "ws://127.0.0.1:9";

        /// <summary>The runs of the harness itself (autotest.gd's match: _run_screens ... _run_aim; RunFor).</summary>
        public static readonly string[] RUNS = { "screens", "sim", "death", "pose", "victory", "perf", "aim" };

        /// <summary>Game.autotest: the run's mode.</summary>
        public readonly string Mode;

        /// <summary>shots_dir: where Shot() saves its PNGs (Game.shots_dir, --shots=; else the user folder's shots).</summary>
        public readonly string ShotsDir;

        /// <summary>log_lines: what Log() logged, in order.</summary>
        public readonly List<string> LogLines = new List<string>();

        /// <summary>Every line the harness printed to the log (its own, the tour's prints, the SCRIPT ERRORs of the
        /// tour's coroutines), in order: what the shell's log of a Godot run holds of them.</summary>
        public readonly List<string> Output = new List<string>();

        /// <summary>get_tree().quit(code): the run's exit code, -1 while nothing quit.</summary>
        public int ExitCode { get; private set; } = -1;

        /// <summary>The run's logger of SCRIPT ERRORs (_script_errors), from the app's start on; null before Run().
        /// A script test's verdict reads it; for the harness's own runs it is run_checks.sh's last scan.</summary>
        public ScriptErrors Errors { get; private set; }

        /// <summary>The tour a script test runs (null otherwise, or before it is made).</summary>
        public ScriptTour Tour { get; private set; }

        public bool QuitAsked => ExitCode >= 0;

        /// <summary>
        /// Godot's --fixed-fps N for the run (0: none, the wall clock's frames): each frame is 1/N s of game time however
        /// long it takes (Time.captureFramerate), from the run's start to its end (Begin, Close). With the physics' 60
        /// ticks a second, --fixed-fps 60 is one physics tick a frame (tests/aim_lab.gd counts on it). Set before Run().
        /// </summary>
        public int FixedFps { get; set; }

        /// <summary>The run's limit in wall-clock seconds (0: none): past it the run stops where it is and exits
        /// EXIT_TIMED_OUT, as timeout(1) ends a Godot run (tools/qa/aim_lab.sh's LW_LAB_TIMEOUT). Set before Run().</summary>
        public double TimeLimitS { get; set; }

        int quitFrame;
        bool killed;
        double startedAt;
        int captureWas;

        public string OutputText => string.Join("\n", Output);

        static int stages;

        bool begun;
        bool closed;
        bool listening;
        string serverUrl;
        string relayUrl;
        bool checkServer;
        bool handOff;
        bool automatedRun;
        bool bodiesWere;
        string givenFolder;
        string folder;
        ScriptedTouchSource hudFingers;

        /// <summary>`mode`: --autotest= (e.g. "script:res://tests/autotest_fixture.gd"); `shotsDir`: --shots= (null or
        /// "": the user folder's shots, as OS.get_user_data_dir().path_join("shots")).</summary>
        public AutoTour(string mode, string shotsDir = null)
        {
            Mode = mode ?? "";
            ShotsDir = string.IsNullOrEmpty(shotsDir) ? Path.Combine(Application.persistentDataPath, "shots") : shotsDir;
        }

        // ------------------------------------------------------------------ the run (_ready, _run_script)

        /// <summary>
        /// The whole run, as autotest.gd's _ready: the logger, the shots folder and the first line; the app's start and
        /// boot (BootApp); then the mode. Ends with the stage cleared and the app as the run found it (Close; a test's
        /// teardown calls it too, for a run cut short).
        /// </summary>
        public IEnumerator Run()
        {
            yield return Begin();
            yield return BootApp();
            if (!killed)                             // (its time limit can end it in the boot)
            {
                if (Mode.StartsWith(SCRIPT_PREFIX, StringComparison.Ordinal))
                    yield return RunScript(Mode.Substring(SCRIPT_PREFIX.Length));
                else
                    yield return RunMode(Mode);
            }
            if (!QuitAsked)
                Print("FAIL  autotest mode=" + Mode + " ended without quitting");
            yield return Close();
        }

        IEnumerator Begin()
        {
            if (begun)
                throw new InvalidOperationException("an AutoTour runs once");
            begun = true;
            // What the run changes, as it was (Close puts it back, also after a run cut short here).
            serverUrl = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            relayUrl = Environment.GetEnvironmentVariable("LW_MQTT_URL");
            checkServer = DebugOverlay.CheckServer;
            handOff = Bootstrap.HandOff;
            automatedRun = IntroSting.AutomatedRun;
            bodiesWere = CharacterModel.BodiesEnabled;   // (a tour turns them off: MatchGaps.SetBodiesEnabled)
            givenFolder = PlatformServices.GivenFolder;
            captureWas = Time.captureFramerate;
            if (FixedFps > 0)
                Time.captureFramerate = FixedFps;
            startedAt = Time.realtimeSinceStartupAsDouble;
            // An empty stage first: what an earlier test left running must not log into this run.
            yield return ClearStage("AutoTour start");
            // The harness judges the run (Godot: errors never stop a process): an error in the log does not fail the
            // test by itself. (For the rest of the test: the Test Framework's log scope is the test's, and it reads
            // the flag when it checks the test's logs, after the run.)
            LogAssert.ignoreFailingMessages = true;
            if (string.IsNullOrEmpty(serverUrl))
                Environment.SetEnvironmentVariable("LW_SERVER_URL", RUN_SERVER_URL);
            if (string.IsNullOrEmpty(relayUrl))
                Environment.SetEnvironmentVariable("LW_MQTT_URL", RUN_RELAY_URL);
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
            Bootstrap.HandOff = true;
            IntroSting.AutomatedRun = true;          // Game.autotest != "": the studio mark is skipped
            folder = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            PlatformServices.GivenFolder = folder;   // the default settings and profile; nothing kept (game.gd _load_json, _save_json)
            ResetTheApp();
            InstallTheAppHooks();
            // (from the boot on: a script test counts every SCRIPT ERROR)
            Errors = new ScriptErrors();
            Application.logMessageReceivedThreaded += OnLog;
            listening = true;
            Directory.CreateDirectory(ShotsDir);
            Log(GStr.Format("autotest mode=%s shots=%s", Mode, ShotsDir));
        }

        /// <summary>
        /// The app's start as an automated run, then its boot: the bootstrap's scene hands over to the boot screen,
        /// which hands over to the lobby by itself. The run starts once it has, so that a test's own scene change is
        /// not undone by that handover.
        /// </summary>
        IEnumerator BootApp()
        {
            AppRoot.Start();                         // (the bootstrap's Awake finds the app started)
            AutomatedRunSettings();
            yield return SceneManager.LoadSceneAsync(SceneNames.Bootstrap, LoadSceneMode.Single);
            while (InBoot() && !StopWanted())
                yield return null;
            Monitors.MarkOrphans();                  // (the app's own lasting objects are no orphans)
        }

        /// <summary>What game.gd does differently for an automated run (Game.autotest != ""), after AppRoot.Start.</summary>
        void AutomatedRunSettings()
        {
            if (!Services.TryGet<GameState>(out GameState game))
                return;
            // goto_login: `if bool(profile.get("guest_ok", false)) or autotest != "": goto_lobby()`. The Unity scene
            // flow has no automated-run branch: the profile's guest_ok (in memory) opens the same way.
            game.Profile["guest_ok"] = true;
            // start_auto_graphics: `auto_graphics_pending = autotest == ""`: an automated run keeps a fixed level (the
            // first run's guess AppRoot's world step made is taken back: the default level, as Godot's run keeps).
            if (Services.TryGet<AutoGraphics>(out AutoGraphics auto))
            {
                bool guessed = auto.AutoGraphicsPending;
                auto.Autotest = Mode;
                if (guessed)
                {
                    auto.StartAutoGraphics();
                    game.Settings["graphics"] = GameState.DEFAULT_SETTINGS["graphics"];
                }
            }
        }

        static bool InBoot()
        {
            Scene s = SceneManager.GetActiveScene();
            return !s.IsValid() || !s.isLoaded || string.Equals(s.name, SceneNames.Bootstrap, StringComparison.Ordinal)
                || string.Equals(s.name, BOOT_SCENE, StringComparison.Ordinal);
        }

        /// <summary>
        /// _run_script: the script test's Run(this) under TourDriver (and TourTicks), its SCRIPT ERRORs counted (the
        /// logger watches Run() in its source file), then the harness's FAIL lines, its last line and its exit code.
        /// </summary>
        public IEnumerator RunScript(string path)
        {
            string refusal = ScriptRefusal(path);
            if (refusal != null)
            {
                Log(refusal);
                Quit(EXIT_CANNOT_RUN);
                yield break;
            }
            Tour = ScriptTour.Load(path);
            if (Tour == null)
            {
                Log("cannot load " + path);
                Quit(EXIT_CANNOT_RUN);
                yield break;
            }
            Errors?.Watch(Tour.SourceFile, "Run");
            var driver = new TourDriver(Tour.Run(this), ReportScriptError, StopWanted);
            yield return DriveTicks(driver);
            if (driver.Interrupted)
                yield break;                         // the tour quit itself and waited on: its process ended there, its code stands
            // (a tour that quit and reached its end in that same frame gets the lines and the harness's code: Godot's
            // last quit() of a frame wins)
            List<string> errors = Errors != null ? Errors.Lines() : new List<string>();
            int count = Errors != null ? Errors.Count() : 0;
            int unkept = Errors != null ? Errors.Unkept() : 0;
            int stoppedAt = driver.StoppedAt > 0 ? driver.StoppedAt : Errors != null ? Errors.StoppedAt() : 0;
            object result = ScriptResult(driver.Result, stoppedAt);
            StopListening();
            foreach (string line in ScriptFailLines(path, result, errors, unkept, stoppedAt))
                Print(line);
            int code = ScriptExitCode(result, count, stoppedAt);
            Log(ScriptSummary(path, code, result, count, stoppedAt));
            Quit(code);
        }

        /// <summary>
        /// The end of a run (also for a run cut short: a test's teardown calls it; a second call does nothing): the
        /// logger off, an empty stage, the app's services gone, and what the run changed put back.
        /// </summary>
        public IEnumerator Close()
        {
            if (!begun || closed)
                yield break;
            closed = true;
            TickStart.Tour = null;                   // (a run cut short: its tour stops here)
            StopListening();
            yield return ClearStage("AutoTour end");
            ResetTheApp();
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = checkServer;
            Bootstrap.HandOff = handOff;
            IntroSting.AutomatedRun = automatedRun;
            // (Godot's BundleBody.enabled ends with the process a script test has to itself; here the Editor runs on:
            // a run that stops with the bodies off, as PerfBodies does on a lane it lacks, leaves no test without them)
            CharacterModel.BodiesEnabled = bodiesWere;
            PlatformServices.GivenFolder = givenFolder;
            RemoveFolder(folder);
            Environment.SetEnvironmentVariable("LW_SERVER_URL", serverUrl);
            Environment.SetEnvironmentVariable("LW_MQTT_URL", relayUrl);
            Time.timeScale = 1f;
            if (FixedFps > 0)
                Time.captureFramerate = captureWas;
        }

        /// <summary>The tests' reset of the app's services (PLAN 2.2) and of what its data steps keep for the app's
        /// whole run, so the next AppRoot.Start starts them again (as AppRootDataStepsTests does).</summary>
        static void ResetTheApp()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            DataAppEvents.ResetForTests();
            Audio.ResetForTests();
            CarryOver.ResetForTests();
        }

        /// <summary>The app's own BeforeSceneLoad installers again (each sets its hooks and Pump steps once: a test before
        /// this one may have reset them, and ResetTheApp drops the Pump steps and the services), as a phone's start runs
        /// them before AppRoot.Start.</summary>
        static void InstallTheAppHooks()
        {
            IntegrationHooks.Install();
            WardrobeHooks.Install();
            SocialIntegration.Install();
            RoomsIntegration.Install();
            SmalluiHooks.Install();
            MatchmakeHooks.Install();
            LanHooks.Install();
            NetarenaRejoin.Install();
            TalkHooks.Install();
        }

        /// <summary>An empty scene of its own as the only one loaded (the test runner's objects live on in
        /// DontDestroyOnLoad, as with any single load: KeepRunner).</summary>
        internal static IEnumerator ClearStage(string name)
        {
            stages += 1;
            Scene stage = SceneManager.CreateScene(name + " " + stages.ToString(System.Globalization.CultureInfo.InvariantCulture));
            SceneManager.SetActiveScene(stage);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s != stage && s.isLoaded)
                    others.Add(s);
            }
            foreach (Scene s in others)
            {
                KeepRunner(s);
                AsyncOperation unload = SceneManager.UnloadSceneAsync(s);
                if (unload != null)
                    yield return unload;
            }
        }

        /// <summary>The Test Framework's PlayMode runner (PlaymodeTestsController.kPlaymodeTestControllerName, a name it
        /// keeps for other tools).</summary>
        public const string TEST_RUNNER = "Code-based tests runner";

        /// <summary>
        /// sp-fixnow R6-2: what a single load keeps of scene `s` goes to DontDestroyOnLoad before `s` is unloaded: its
        /// HideFlags.DontSave roots and the test runner. A run starts in the Test Framework's own scene, the runner
        /// (whose coroutine runs the test) a DontSave root there: a single load keeps it, an unload destroys it. So a
        /// tour run first in its PlayMode run (no single load before it) stopped at its first ClearStage and the test
        /// never ended (a filtered run of MenusTourTests or ShotToursTests till uwrun's time limit).
        /// </summary>
        internal static void KeepRunner(Scene s)
        {
            if (!s.IsValid() || !s.isLoaded)
                return;
            foreach (GameObject root in s.GetRootGameObjects())
            {
                if ((root.hideFlags & HideFlags.DontSave) == HideFlags.DontSave
                    || string.Equals(root.name, TEST_RUNNER, StringComparison.Ordinal))
                    Object.DontDestroyOnLoad(root);
            }
        }

        static void RemoveFolder(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Path.GetFileName(dir).StartsWith("wolfarena-autotour-", StringComparison.Ordinal))
                return;
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // a file still open: the system's temp cleaning takes it
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        void OnLog(string condition, string stackTrace, LogType type)
        {
            // (any thread; the logger locks)
            Errors?.TakeLog(condition, stackTrace, (int)type);
        }

        void StopListening()
        {
            if (!listening)
                return;
            listening = false;
            Application.logMessageReceivedThreaded -= OnLog;
        }

        /// <summary>A coroutine of the tour stopped (TourDriver): its SCRIPT ERROR, to the log as an error (the
        /// logger counts it) and to Output.</summary>
        void ReportScriptError(string text)
        {
            Output.Add(text);
            Debug.LogError(text);
        }

        // ------------------------------------------------------------------ the tours' helpers

        /// <summary>shot(name): the screen as the player sees it, in ShotsDir/&lt;name&gt;.png ("saved &lt;path&gt;"
        /// in the log). Without a renderer (uwrun test runs the Editor with -nographics, as run_checks.sh runs the
        /// tours headless) there is no picture and the run goes on: the checks run.</summary>
        public IEnumerator Shot(string shotName)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            // RenderingServer.frame_post_draw: the frame drawn. (In batch mode the end of a frame may never come: the
            // next frame's start, when the screen holds the frame drawn last, as the Editor's Shot captures.)
            if (Application.isBatchMode)
                yield return null;
            else
                yield return EndOfFrame;
            string path = Path.Combine(ShotsDir, shotName + ".png");
            File.WriteAllBytes(path, CaptureScreen());
            Log("saved " + path);
        }

        static readonly WaitForEndOfFrame EndOfFrame = new WaitForEndOfFrame();

        /// <summary>The screen in a PNG (RGB, as Godot's viewport image).</summary>
        static byte[] CaptureScreen()
        {
            Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
            if (screen == null)
                throw new InvalidOperationException("the screen capture gave nothing");
            try
            {
                var rgb = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
                try
                {
                    rgb.SetPixels32(screen.GetPixels32());
                    rgb.Apply(false);
                    return rgb.EncodeToPNG();
                }
                finally
                {
                    Object.Destroy(rgb);
                }
            }
            finally
            {
                Object.Destroy(screen);
            }
        }

        /// <summary>wait(sec): a SceneTreeTimer (process always, not in physics, ignoring the time scale): it counts the
        /// frames' real time down and times out in a later frame than the one it was made in.</summary>
        public IEnumerator Wait(double sec)
        {
            double left = sec;
            do
            {
                yield return null;
                left -= Time.unscaledDeltaTime;
            }
            while (left > 0.0);
        }

        /// <summary>`await get_tree().physics_frame`: `yield return AutoTour.PhysicsFrame` (a process frame,
        /// `await get_tree().process_frame`, is `yield return null`).</summary>
        public static readonly WaitForFixedUpdate PhysicsFrame = new WaitForFixedUpdate();

        /// <summary>wait_for_phase(arena, want, timeout): until the arena's phase is `want`, at most `timeout` seconds
        /// (counted 0.1 s a wait, as Godot's).</summary>
        public IEnumerator WaitForPhase(IArenaView arena, int want, double timeout = 60.0)
        {
            double t = 0.0;
            while (arena.Phase != want && t < timeout)
            {
                yield return Wait(0.1);
                t += 0.1;
            }
        }

        public IEnumerator WaitForPhase(IArenaView arena, ArenaPhase want, double timeout = 60.0) =>
            WaitForPhase(arena, (int)want, timeout);

        /// <summary>touch(index, pos, pressed): a finger down or up at `pos`, in window pixels (from the top left, y down:
        /// what Input.parse_input_event takes; Win() makes them from canvas points). It reaches the screens (UI
        /// Toolkit's pointer events, at that point of the panel) and the HUD (its touch router; TODO(hud2)).</summary>
        public void Touch(int index, Vector2 pos, bool pressed)
        {
            SendFinger(index, pos, Vector2.zero, pressed ? TouchPhase.Began : TouchPhase.Ended);
            ScriptedTouchSource fingers = HudFingers();
            if (fingers == null)
                return;
            if (pressed)
                fingers.Down(index, ToScreen(pos));
            else
                fingers.Up(index);
        }

        /// <summary>drag(index, pos, rel): a finger that is down moves to `pos` (window pixels), by `rel`.</summary>
        public void Drag(int index, Vector2 pos, Vector2 rel)
        {
            SendFinger(index, pos, rel, TouchPhase.Moved);
            HudFingers()?.Move(index, ToScreen(pos));
        }

        /// <summary>_win(canvas_pos): canvas (viewport) coordinates to window pixels; they differ on a stretched window
        /// (2400 x 1080: 1.5 window pixels per canvas pixel; CanvasSpace's stretch).</summary>
        public Vector2 Win(Vector2 canvasPos) => canvasPos * CanvasSpace.OfScreen(Screen.width, Screen.height).Scale;

        /// <summary>log_line(t): a line of the run's log ("[autotest] &lt;t&gt;").</summary>
        public void LogLine(string t) => Log(t);

        /// <summary>_log(t): print("[autotest] ", t), kept in LogLines.</summary>
        public void Log(string t)
        {
            Print("[autotest] " + t);
            LogLines.Add(t);
        }

        /// <summary>print(line): a line of the log as it is (no stack trace).</summary>
        public void Print(string line)
        {
            Output.Add(line);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);
        }

        /// <summary>push_error(line): an engine error (Debug.LogError); no SCRIPT ERROR, it does not fail a run.</summary>
        public void PushError(string line) => Debug.LogError(line);

        /// <summary>push_warning(line): a warning; it does not fail a run.</summary>
        public void PushWarning(string line) => Debug.LogWarning(line);

        /// <summary>get_tree().quit(code): the run ends with `code` (the last quit's) at the end of this frame: the tour
        /// runs on to its first wait of a later frame and stops there (ProcessEnded).</summary>
        public void Quit(int code)
        {
            if (ExitCode < 0)
                quitFrame = Time.frameCount;
            ExitCode = code;
        }

        /// <summary>The run's process has ended: the frame of its first quit is over, or its time limit (TimeLimitS) is
        /// past, which ends it at once with EXIT_TIMED_OUT (unless it quit already). The tour's driver stops there.</summary>
        bool StopWanted()
        {
            if (!killed && TimeLimitS > 0.0 && ExitCode < 0 && Time.realtimeSinceStartupAsDouble - startedAt > TimeLimitS)
            {
                killed = true;
                ExitCode = EXIT_TIMED_OUT;
            }
            return killed || ProcessEnded(ExitCode, quitFrame, Time.frameCount);
        }

        /// <summary>_scene(): the scene on the screen.</summary>
        public Scene CurrentScene() => SceneManager.GetActiveScene();

        /// <summary>A component of the scene on the screen (the tours' way to its nodes); null when there is none.</summary>
        public static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>();

        /// <summary>_aim_at(p, target): aim like a skilled player, compensating the camera's recoil offset (target in
        /// Unity space; the angles are Godot's).</summary>
        public void AimAt(Player p, Vector3 target)
        {
            GVec3 dir = GodotSpace.ToGodot(target - p.Camera.transform.position).Normalized();
            p.AimYaw = Math.Atan2(-dir.x, -dir.z) - GMath.DegToRad(TourGaps.RecoilYaw(p));
            p.AimPitch = Math.Asin(GMath.Clampf(dir.y, -1.0, 1.0)) - GMath.DegToRad(TourGaps.RecoilPitch(p));
            TourGaps.ForgetAimHold(p);
        }

        /// <summary>_aim_height(p, b, held): the aim's height on b: 0 the chest, 1 the head's centre (below the chest:
        /// negative); held: less the gun's climb (Player.recoil_pitch), where the assist holds it.</summary>
        public double AimHeight(Player p, IFighterView b, bool held = false)
        {
            Vector2 chest = TourGaps.AimAnglesFor(p, TourGaps.ChestPosition(b));
            Vector2 head = TourGaps.AimAnglesFor(p, TourGaps.HeadPosition(b));
            return (p.AimPitch - chest.y - (held ? GMath.DegToRad(TourGaps.RecoilPitch(p)) : 0.0))
                / GMath.Maxf(head.y - chest.y, 1e-5);
        }

        /// <summary>_crosshair_hits(p, b, point): whether a shot aimed at `point` (the camera settled: aimed twice, each
        /// time a process and a physics frame) reaches b first, as Player._try_fire traces it; `answer` gets it.</summary>
        public IEnumerator CrosshairHits(Player p, IFighterView b, Vector3 point, Action<bool> answer)
        {
            for (int k = 0; k < 2; k++)
            {
                AimAt(p, point);
                yield return null;
                yield return PhysicsFrame;
            }
            Transform xf = p.Camera.transform;
            Vector3 fwd = xf.forward;                // Godot's -basis.z (the same direction in Unity's space)
            Vector3 from = xf.position + fwd * Mathf.Max(Vector3.Dot(TourGaps.EyePosition(p) - xf.position, fwd), 0f);
            answer(TourGaps.TraceHitsFighter(p, from, fwd, 60f, b));
        }

        // ------------------------------------------------------------------ fingers

        /// <summary>A finger's event on the panel of the scene's UI (all UIDocuments share the app's one panel), at the
        /// panel point of window pixel `window`.</summary>
        static void SendFinger(int index, Vector2 window, Vector2 rel, TouchPhase phase)
        {
            IPanel panel = Panel();
            if (panel == null)
                return;
            float k = CanvasSpace.OfScreen(Screen.width, Screen.height).Scale;
            EventBase e = Finger(index, window / k, rel / k, phase);
            using (e)
                panel.visualTree.SendEvent(e);
        }

        static IPanel Panel()
        {
            foreach (UIDocument doc in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                IPanel panel = doc.rootVisualElement?.panel;
                if (panel != null)
                    return panel;
            }
            return null;
        }

        /// <summary>A finger's pointer event at panel point `at`. UI Toolkit takes a touch's height from the screen's
        /// bottom (it turns y into Screen.height - y), so the touch is given the height that comes out as `at`.</summary>
        static EventBase Finger(int index, Vector2 at, Vector2 delta, TouchPhase phase)
        {
            EventBase e = MakeFinger(index, at, delta, phase);
            float y = ((IPointerEvent)e).position.y;
            if (Mathf.Approximately(y, at.y))
                return e;
            e.Dispose();
            return MakeFinger(index, new Vector2(at.x, y), delta, phase);
        }

        static EventBase MakeFinger(int index, Vector2 p, Vector2 delta, TouchPhase phase)
        {
            var t = new UnityEngine.Touch
            {
                fingerId = index, position = p, rawPosition = p, deltaPosition = delta, phase = phase, tapCount = 1,
                pressure = 1f, maximumPossiblePressure = 1f, type = TouchType.Direct,
            };
            switch (phase)
            {
                case TouchPhase.Began:
                    return PointerDownEvent.GetPooled(t, EventModifiers.None);
                case TouchPhase.Moved:
                    return PointerMoveEvent.GetPooled(t, EventModifiers.None);
                default:
                    return PointerUpEvent.GetPooled(t, EventModifiers.None);
            }
        }

        /// <summary>The HUD's scripted fingers: given to its touch router the first time (TourGaps.HudTouchRouter,
        /// TODO(hud2)); null while there is none.</summary>
        ScriptedTouchSource HudFingers()
        {
            TouchRouter router = TourGaps.HudTouchRouter();
            if (router == null)
                return null;
            if (hudFingers == null || hudFingers.Disposed || !ReferenceEquals(router.Source, hudFingers))
            {
                hudFingers = new ScriptedTouchSource();
                router.SetSource(hudFingers);
            }
            return hudFingers;
        }

        /// <summary>Window pixels (y down) to Unity's screen pixels (y up), where ITouchSource's fingers are.</summary>
        static Vector2 ToScreen(Vector2 window) => new Vector2(window.x, Screen.height - window.y);
    }
}
