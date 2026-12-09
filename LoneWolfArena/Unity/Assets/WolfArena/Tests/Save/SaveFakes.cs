// Data lane, tests only: the services the save code uses (IClock, ILog, IPlatform, IFileStore), set by hand. The
// foundation lane ships shared fakes in Core's test assembly; the Save tests keep these small ones so they need
// nothing but the Save assembly and the contracts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    /// Time.get_ticks_usec / get_unix_time_from_system as the test sets them.
    internal sealed class FakeClock : IClock
    {
        public long TicksUs { get; set; }
        public double UnixTime { get; set; }
        public long TicksMs => TicksUs / 1000;
        public long UnixMs => (long)(UnixTime * 1000.0);

        /// Both clocks move: the game clock by gameS seconds, the wall clock by wallS seconds.
        public void Advance(double gameS, double wallS)
        {
            TicksUs += (long)Math.Round(gameS * 1e6);
            UnixTime += wallS;
        }
    }

    /// print / push_warning / push_error, kept in order as "print: ...", "warn: ...", "error: ...".
    internal sealed class RecordingLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add("print: " + line);
        public void Warn(string line) => Lines.Add("warn: " + line);
        public void Error(string line) => Lines.Add("error: " + line);
    }

    /// A RecordingLog that throws on every line starting with ThrowOn (anything that ends a load half way: the
    /// carry-over guards must hold all the same).
    internal sealed class ThrowingLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        readonly string throwOn;

        public ThrowingLog(string throwOn) => this.throwOn = throwOn;

        public void Print(string line) => Add("print: ", line);
        public void Warn(string line) => Add("warn: ", line);
        public void Error(string line) => Add("error: ", line);

        void Add(string kind, string line)
        {
            if (line.StartsWith(throwOn, StringComparison.Ordinal))
                throw new InvalidOperationException("test log: " + line);
            Lines.Add(kind + line);
        }
    }

    /// An OS as the test describes it; SigningCheck answers SigningAnswer and keeps what it was asked.
    internal sealed class FakePlatform : IPlatform
    {
        public string OsName { get; set; } = "Linux";
        public readonly HashSet<string> Features = new HashSet<string>(StringComparer.Ordinal);
        public string SigningAnswer = "ok";
        public readonly List<IList<byte[]>> SigningAsked = new List<IList<byte[]>>();

        public string UniqueId => "test-device-0001";
        public string Model => "test phone";
        public bool HasFeature(string tag) => Features.Contains(tag);
        public void Vibrate(int ms) { }
        public int VirtualKeyboardHeight => 0;
        public string ClipboardGet() => "";
        public void ClipboardSet(string text) { }
        public void OpenUrl(string url) { }
        public float ScreenRefreshRate => 60f;
        public float[] SafeAreaInsets => new float[4];
        public bool MicGranted => false;
        public void RequestMic(Action<bool> done) => done?.Invoke(false);
        public string ArchitectureName => "arm64";
        public bool PerAppIds() => false;

        public string SigningCheck(IList<byte[]> acceptedCertSha256)
        {
            SigningAsked.Add(acceptedCertSha256);
            return SigningAnswer;
        }
    }

    /// user:// in memory, as Godot's FileAccess and DirAccess treat the saves: ReadText decodes UTF-8 and skips a
    /// byte order mark (Godot's String.parse_utf8 does), WriteText writes UTF-8 without one (store_string), Rename
    /// replaces its target. FailWrite, FailRename (by source), FailRemove and FailRead make those calls fail;
    /// ReadBack, when set, changes what ReadText returns (a store that reads back other bytes). Throws, when set,
    /// makes a call throw an IOException where it returns true for (op, path), op being "exists", "read" (ReadText,
    /// ReadBytes), "write", "rename" (by source), "remove" or "list": a store that lets an I/O error through, which
    /// IFileStore's contract (null or false) does not allow, so the guards must hold against it. Ops lists every call
    /// that changes a file, in order, also one that then fails or throws: "write <path>", "rename <from> <to>",
    /// "remove <path>".
    internal sealed class MemoryFiles : IFileStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        public readonly HashSet<string> FailWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRename = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRemove = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRead = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Ops = new List<string>();
        public Func<string, string, string> ReadBack;
        public Func<string, string, bool> Throws;

        public string Root => "memory";
        public string Abs(string userPath) => Root + "/" + Name(userPath);

        public bool Exists(string userPath)
        {
            ThrowIf("exists", userPath);
            return Files.ContainsKey(userPath);
        }

        public string ReadText(string userPath)
        {
            ThrowIf("read", userPath);
            if (FailRead.Contains(userPath) || !Files.TryGetValue(userPath, out byte[] b))
                return null;
            int skip = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            string text = Utf8.GetString(b, skip, b.Length - skip);
            return ReadBack != null ? ReadBack(userPath, text) : text;
        }

        public byte[] ReadBytes(string userPath)
        {
            ThrowIf("read", userPath);
            return !FailRead.Contains(userPath) && Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;
        }

        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Utf8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Ops.Add("write " + userPath);
            ThrowIf("write", userPath);
            if (FailWrite.Contains(userPath))
                return false;
            Files[userPath] = (byte[])data.Clone();
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            Ops.Add("rename " + fromUserPath + " " + toUserPath);
            ThrowIf("rename", fromUserPath);
            if (FailRename.Contains(fromUserPath) || !Files.TryGetValue(fromUserPath, out byte[] b))
                return false;
            Files.Remove(fromUserPath);
            Files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath)
        {
            Ops.Add("remove " + userPath);
            ThrowIf("remove", userPath);
            return !FailRemove.Contains(userPath) && Files.Remove(userPath);
        }

        public string[] List(string userDirPath)
        {
            ThrowIf("list", userDirPath);
            string dir = userDirPath.EndsWith("/", StringComparison.Ordinal) ? userDirPath : userDirPath + "/";
            var names = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(dir, StringComparison.Ordinal) && p.IndexOf('/', dir.Length) < 0)
                    names.Add(p.Substring(dir.Length));
            }
            return names.ToArray();
        }

        /// A copy of every file (path -> bytes), to compare after a step.
        public SortedDictionary<string, byte[]> Snapshot()
        {
            var copy = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in Files)
                copy[e.Key] = (byte[])e.Value.Clone();
            return copy;
        }

        public string Text(string userPath) => Utf8.GetString(Files[userPath]);

        void ThrowIf(string op, string userPath)
        {
            if (Throws != null && Throws(op, userPath))
                throw new IOException("test store: " + op + " " + userPath);
        }

        static string Name(string userPath) =>
            userPath.StartsWith("user://", StringComparison.Ordinal) ? userPath.Substring(7) : userPath;
    }

    /// The parts of the foundation lane's Godot runtime (GDict, GV, GodotJson, GStr, GMath, Pcg32) the save code runs
    /// on. While this branch has only the contract's stubs, a test that needs one is skipped with that reason
    /// (Ignore), and it runs as it is once that part is merged. Each test asks only for what its code uses, so a part
    /// merged before the others runs its tests at once: the foundation lane's GDict, GV, GodotJson and GStr came
    /// before its GMath and Pcg32, and with them the ReadJson, WriteJson and signed-dictionary proofs (NeedJson) and
    /// the profile (NeedProfile) run while the settings tests (Need: the settings sanitizer clamps with GMath) and
    /// RandomName's (NeedRng) wait. No Save test is skipped once all are merged. Only a stub
    /// (NotImplementedException) skips: a merged part that misbehaves fails its tests.
    internal static class Runtime
    {
        /// GDict and GodotJson: CarryOver.ReadJson, GameState.WriteJson, Guard's signed dictionaries.
        public static void NeedJson() => Need("GDict and GodotJson", ProbeJson);

        /// GDict, GV, GodotJson and GStr: GameState's profile (read, verified, migrated and sanitized with GV and
        /// GStr, signed and written). The profile half clamps without GMath, so it runs while GMath waits.
        public static void NeedProfile() => Need("GDict, GV, GodotJson and GStr", () =>
        {
            ProbeJson();
            GV.Int(GV.Float(GV.Str(1L)));
            GV.Truthy(new GDict());
            GStr.Substr(GStr.StripEdges(GStr.ToUpper(" probe ")), 0, 2);
            GStr.Format("%02d", 7L);
        });

        /// Godot's global random numbers (Pcg32.Global: seed(), pick_random, randi_range): GameState.RandomName.
        public static void NeedRng() => Need("Pcg32", () => Pcg32.Global.Randi());

        /// All four: GameState's settings (read, migrated with GV, sanitized with GMath, written).
        public static void Need() => Need("GDict, GV, GodotJson and GMath", () =>
        {
            ProbeJson();
            var probe = new GDict();
            GV.TypeOf(probe);
            GV.IsNum(1L);
            GV.Int(GV.Float(1L));
            GV.Str("probe");
            GV.Truthy(true);
            GMath.Clampi(GMath.Roundi(1.5), 0, 2);
            GMath.Clampf(1.0, 0.0, 2.0);
        });

        static void Need(string what, Action probe)
        {
            try
            {
                probe();
            }
            catch (NotImplementedException)
            {
                Assert.Ignore("waits for the foundation lane's " + what + " (contract stubs on this branch)");
            }
        }

        static void ProbeJson()
        {
            var probe = new GDict();
            probe["probe"] = 1L;
            GodotJson.Stringify(probe, "\t");
            GodotJson.ParseString("{}");
            GodotJson.TryParse("{}", out object _, out int _, out string _);
        }
    }
}
