// Data lane: autoload/guard.gd at the pin 19eeff1 (Godot 4.7.2), engine-free. Goldens: Goldens/Save/guard.json and
// the Godot-signed profiles of Goldens/Save/profile/ (make_save.gd); tests: Tests/Save/GuardTests.cs, GuardDictTests.cs.
//
// guard.gd: "Tamper protection, all on the phone: nothing here talks to a server or sends anything (the game's
// network use is elsewhere). It makes the usual mobile cheats fail or get noticed:
// - memory scanners that search for and freeze values (HP, ammo, items): those values live XOR-masked with a
//   checksum in SecureNum, so they can't be found and edits are detected;
// - speed hacks: the game clock is compared with the wall clock;
// - edited save files: the profile is signed with an HMAC tied to this device and to a secret that exists only
//   in release builds;
// - repackaged APKs: on Android 9+ the system's package manager must confirm that the app is signed with a
//   certificate of the official build. A question it cannot answer counts as "unknown" (allowed); a different
//   certificate, or a release build without the list, counts.
// ... Offline, someone who digs through the APK can still recover them: this raises the bar, it is not a lock.
// A detection ends the running match without XP ("INTEGRITY CHECK FAILED")."
//
// The port: Godot's res://build_keys.gd (KEYS_SCRIPT, build_keys()) is WolfArena.App.BuildKeys, which hands the
// secret and the signer list to the constructor; _ready's work is the constructor; _process is Process (App's
// Pump calls it every frame, paused or not, as PROCESS_MODE_ALWAYS); _notification's pause and resume call
// ResetClock (the App's pause hook); _check_signature (deferred from _ready) is CheckSignature, which the App
// calls once with the platform. The secret never appears in a log line or an exception.
// The results go to the log (with the game's progress markers, GameState.Mark and the UI's GameMarks) only in the
// builds that log them (LogsMarks, guard.gd logs_marks): the Editor and every test build, never a player's.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Save
{
    /// autoload/guard.gd: the profile signer (HMAC-SHA256 with SHA-256("lw-arena|" + ANDROID_ID + "|" + secret)),
    /// masked numbers, the speed check and the APK signer check. The secret and signer list come from
    /// WolfArena.App.BuildKeys (written into the build slot at release build time, never in git; "dev"
    /// otherwise; a release build without a secret of 32+ characters fails: PLAN 2.5d). It is the masked numbers'
    /// Guard too (IGuardLink: SecureNum.new() reaches the one Guard autoload), which DataStart registers.
    public sealed class Guard : IGuardLink
    {
        public const long SPEED_WINDOW_USEC = 3000000;
        public const double SPEED_FAST = 1.6;              // game clock vs real time over one window
        public const double SPEED_SLOW = 0.6;
        public const long SPEED_STRIKES = 2;               // in a row: one odd window is the wall clock being set
        public const long CERT_INPUT_SHA256 = 1;           // android.content.pm.PackageManager.CERT_INPUT_SHA256

        /// signal tampered(reason): raised once per reason, after Flags has it.
        public event Action<string> Tampered;
        public List<string> Flags { get; } = new List<string>();
        public string SignatureState { get; set; } = "unchecked";

        /// guard.gd logs_marks: whether the integrity results (Flag, the APK signature) and the game's progress
        /// markers (GameState.Mark, the UI's GameMarks) go to the log: in a debug or QA build (LogsMarksOf: the
        /// Editor and every test build), never in a player's release build. A flag counts the same either way.
        /// Fail closed: false for the game's Guard until DataStart sets it from the platform; true for the
        /// tests' and tools' Guard (the constructor with a log), as their lines always were.
        public bool LogsMarks { get; set; }

        /// OS.has_feature("debug") or OS.has_feature("qa"): the rule of guard.gd logs_marks for a platform (false
        /// without one).
        public static bool LogsMarksOf(IPlatform platform) =>
            platform != null && (platform.HasFeature("debug") || platform.HasFeature("qa"));

        /// Whether the progress markers go to the log now, for the marks that have no GameState of their own (the
        /// UI's GameMarks): the registered Guard's LogsMarks; before there is one (or in a run whose data did not
        /// start), the registered platform's rule (LogsMarksOf); with neither (the tests and tools that register no
        /// platform), they do. No allocation.
        public static bool MarksLogged()
        {
            if (Services.TryGet(out Guard guard))
                return guard.LogsMarks;
            return !Services.TryGet(out IPlatform platform) || LogsMarksOf(platform);
        }

        /// Whether the build's own secret keys the signer (the SAVE_SECRET given has 32 or more characters, counted
        /// as Godot counts them: code points); false while it signs with "dev" (the Editor, the tests, every test
        /// build). PLAN 2.5d: a release build whose Guard has none writes no profile (GameState.ReleaseBuild).
        public bool HasSaveSecret { get; }

        // guard.gd's privates (the tests set and read them as make_save.gd does: AssemblyInfo.cs).
        internal long Salt;                                // _salt
        internal long MaskState;                           // _mask_state
        readonly byte[] hmacKey;                           // _hmac_key
        long TickStart;                                    // _tick_start (Time.get_ticks_usec)
        double WallStart;                                  // _wall_start (Time.get_unix_time_from_system)
        long SpeedStrikes;                                 // _speed_strikes

        readonly List<string> signers;
        readonly IClock clock;
        readonly ILog log;
        readonly bool fromServices;
        IClock windowClock;                                // the clock TickStart and WallStart were read from
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// Guard as the game makes it: the clock and log are Services' IClock and ILog, looked up each time they
        /// are used (AppRoot registers them first, in RegisterPlatform). A Guard made before that is not left
        /// without its checks: its first speed window starts at the first Process that finds the clock, and its
        /// flags are logged as soon as the log is there. (guard.gd calls Time and print directly: always there.)
        public Guard(string uniqueId, string saveSecret, IList<string> signers)
            : this(uniqueId, saveSecret, signers, null, null, true)
        {
        }

        /// guard.gd _ready. uniqueId = OS.get_unique_id() (on Android the RAW Settings.Secure.ANDROID_ID);
        /// saveSecret = build_keys().SAVE_SECRET, used only when it has 32 or more characters (Godot counts code
        /// points), else "dev" (editor and test runs; every exported build ships its own); signers =
        /// build_keys().SIGNERS (certificate SHA-256s for the APK check). Tests and tools: a null clock means no
        /// speed check, a null log no lines.
        public Guard(string uniqueId, string saveSecret, IList<string> signers, IClock clock, ILog log)
            : this(uniqueId, saveSecret, signers, clock, log, false)
        {
        }

        Guard(string uniqueId, string saveSecret, IList<string> signers, IClock clock, ILog log, bool fromServices)
        {
            this.clock = clock;
            this.log = log;
            this.fromServices = fromServices;
            LogsMarks = !fromServices;
            this.signers = signers == null ? new List<string>() : new List<string>(signers);
            // _salt = rng.randi() | (rng.randi() << 31); _mask_state = rng.randi() | 1 (randi(): 32 random bits).
            // Any unpredictable source will do: the masks never leave memory.
            var random = new byte[12];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(random);
            Salt = (long)BitConverter.ToUInt32(random, 0) | ((long)BitConverter.ToUInt32(random, 4) << 31);
            MaskState = (long)BitConverter.ToUInt32(random, 8) | 1L;
            string secret = "dev";      // editor and test runs; every exported build ships its own
            if (saveSecret != null && CodePoints(saveSecret) >= 32)
            {
                secret = saveSecret;
                HasSaveSecret = true;
            }
            using (SHA256 sha = SHA256.Create())
                hmacKey = sha.ComputeHash(Utf8.GetBytes("lw-arena|" + (uniqueId ?? "") + "|" + secret));
            ResetClock();
        }

        /// _hmac_key, a copy (tests).
        internal byte[] HmacKey => (byte[])hmacKey.Clone();

        // ---------------------------------------------------------------- masked values

        /// xorshift64*: a new mask for every write, so a value's bytes never repeat in memory.
        public long NextMask()
        {
            long x = MaskState;
            unchecked
            {
                x ^= x << 13;
                x ^= x >> 7;                               // arithmetic, as GDScript's >> on a negative int
                x ^= x << 17;
            }
            MaskState = x != 0 ? x : 0x2545F491;
            return MaskState;
        }

        public long Checksum(long raw, long mask) =>
            unchecked((raw * 0x9E3779B1L) ^ (mask >> 7) ^ Salt) & 0x3FFFFFFFFFFFFFFF;

        // ---------------------------------------------------------------- detections

        public void Flag(string reason)
        {
            reason = reason ?? "";
            if (Flags.Contains(reason))
                return;
            Flags.Add(reason);
            if (LogsMarks)
            {
                ILog l = Log;
                l?.Warn("[Guard] integrity check failed: " + reason);     // push_warning
                l?.Print("[LoneWolf] integrity flag: " + reason);
            }
            Tampered?.Invoke(reason);
        }

        /// _reset_clock; also what _notification does on APPLICATION_PAUSED and RESUMED: the monotonic clock
        /// stops while the phone sleeps, so the App calls this when the app pauses and resumes. A pending strike
        /// is kept, so switching apps does not clear it.
        public void ResetClock()
        {
            IClock c = Clock;
            windowClock = c;
            if (c == null)
                return;
            TickStart = c.TicksUs;
            WallStart = c.UnixTime;
        }

        /// _process: every frame (App's Pump), paused or not. Allocates nothing.
        public void Process(double delta)
        {
            IClock c = Clock;
            if (c == null)
                return;
            if (c != windowClock)
            {
                // The window did not start on this clock (a Guard made before the platform registered it, or a
                // clock registered anew): it starts now, never judged against another clock's readings.
                ResetClock();
                return;
            }
            long ticks = c.TicksUs - TickStart;
            if (ticks < SPEED_WINDOW_USEC)
                return;
            // A wall clock that is set (network time, by hand) gives one odd window, so only odd windows in a row
            // count.
            switch (SpeedWindow(ticks / 1e6, c.UnixTime - WallStart))
            {
                case 1:
                    SpeedStrikes += 1;
                    if (SpeedStrikes >= SPEED_STRIKES)
                        Flag("speed");
                    break;
                case 0:
                    SpeedStrikes = 0;
                    break;
            }
            ResetClock();
        }

        /// One window of game-clock seconds against wall-clock seconds: 1 when the game clock ran ahead of real
        /// time (a speed tool: faster play) or behind it (more time to aim), 0 when normal, -1 when the wall clock
        /// went backwards (it was set; no verdict).
        public static int SpeedWindow(double ticksS, double wallS)
        {
            if (wallS <= 0.0)
                return -1;
            double ratio = ticksS / wallS;
            return ratio > SPEED_FAST || ratio < SPEED_SLOW ? 1 : 0;
        }

        // ---------------------------------------------------------------- signed saves

        /// HMAC-SHA256 of the text's UTF-8 bytes with the key, as lowercase hex (HMACContext, hex_encode).
        public string SignText(string text)
        {
            using (var hmac = new HMACSHA256(hmacKey))
                return Hex(hmac.ComputeHash(Utf8.GetBytes(text ?? "")));
        }

        /// _canonical: JSON turns every number into a float on load, so whole numbers are signed as ints on both
        /// sides (otherwise 3 and 3.0 would sign differently). A float is whole by Godot's
        /// is_equal_approx(v, roundf(v)) (within 1e-5, relative above 1: 1780000000.5 is whole) and then becomes
        /// int(v), which truncates (3.99999 -> 3), below 1e15. Dictionaries and arrays are copied.
        internal static object Canonical(object v)
        {
            switch (v)
            {
                case double f:
                    return IsWhole(f) && Math.Abs(f) < 1.0e15 ? (object)(long)f : f;
                case GDict d:
                    var copy = new GDict();
                    foreach (KeyValuePair<string, object> e in d)
                        copy[e.Key] = Canonical(e.Value);
                    return copy;
                case List<object> a:
                    var list = new List<object>(a.Count);
                    foreach (object x in a)
                        list.Add(Canonical(x));
                    return list;
            }
            return v;
        }

        public GDict SignDict(GDict data)
        {
            var body = (GDict)Canonical(data ?? throw new ArgumentNullException(nameof(data)));
            body.Erase("_sig");
            GDict signed = body.Duplicate(true);
            signed["_sig"] = SignText(GodotJson.Stringify(body, "", true));
            return signed;
        }

        /// Returns {"ok": bool, "data": GDict-without-signature}. A missing or malformed signature fails like a
        /// wrong one: every build that a player can update from signs its profile.
        public GDict VerifyDict(GDict data)
        {
            var body = (GDict)Canonical(data ?? throw new ArgumentNullException(nameof(data)));
            object sig = body.Get("_sig");
            body.Erase("_sig");
            var result = new GDict();
            if (!(sig is string text) || text.Length == 0)
            {
                result["ok"] = false;
                result["data"] = body;
                return result;
            }
            result["ok"] = text == SignText(GodotJson.Stringify(body, "", true));
            result["data"] = body;
            return result;
        }

        // ---------------------------------------------------------------- APK signature (Android)

        /// _check_signature (Godot defers it from _ready; the App calls it once at start with the platform):
        /// the state, printed on Android where the results are logged ("[LoneWolf] signature <state>": LogsMarks),
        /// and the "signature" flag on a mismatch.
        public void CheckSignature(IPlatform platform)
        {
            SignatureState = SignatureStateNow(platform);
            if (platform.OsName == "Android" && LogsMarks)
                Log?.Print("[LoneWolf] signature " + SignatureState);
            if (SignatureState.StartsWith("mismatch", StringComparison.Ordinal))
                Flag("signature");
        }

        /// _signature_state(): "not android", "unknown (no signer list)" / "mismatch (no signer list)" (every
        /// official release build carries the list, so a release without it was altered), else the system's
        /// answer for the listed certificates (IPlatform.SigningCheck: "ok", "mismatch" or "unknown (<why>)").
        public string SignatureStateNow(IPlatform platform)
        {
            if (platform == null)
                throw new ArgumentNullException(nameof(platform));
            if (platform.OsName != "Android")
                return "not android";
            List<byte[]> accepted = SignerDigests(string.Join("\n", signers));
            if (accepted.Count == 0)
                return platform.HasFeature("template_release") ? "mismatch (no signer list)" : "unknown (no signer list)";
            return platform.SigningCheck(accepted);
        }

        /// Certificate SHA-256s, one per line (hex, with or without colons), as 32-byte arrays; empty when any
        /// line is not one. With Godot's string rules: split("\n", false), strip_edges() (characters up to the
        /// space), to_lower(), is_valid_hex_number() (one leading sign allowed; hex_decode() then fails on it and
        /// gives an empty array, which still counts as a line).
        public static List<byte[]> SignerDigests(string text)
        {
            var result = new List<byte[]>();
            foreach (string line in (text ?? "").Split('\n'))
            {
                if (line.Length == 0)
                    continue;
                string hex = AsciiLower(StripEdges(line)).Replace(":", "");
                if (hex.Length == 0)
                    continue;
                // (A line with a character outside ASCII fails here whatever its length: no such character is a
                // hex digit, and Godot's to_lower() keeps one character per character.)
                if (hex.Length != 64 || !IsValidHexNumber(hex))
                    return new List<byte[]>();
                result.Add(HexDecode(hex));
            }
            return result;
        }

        // ---------------------------------------------------------------- helpers (Godot's rules)

        /// The constructor's clock and log, or Services' at this moment (the game's constructor). No allocation:
        /// Process asks every frame.
        IClock Clock => fromServices ? Service<IClock>() : clock;
        ILog Log => fromServices ? Service<ILog>() : log;

        static T Service<T>() where T : class => Services.TryGet(out T found) ? found : null;

        /// is_equal_approx(v, roundf(v)): v == r, or |v - r| < max(1e-5 * |v|, 1e-5) for the nearest whole r.
        /// |v - r| is exact, and at a .5 tie both neighbours are 0.5 away, so the tie rule cannot matter.
        static bool IsWhole(double v)
        {
            double below = Math.Floor(v);
            if (v == below)
                return true;                               // whole, or an infinity
            double distance = Math.Min(v - below, Math.Ceiling(v) - v);
            double tolerance = 0.00001 * Math.Abs(v);      // CMP_EPSILON
            if (tolerance < 0.00001)
                tolerance = 0.00001;
            return distance < tolerance;
        }

        /// String.length(): Godot counts code points (a surrogate pair is one).
        static int CodePoints(string s)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                    i++;
                n++;
            }
            return n;
        }

        /// strip_edges(): every character up to the space (code 32) from both ends.
        static string StripEdges(string s)
        {
            int start = 0, end = s.Length;
            while (start < end && s[start] <= ' ')
                start++;
            while (end > start && s[end - 1] <= ' ')
                end--;
            return s.Substring(start, end - start);
        }

        /// to_lower() for the ASCII letters (a hex digit is ASCII; see SignerDigests).
        static string AsciiLower(string s)
        {
            var b = new StringBuilder(s.Length);
            foreach (char c in s)
                b.Append(c >= 'A' && c <= 'Z' ? (char)(c + 32) : c);
            return b.ToString();
        }

        static bool IsHexDigit(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

        /// is_valid_hex_number(false): not empty, one leading '+' or '-' when longer than one character, then
        /// hex digits only.
        static bool IsValidHexNumber(string s)
        {
            if (s.Length == 0)
                return false;
            int from = s.Length != 1 && (s[0] == '+' || s[0] == '-') ? 1 : 0;
            for (int i = from; i < s.Length; i++)
            {
                if (!IsHexDigit(s[i]))
                    return false;
            }
            return true;
        }

        /// hex_decode(): empty for an odd length or any character that is not a hex digit.
        static byte[] HexDecode(string s)
        {
            if (s.Length % 2 != 0)
                return new byte[0];
            var bytes = new byte[s.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                int high = HexValue(s[2 * i]), low = HexValue(s[2 * i + 1]);
                if (high < 0 || low < 0)
                    return new byte[0];
                bytes[i] = (byte)(high * 16 + low);
            }
            return bytes;
        }

        static int HexValue(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';
            if (c >= 'a' && c <= 'f')
                return c - 'a' + 10;
            if (c >= 'A' && c <= 'F')
                return c - 'A' + 10;
            return -1;
        }

        /// hex_encode(): lowercase.
        static string Hex(byte[] bytes)
        {
            const string digits = "0123456789abcdef";
            var chars = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[2 * i] = digits[bytes[i] >> 4];
                chars[2 * i + 1] = digits[bytes[i] & 15];
            }
            return new string(chars);
        }
    }
}
