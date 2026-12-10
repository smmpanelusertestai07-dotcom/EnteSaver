// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/SocialFakes.cs (NUnit; dotnet and Unity).
// The services NetChat uses (IFileStore, IClock, ILog: Godot's FileAccess / DirAccess, Time and print), set by hand.
// CATCH-UP foundation: its shared fakes (FakeClock, RecordingLog, MemoryFileStore) are merged since round 4, but in
// the test assembly WolfArena.Core.Tests, which this one (WolfArena.Net.Protocol.Tests) does not reference. Its asmdef
// and Dotnet csproj are not the social lane's, so the integrator decides on that reference. With it, these three go:
// FakeClock and RecordingLog as they are, and MemoryFileStore with its Throws hook counting the reads that
// NetChatFileTests checks (SocialFiles.Reads). MemoryFileStore also reads a file as Godot's get_as_text does (a NUL
// ends the text, bad UTF-8 as U+FFFD).
using System;
using System.Collections.Generic;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// Time.get_unix_time_from_system (and the game clocks) as the test sets them.
    internal sealed class SocialClock : IClock
    {
        public double UnixTime { get; set; }
        public long TicksUs { get; set; }
        public long TicksMs => TicksUs / 1000;
        public long UnixMs => (long)Math.Floor(UnixTime * 1000.0);
    }

    /// print / push_warning / push_error, kept in order as "print: ...", "warn: ...", "error: ...".
    internal sealed class SocialLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add("print: " + line);
        public void Warn(string line) => Lines.Add("warn: " + line);
        public void Error(string line) => Lines.Add("error: " + line);

        /// How many lines are exactly `line` ("print: ..." and so on).
        public int Count(string line)
        {
            int n = 0;
            foreach (string l in Lines)
            {
                if (string.Equals(l, line, StringComparison.Ordinal))
                    n++;
            }
            return n;
        }
    }

    /// user:// in memory, as Godot's FileAccess and DirAccess treat the saves: ReadText decodes UTF-8 and skips a byte
    /// order mark (Godot's String.parse_utf8 does), WriteText writes UTF-8 without one (store_string), Rename replaces
    /// its target. FailRead makes ReadText and ReadBytes fail (null, as a file that cannot be opened). Ops lists every
    /// call that changes a file, in order: "write <path>", "rename <from> <to>", "remove <path>"; Reads every path
    /// ReadText or ReadBytes was asked for, in order.
    internal sealed class SocialFiles : IFileStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRead = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Ops = new List<string>();
        public readonly List<string> Reads = new List<string>();

        public string Root => "memory";
        public string Abs(string userPath) => Root + "/" + Name(userPath);
        public bool Exists(string userPath) => Files.ContainsKey(userPath);

        public string ReadText(string userPath)
        {
            Reads.Add(userPath);
            if (FailRead.Contains(userPath) || !Files.TryGetValue(userPath, out byte[] b))
                return null;
            int skip = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            return Utf8.GetString(b, skip, b.Length - skip);
        }

        public byte[] ReadBytes(string userPath)
        {
            Reads.Add(userPath);
            return !FailRead.Contains(userPath) && Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;
        }

        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Utf8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Ops.Add("write " + userPath);
            Files[userPath] = (byte[])data.Clone();
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            Ops.Add("rename " + fromUserPath + " " + toUserPath);
            if (!Files.TryGetValue(fromUserPath, out byte[] b))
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

        /// The paths of the files there are now, sorted.
        public List<string> Paths() => new List<string>(Files.Keys);

        /// A file's bytes (a copy), null when there is no such file.
        public byte[] Bytes(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;

        /// A copy of every file (path -> bytes), to compare after a step.
        public SortedDictionary<string, byte[]> Snapshot()
        {
            var copy = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in Files)
                copy[e.Key] = (byte[])e.Value.Clone();
            return copy;
        }

        /// A file's text as Godot's test harness reads it (make_social.gd _user_text): its UTF-8 with a leading byte
        /// order mark kept as U+FEFF; null when there is no such file.
        public string Text(string userPath)
        {
            if (!Files.TryGetValue(userPath, out byte[] b))
                return null;
            bool bom = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
            return (bom ? "﻿" : "") + Utf8.GetString(b, bom ? 3 : 0, b.Length - (bom ? 3 : 0));
        }

        static string Name(string userPath) =>
            userPath.StartsWith("user://", StringComparison.Ordinal) ? userPath.Substring(7) : userPath;
    }
}
