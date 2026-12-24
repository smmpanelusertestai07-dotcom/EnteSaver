// The crash reporter's report (NEW IN UNITY, no Godot source: the owner's change of 15 Dec; Tools/ported_from/
// unity_only.txt): one crash report as the game's own crash server, wa-diag, takes it at POST /v1/diag
// (LoneWolfArena/server/diag/src/diag.js, reportOf: the same fields and limits), what makes one and what it may never
// carry. No SDK: our own server only. Engine-free: CrashLog (WolfArena.App) fills it from Unity's log, SystemInfo and
// Android's exit reasons, DiagQueue keeps it on the phone until ServerApi.SendDiag sends it.
//   THE REPORT: {"v": 1, "app": "unity", "ver", "code", "os", "api", "model", "gfx", "mem", "scene", "kind", "hash",
//   "type", "frames" (<= 5), "log" (<= 50), "at", "count", "reason"}, at most MAX_BYTES of JSON (the oldest log lines
//   go first). No player id, account id, name, chat, IP address, location, device id or advertising id.
//   THE SCRUB: Scrub is wa-diag's scrub.js (scrub) rule for rule and in its order (its tests run scrub.test.mjs's
//   table), plus the names of the player, friends and recent opponents as <name> (NamesOf) right after the
//   characters that do not print; ScrubCode is its scrubCode (exception types, frames, models, scenes: only the path
//   and hex rules); Cut is its cut. wa-diag scrubs every report again before it stores anything. JavaScript's \b, \d
//   and \s are spelled out here (.NET's are wider: Unicode letters and digits), and no rule ignores case (.NET folds
//   more letters than JavaScript does): the codes' rule lists both cases.
//   THE HASH (the group a report joins on the server): SHA-256 of type + "\n" + the top frames, normalised
//   (NormaliseFrame) and one a line, its first 16 hex digits; a kind without frames: SHA-256 of
//   kind|reason code|scene|ver.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// What a report says of the game and the phone: the installed app's version and SystemInfo now (CrashLog), or the
    /// running marker's for a run that ended before this one (its version, its scene).
    public sealed class DiagDevice
    {
        public string Ver = BuildInfo.Version;      // the installed app's version name: "1.15.0", "1.15.0-unity.3"
        public long Code = BuildInfo.VersionCode;   // the installed app's Android versionCode
        public string Os = "";                      // "Android 13"
        public long Api;                            // Build.VERSION.SDK_INT (0 off Android)
        public string Model = "";                   // SystemInfo.deviceModel
        public string Gfx = "";                     // SystemInfo.graphicsDeviceType: "Vulkan", "OpenGLES3"
        public long Mem;                            // SystemInfo.systemMemorySize (MB)
        public string Scene = "";                   // the scene on screen
    }

    /// One crash report (the JSON POST /v1/diag takes), made by ForException or ForExit: every text scrubbed and cut,
    /// every number in its range, the hash set.
    public sealed class DiagReport
    {
        public const long V = 1;
        public const string APP = "unity";
        /// wa-diag's DIAG_BODY: a report's JSON at most (bytes).
        public const int MAX_BYTES = 8192;
        /// The texts' limits (code points) and the lists' (reportOf's).
        public const int OS_MAX = 24, MODEL_MAX = 40, GFX_MAX = 24, SCENE_MAX = 32, TYPE_MAX = 80, REASON_MAX = 200;
        public const int FRAMES_MAX = 5, FRAME_MAX = 160, LOG_MAX = 50, LINE_MAX = 200;
        /// The numbers' ranges (reportOf's): the version code, the Android SDK level, the memory (MB), the repeats.
        public const long CODE_MAX = 1000000, API_MAX = 99, MEM_MAX = 65536, COUNT_MAX = 1000;
        /// Names shorter than this are not scrubbed: one letter or digit names nobody, and would take every "A" of a
        /// line.
        public const int NAME_MIN = 2;
        public const string NAME_MARK = "<name>";
        /// wa-diag's KINDS: an exception Unity logged; and from Android's exit reasons (KindOf) or the running marker,
        /// a crash of Java code, a native crash, an ANR, an out-of-memory kill, a kill, a start that failed.
        public static readonly IReadOnlyList<string> KINDS = new[] { "exception", "crash", "native", "anr", "oom", "killed", "start_fail" };

        // ApplicationExitInfo's reasons (Android 11, API 30: getReason) that KindOf reads, SIGKILL (getStatus of a
        // REASON_SIGNALED) and RunningAppProcessInfo.IMPORTANCE_VISIBLE (getImportance: 100 foreground, 125 a
        // foreground service, 200 visible; higher is further back).
        public const int REASON_UNKNOWN = 0, REASON_SIGNALED = 2, REASON_LOW_MEMORY = 3, REASON_CRASH = 4, REASON_CRASH_NATIVE = 5;
        public const int REASON_ANR = 6, REASON_INITIALIZATION_FAILURE = 7, REASON_EXCESSIVE_RESOURCE_USAGE = 9;
        public const int SIGKILL = 9, IMPORTANCE_VISIBLE = 200;

        public string Ver = BuildInfo.Version;      // the numbers of the installed version's name (VerOf)
        public long Code = BuildInfo.VersionCode;   // its versionCode: wa-diag opens a FIXED crash again from its fixed_in on
        public string Os = "";
        public long Api;
        public string Model = "";
        public string Gfx = "";
        public long Mem;
        public string Scene = "";
        public string Kind = "exception";
        public string Hash = "";
        public string Type = "";
        public List<string> Frames = new List<string>();
        public List<string> Log = new List<string>();
        public long At;                             // when (the phone's clock, ms)
        public long Count = 1;                      // this hash's repeats that day (DiagQueue)
        public string Reason = "";                  // Android's words for an exit (ApplicationExitInfo.getDescription)

        // ------------------------------------------------------------------ making one

        /// An exception Unity logged (LogType.Exception): its type from the condition ("NullReferenceException:
        /// Object reference ..."), its top frames from the stack trace, the ring's last lines as its log (scrubbed here,
        /// names too). Its hash is the type's and the frames'.
        public static DiagReport ForException(string condition, string stackTrace, IList<string> log, DiagDevice device,
            long atMs, IReadOnlyList<string> names)
        {
            DiagReport r = Of(device, "exception", log, atMs, names);
            r.Type = Cut(ScrubCode(TypeOf(condition)), TYPE_MAX);
            r.Frames = FramesOf(stackTrace);
            r.Hash = Hex16(r.Type + "\n" + string.Join("\n", r.Frames));
            return r;
        }

        /// A run that ended badly: `kind` from KindOf (Android's exit reason) or "killed" (the running marker of a
        /// run that died in the foreground), `reasonCode` the exit reason's number ("" without one), `description`
        /// Android's words for it (ApplicationExitInfo.getDescription; null none), `log` the marker's tail. Null for a
        /// kind that is not one of KINDS. Its hash is SHA-256 of kind|reason code|scene|ver.
        public static DiagReport ForExit(string kind, string reasonCode, string description, IList<string> log,
            DiagDevice device, long atMs, IReadOnlyList<string> names)
        {
            if (kind == "exception" || !IsKind(kind))
                return null;
            DiagReport r = Of(device, kind, log, atMs, names);
            r.Reason = Cut(Scrub(description, names), REASON_MAX);
            r.Hash = Hex16(kind + "|" + (reasonCode ?? "") + "|" + r.Scene + "|" + r.Ver);
            return r;
        }

        /// The version of an installed app's version name as wa-diag takes one: the 2 to 4 numbers the name begins with
        /// ("1.15.0"; a test build's "1.15.0-unity.3" gives "1.15.0" too), or the build's own where it begins with none.
        public static string VerOf(string name)
        {
            Match m = name != null ? Rx.VerHead.Match(name) : Match.Empty;
            return m.Success ? m.Value : BuildInfo.Version;
        }

        /// A report of `kind` with the device's fields, cleaned as wa-diag checks them (a value it would refuse is the
        /// build's own, or cut, or held in its range), and the last LOG_MAX lines of `log` scrubbed and cut.
        static DiagReport Of(DiagDevice device, string kind, IList<string> log, long atMs, IReadOnlyList<string> names)
        {
            DiagDevice d = device ?? new DiagDevice();
            var r = new DiagReport
            {
                Ver = VerOf(d.Ver),
                Code = d.Code >= 1 && d.Code <= CODE_MAX ? d.Code : BuildInfo.VersionCode,
                Os = Cut(Scrub(d.Os, names), OS_MAX),
                Api = Clamp(d.Api, 0, API_MAX),
                Model = Cut(Only(ScrubCode(d.Model), IsModelChar), MODEL_MAX),
                Gfx = Cut(Scrub(d.Gfx, names), GFX_MAX),
                Mem = Clamp(d.Mem, 0, MEM_MAX),
                Scene = Cut(Only(ScrubCode(d.Scene), IsWordChar), SCENE_MAX),
                Kind = kind,
                At = Math.Max(0, atMs),
            };
            if (log != null)
            {
                for (int i = Math.Max(0, log.Count - LOG_MAX); i < log.Count; i++)
                    r.Log.Add(Cut(Scrub(log[i], names), LINE_MAX));
            }
            return r;
        }

        /// The exception's type in Unity's condition text ("NullReferenceException: Object reference not set ..."): the
        /// words before the first ':' when they name a type (letters, digits and _ . ` + < > [ ] ,), else "Exception".
        /// The message after it is never a type: it goes to the log with the condition's line. A release build's
        /// rewritten exception ("ScrubbedException: KeyNotFoundException: ...", App's ReleaseLog) gives the original's
        /// type (LogScrub.Unwrapped), so its reports group with that type's.
        public static string TypeOf(string condition)
        {
            string c = LogScrub.Unwrapped(condition);
            int colon = c.IndexOf(':');
            string head = (colon >= 0 ? c.Substring(0, colon) : c).Trim();
            return Rx.TypeName.IsMatch(head) ? head : "Exception";
        }

        /// The top frames of a stack trace (Unity's "Ns.Class.Method () (at Assets/...cs:12)" lines or .NET's
        /// "  at Ns.Class.Method () [0x00012] in <...>:0"), normalised, scrubbed as code names and cut: at most
        /// FRAMES_MAX. A "Rethrow as ..." line, "--- End of ... ---" and an exception's own line (ExceptionLine) are not
        /// frames.
        public static List<string> FramesOf(string stackTrace)
        {
            var frames = new List<string>();
            if (string.IsNullOrEmpty(stackTrace))
                return frames;
            foreach (string raw in stackTrace.Split('\n'))
            {
                if (frames.Count >= FRAMES_MAX)
                    break;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("Rethrow as ", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal)
                    || ExceptionLine(line))
                    continue;
                string frame = Cut(ScrubCode(NormaliseFrame(line)), FRAME_MAX);
                if (frame.Length > 0)
                    frames.Add(frame);
            }
            return frames;
        }

        /// [sp-secure] Whether a stack text's line (trimmed) is an exception's own line, not a frame: its message could
        /// carry anything, and ScrubCode keeps it. An AndroidJavaException's stack text begins with Java's
        /// (android.util.Log.getStackTraceString): the Java exception's "class: message" line, a "Caused by: class:
        /// message" line for each cause, "Suppressed: ..." lines and "... 3 more". So: a "Caused by:" or "Suppressed:"
        /// line, "... N more", and a "Type: message" line (a type name, then ": "; a frame has no ": ").
        public static bool ExceptionLine(string line)
        {
            if (string.IsNullOrEmpty(line))
                return false;
            if (line.StartsWith("Caused by:", StringComparison.Ordinal) || line.StartsWith("Suppressed:", StringComparison.Ordinal))
                return true;
            if (line.StartsWith("... ", StringComparison.Ordinal) && line.EndsWith(" more", StringComparison.Ordinal))
                return true;
            int colon = line.IndexOf(": ", StringComparison.Ordinal);
            return colon > 0 && Rx.TypeName.IsMatch(line.Substring(0, colon));
        }

        /// A frame as the hash reads it, the same on every phone and build: no "at ", no "(wrapper ...)", no file and
        /// line ("(at Assets/...cs:12)", " in <...>:0"), no IL offset ([0x00012]), no address (0x7f12...), no
        /// parameter list, no generic arity (`2), compiler names in a stable form (<>c__DisplayClass12_0 -> <>c,
        /// <Method>b__3_0 -> <Method>b, <Method>g__Local|3_0 -> <Method>g__Local), and Unity's "Class:Method" as
        /// "Class.Method".
        public static string NormaliseFrame(string line)
        {
            string s = (line ?? "").Trim();
            if (s.StartsWith("at ", StringComparison.Ordinal))
                s = s.Substring(3);
            s = Rx.Wrapper.Replace(s, "");
            s = Rx.AtFile.Replace(s, "");
            s = Rx.InFile.Replace(s, "");
            s = Rx.IlOffset.Replace(s, "");
            s = Rx.Address.Replace(s, "");
            s = Rx.Params.Replace(s, "");
            s = Rx.Arity.Replace(s, "");
            s = Rx.DisplayClass.Replace(s, "<>c");
            s = Rx.LocalFunction.Replace(s, "<$1>g__$2");
            s = Rx.Compiler.Replace(s, "<$1>$2");
            s = Rx.ClassColon.Replace(s, ".");
            return Rx.Spaces.Replace(s, " ").Trim();
        }

        /// The kind of a run's end from Android's ApplicationExitInfo: getReason, getStatus, getImportance, and whether
        /// the running marker says the game was in the foreground. Null: not a crash (EXIT_SELF, USER_REQUESTED, an
        /// update, a kill in the background...). LOW_MEMORY, SIGNALED with SIGKILL and EXCESSIVE_RESOURCE_USAGE count
        /// only while the game could be seen (importance at most IMPORTANCE_VISIBLE): Android closing a game in the
        /// background is normal. A LOW_MEMORY kill shows as SIGNALED 9 on phones without low-memory reports
        /// (ActivityManager.isLowMemoryKillReportSupported).
        public static string KindOf(int reason, int status, int importance, bool markerFg)
        {
            bool seen = importance <= IMPORTANCE_VISIBLE;
            switch (reason)
            {
                case REASON_CRASH: return "crash";
                case REASON_CRASH_NATIVE: return "native";
                case REASON_ANR: return "anr";
                case REASON_INITIALIZATION_FAILURE: return "start_fail";
                case REASON_LOW_MEMORY: return seen ? "oom" : null;
                case REASON_SIGNALED: return status == SIGKILL && seen ? "killed" : null;
                case REASON_EXCESSIVE_RESOURCE_USAGE: return seen ? "killed" : null;
                case REASON_UNKNOWN: return markerFg ? "killed" : null;
                default: return null;    // EXIT_SELF 1, PERMISSION_CHANGE 8, USER_REQUESTED 10 ... ANOMALY 18
            }
        }

        public static bool IsKind(string kind)
        {
            foreach (string k in KINDS)
            {
                if (string.Equals(k, kind, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the JSON

        /// The report's JSON (Godot's JSON.stringify: sorted keys), at most MAX_BYTES of UTF-8: the oldest log lines
        /// go first until it fits (the rest of a report is at most about 5 KB: it always fits without its log).
        public string ToJson()
        {
            var log = new List<string>(Log);
            var frames = new List<string>(Frames);
            string json = Json(frames, log);
            while (Encoding.UTF8.GetByteCount(json) > MAX_BYTES && (log.Count > 0 || frames.Count > 0))
            {
                if (log.Count > 0)
                    log.RemoveAt(0);
                else
                    frames.RemoveAt(frames.Count - 1);
                json = Json(frames, log);
            }
            return json;
        }

        string Json(List<string> frames, List<string> log)
        {
            return GodotJson.Stringify(new GDict
            {
                ["v"] = V, ["app"] = APP, ["ver"] = Ver, ["code"] = Code, ["os"] = Os, ["api"] = Api, ["model"] = Model,
                ["gfx"] = Gfx, ["mem"] = Mem, ["scene"] = Scene, ["kind"] = Kind, ["hash"] = Hash, ["type"] = Type,
                ["frames"] = new List<object>(frames), ["log"] = new List<object>(log), ["at"] = At, ["count"] = Count,
                ["reason"] = Reason,
            });
        }

        /// A report read back from its JSON (a queued file), checked as wa-diag's reportOf checks one: null when it is
        /// not one (a file to drop), or wa-diag would refuse it.
        public static DiagReport Parse(string json)
        {
            if (string.IsNullOrEmpty(json) || !GodotJson.TryParse(json, out object data, out _, out _) || !(data is GDict d))
                return null;
            var r = new DiagReport();
            if (!WholeIn(d.Get("v"), 1, 1, out long v) || !string.Equals(d.Get("app") as string, APP, StringComparison.Ordinal)
                || !(d.Get("ver") is string ver) || !Rx.Ver.IsMatch(ver)
                || !WholeIn(d.Get("code"), 1, CODE_MAX, out r.Code)
                || !TextIn(d.Get("os"), OS_MAX, out r.Os)
                || !WholeIn(d.Get("api"), 0, API_MAX, out r.Api)
                || !TextIn(d.Get("model"), MODEL_MAX, out r.Model) || !All(r.Model, IsModelChar)
                || !TextIn(d.Get("gfx"), GFX_MAX, out r.Gfx)
                || !WholeIn(d.Get("mem"), 0, MEM_MAX, out r.Mem)
                || !TextIn(d.Get("scene"), SCENE_MAX, out r.Scene) || !All(r.Scene, IsWordChar)
                || !(d.Get("kind") is string kind) || !IsKind(kind)
                || !(d.Get("hash") is string hash) || !Rx.Hash.IsMatch(hash)
                || !TextIn(d.Get("type"), TYPE_MAX, out r.Type)
                || !ListIn(d.Get("frames"), FRAMES_MAX, FRAME_MAX, out r.Frames)
                || !ListIn(d.Get("log"), LOG_MAX, LINE_MAX, out r.Log)
                || !WholeIn(d.Get("at"), 0, MAX_SAFE_INTEGER, out r.At)
                || !WholeIn(d.Get("count"), 1, COUNT_MAX, out r.Count))
                return null;
            r.Reason = "";
            if (d.Has("reason") && !TextIn(d.Get("reason"), REASON_MAX, out r.Reason))
                return null;
            r.Ver = ver;
            r.Kind = kind;
            r.Hash = hash;
            return r;
        }

        /// JavaScript's Number.MAX_SAFE_INTEGER (reportOf's limit of at).
        const long MAX_SAFE_INTEGER = 9007199254740991;

        /// isInt(v, lo, hi): a whole number in [lo, hi] (JSON's numbers read as doubles here).
        static bool WholeIn(object v, long lo, long hi, out long n)
        {
            n = 0;
            if (v is long l)
                n = l;
            else if (v is double x && !double.IsNaN(x) && !double.IsInfinity(x) && Math.Floor(x) == x && Math.Abs(x) <= MAX_SAFE_INTEGER)
                n = (long)x;
            else
                return false;
            return n >= lo && n <= hi;
        }

        /// textOf(v, max): a string of at most max code points.
        static bool TextIn(object v, int max, out string s)
        {
            s = v as string;
            return s != null && CodePoints(s) <= max;
        }

        /// listOf(v, n, max): an array of at most n such strings (missing: none).
        static bool ListIn(object v, int n, int max, out List<string> list)
        {
            list = new List<string>();
            if (v == null)
                return true;
            if (!(v is List<object> items) || items.Count > n)
                return false;
            foreach (object item in items)
            {
                if (!TextIn(item, max, out string s))
                    return false;
                list.Add(s);
            }
            return true;
        }

        // ------------------------------------------------------------------ the scrub (wa-diag's scrub.js)

        /// scrub(v): every rule, in order (a log line, Android's exit description, a system's name), and before them
        /// all but the characters that do not print, the `names` (NamesOf) as <name>.
        public static string Scrub(string text, IReadOnlyList<string> names = null)
        {
            string s = Printable(text ?? "");
            s = ScrubNames(s, names);
            s = Rx.Email.Replace(s, "<email>");
            s = Rx.Upi.Replace(s, "<upi>");
            s = Ipv6(s);
            s = Rx.V4.Replace(s, "<ip>");
            s = Rx.Query.Replace(s, "$1?<q>");
            s = Paths(s);
            s = Rx.CodeUpper.Replace(s, "<code>");
            s = Rx.CodeDashed.Replace(s, "<code>");
            s = Rx.Hex.Replace(s, "<id>");
            s = Rx.Token.Replace(s, m => HasDigitAndLetter(m.Value) ? "<tok>" : m.Value);
            return Rx.Digits.Replace(s, "<n>");
        }

        /// scrubCode(v): only the path and hex rules (an exception's type, a frame, a model, a scene: names of code and
        /// of phones, which the token and digit rules would eat).
        public static string ScrubCode(string text) => Rx.Hex.Replace(Paths(Printable(text ?? "")), "<id>");

        /// cut(s, max): at most max characters (code points: a cut never splits a pair of surrogates).
        public static string Cut(string s, int max)
        {
            if (s == null)
                return "";
            if (s.Length <= max)
                return s;
            int i = 0;
            for (int n = 0; n < max && i < s.Length; n++)
                i += IsPair(s, i) ? 2 : 1;
            return s.Substring(0, i);
        }

        /// [...s].length: the code points of s (a lone surrogate is one).
        public static int CodePoints(string s)
        {
            int n = 0;
            for (int i = 0; i < s.Length; n++)
                i += IsPair(s, i) ? 2 : 1;
            return n;
        }

        static bool IsPair(string s, int i) => char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);

        /// UNPRINTABLE (/[\p{Cc}\p{Cf}\p{Cs}\p{Co}\u2028\u2029]/gu): each such code point (a lone surrogate too) as
        /// one space.
        static string Printable(string s)
        {
            StringBuilder sb = null;
            for (int i = 0; i < s.Length;)
            {
                int width = IsPair(s, i) ? 2 : 1;
                if (Unprintable(s, i))
                {
                    sb ??= new StringBuilder(s.Length).Append(s, 0, i);
                    sb.Append(' ');
                }
                else
                {
                    sb?.Append(s, i, width);
                }
                i += width;
            }
            return sb != null ? sb.ToString() : s;
        }

        static bool Unprintable(string s, int i)
        {
            if (s[i] == '\u2028' || s[i] == '\u2029')
                return true;
            switch (CharUnicodeInfo.GetUnicodeCategory(s, i))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.Surrogate:
                case UnicodeCategory.PrivateUse:
                    return true;
                default:
                    return false;
            }
        }

        /// ipv6(s): an IPv6 address as <ip>, whole runs of hex digits, colons and dots only (never a part of a longer
        /// word, such as std::vector or Foo::Bar), the dots at a run's end kept after the mark.
        static string Ipv6(string s)
        {
            return Rx.V6Run.Replace(s, m =>
            {
                string run = m.Value;
                int at = m.Index, after = at + run.Length;
                if ((at > 0 && IsAlnum(s[at - 1])) || (after < s.Length && IsAlnum(s[after])))
                    return run;
                string body = run.TrimEnd('.');
                int colons = 0;
                foreach (char c in body)
                {
                    if (c == ':')
                        colons++;
                }
                return colons < 2 || !IsV6(body) ? run : "<ip>" + run.Substring(body.Length);
            });
        }

        /// isV6(s): an IPv6 address (with a zone or an IPv4 tail, or neither).
        static bool IsV6(string s)
        {
            string t = Rx.Zone.Replace(s, "");
            string[] halves = t.Split(new[] { "::" }, StringSplitOptions.None);
            if (halves.Length > 2)
                return false;
            var all = new List<string>(GroupsOf(halves[0]));
            if (halves.Length == 2)
                all.AddRange(GroupsOf(halves[1]));
            int n = all.Count;
            if (n > 0 && all[n - 1].IndexOf('.') >= 0)
            {
                if (!Rx.V4Whole.IsMatch(all[n - 1]))
                    return false;
                all.RemoveAt(n - 1);
                n += 1;    // (an IPv4 tail fills two groups)
            }
            foreach (string g in all)
            {
                if (!Rx.Group.IsMatch(g))
                    return false;
            }
            if (!Rx.AnyHex.IsMatch(t))
                return false;
            return halves.Length == 2 ? n <= 7 : n == 8;
        }

        static string[] GroupsOf(string half) => half.Length == 0 ? new string[0] : half.Split(':');

        /// The phone's own folders as <app> (the slash after one kept).
        static string Paths(string s)
        {
            foreach (Regex path in Rx.Paths)
                s = path.Replace(s, m => "<app>" + m.Groups[1].Value);
            return s;
        }

        static bool HasDigitAndLetter(string s)
        {
            bool digit = false, letter = false;
            foreach (char c in s)
            {
                digit |= c >= '0' && c <= '9';
                letter |= IsAsciiLetter(c);
            }
            return digit && letter;
        }

        // ------------------------------------------------------------------ names

        /// The names a report may not carry (the phone's part of the scrub): the player's own, friends', friend
        /// requests' both ways, recent opponents', and blocked and muted players' (the profile's "name", "friends",
        /// "friend_in", "friend_out", "recent", "blocked", "muted"). Names(...) of them.
        public static List<string> NamesOf(GameState game)
        {
            var raw = new List<string>();
            if (game == null)
                return raw;
            GDict p = game.Profile;
            if (p.Get("name") is string own)
                raw.Add(own);
            foreach (string key in new[] { "friends", "friend_in", "friend_out" })
            {
                if (!(p.Get(key) is GDict players))
                    continue;
                foreach (KeyValuePair<string, object> kv in players)
                {
                    if (kv.Value is GDict entry && entry.Get("name") is string name)
                        raw.Add(name);
                }
            }
            foreach (string key in new[] { "recent", "blocked", "muted" })
            {
                if (!(p.Get(key) is List<object> players))
                    continue;
                foreach (object item in players)
                {
                    if (item is GDict entry && entry.Get("name") is string name)
                        raw.Add(name);
                }
            }
            return Names(raw);
        }

        /// The names to scrub: trimmed, each once (letters in any case), at least NAME_MIN characters with a letter or
        /// a digit, the longest first (a name inside a longer one comes after it).
        public static List<string> Names(IEnumerable<string> raw)
        {
            var names = new List<string>();
            if (raw == null)
                return names;
            foreach (string r in raw)
            {
                string name = (r ?? "").Trim();
                if (name.Length < NAME_MIN || !HasAlnum(name))
                    continue;
                bool seen = false;
                foreach (string kept in names)
                    seen |= kept.Length == name.Length && IndexOfAscii(kept, name, 0) == 0;
                if (!seen)
                    names.Add(name);
            }
            names.Sort((a, b) => b.Length != a.Length ? b.Length - a.Length : string.CompareOrdinal(a, b));
            return names;
        }

        /// Each name as <name> where it stands as a word of its own (A-Z in either case alike; a name's first or last
        /// letter or digit must not run on into another one, so "PLAYER" leaves "PlayerBanner" alone).
        static string ScrubNames(string s, IReadOnlyList<string> names)
        {
            if (names == null)
                return s;
            foreach (string name in names)
            {
                if (string.IsNullOrEmpty(name))
                    continue;
                bool wordStart = IsWordChar(name[0]), wordEnd = IsWordChar(name[name.Length - 1]);
                int from = 0;
                while (from < s.Length)
                {
                    int at = IndexOfAscii(s, name, from);
                    if (at < 0)
                        break;
                    int end = at + name.Length;
                    if ((wordStart && at > 0 && IsWordChar(s[at - 1])) || (wordEnd && end < s.Length && IsWordChar(s[end])))
                    {
                        from = at + 1;
                        continue;
                    }
                    s = s.Substring(0, at) + NAME_MARK + s.Substring(end);
                    from = at + NAME_MARK.Length;
                }
            }
            return s;
        }

        /// The first place of `needle` in s from `from`, A-Z and a-z alike (every other character as it is), or -1.
        static int IndexOfAscii(string s, string needle, int from)
        {
            for (int at = Math.Max(0, from); at + needle.Length <= s.Length; at++)
            {
                int i = 0;
                while (i < needle.Length && SameAscii(s[at + i], needle[i]))
                    i++;
                if (i == needle.Length)
                    return at;
            }
            return -1;
        }

        static bool SameAscii(char a, char b) => a == b || (IsAsciiLetter(a) && (a ^ 0x20) == b);

        static bool HasAlnum(string s)
        {
            foreach (char c in s)
            {
                if (IsAlnum(c))
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the log lines kept out

        /// What starts a line of the chat's, voice's and social code's own (after "[LoneWolf] " or "WolfArena: "), in
        /// any case: such a line can hold what players said, their names or their ids.
        static readonly string[] DENY_HEADS = { "chat", "voice", "talk", "friend", "group", "invite" };
        /// The relay's topic lines (Cloud.Mqtt: a topic holds players' ids).
        static readonly string[] DENY_PREFIXES = { "Cloud: not a topic", "Cloud: no more than" };
        static readonly string[] LOG_TAGS = { "[LoneWolf] ", "WolfArena: " };

        /// Whether a log line stays out of the ring (CrashLog), so it never reaches a report: the lines of the chat,
        /// voice and social code (NetVoice's "VOICE ch=..." and "voice: no input", NetChat's "[LoneWolf] chat not
        /// saved: ...", and any line whose first word starts with chat, voice, talk, friend, group or invite, in any
        /// case) and the relay's topic lines (Cloud.Mqtt's "Cloud: not a topic the relay takes: ..." and "Cloud: no
        /// more than N subscriptions on the relay: ..."). Allocates nothing (Unity's log thread calls it per line).
        public static bool Denied(string line)
        {
            if (string.IsNullOrEmpty(line))
                return false;
            foreach (string prefix in DENY_PREFIXES)
            {
                if (line.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            }
            int start = 0;
            foreach (string tag in LOG_TAGS)
            {
                if (line.StartsWith(tag, StringComparison.Ordinal))
                {
                    start = tag.Length;
                    break;
                }
            }
            foreach (string head in DENY_HEADS)
            {
                if (start + head.Length > line.Length)
                    continue;
                int i = 0;
                while (i < head.Length && SameAscii(line[start + i], head[i]))
                    i++;
                if (i == head.Length)
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ helpers

        static string Hex16(string text) => GStr.Left(GStr.Sha256Text(text), 16);

        static long Clamp(long v, long lo, long hi) => v < lo ? lo : v > hi ? hi : v;

        /// s with every character `ok` refuses as "_" (a model and a scene take only what wa-diag's MODEL_RE and
        /// SCENE_RE allow).
        static string Only(string s, Func<char, bool> ok)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i += IsPair(s, i) ? 2 : 1)
                sb.Append(ok(s[i]) ? s[i] : '_');
            return sb.ToString();
        }

        static bool All(string s, Func<char, bool> ok)
        {
            foreach (char c in s)
            {
                if (!ok(c))
                    return false;
            }
            return true;
        }

        static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        static bool IsAlnum(char c) => IsAsciiLetter(c) || (c >= '0' && c <= '9');
        /// JavaScript's \w (and SCENE_RE's characters): A-Z a-z 0-9 _.
        static bool IsWordChar(char c) => IsAlnum(c) || c == '_';
        /// MODEL_RE's characters: A-Z a-z 0-9 space . _ ( ) + -.
        static bool IsModelChar(char c) => IsWordChar(c) || c == ' ' || c == '.' || c == '(' || c == ')' || c == '+' || c == '-';

        /// The expressions, made the first time a report is (not when Denied first runs on Unity's log thread).
        /// scrub.js's, with JavaScript's \b before and after a word character as (?<![A-Za-z0-9_]) and
        /// (?![A-Za-z0-9_]), \d as [0-9], \s as ECMAScript's white space and line ends, $ as \z.
        static class Rx
        {
            const RegexOptions O = RegexOptions.CultureInvariant;
            const string B0 = "(?<![A-Za-z0-9_])", B1 = "(?![A-Za-z0-9_])";
            const string WS = @"\t\n\u000B\f\r \u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000\uFEFF";
            const string OCTET = "(?:25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])";
            const string V4_BODY = "(?:" + OCTET + @"\.){3}" + OCTET;
            const string C = "[ABCDEFGHJKLMNPQRSTUVWXYZ]";
            const string CI = "[ABCDEFGHJKLMNPQRSTUVWXYZabcdefghjklmnpqrstuvwxyz]";

            internal static readonly Regex Email = new Regex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}" + B1, O);
            internal static readonly Regex Upi = new Regex("[A-Za-z0-9._-]+@[A-Za-z0-9]+", O);
            internal static readonly Regex V4 = new Regex(B0 + V4_BODY + B1, O);
            internal static readonly Regex V4Whole = new Regex("^" + V4_BODY + @"\z", O);
            internal static readonly Regex V6Run = new Regex("[0-9A-Fa-f:.]{2,}", O);
            internal static readonly Regex Zone = new Regex(@"%[0-9A-Za-z._-]+\z", O);
            internal static readonly Regex Group = new Regex(@"^[0-9A-Fa-f]{1,4}\z", O);
            internal static readonly Regex AnyHex = new Regex("[0-9A-Fa-f]", O);
            internal static readonly Regex Query = new Regex(
                "((?:" + B0 + "[A-Za-z][A-Za-z0-9+.-]*://|/)[^" + WS + "?#\"']*)\\?[^" + WS + "#\"']+", O);
            internal static readonly Regex[] Paths =
            {
                new Regex("/data/user(?:_de)?/[0-9]+/[A-Za-z0-9._]+(/|(?![A-Za-z0-9._]))", O),
                new Regex("/data/data/[A-Za-z0-9._]+(/|(?![A-Za-z0-9._]))", O),
                new Regex("/storage/emulated/[0-9]+(/|(?![0-9]))", O),
                new Regex("/data/app/(?:~~[A-Za-z0-9_=-]+/)?[A-Za-z0-9._]+-[A-Za-z0-9_=-]+(/|(?![A-Za-z0-9_=-]))", O),
            };
            internal static readonly Regex CodeUpper = new Regex(B0 + C + "{4}[- ]?" + C + "{4}[- ]?" + C + "{4}" + B1, O);
            internal static readonly Regex CodeDashed = new Regex(B0 + CI + "{4}-" + CI + "{4}-" + CI + "{4}" + B1, O);
            internal static readonly Regex Hex = new Regex("[0-9A-Fa-f]{12,}", O);
            internal static readonly Regex Token = new Regex("[A-Za-z0-9+/=_-]{20,}", O);
            internal static readonly Regex Digits = new Regex("[0-9]{6,}", O);

            // reportOf's VER_RE and HASH_RE
            internal static readonly Regex Ver = new Regex(@"^[0-9]{1,3}(?:\.[0-9]{1,3}){1,3}\z", O);
            internal static readonly Regex VerHead = new Regex(@"^[0-9]{1,3}(?:\.[0-9]{1,3}){1,3}(?![0-9])", O);
            internal static readonly Regex Hash = new Regex(@"^[0-9a-f]{16}\z", O);

            // TypeOf and NormaliseFrame
            internal static readonly Regex TypeName = new Regex(@"^[A-Za-z_][A-Za-z0-9_.`+<>\[\],]*\z", O);
            internal static readonly Regex Wrapper = new Regex(@"^\(wrapper[^)]*\)\s*", O);
            internal static readonly Regex AtFile = new Regex(@"\s*\(at .*\)\s*\z", O);
            internal static readonly Regex InFile = new Regex(@"\s+in\s+.*:[0-9]+\s*\z", O);
            internal static readonly Regex IlOffset = new Regex(@"\s*\[0x[0-9A-Fa-f]+\]", O);
            internal static readonly Regex Address = new Regex(@"\s*<?0x[0-9A-Fa-f]+>?", O);
            internal static readonly Regex Params = new Regex(@"\s*\(.*\)\s*\z", O);
            internal static readonly Regex Arity = new Regex("`[0-9]+", O);
            internal static readonly Regex DisplayClass = new Regex("<>c__DisplayClass[0-9]+(?:_[0-9]+)?", O);
            internal static readonly Regex LocalFunction = new Regex(@"<([^<>]*)>g__([A-Za-z0-9_]+)\|[0-9]+(?:_[0-9]+)?", O);
            internal static readonly Regex Compiler = new Regex("<([^<>]*)>([A-Za-z])__[0-9]+(?:_[0-9]+)?", O);
            internal static readonly Regex ClassColon = new Regex("(?<=[A-Za-z0-9_>\\]]):(?=[A-Za-z_<])", O);
            internal static readonly Regex Spaces = new Regex(@"\s+", O);
        }
    }
}
