// Not in Godot (Tools/ported_from/unity_only.txt, the sp-secure lane): the phone's integrity signals, which a release
// build sends with its hello (the login) for the server to weigh. They never stop anything on the phone: offline play
// is never refused for them, and the server alone decides what an online signal means (needs_integrator: its rule).
//   - only a release build (the release package, or a test APK built with WA_HARDEN=1) probes and sends; the Editor,
//     the tests and every test build send nothing, so their hello is the Godot game's, byte for byte;
//   - the signals: the signing certificate (Guard's state: ok, mismatch, unknown), a Java debugger attached, a tracer
//     on the process (/proc/self/status TracerPid: a native debugger or a hook that attached), an su binary or
//     Magisk's files, a ROM signed with the public test keys (Build.TAGS), a hook framework's library in the process
//     (/proc/self/maps: Frida, Xposed, LSPosed, Substrate, Riru, Zygisk);
//   - each is 1 (seen), 0 (looked, not seen) or ? (the look failed): a failed look is never a 1;
//   - the report is fixed words and digits only: nothing of the player, the phone's ids or its files;
//   - the one signal the game may act on itself is the certificate (a release whose certificate is not the release's
//     is not the game: Guard's "signature" flag, ported from guard.gd); the rest are the server's to weigh, never to
//     block a phone on (cloud phones and custom ROMs are often rooted).
// The probe of a phone: App's AndroidIntegrityProbe (IntegrityStart). Tests: Tests/Server/IntegritySignalsTests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// <summary>What a phone answers for each signal (App's AndroidIntegrityProbe). Any call may throw: that signal is
    /// then unknown.</summary>
    public interface IIntegrityProbe
    {
        /// <summary>android.os.Debug.isDebuggerConnected().</summary>
        bool JavaDebuggerConnected();

        /// <summary>/proc/self/status; null when it cannot be read.</summary>
        string ProcStatus();

        /// <summary>/proc/self/maps (its first bytes at most); null when it cannot be read.</summary>
        string ProcMaps();

        /// <summary>Whether any of these files exists.</summary>
        bool AnyExists(IReadOnlyList<string> paths);

        /// <summary>android.os.Build.TAGS; null when it cannot be read.</summary>
        string BuildTags();
    }

    /// <summary>The integrity signals and their report: see the file's head.</summary>
    public static class IntegritySignals
    {
        /// <summary>The report's version: its first word.</summary>
        public const string VERSION = "v1";

        /// <summary>Where an su binary or Magisk keeps its files.</summary>
        public static readonly string[] RootPaths =
        {
            "/system/bin/su", "/system/xbin/su", "/sbin/su", "/su/bin/su", "/system/sbin/su", "/vendor/bin/su",
            "/data/local/su", "/data/local/bin/su", "/data/local/xbin/su", "/system/app/Superuser.apk",
            "/data/adb/magisk", "/data/adb/modules", "/sbin/.magisk", "/cache/.disable_magisk",
        };

        /// <summary>A hook framework's mark in a mapped file's name (lower case).</summary>
        public static readonly string[] HookMarks =
        {
            "frida", "gum-js-loop", "gadget.so", "xposed", "lsposed", "edxp", "substrate", "libriru", "zygisk",
        };

        /// <summary>At most this much of /proc/self/maps is read (AndroidIntegrityProbe).</summary>
        public const int MAPS_MAX = 4 * 1024 * 1024;

        /// <summary>The signals this phone shows now ("dbg=0 trace=0 su=0 tk=0 hook=0"), or "" when this run does not
        /// probe (`applies` false: not a release build). The certificate's word is added when the report is sent
        /// (IntegrityReport.Text), as Guard knows it then.</summary>
        public static string Probe(IIntegrityProbe probe, bool applies)
        {
            if (!applies || probe == null)
                return "";
            var report = new StringBuilder();
            Add(report, "dbg", Look(() => probe.JavaDebuggerConnected()));
            Add(report, "trace", Look(() => Traced(probe.ProcStatus())));
            Add(report, "su", Look(() => probe.AnyExists(RootPaths)));
            Add(report, "tk", Look(() => TestKeys(probe.BuildTags())));
            Add(report, "hook", Look(() => Hooked(probe.ProcMaps())));
            return report.ToString();
        }

        /// <summary>Guard's signing state (Guard.SignatureStateNow) as the report's word: "ok", "mismatch" (also without a
        /// signer list in a release) or "unknown" (anything else: not checked, not Android, the system did not say).</summary>
        public static string SignatureWord(string state)
        {
            if (state == "ok")
                return "ok";
            if (state != null && state.StartsWith("mismatch", StringComparison.Ordinal))
                return "mismatch";
            return "unknown";
        }

        /// <summary>/proc/self/status's TracerPid: whether a process traces this one (true), not (false); null when the
        /// line is missing or not a number.</summary>
        public static bool? Traced(string status)
        {
            if (status == null)
                return null;
            foreach (string line in status.Split('\n'))
            {
                if (!line.StartsWith("TracerPid:", StringComparison.Ordinal))
                    continue;
                string value = line.Substring("TracerPid:".Length).Trim();
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
                    return null;
                return pid != 0;
            }
            return null;
        }

        /// <summary>Whether a mapped file's name carries a hook framework's mark (HookMarks); null when unread.</summary>
        public static bool? Hooked(string maps)
        {
            if (maps == null)
                return null;
            foreach (string line in maps.Split('\n'))
            {
                int slash = line.IndexOf('/');
                if (slash < 0)
                    continue;
                string file = GStr.ToLower(line.Substring(slash));
                foreach (string mark in HookMarks)
                {
                    if (file.IndexOf(mark, StringComparison.Ordinal) >= 0)
                        return true;
                }
            }
            return false;
        }

        /// <summary>Whether Build.TAGS names the public test keys; null when unread.</summary>
        public static bool? TestKeys(string tags) => tags == null ? (bool?)null : tags.IndexOf("test-keys", StringComparison.Ordinal) >= 0;

        static bool? Look(Func<bool?> look)
        {
            try
            {
                return look();
            }
            catch (Exception)
            {
                return null;
            }
        }

        static void Add(StringBuilder report, string name, bool? seen)
        {
            if (report.Length > 0)
                report.Append(' ');
            report.Append(name).Append('=').Append(seen == null ? "?" : seen.Value ? "1" : "0");
        }
    }

    /// <summary>The report this run sends with its hello (ServerApi.HelloBodyFor's "integrity").</summary>
    public static class IntegrityReport
    {
        static volatile string probed = "";

        /// <summary>The phone's signals (App's IntegrityStart, once at start): IntegritySignals.Probe's report; "" for none.</summary>
        public static void SetProbed(string signals) => probed = signals ?? "";

        /// <summary>hello's "integrity": "" when this run probed nothing (then the hello carries none), else the version,
        /// the certificate's word as Guard knows it now, and the signals ("v1 sig=ok dbg=0 trace=0 su=0 tk=0 hook=0").</summary>
        public static string Text()
        {
            string signals = probed;
            if (signals == "")
                return "";
            string state = Services.TryGet(out Guard guard) ? guard.SignatureState : null;
            return IntegritySignals.VERSION + " sig=" + IntegritySignals.SignatureWord(state) + " " + signals;
        }
    }
}
