// Not in Godot (Tools/ported_from/unity_only.txt, the sp-secure lane): a release build on an Android phone probes the
// phone's integrity signals once at start (Server/Diag/IntegritySignals.cs) for its match ticket asks to carry, while
// the report's switch is on (IntegrityReport.SEND_SIGNALS: off until the owner approves the Privacy Policy's words for
// it); nothing on the phone acts on them. The Editor, the tests and test builds (not WA_HARDENED, not the release
// package) never probe, nor does any build while the switch is off. The probe reads the process's own files
// (/proc/self/status and maps, the su and Magisk paths) and asks Java two things (Debug.isDebuggerConnected,
// Build.TAGS), on the main thread, once: a few milliseconds after the first scene has loaded.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using WolfArena.Server;

namespace WolfArena.App
{
    /// <summary>The start step that probes the phone once (a release build on Android only).</summary>
    public static class IntegrityStart
    {
#if WA_HARDENED
        const bool Hardened = true;
#else
        const bool Hardened = false;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ProbeAtStart()
        {
            if (Application.platform != RuntimePlatform.Android || !IntegrityReport.SendingOn())
                return;
            IntegrityReport.ProbeAtStart(new AndroidIntegrityProbe(), LogScrub.AppliesTo(Application.identifier, Hardened, Application.isEditor));
        }
    }

    /// <summary>An Android phone's answers to the integrity signals (IIntegrityProbe): Java's on the calling (main)
    /// thread, the process's own files read here. Every call may throw: IntegritySignals counts that signal unknown.</summary>
    public sealed class AndroidIntegrityProbe : IIntegrityProbe
    {
        public bool JavaDebuggerConnected()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var debug = new AndroidJavaClass("android.os.Debug"))
                return debug.CallStatic<bool>("isDebuggerConnected");
#else
            return System.Diagnostics.Debugger.IsAttached;
#endif
        }

        public string ProcStatus() => File.ReadAllText("/proc/self/status");

        public string ProcMaps()
        {
            using (var reader = new StreamReader("/proc/self/maps", Encoding.UTF8))
            {
                var buffer = new char[64 * 1024];
                var text = new StringBuilder();
                int read;
                while (text.Length < IntegritySignals.MAPS_MAX && (read = reader.Read(buffer, 0, buffer.Length)) > 0)
                    text.Append(buffer, 0, read);
                return text.ToString();
            }
        }

        public bool AnyExists(IReadOnlyList<string> paths)
        {
            foreach (string path in paths)
            {
                try
                {
                    if (File.Exists(path) || Directory.Exists(path))
                        return true;
                }
                catch (IOException)
                {
                    // (a path the system will not let this app look at: not seen)
                }
                catch (System.UnauthorizedAccessException)
                {
                }
            }
            return false;
        }

        public string BuildTags()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var build = new AndroidJavaClass("android.os.Build"))
                return build.GetStatic<string>("TAGS");
#else
            return null;
#endif
        }
    }
}
