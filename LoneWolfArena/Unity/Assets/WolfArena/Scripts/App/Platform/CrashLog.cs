// Not in Godot (Tools/ported_from/unity_only.txt): the Unity game's crash reports, their engine half. DiagLog
// (Server/Diag/DiagLog.cs) is the engine-free half: the ring, the reports, the running marker, the previous run's check
// and the flushes. Here Unity's log (Application.logMessageReceivedThreaded, any thread) feeds DiagLog.Add, App's frame
// loop runs DiagLog.Process, CrashLogEvents (a DontDestroyOnLoad object) gives it the app's pause, resume and quit, and
// SceneManager the scene on screen. A report says the installed app's version (its name and code as the phone has them, not
// the 1.14.1 / 32 the game tells its servers) and what SystemInfo says of the phone; how the previous run ended comes from
// its marker and Android's exit reasons (ExitReasons). Reports go to the registered
// ServerApi (IDiagSender: nothing reaches the live wa-diag while ServerConfig.LiveWrites is off); the settings screens
// reach the crash log as ICrashReports. No SDK, no Unity cloud service: our own server only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.App
{
    public static class CrashLog
    {
        /// The DontDestroyOnLoad object with CrashLogEvents.
        public const string HostName = "WolfArena.CrashLog";

        static DiagLog current;
        static IFileStore currentFiles;
        static GameObject host;

        // (the delegates DiagLog keeps, made once)
        static readonly Func<IReadOnlyList<string>> NamesFn = NamesNow;
        static readonly Func<IDiagSender> SenderFn = SenderNow;

        /// This run's crash log (null before Start, and in a run without a files folder: then no file is written).
        public static DiagLog Current => current;

        /// Tests: the object with CrashLogEvents (null before Start and after Stop).
        public static GameObject HostForTests => host;

        /// AppRoot's RegisterPlatform, after PlatformServices.Register (the files folder open, its snapshot made): the
        /// crash log of this run over the registered IFileStore and IClock (none registered: none in this run), with
        /// Android's exit reasons for the previous run's check. Once a run (again over another IFileStore: tests).
        public static void Start()
        {
            if (!Services.TryGet(out IFileStore files) || !Services.TryGet(out IClock clock))
                return;
            if (current != null && ReferenceEquals(files, currentFiles))
                return;
            Services.TryGet(out ILog log);
            Start(files, clock, ExitReasons.Read(log));
        }

        /// The crash log over `files` and `clock`, `exits` as Android's exit reasons (null: Android cannot say), in place
        /// of a running one: the previous run's check and this run's marker (DiagLog.Start), then Unity's log, the scene
        /// changes, App's frame loop and the app's pause and quit hooked, and ICrashReports registered. Returns it.
        public static DiagLog Start(IFileStore files, IClock clock, IList<DiagExit> exits)
        {
            Stop();
            Stopwatch watch = Stopwatch.StartNew();
            var diag = new DiagLog(files, () => clock.UnixMs, () => watch.ElapsedMilliseconds, () => clock.UnixMs + ServerOffset())
            {
                Device = DeviceNow(), Names = NamesFn, Sender = SenderFn,
            };
            diag.Start(exits);
            current = diag;
            currentFiles = files;
            Application.logMessageReceivedThreaded += OnLog;
            SceneManager.activeSceneChanged += OnSceneChanged;
            Pump.Add(diag.Process);
            Services.Register<ICrashReports>(diag);
            host = new GameObject(HostName);
            if (Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<CrashLogEvents>();
            return diag;
        }

        /// Unhooks this run's crash log (a new Start; tests). Its files stay.
        public static void Stop()
        {
            if (current == null)
                return;
            Application.logMessageReceivedThreaded -= OnLog;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Pump.Remove(current.Process);
            if (host != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(host);
                else
                    UnityEngine.Object.DestroyImmediate(host);
            }
            host = null;
            current = null;
            currentFiles = null;
        }

        /// Application.logMessageReceivedThreaded, on any thread: the line into the ring, an exception noted.
        static void OnLog(string condition, string stackTrace, LogType type)
        {
            DiagLog diag = current;
            if (diag != null)
                diag.Add(Letter(type), condition, stackTrace, type == LogType.Exception);
        }

        /// The ring's letter of a log line's type: I, W, E, A (an assert), X (an exception).
        public static char Letter(LogType type)
        {
            switch (type)
            {
                case LogType.Warning: return 'W';
                case LogType.Error: return 'E';
                case LogType.Assert: return 'A';
                case LogType.Exception: return 'X';
                default: return 'I';
            }
        }

        static void OnSceneChanged(Scene from, Scene to) => current?.SceneChanged(to.name);

        /// What a report says of the game and the phone now: the installed app's version name and code (wa-diag opens a
        /// crash marked FIXED again when a version from its fixed_in on reports it: the code must be the release's own), the
        /// OS ("Android 13") and API level (OsOf), SystemInfo's model, graphics API and memory (MB), the scene on screen.
        public static DiagDevice DeviceNow()
        {
            OsOf(SystemInfo.operatingSystem, Application.platform == RuntimePlatform.Android,
                SystemInfo.operatingSystemFamily.ToString(), out string os, out long api);
            return new DiagDevice
            {
                Ver = Application.version, Code = FileStore.InstalledVersionCode(), Os = os, Api = api,
                Model = SystemInfo.deviceModel ?? "",
                Gfx = SystemInfo.graphicsDeviceType.ToString(), Mem = Math.Max(0, SystemInfo.systemMemorySize),
                Scene = SceneManager.GetActiveScene().name ?? "",
            };
        }

        /// The OS and API level of SystemInfo.operatingSystem: on Android "Android OS 13 / API-33 (TP1A...)" gives
        /// "Android 13" and 33 (only "Android" and 0 when it reads otherwise); anywhere else the OS family
        /// (SystemInfo.operatingSystemFamily: "Windows", "MacOSX", "Linux") and 0.
        public static void OsOf(string operatingSystem, bool android, string family, out string os, out long api)
        {
            api = 0;
            if (!android)
            {
                os = family ?? "";
                return;
            }
            os = "Android";
            const string Head = "Android OS ", ApiMark = " / API-";
            string s = operatingSystem ?? "";
            int at = s.IndexOf(ApiMark, StringComparison.Ordinal);
            if (!s.StartsWith(Head, StringComparison.Ordinal) || at < Head.Length)
                return;
            string release = s.Substring(Head.Length, at - Head.Length).Trim();
            if (release.Length > 0)
                os = "Android " + release;
            for (int i = at + ApiMark.Length, digits = 0; i < s.Length && digits < 3 && s[i] >= '0' && s[i] <= '9'; i++, digits++)
                api = api * 10 + (s[i] - '0');
        }

        /// The names reports and the marker's tail must not carry: the player's, friends' and recent opponents'
        /// (DiagReport.NamesOf the registered GameState); null before GameState is registered.
        static IReadOnlyList<string> NamesNow() => Services.TryGet(out GameState game) ? DiagReport.NamesOf(game) : null;

        /// The registered ServerApi (null before RegisterServer).
        static IDiagSender SenderNow() => Services.TryGet(out ServerApi api) ? api : null;

        /// The server's clock less the phone's (ServerApi.ServerOffset; 0 before the server answered): the IST day is
        /// the server's.
        static long ServerOffset() => Services.TryGet(out ServerApi api) ? api.ServerOffset : 0;
    }

    /// The app's pause, resume and quit for the crash log (on CrashLog's DontDestroyOnLoad object).
    public sealed class CrashLogEvents : MonoBehaviour
    {
        public void OnApplicationPause(bool paused) => CrashLog.Current?.Pause(paused);

        public void OnApplicationQuit() => CrashLog.Current?.Quit();
    }
}
