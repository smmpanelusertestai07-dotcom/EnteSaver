// The goldens APK's runner (PLAN 3.6; core): the one object of the APK's one scene (Editor/GoldenBuild.cs makes
// both, in the build slot only). As the app starts it makes German (de-DE) the app's culture before anything else
// of ours runs (the app's own threads only: the phone's language settings are never touched), so a number or text
// that follows the phone's language breaks as it would on a phone set to German. Then it unpacks the golden files
// the build packed into StreamingAssets/GoldenRunner into its cache folder, makes that folder the current directory
// (the suites find Goldens/ by walking up from it, as in the Editor and under dotnet), and runs the golden suites of
// every test assembly the build put in (run.txt names them; its own RunnerChecks first), on a thread of their own.
// Each suite is one logcat line (tag Unity):
//     [LoneWolf] golden <suite> PASS n / FAIL n <first failure>
// and the last line all of them together:
//     [LoneWolf] golden ALL PASS n / FAIL n (k suites, m test assemblies, de-DE, IL2CPP, t s)
// The lines also stay on the screen, under ALL PASS (green) or FAILED (red). The app never quits by itself.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace WolfArena.Goldens
{
    /// <summary>Runs the golden suites in the goldens APK and shows how they did (see the file's head).</summary>
    public sealed class GoldenRunner : MonoBehaviour
    {
        /// <summary>The folder of StreamingAssets the build packs into, and of the app's cache the runner unpacks into.</summary>
        public const string Folder = "GoldenRunner";

        /// <summary>The name a failure of the runner itself goes under (it could not read or unpack what was packed).</summary>
        public const string Self = "WolfArena.GoldenRunner";

        /// <summary>The suites' temporary folder (TMPDIR, so Path.GetTempPath()), in the runner's work folder.</summary>
        public const string TemporaryFolder = "tmp";

        /// <summary>True while the runner runs the suites: RunnerChecks runs only then.</summary>
        public static volatile bool Running;

        /// <summary>The golden files the runner unpacked into the current directory (RunnerChecks finds each one).</summary>
        public static IReadOnlyList<GoldenFile> Unpacked => unpacked;

        static readonly List<GoldenFile> unpacked = new List<GoldenFile>();

        readonly List<SuiteResult> results = new List<SuiteResult>();
        readonly List<string> lines = new List<string>();
        volatile int version;
        volatile bool suitesDone;
        int shownVersion = -1;
        string shownText = "";
        string status = "RUNNING";
        Color statusColor = Color.yellow;
        Vector2 scroll;
        GUIStyle textStyle;
        GUIStyle statusStyle;
        CultureInfo culture;
        string cultureError;
        float started;

        void Awake()
        {
            if (Application.isEditor)
                return;   // (Start says why: the runner runs only in its APK)
            // First of all, the culture (PLAN 3.6): every line of ours after this one runs in German.
            try
            {
                culture = GoldenRun.UseCulture(GoldenRun.Culture);
            }
            catch (Exception e)
            {
                cultureError = e.Message;
            }
            // One logcat line per log line (a player adds the stack trace of each Debug.Log otherwise).
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        IEnumerator Start()
        {
            started = Time.realtimeSinceStartup;
            Say(GoldenRun.Prefix + "runner: " + Application.identifier + " " + Application.version + ", " + GoldenRun.Runtime
                + ", " + SystemInfo.deviceModel + ", " + SystemInfo.operatingSystem);
            if (Application.isEditor)
            {
                Fail("the runner runs only in the goldens APK: it changes the culture and the current directory, which the Editor needs", 0);
                yield break;
            }
            if (culture == null)
            {
                Fail("the culture " + GoldenRun.Culture + " is missing: " + cultureError, 0);
                yield break;
            }
            Say(GoldenRun.Prefix + "runner: culture " + CultureInfo.CurrentCulture.Name + " (1.5 is written "
                + 1.5.ToString(CultureInfo.CurrentCulture) + ")");

            // 1. What the build packed (run.txt).
            string source = Application.streamingAssetsPath + "/" + Folder;
            string work = Path.Combine(Application.temporaryCachePath, Folder);
            byte[] bytes = null;
            string error = null;
            yield return Read(Url(source, GoldenRunFile.Name), b => bytes = b, e => error = e);
            GoldenRunFile run = null;
            if (bytes != null)
            {
                try
                {
                    run = GoldenRunFile.Parse(Encoding.UTF8.GetString(bytes));
                }
                catch (FormatException e)
                {
                    error = e.Message;
                }
            }
            if (run == null)
            {
                Fail("cannot read StreamingAssets/" + Folder + "/" + GoldenRunFile.Name + ": " + error, 0);
                yield break;
            }

            // 2. The golden files, unpacked afresh into the work folder, which becomes the current directory (its
            // Goldens/ is there even when the build packed no file). A suite may write in a temporary folder
            // (Path.GetTempPath(): Tools/AGENTS.txt, GOLDEN SUITES), which follows TMPDIR; an Android app may have
            // none, and then it answers a folder the app cannot write in: the suites get the work folder's own.
            unpacked.Clear();
            string temporary = Path.Combine(work, TemporaryFolder);
            try
            {
                if (Directory.Exists(work))
                    Directory.Delete(work, true);
                Directory.CreateDirectory(Path.Combine(work, GoldenRunFile.GoldensFolder));
                Directory.CreateDirectory(temporary);
                Environment.SetEnvironmentVariable("TMPDIR", temporary);
            }
            catch (Exception e)
            {
                Fail("cannot make the folder " + work + ": " + e.Message, run.Assemblies.Count);
                yield break;
            }
            string unpackError = null;
            yield return UnpackAll(source, work, run.Files, Read, unpacked, e => unpackError = e);
            if (unpackError != null)
            {
                Fail(unpackError, run.Assemblies.Count);
                yield break;
            }
            string onDisk;
            try
            {
                onDisk = GoldenRunFile.OnDisk(work);
                Directory.SetCurrentDirectory(work);
            }
            catch (Exception e)
            {
                Fail("cannot make " + work + " the current directory: " + e.Message, run.Assemblies.Count);
                yield break;
            }
            Say(GoldenRun.Prefix + "runner: " + onDisk + " unpacked into the current directory " + Directory.GetCurrentDirectory()
                + "; the temporary folder " + Path.GetTempPath());

            // 3. The suites, on a thread of their own (the screen keeps drawing): the runner's own checks first. In
            // German still: nothing of the app should have changed the culture since Awake (this APK has no scene of
            // the game, so no AppRoot.Start); if something did, a line says so and the suites run in German anyway.
            if (CultureInfo.CurrentCulture.Name != GoldenRun.Culture || CultureInfo.DefaultThreadCurrentCulture == null
                || CultureInfo.DefaultThreadCurrentCulture.Name != GoldenRun.Culture)
            {
                Say(GoldenRun.Prefix + "runner: the culture became \"" + CultureInfo.CurrentCulture.Name + "\" after the runner set "
                    + GoldenRun.Culture + ": " + GoldenRun.Culture + " again for the suites");
                GoldenRun.UseCulture(GoldenRun.Culture);
            }
            var assemblies = new List<Assembly> { typeof(GoldenRunner).Assembly };
            foreach (string name in run.Assemblies)
            {
                Assembly assembly = GoldenRun.Load(name, out SuiteResult missing);
                if (assembly != null)
                    assemblies.Add(assembly);
                else
                    Add(missing);
            }
            Running = true;
            var thread = new Thread(() => RunSuites(assemblies)) { IsBackground = true, Name = "golden suites" };
            thread.Start();
            while (!suitesDone)
                yield return null;
            Running = false;
            Done(run.Assemblies.Count);
        }

        void RunSuites(List<Assembly> assemblies)
        {
            try
            {
                foreach (Assembly assembly in assemblies)
                {
                    List<SuiteResult> ran = GoldenRun.Run(assembly, GoldenRun.Category, Add);
                    if (ran.Count == 0 && assembly != typeof(GoldenRunner).Assembly)
                        Say(GoldenRun.Prefix + "runner: " + assembly.GetName().Name + " has no golden suite");
                }
            }
            catch (Exception e)
            {
                Add(new SuiteResult(Self, 0, 1, 0, GoldenRun.OneLine("the run broke: " + e)));
            }
            finally
            {
                suitesDone = true;
            }
        }

        void Fail(string why, int assemblies)
        {
            Add(new SuiteResult(Self, 0, 1, 0, GoldenRun.OneLine(why)));
            Done(assemblies);
        }

        void Done(int assemblies)
        {
            List<SuiteResult> all;
            lock (results)
                all = new List<SuiteResult>(results);
            float seconds = Time.realtimeSinceStartup - started;
            string how = Number(assemblies) + (assemblies == 1 ? " test assembly, " : " test assemblies, ")
                + CultureInfo.CurrentCulture.Name + ", " + GoldenRun.Runtime + ", " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";
            int fails = 0;
            foreach (SuiteResult r in all)
                fails += r.Fail;
            bool green = all.Count > 0 && fails == 0;
            status = green ? "ALL PASS" : "FAILED";
            statusColor = green ? Color.green : Color.red;
            Say(GoldenRun.AllLine(all, how));
        }

        void Add(SuiteResult result)
        {
            lock (results)
                results.Add(result);
            Say(result.Line);
        }

        void Say(string line)
        {
            Debug.Log(line);
            lock (lines)
            {
                lines.Add(line);
                version++;
            }
        }

        static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>A file of the packed folder as a path or URL, each part of a relative path escaped.</summary>
        static string Url(string source, string relative)
        {
            if (source.IndexOf("://", StringComparison.Ordinal) < 0)
                return source + "/" + relative;
            var url = new StringBuilder(source);
            foreach (string part in relative.Split('/'))
                url.Append('/').Append(Uri.EscapeDataString(part));
            return url.ToString();
        }

        /// <summary>Reads one packed file, a path or a URL: <paramref name="got"/> hears its bytes, or
        /// <paramref name="failed"/> why there are none.</summary>
        public delegate IEnumerator Reader(string path, Action<byte[]> got, Action<string> failed);

        /// <summary>
        /// Unpacks the packed golden files, one after the other: reads each from <paramref name="source"/>/Goldens/ with
        /// <paramref name="read"/>, writes it into <paramref name="work"/>/Goldens/ and adds it to <paramref name="done"/>.
        /// The first one that could not be read or written ends it: <paramref name="failed"/> hears its name and why.
        /// </summary>
        public static IEnumerator UnpackAll(string source, string work, IEnumerable<GoldenFile> files, Reader read,
            ICollection<GoldenFile> done, Action<string> failed)
        {
            foreach (GoldenFile file in files)
            {
                byte[] bytes = null;
                string error = null;
                yield return read(Url(source, GoldenRunFile.GoldensFolder + "/" + file.Path), b => bytes = b, e => error = e);
                string unpackError = null;
                try
                {
                    GoldenRunFile.Unpack(work, file, bytes);
                }
                catch (Exception e)
                {
                    // (a read that failed says why; one that says nothing is told by what is missing)
                    unpackError = string.IsNullOrEmpty(error) ? e.Message : error;
                }
                if (unpackError != null)
                {
                    failed("cannot unpack Goldens/" + file.Path + ": " + unpackError);
                    yield break;
                }
                done.Add(file);
            }
        }

        /// <summary>Reads a file of StreamingAssets: inside the APK on Android (a jar: URL, through UnityWebRequest),
        /// a plain file elsewhere.</summary>
        public static IEnumerator Read(string path, Action<byte[]> got, Action<string> failed)
        {
            if (path.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                byte[] data = null;
                string error = null;
                try
                {
                    data = File.ReadAllBytes(path);
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                if (data != null)
                    got(data);
                else
                    failed(error);
                yield break;
            }
            using (UnityWebRequest request = UnityWebRequest.Get(path))
            {
                yield return request.SendWebRequest();
                // (UnityWebRequest answers null for a file of 0 bytes: an empty file is a file. Unpack knows each file's
                // size, so one that came back empty and should not have still fails)
                if (request.result == UnityWebRequest.Result.Success)
                    got(request.downloadHandler.data ?? Array.Empty<byte>());
                else
                    failed(request.error + " (" + path + ")");
            }
        }

        void OnGUI()
        {
            if (textStyle == null)
            {
                int size = Mathf.Max(12, Screen.height / 48);
                textStyle = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true, richText = false };
                textStyle.normal.textColor = Color.white;
                statusStyle = new GUIStyle(textStyle) { fontSize = size * 2, fontStyle = FontStyle.Bold };
            }
            if (shownVersion != version)
            {
                lock (lines)
                {
                    shownText = string.Join("\n", lines);
                    shownVersion = version;
                }
            }
            statusStyle.normal.textColor = statusColor;
            Rect safe = Screen.safeArea;
            GUILayout.BeginArea(new Rect(safe.x + 8, Screen.height - safe.yMax + 8, safe.width - 16, safe.height - 16));
            GUILayout.Label(status, statusStyle);
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.Label(shownText, textStyle);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
