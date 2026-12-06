// Relay lane, tests only: the services Cloud's identity uses, set by hand (Godot's Time, user://, print and
// push_error, DeviceRestore and the scene tree). In the relay tests' own namespace: the social lane's tests share
// this assembly and keep their fakes in theirs.
using System;
using System.Collections.Generic;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// Time.get_ticks_usec / get_unix_time_from_system as the test sets them.
    internal sealed class FakeClock : IClock
    {
        public long TicksUs { get; set; }
        public double UnixTime { get; set; } = 1764950400.0;     // 5 Dec 2025, 16:00 UTC: any fixed time will do
        public long TicksMs => TicksUs / 1000;
        public long UnixMs => (long)(UnixTime * 1000.0);
    }

    /// print / push_warning / push_error, kept in order as "print: ...", "warn: ...", "error: ...".
    internal sealed class RecordingLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add("print: " + line);
        public void Warn(string line) => Lines.Add("warn: " + line);
        public void Error(string line) => Lines.Add("error: " + line);

        /// The lines that start with `start` (after their "print: " / "warn: " / "error: ").
        public List<string> Starting(string start)
        {
            var found = new List<string>();
            foreach (string l in Lines)
            {
                if (l.Substring(l.IndexOf(": ", StringComparison.Ordinal) + 2).StartsWith(start, StringComparison.Ordinal))
                    found.Add(l);
            }
            return found;
        }
    }

    /// user:// in memory. ReadBytes gives a copy; WriteBytes keeps a copy (as a disk would). FailWrite and FailRead
    /// make those calls fail for a path, FailRename a rename from it; CutWrite keeps only the first half of what is
    /// written to a path and says it worked (a write cut short that nobody noticed). Ops lists every call that
    /// changes a file, in order: "write <path>", "rename <from> <to>", "remove <path>".
    internal sealed class MemoryFileStore : IFileStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        public readonly HashSet<string> FailWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRead = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRename = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> CutWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Ops = new List<string>();

        public string Root => "memory";
        public string Abs(string userPath) => Root + "/" + Name(userPath);
        public bool Exists(string userPath) => Files.ContainsKey(userPath);

        public string ReadText(string userPath)
        {
            byte[] b = ReadBytes(userPath);
            return b == null ? null : Utf8.GetString(b);
        }

        public byte[] ReadBytes(string userPath) =>
            !FailRead.Contains(userPath) && Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;

        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Utf8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Ops.Add("write " + userPath);
            if (FailWrite.Contains(userPath))
                return false;
            byte[] kept = (byte[])data.Clone();
            if (CutWrite.Contains(userPath))
                Array.Resize(ref kept, kept.Length / 2);
            Files[userPath] = kept;
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            Ops.Add("rename " + fromUserPath + " " + toUserPath);
            if (FailRename.Contains(fromUserPath) || !Files.TryGetValue(fromUserPath, out byte[] b))
                return false;
            Files.Remove(fromUserPath);
            Files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath)
        {
            Ops.Add("remove " + userPath);
            return Files.Remove(userPath);
        }

        public string[] List(string userDirPath)
        {
            string dir = userDirPath.EndsWith("/", StringComparison.Ordinal) ? userDirPath : userDirPath + "/";
            var names = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(dir, StringComparison.Ordinal) && p.IndexOf('/', dir.Length) < 0)
                    names.Add(p.Substring(dir.Length));
            }
            return names.ToArray();
        }

        /// The paths that start with `start`, in ordinal order.
        public List<string> PathsStarting(string start)
        {
            var found = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(start, StringComparison.Ordinal))
                    found.Add(p);
            }
            return found;
        }

        static string Name(string userPath) =>
            userPath.StartsWith("user://", StringComparison.Ordinal) ? userPath.Substring(7) : userPath;
    }

    /// DeviceRestore as Cloud's identity sees it (IRestoreLink): busy() as the test sets it, take_copy() gives Copy
    /// once. Calls lists what Cloud called, in order ("busy" is not listed: Cloud asks it every frame).
    internal sealed class FakeRestoreLink : IRestoreLink
    {
        public bool BusyNow;
        public GDict Copy = new GDict();
        public readonly List<string> Calls = new List<string>();
        public ICloudLink LookupBy;
        public GDict AppliedFields, AppliedProfile;
        public bool AppliedLook;
        public string SettledId;
        public GDict SettledCopy;
        public int Ticks;

        public bool Enabled() => true;
        public bool Busy() => BusyNow;

        public void BeginLookup(ICloudLink cloud)
        {
            Calls.Add("begin_lookup");
            LookupBy = cloud;
        }

        public GDict TakeCopy()
        {
            Calls.Add("take_copy");
            GDict f = Copy;
            Copy = new GDict();
            return f;
        }

        public void Apply(GDict fields, GDict profile, bool look = true)
        {
            Calls.Add("apply");
            AppliedFields = fields;
            AppliedProfile = profile;
            AppliedLook = look;
        }

        public void Settled(string id, GDict copy = null)
        {
            Calls.Add("settled");
            SettledId = id;
            SettledCopy = copy;
        }

        public void Tick(double delta, ICloudLink cloud) => Ticks++;
        public void Stop() => Calls.Add("stop");
        public void Reset() => Calls.Add("reset");
        public void Forget(ICloudLink cloud, Action<bool> done) => Calls.Add("forget");
        public void SendOwed() => Calls.Add("send_owed");
        public List<string> GoneIds() => new List<string>();
    }

    /// The scene on screen (get_tree().current_scene), and the lobby loads asked for (Game.goto_lobby).
    internal sealed class FakeSceneFlow : ISceneFlow
    {
        public string Current { get; set; } = SceneNames.Lobby;
        public int LobbyLoads;
        public void GotoLogin() { }
        public void GotoLobby() => LobbyLoads++;
        public void GotoArena() { }
        public void GotoHudEditor() { }
    }
}
