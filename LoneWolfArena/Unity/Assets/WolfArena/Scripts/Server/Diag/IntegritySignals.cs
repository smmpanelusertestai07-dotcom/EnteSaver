// Not in Godot (Tools/ported_from/unity_only.txt, the sp-secure lane): the phone's integrity signals, which a release
// build sends with each match ticket ask (MatchSearch) and with the call that makes or joins a paid room (ServerApi.Paid.cs)
// for the server to weigh for that match. They never stop anything on the phone: offline play is never refused for them, and
// the server alone decides what an online signal means (needs_integrator: its rule; it keeps none of them).
//   - THE SWITCH (IntegrityReport.SEND_SIGNALS, off until the owner approves the Privacy Notice's words for the report,
//     IntegrityReport.NOTICE): while it is off no build probes the phone or sends anything, and the notice says nothing
//     of it; once it is on, Login.PrivacySections' match server section carries NOTICE, so the notice says what these
//     calls carry exactly while they carry it;
//   - only a release build (the release package, or a test APK built with WA_HARDEN=1) probes and sends; the Editor,
//     the tests and every test build send nothing. The hello (the login) never carries the report: what it is for is
//     a match, so only the calls for one do;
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

    /// <summary>The report this run sends with the calls for a match (AddTo: "integrity"), its switch and the Privacy Notice's
    /// words for it: see the file's head.</summary>
    public static class IntegrityReport
    {
        /// <summary>THE SWITCH: a release build probes its phone and sends the report with each match ticket ask and each paid
        /// room it makes or joins. Off in every build until the owner approves the Privacy Notice's words for it (NOTICE, which
        /// the notice shows exactly while this is on): the release that turns it on changes this line, nothing else does.</summary>
        public const bool SEND_SIGNALS = false;

        /// <summary>The switch for this run only (tests).</summary>
        public static bool SendAsked;

        /// <summary>
        /// The Privacy Notice's words for the report, in the match server's section after what a ticket ask sends
        /// (Login.PrivacySections, through NoticeWords): one phrase for each signal the report carries
        /// (IntegritySignalsTests holds them together), and what the server does with them (needs_integrator: it keeps
        /// none). A DRAFT FOR OWNER APPROVAL with the rest of the notice.
        /// </summary>
        public const string NOTICE = "A release build of the game also adds a few checks of the phone and the app to "
            + "each of these asks, and when you create or join a paid room: whether the app is signed with the game's own "
            + "certificate, whether a debugger or another program is attached to the game, whether the phone is rooted or runs "
            + "a test build of Android, and whether a known cheating tool is loaded into the game. They say nothing about you "
            + "or your files, and the server uses them only for that match: it does not keep them.";

        static volatile string probed = "";

        /// <summary>Whether this run sends the report (the switch, or SendAsked).</summary>
        public static bool SendingOn()
        {
            bool on = SEND_SIGNALS;   // (a local: the const alone would make the rest unreachable code)
            return on || SendAsked;
        }

        /// <summary>The notice's words for the report while this run would send it (a space, then NOTICE), else "".</summary>
        public static string NoticeWords() => SendingOn() ? " " + NOTICE : "";

        /// <summary>
        /// The start's probe (App's IntegrityStart, once): the phone's signals for the report, only in a release build
        /// (`releaseBuild`) while sending is on (SendingOn); else the phone is not even asked. Never throws.
        /// </summary>
        public static void ProbeAtStart(IIntegrityProbe probe, bool releaseBuild)
        {
            if (!releaseBuild || !SendingOn())
                return;
            SetProbed(IntegritySignals.Probe(probe, true));
        }

        /// <summary>The phone's signals (ProbeAtStart): IntegritySignals.Probe's report; "" for none.</summary>
        public static void SetProbed(string signals) => probed = signals ?? "";

        /// <summary>A call for a match with the report in it: `body` with "integrity" (Text), or as it is while this run sends
        /// none. The one place that puts it into a body: a match ticket's ask (MatchSearch), a paid room's create and join
        /// (ServerApi.CreateChallenge, JoinChallenge).</summary>
        public static GDict AddTo(GDict body)
        {
            string report = Text();
            if (report != "")
                body["integrity"] = report;
            return body;
        }

        /// <summary>The report as a call carries it (AddTo): "" when this run sends none (sending off, or nothing probed: then the
        /// call carries none), else the version, the certificate's word as Guard knows it now, and the signals
        /// ("v1 sig=ok dbg=0 trace=0 su=0 tk=0 hook=0").</summary>
        public static string Text()
        {
            string signals = probed;
            if (signals == "" || !SendingOn())
                return "";
            string state = Services.TryGet(out Guard guard) ? guard.SignatureState : null;
            return IntegritySignals.VERSION + " sig=" + IntegritySignals.SignatureWord(state) + " " + signals;
        }
    }
}
