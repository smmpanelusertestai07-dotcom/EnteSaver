// Data lane, tests only: what the platform tests (FileStoreTests, SnapshotTests, ClockAndLogTests) share: a fresh
// folder for each test, the Godot-made goldens (LoneWolfArena/Unity/Goldens), a log that keeps its lines, a clock that
// stands still and a store whose writes take their time.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.App.Tests
{
    internal static class PlatformTestKit
    {
        /// A new empty folder under the machine's temp folder (never the project, never a phone's files).
        public static string NewFolder()
        {
            string dir = Path.Combine(Path.GetTempPath(), "wolfarena-platform-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// Removes a folder NewFolder made (and only such a folder).
        public static void RemoveFolder(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Path.GetFileName(dir).StartsWith("wolfarena-platform-", StringComparison.Ordinal))
                return;
            FileJobs.Wait();                // (a file still on its way beside the picture)
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }

        /// LoneWolfArena/Unity/Goldens/<area>/<file>, parsed by the game's own GodotJson: the first folder up from
        /// the working folder (the project folder in Unity) or the test assembly's that has Goldens/.
        public static object Golden(string area, string file) =>
            GodotJson.ParseString(File.ReadAllText(GoldenPath(area, file), new UTF8Encoding(false, true)));

        /// The bytes of a golden file (a Godot-made save, put into a test's folder as the Godot game left it).
        public static byte[] GoldenBytes(string area, string file) => File.ReadAllBytes(GoldenPath(area, file));

        static string GoldenPath(string area, string file)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                if (string.IsNullOrEmpty(start))
                    continue;
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    string path = Path.Combine(d.FullName, "Goldens", area, file);
                    if (File.Exists(path))
                        return path;
                }
            }
            throw new FileNotFoundException("no Goldens/" + area + "/" + file + " above the working folder or the test assembly");
        }

        /// "61 fffd 1f600" -> the text of those code points.
        public static string CodePoints(string hex)
        {
            var text = new StringBuilder();
            foreach (string h in hex.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                text.Append(char.ConvertFromUtf32(Convert.ToInt32(h, 16)));
            return text.ToString();
        }

        /// A text's code points as "61 fffd 1f600" (the golden's spelling).
        public static string Hex(string text)
        {
            var parts = new List<string>();
            for (int i = 0; i < text.Length; i++)
            {
                int cp = char.ConvertToUtf32(text, i);
                if (cp > 0xFFFF)
                    i++;
                parts.Add(cp.ToString("x", System.Globalization.CultureInfo.InvariantCulture));
            }
            return string.Join(" ", parts);
        }

        public static byte[] Bytes(string hex)
        {
            var b = new byte[hex.Length / 2];
            for (int i = 0; i < b.Length; i++)
                b[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
            return b;
        }

        public static string HexBytes(byte[] b)
        {
            var s = new StringBuilder(b.Length * 2);
            foreach (byte x in b)
                s.Append(x.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return s.ToString();
        }

        /// Every file under dir (relative paths with '/', in code point order) and its bytes.
        public static SortedDictionary<string, byte[]> Files(string dir)
        {
            var all = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                all[f.Substring(dir.Length + 1).Replace('\\', '/')] = File.ReadAllBytes(f);
            return all;
        }

        public static void Put(string dir, string rel, string text) => Put(dir, rel, Encoding.UTF8.GetBytes(text));

        public static void Put(string dir, string rel, byte[] bytes)
        {
            string path = Path.Combine(dir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
        }
    }

    /// print / push_warning / push_error kept in order as "print: ...", "warn: ...", "error: ...".
    internal sealed class TestLines : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add("print: " + line);
        public void Warn(string line) => Lines.Add("warn: " + line);
        public void Error(string line) => Lines.Add("error: " + line);
    }

    /// A phone whose storage takes its time: `files` with writeMs before each write.
    internal sealed class SlowStore : IFileStore, IFileStoreLayer
    {
        readonly IFileStore files;
        readonly int writeMs;

        public SlowStore(IFileStore files, int writeMs)
        {
            this.files = files;
            this.writeMs = writeMs;
        }

        public IFileStore Inner => files;
        public string Root => files.Root;
        public string Abs(string userPath) => files.Abs(userPath);
        public bool Exists(string userPath) => files.Exists(userPath);
        public string ReadText(string userPath) => files.ReadText(userPath);
        public byte[] ReadBytes(string userPath) => files.ReadBytes(userPath);

        public bool WriteText(string userPath, string text)
        {
            Thread.Sleep(writeMs);
            return files.WriteText(userPath, text);
        }

        public bool WriteBytes(string userPath, byte[] data)
        {
            Thread.Sleep(writeMs);
            return files.WriteBytes(userPath, data);
        }

        public bool Rename(string fromUserPath, string toUserPath) => files.Rename(fromUserPath, toUserPath);
        public bool Remove(string userPath) => files.Remove(userPath);
        public string[] List(string userDirPath) => files.List(userDirPath);
    }

    /// A clock that stands where the test puts it.
    internal sealed class StillClock : IClock
    {
        public long TicksUs { get; set; }
        public long TicksMs => TicksUs / 1000;
        public double UnixTime { get; set; } = 1780000000.0;
        public long UnixMs => (long)(UnixTime * 1000.0);
    }
}
