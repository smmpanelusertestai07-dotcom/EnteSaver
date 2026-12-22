using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// `uwrun shot &lt;worktree&gt; &lt;scene&gt; &lt;out.png&gt; [w h]`: one scene of the game as the player sees it, in a PNG,
    /// for screenshot pairs against the Godot game's shots_* screens (PLAN 7 kind 4). uwrun runs the Editor in batch
    /// mode WITH a graphics device (OpenGL core on Mesa's llvmpipe, under xvfb-run; never -nographics) and calls
    /// Take, which enters play mode as the app starts: the Bootstrap scene (AppRoot.Start, the services in Godot's
    /// autoload order) with its hand-off held, then the asked scene, loaded as Bootstrap would load it (its entry
    /// builds it in code). After the scene has run WaitVar seconds (and MinFrames frames, and QuietFrames frames with
    /// no shader compiling) the play mode screen is captured: the engine's own composition of every camera, canvas and
    /// UI Toolkit panel, as in the game view. The debug overlay's plate is not drawn (as the phones' wa_overlay false)
    /// and asks no server. The PNG is RGB (no alpha) at the asked size, Godot's 1280 x 720 viewport by default.
    /// THE GAME'S OWN FILES (Application.persistentDataPath with its PlayerPrefs, temporaryCachePath) go into folders
    /// of their own: the product name is uwrun's per-slot ProductVar for this run (only in the slot; never saved), the
    /// folders are written to DataListVar's file, and uwrun deletes them after the run: a shot starts from a fresh
    /// install, shares no save with any other run and leaves nothing behind. The play mode screen's size goes into
    /// Unity's per-user file of the game view's sizes (ViewSizesVar names it): uwrun keeps that file and puts it back
    /// after the shot, and the shot runs only when the Editor's file is the one uwrun keeps.
    /// Nothing here runs in an Editor that is not in batch mode or has no WA_SHOT_SCENE.
    /// </summary>
    [InitializeOnLoad]
    public static class Shot
    {
        public const string SceneVar = "WA_SHOT_SCENE";
        public const string OutVar = "WA_SHOT_OUT";
        public const string WidthVar = "WA_SHOT_W";
        public const string HeightVar = "WA_SHOT_H";
        public const string WaitVar = "WA_SHOT_WAIT_S";
        public const string ProductVar = "WA_SHOT_PRODUCT";
        public const string DataListVar = "WA_SHOT_DATA_LIST";
        public const string ViewSizesVar = "WA_SHOT_VIEW_SIZES";

        /// <summary>
        /// "1": the shot shows the test-world build's banner over the scene, for its look (this run is no such build and
        /// asks no server): WA_SHOT_TEST_WORLD=1 uwrun shot ... Not set: no banner, as in every other build.
        /// </summary>
        public const string TestWorldVar = "WA_SHOT_TEST_WORLD";

        /// <summary>The name of the per-user file in which Unity keeps the game view's sizes.</summary>
        public const string ViewSizesFileName = "GameViewSizes.asset";

        /// <summary>Every product name of a shot starts so (uwrun: "Wolf Arena shot &lt;slot&gt;").</summary>
        public const string ProductPrefix = "Wolf Arena shot";

        /// <summary>A side of the picture, in pixels; at most MaxPixels in all (PNGs stay small: 1080p at most).</summary>
        public const int MinSide = 64;
        public const int MaxSide = 1920;
        public const long MaxPixels = 1920L * 1080L;

        /// <summary>The longest wait after the scene is up (seconds).</summary>
        public const double MaxWaitS = 120;

        /// <summary>The scene runs at least this many frames before the shot.</summary>
        public const int MinFrames = 10;

        /// <summary>
        /// ... and the last this many frames with no shader compiling: the Editor draws an object whose shader is
        /// still compiling in plain cyan (the first shot of a slot compiles the OpenGL core variants).
        /// </summary>
        public const int QuietFrames = 3;

        /// <summary>The shot's own time limit after the wait (uwrun's UW_TIMEOUT stops the Editor in any case).</summary>
        public const double TimeLimitS = 600;

        const string Tag = "WOLFARENA shot ";

        /// <summary>What uwrun asked for (its environment).</summary>
        public sealed class Settings
        {
            public string Scene;
            public string Out;
            public int Width;
            public int Height;
            public double WaitS;
            public string Product;
            public string DataList;
            public string ViewSizes;
            public bool TestWorldBanner;
        }

        enum Phase { Starting, Bootstrap, Loading, Running }

        static Settings settings;
        static bool prepared;   // the play mode's domain set the shot up (before its first scene woke)
        static Phase phase;
        static double deadline;
        static int startFrame;
        static int upFrame;
        static double upAt;
        static int lastFrame;
        static int quiet;
        static int errors;
        static string firstError;

        static Shot()
        {
            if (!Application.isBatchMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SceneVar)))
                return;
            // Take() asked for play mode; this is the play mode's domain (its scene has not woken yet).
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            try
            {
                settings = Parse(Environment.GetEnvironmentVariable);
                string data = Application.persistentDataPath;
                string cache = Application.temporaryCachePath;
                if (!OwnFolder(data, settings.Product) || !OwnFolder(cache, settings.Product))
                    throw new InvalidOperationException("the game's files would go to " + data + " and " + cache
                        + ", not to folders of this shot's own (" + settings.Product + "): nothing was run");
                File.WriteAllText(settings.DataList, data + "\n" + cache + "\n");
                Debug.Log(Tag + "the game's files: " + data + " and " + cache + " (deleted after the run)");
            }
            catch (Exception e)
            {
                // Before the first scene wakes: the game never runs with its files in a shared folder.
                Debug.Log(Tag + "FAILED: " + e.Message);
                EditorApplication.Exit(1);
                return;
            }
            EditorSettings.asyncShaderCompilation = false;
            Bootstrap.HandOff = false;              // the shot loads the asked scene itself
            DebugOverlay.CheckServer = false;       // no live server call
            Application.logMessageReceived += CountErrors;
            prepared = true;
            phase = Phase.Starting;
            deadline = EditorApplication.timeSinceStartup + settings.WaitS + TimeLimitS;
            EditorApplication.update += Tick;
        }

        /// <summary>uwrun's entry point (-executeMethod): checks what was asked, then enters play mode.</summary>
        public static void Take()
        {
            try
            {
                if (!Application.isBatchMode)
                    throw new InvalidOperationException("Shot.Take runs only in batch mode, through uwrun shot");
                settings = Parse(Environment.GetEnvironmentVariable);
                if (!SceneInBuild(settings.Scene))
                    throw new InvalidOperationException("the scene " + settings.Scene + " is not in the build's scene list "
                        + "(ProjectSettings/EditorBuildSettings.asset; `uwrun setup` puts every scene of SceneNames.All there)");
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                    throw new InvalidOperationException("the Editor has no graphics device: a shot runs without -nographics, under xvfb-run");
                Debug.Log(Tag + "take: " + settings.Scene + ", " + settings.Width + "x" + settings.Height + ", after "
                    + settings.WaitS.ToString("0.###", CultureInfo.InvariantCulture) + " s; " + SystemInfo.graphicsDeviceType + " on "
                    + SystemInfo.graphicsDeviceName + "; display " + Environment.GetEnvironmentVariable("DISPLAY"));
                // The play mode screen's size (without one the screen capture gives nothing in batch mode). Unity
                // keeps it in a file of the user's own, which every Editor reads: uwrun keeps that file and puts it
                // back after the shot, so the shot goes on only when Unity's file is the one uwrun kept.
                string sizes = GameViewSizesFile();
                if (!string.Equals(sizes, settings.ViewSizes, StringComparison.Ordinal))
                    throw new InvalidOperationException("the Editor keeps the game view's sizes in " + sizes + ", not in "
                        + settings.ViewSizes + ", the file uwrun puts back after a shot: nothing was run");
                // Only in this Editor (the slot's settings are never saved and the next run's mirror replaces them):
                // shaders compile before they draw, the game's files go to the shot's own folders.
                EditorSettings.asyncShaderCompilation = false;
                PlayerSettings.productName = settings.Product;
                PlayModeWindow.SetCustomRenderingResolution((uint)settings.Width, (uint)settings.Height, "uwrun shot");
                EditorSceneManager.OpenScene(ProjectSetup.BootstrapScene, OpenSceneMode.Single);
                phase = Phase.Starting;
                deadline = EditorApplication.timeSinceStartup + TimeLimitS;   // (play mode never came: a failure)
                EditorApplication.update += Tick;
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        /// <summary>What uwrun asked for, from its environment; an ArgumentException says what is wrong.</summary>
        public static Settings Parse(Func<string, string> env)
        {
            string scene = env(SceneVar);
            if (!IsScene(scene))
                throw new ArgumentException("the scene must be one of SceneNames.All (" + string.Join(", ", SceneNames.All)
                    + "), not '" + scene + "'");
            string output = env(OutVar);
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) || !output.EndsWith(".png", StringComparison.Ordinal))
                throw new ArgumentException("the output must be an absolute path ending in .png, not '" + output + "'");
            int width = Side(env(WidthVar), "width");
            int height = Side(env(HeightVar), "height");
            if ((long)width * height > MaxPixels)
                throw new ArgumentException("at most " + MaxPixels + " pixels (1920 x 1080), not " + width + " x " + height);
            string waitText = env(WaitVar);
            if (!double.TryParse(waitText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double wait)
                || wait < 0 || wait > MaxWaitS)
                throw new ArgumentException("the wait is seconds from 0 to " + MaxWaitS.ToString(CultureInfo.InvariantCulture)
                    + " (UW_SHOT_WAIT_S), not '" + waitText + "'");
            string product = env(ProductVar);
            if (string.IsNullOrEmpty(product) || !product.StartsWith(ProductPrefix, StringComparison.Ordinal)
                || product.IndexOf('/') >= 0 || product.IndexOf('\\') >= 0)
                throw new ArgumentException("the product name must start with '" + ProductPrefix + "' and name no folder, not '" + product + "'");
            string dataList = env(DataListVar);
            if (string.IsNullOrEmpty(dataList) || !Path.IsPathRooted(dataList))
                throw new ArgumentException("the list of the game's folders must be an absolute path, not '" + dataList + "'");
            string viewSizes = env(ViewSizesVar);
            if (string.IsNullOrEmpty(viewSizes) || !Path.IsPathRooted(viewSizes)
                || !string.Equals(Path.GetFileName(viewSizes), ViewSizesFileName, StringComparison.Ordinal))
                throw new ArgumentException("the game view's sizes file uwrun puts back must be an absolute path to "
                    + ViewSizesFileName + ", not '" + viewSizes + "'");
            string testWorld = env(TestWorldVar) ?? "";
            if (testWorld.Length > 0 && !string.Equals(testWorld, "1", StringComparison.Ordinal))
                throw new ArgumentException("the test-world build's banner is asked with " + TestWorldVar + "=1, not '" + testWorld + "'");
            return new Settings
            {
                Scene = scene,
                Out = output,
                Width = width,
                Height = height,
                WaitS = wait,
                Product = product,
                DataList = dataList,
                ViewSizes = viewSizes,
                TestWorldBanner = testWorld.Length > 0,
            };
        }

        /// <summary>The file in which this Editor keeps the game view's sizes (in the user's Unity preferences).</summary>
        public static string GameViewSizesFile()
        {
            return Path.Combine(InternalEditorUtility.unityPreferencesFolder, ViewSizesFileName);
        }

        /// <summary>One of SceneNames.All (exactly).</summary>
        public static bool IsScene(string name)
        {
            foreach (string scene in SceneNames.All)
            {
                if (string.Equals(scene, name, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>Is folder one of this shot's own (its last part is the shot's product name)?</summary>
        public static bool OwnFolder(string folder, string product)
        {
            return !string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(product)
                && string.Equals(Path.GetFileName(folder.TrimEnd('/')), product, StringComparison.Ordinal);
        }

        /// <summary>
        /// Is it time for the shot: the asked scene is up, has run waitS seconds and MinFrames frames, and the last
        /// QuietFrames frames compiled no shader?
        /// </summary>
        public static bool Ready(bool sceneUp, double secondsUp, int framesUp, int quietFrames, double waitS)
        {
            return sceneUp && secondsUp >= waitS && framesUp >= MinFrames && quietFrames >= QuietFrames;
        }

        static int Side(string text, string what)
        {
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < MinSide || value > MaxSide)
                throw new ArgumentException("the " + what + " must be whole pixels from " + MinSide + " to " + MaxSide + ", not '" + text + "'");
            return value;
        }

        static bool SceneInBuild(string scene)
        {
            string path = ProjectSetup.ScenePath(scene);
            foreach (var built in EditorBuildSettings.scenes)
            {
                if (built.enabled && string.Equals(built.path, path, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Is a logged error the game's (not the Editor's own: one raised in UnityEditor code, as its search
        /// indexing's on a start in batch mode)?
        /// </summary>
        public static bool GameError(LogType type, string stackTrace)
        {
            return (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                && (stackTrace == null || stackTrace.IndexOf("UnityEditor.", StringComparison.Ordinal) < 0);
        }

        static void CountErrors(string message, string stackTrace, LogType type)
        {
            if (!GameError(type, stackTrace))
                return;
            if (errors++ == 0)
            {
                string line = (message ?? "").Split('\n')[0];
                firstError = line.Length > 160 ? line.Substring(0, 160) + "..." : line;
            }
        }

        static void Tick()
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        static void Step()
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("no shot within the time limit (" + phase + ")");
            if (!EditorApplication.isPlaying)
                return;   // (Take's domain: play mode is on its way; the play mode's domain goes on from here)
            var overlay = DebugOverlay.Instance;
            if (overlay != null && overlay.PlateShown)
                overlay.PlateShown = false;
            switch (phase)
            {
                case Phase.Starting:
                    if (!prepared)
                        throw new InvalidOperationException("play mode started without reloading the scripts, so the shot "
                            + "could not set itself up before the first scene woke (Enter Play Mode Options must reload the domain)");
                    startFrame = Time.frameCount;
                    phase = Phase.Bootstrap;
                    break;
                case Phase.Bootstrap:
                    // Bootstrap's own first frames, as the app has them, then the asked scene as it would load it.
                    if (Time.frameCount < startFrame + Bootstrap.HandOffFrames + 1)
                        return;
                    if (!string.Equals(settings.Scene, SceneNames.Bootstrap, StringComparison.Ordinal))
                        SceneManager.LoadScene(settings.Scene, LoadSceneMode.Single);
                    phase = Phase.Loading;
                    break;
                case Phase.Loading:
                    var active = SceneManager.GetActiveScene();
                    if (!active.isLoaded || !string.Equals(active.name, settings.Scene, StringComparison.Ordinal))
                        return;
                    if (settings.TestWorldBanner)
                        LiveTestBanner.ShowWords(BuildInfo.TestWorldBanner);
                    upAt = Time.realtimeSinceStartupAsDouble;
                    upFrame = Time.frameCount;
                    lastFrame = upFrame;
                    quiet = 0;
                    phase = Phase.Running;
                    break;
                case Phase.Running:
                    if (ShaderUtil.anythingCompiling)
                        quiet = 0;
                    else if (Time.frameCount != lastFrame)
                        quiet++;
                    lastFrame = Time.frameCount;
                    if (Ready(true, Time.realtimeSinceStartupAsDouble - upAt, Time.frameCount - upFrame, quiet, settings.WaitS))
                        Capture();
                    break;
            }
        }

        static void Capture()
        {
            // The screen holds the frame drawn last (the player loop runs between the Editor's updates).
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            if (screen == null)
                throw new InvalidOperationException("the screen capture gave nothing");
            byte[] png;
            try
            {
                if (screen.width != settings.Width || screen.height != settings.Height)
                    throw new InvalidOperationException("the play mode screen is " + screen.width + "x" + screen.height
                        + ", not the asked " + settings.Width + "x" + settings.Height);
                var rgb = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
                try
                {
                    rgb.SetPixels32(screen.GetPixels32());
                    rgb.Apply(false);
                    png = rgb.EncodeToPNG();
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(rgb);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(screen);
            }
            File.WriteAllBytes(settings.Out, png);
            Debug.Log(Tag + "ok: " + settings.Scene + " " + settings.Width + "x" + settings.Height + ", " + png.Length + " bytes, "
                + (Time.frameCount - upFrame) + " frames and "
                + (Time.realtimeSinceStartupAsDouble - upAt).ToString("0.0", CultureInfo.InvariantCulture) + " s after the scene was up; "
                + errors + " errors in the game's log" + (errors > 0 ? ", the first: " + firstError : ""));
            EditorApplication.update -= Tick;
            EditorApplication.Exit(0);
        }

        static void Fail(Exception e)
        {
            EditorApplication.update -= Tick;
            if (!(e is ArgumentException) && !(e is InvalidOperationException) && !(e is TimeoutException))
                Debug.LogException(e);
            Debug.Log(Tag + "FAILED: " + e.Message);
            EditorApplication.Exit(1);
        }
    }
}
