// MemoryFileStore (the shared IFileStore fake) against Godot 4.7.2's user://: Goldens/Core/files.json (made by Godot
// itself with Goldens/Core/make_core.gd) step by step, each step's result, every file afterwards (hidden ones and
// those in sub folders too) and what Godot printed; then the fake's own levers (FailWrite, CutWrite, Throws...).
// FileStoreContract (below) is IFileStore's contract (Services.cs) as tests any store can run: the fake runs them
// here (MemoryFileStoreContractTests), the game's store (the data lane's FileStore) by subclassing it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class MemoryFileStoreTests
    {
        RecordingLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        static string Hex(byte[] b)
        {
            if (b == null) return null;
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append("0123456789abcdef"[x >> 4]).Append("0123456789abcdef"[x & 0xF]);
            return sb.ToString();
        }

        static byte[] Bytes(object node)
        {
            var list = (List<object>)node;
            var b = new byte[list.Count];
            for (int i = 0; i < b.Length; i++) b[i] = checked((byte)(long)list[i]);
            return b;
        }

        // Every file under the probe folder as "path=hex" lines, sorted by code point as Godot sorts (the golden's
        // "files").
        static List<string> State(MemoryFileStore store, string fs)
        {
            List<string> paths = store.PathsStarting(fs + "/");
            paths.Sort(MemoryFileStore.CompareCodePoints);
            var rows = new List<string>();
            foreach (string p in paths) rows.Add(p.Substring(fs.Length + 1) + "=" + Hex(store.Bytes(p)));
            return rows;
        }

        static List<string> GoldenState(object node)
        {
            var rows = new List<string>();
            foreach (object row in (List<object>)node)
            {
                var pair = (List<object>)row;
                rows.Add(Goldens.Text(pair[0]) + "=" + (string)pair[1]);
            }
            return rows;
        }

        [Test]
        public void GodotsUserFolderStepByStep()
        {
            Dictionary<string, object> golden = Goldens.Load("files.json");
            Assert.That((string)golden["pin"], Is.EqualTo("19eeff1"));
            string fs = (string)golden["fs"];
            var steps = (List<object>)golden["steps"];
            Assert.That(steps.Count, Is.EqualTo(Goldens.IndexCount("files.json")), "steps against index.json");
            var store = new MemoryFileStore();
            // (make_core.gd makes the probe folder first)
            Assert.That(store.MakeDir(fs), Is.True);
            var m = new Mismatches("files.json");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int n = 0, godotOnly = 0;
            foreach (object node in steps)
            {
                var st = (List<object>)node;
                string op = (string)st[0];
                string name = Goldens.Text(st[1]);
                string path = name.Length == 0 ? fs : fs + "/" + name;
                string label = n.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + op + " " + Goldens.Quote(name);
                seen.Add(op);
                log.Clear();
                object expected = st[3];
                switch (op)
                {
                    case "write":
                        m.Value(label, "opened", (bool)expected, store.WriteText(path, Goldens.Text(st[2])));
                        break;
                    case "write_bytes":
                        m.Value(label, "opened", (bool)expected, store.WriteBytes(path, Bytes(st[2])));
                        break;
                    case "read":
                        m.Text(label, "text", expected == null ? null : Goldens.Text(expected), store.ReadText(path));
                        break;
                    case "read_bytes":
                        m.Text(label, "bytes", (string)expected, Hex(store.ReadBytes(path)));
                        break;
                    case "exists":
                        m.Value(label, "exists", (bool)expected, store.Exists(path));
                        break;
                    case "rename":
                        // (Godot's Error code: 0 OK, 1 FAILED)
                        m.Value(label, "ok", (long)expected == 0L, store.Rename(path, fs + "/" + Goldens.Text(st[2])));
                        break;
                    case "remove":
                        m.Value(label, "ok", (long)expected == 0L, store.Remove(path));
                        break;
                    case "make_dir":
                        m.Value(label, "ok", (long)expected == 0L, store.MakeDir(path));
                        break;
                    case "list":
                    {
                        var want = new List<string>();
                        foreach (object x in (List<object>)expected) want.Add(Goldens.Text(x));
                        m.Log(label, "names", want, new List<string>(store.List(path)));
                        break;
                    }
                    default:
                        Assert.Fail("files.json has a step this test does not know: " + op);
                        break;
                }
                List<string> godotLog = Goldens.Log(st[5]);
                if (op == "list" && godotLog.Count == 1 && godotLog[0] == "Couldn't open directory at path \"" + path + "\".")
                {
                    // Godot prints this for a folder that is not there; IFileStore's contract (as the game's store)
                    // gives none and logs nothing there.
                    godotLog.Clear();
                    godotOnly++;
                }
                m.Log(label, "log", godotLog, log.TakeProblems());
                m.Log(label, "files", GoldenState(st[4]), State(store, fs));
                n++;
            }
            Assert.That(seen, Is.EquivalentTo(new[] { "write", "write_bytes", "read", "read_bytes", "exists", "rename", "remove", "make_dir", "list" }));
            Assert.That(godotOnly, Is.EqualTo(1), "the one step where Godot logs and the contract does not (a missing folder's list)");
            m.AssertNone(n);
        }

        // --- the fake's own levers -----------------------------------------------------------------------------

        [Test]
        public void TextIsUtf8WithoutABomAndReadsAsGodotsGetAsText()
        {
            var store = new MemoryFileStore();
            Assert.That(store.WriteText("user://a.json", "{\"n\":\"é\"}"), Is.True);
            Assert.That(Hex(store.Bytes("user://a.json")), Is.EqualTo("7b226e223a22c3a9227d"));
            store.Files["user://bom.json"] = new byte[] { 0xEF, 0xBB, 0xBF, 0x7B, 0x7D };
            Assert.That(store.ReadText("user://bom.json"), Is.EqualTo("{}"));
            // Text() is the file as it is: the byte order mark stays (U+FEFF), a missing file is null
            Assert.That(store.Text("user://bom.json"), Is.EqualTo("﻿{}"));
            Assert.That(store.Text("user://none.json"), Is.Null);
            Assert.That(store.ReadText("user://none.json"), Is.Null);
            Assert.That(store.ReadBytes("user://none.json"), Is.Null);
            // what ReadBytes gives and WriteBytes takes are copies, as a disk's would be
            byte[] got = store.ReadBytes("user://a.json");
            got[0] = 0;
            Assert.That(store.Files["user://a.json"][0], Is.EqualTo((byte)0x7B));
            var data = new byte[] { 1, 2, 3 };
            store.WriteBytes("user://b.bin", data);
            data[0] = 9;
            Assert.That(Hex(store.Bytes("user://b.bin")), Is.EqualTo("010203"));
            Assert.That(log.Problems, Is.Empty);
        }

        [Test]
        public void RootAbsAndPaths()
        {
            var store = new MemoryFileStore();
            Assert.That(store.Root, Is.EqualTo("memory"));
            Assert.That(store.Abs("user://profile.json"), Is.EqualTo("memory/profile.json"));
            store.Root = "/data/user/0/com.lonewolf.arena/files";
            Assert.That(store.Abs("user://profile.json"), Is.EqualTo("/data/user/0/com.lonewolf.arena/files/profile.json"));
            store.WriteText("user://b.json", "b");
            store.WriteText("user://a.json", "a");
            store.WriteText("user://a.json.bak", "a");
            Assert.That(store.Paths(), Is.EqualTo(new[] { "user://a.json", "user://a.json.bak", "user://b.json" }));
            Assert.That(store.PathsStarting("user://a."), Is.EqualTo(new[] { "user://a.json", "user://a.json.bak" }));
            SortedDictionary<string, byte[]> snap = store.Snapshot();
            store.Files["user://a.json"][0] = (byte)'z';
            Assert.That(snap["user://a.json"][0], Is.EqualTo((byte)'a'), "a snapshot is a copy");
        }

        [Test]
        public void Folders()
        {
            var store = new MemoryFileStore();
            // a file goes only into a folder there is (FileAccess.open fails, quietly, as Godot's does)
            Assert.That(store.WriteText("user://chats/a.json", "{}"), Is.False);
            Assert.That(store.Exists("user://chats/a.json"), Is.False);
            Assert.That(store.MakeDir("user://chats"), Is.True);
            Assert.That(store.MakeDir("user://chats"), Is.False, "it is there already");
            Assert.That(store.MakeDir("user://chats/../x"), Is.False, "a refused path");
            Assert.That(store.WriteText("user://chats/a.json", "{}"), Is.True);
            Assert.That(store.List("user://"), Is.Empty, "a folder is not a file");
            Assert.That(store.List("user://chats"), Is.EqualTo(new[] { "a.json" }));
            Assert.That(store.List("user://chats/"), Is.EqualTo(new[] { "a.json" }));
            // a folder is never removed (IFileStore: files only; Godot would remove an empty one)
            Assert.That(store.Remove("user://chats"), Is.False);
            Assert.That(store.Remove("user://chats/a.json"), Is.True);
            Assert.That(store.Remove("user://chats"), Is.False, "an empty folder stays");
            Assert.That(store.Folders, Does.Contain("user://chats"));
            Assert.That(store.List("user://chats"), Is.Empty);
            Assert.That(store.List("user://none"), Is.Empty, "a folder that is not there");
            Assert.That(log.Problems, Is.Empty, "and nothing is logged (Godot prints an error there; the contract does not)");
            // a file put in Files by a test makes its folder
            store.Files["user://logs/x.log"] = new byte[0];
            Assert.That(store.List("user://logs"), Is.EqualTo(new[] { "x.log" }));
            // a rename into a folder there is not fails, and onto a folder too
            store.WriteText("user://a.txt", "a");
            Assert.That(store.Rename("user://a.txt", "user://nowhere/a.txt"), Is.False);
            Assert.That(store.Rename("user://a.txt", "user://logs"), Is.False);
            Assert.That(store.Rename("user://logs", "user://logs2"), Is.False, "only files are renamed here");
            Assert.That(store.Text("user://a.txt"), Is.EqualTo("a"));
            Assert.That(log.Problems, Is.Empty);
        }

        [Test]
        public void ListSortsByCodePointAndLeavesHiddenFilesOut()
        {
            var store = new MemoryFileStore();
            // U+FF5E (a fullwidth tilde) sorts before U+1F600 by code point, after it by UTF-16 unit
            foreach (string name in new[] { "b", "B", "～", "\U0001F600", "a.json", ".hidden", "10", "9" })
                store.WriteText("user://" + name, "x");
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "10", "9", "B", "a.json", "b", "～", "\U0001F600" }));
            Assert.That(store.Exists("user://.hidden"), Is.True);
        }

        [Test]
        public void FailuresAndOpsAsTheLanesUseThem()
        {
            var store = new MemoryFileStore();
            store.WriteText("user://p.json", "one");
            store.FailWrite.Add("user://p.json.tmp");
            Assert.That(store.WriteText("user://p.json.tmp", "two"), Is.False);
            Assert.That(store.Exists("user://p.json.tmp"), Is.False);
            store.FailRename.Add("user://p.json");
            Assert.That(store.Rename("user://p.json", "user://p.json.bak"), Is.False);
            store.FailRename.Clear();
            store.FailRead.Add("user://p.json");
            Assert.That(store.ReadText("user://p.json"), Is.Null);
            Assert.That(store.ReadBytes("user://p.json"), Is.Null);
            Assert.That(store.Exists("user://p.json"), Is.True, "a file that cannot be read is still there");
            store.FailRead.Clear();
            // CutWrite keeps the first half and says it worked
            store.CutWrite.Add("user://cut.json");
            Assert.That(store.WriteText("user://cut.json", "abcdef"), Is.True);
            Assert.That(store.Text("user://cut.json"), Is.EqualTo("abc"));
            // ReadBack changes what ReadText gives (not ReadBytes)
            store.ReadBack = (path, text) => path == "user://p.json" ? text + "!" : text;
            Assert.That(store.ReadText("user://p.json"), Is.EqualTo("one!"));
            Assert.That(Encoding.UTF8.GetString(store.ReadBytes("user://p.json")), Is.EqualTo("one"));
            store.ReadBack = null;
            // Throws: an I/O error where IFileStore's contract has none (the code under test must hold)
            store.Throws = (op, path) => op == "rename" && path == "user://p.json";
            Assert.Throws<IOException>(() => store.Rename("user://p.json", "user://q.json"));
            store.Throws = (op, path) => op == "list";
            Assert.Throws<IOException>(() => store.List("user://"));
            store.Throws = null;
            // rename replaces its target; renaming a file to itself changes nothing; a missing one fails
            store.WriteText("user://q.json", "old");
            Assert.That(store.Rename("user://p.json", "user://q.json"), Is.True);
            Assert.That(store.Text("user://q.json"), Is.EqualTo("one"));
            Assert.That(store.Rename("user://q.json", "user://q.json"), Is.True);
            Assert.That(store.Rename("user://p.json", "user://r.json"), Is.False);
            Assert.That(store.Remove("user://p.json"), Is.False);
            Assert.That(store.Ops, Is.EqualTo(new[]
            {
                "write user://p.json", "write user://p.json.tmp", "rename user://p.json user://p.json.bak",
                "write user://cut.json", "rename user://p.json user://q.json", "write user://q.json",
                "rename user://p.json user://q.json", "rename user://q.json user://q.json",
                "rename user://p.json user://r.json", "remove user://p.json",
            }));
            Assert.That(log.Problems, Is.Empty);
        }

        [Test]
        public void PathsAreKeptPlainAndOpsAsGiven()
        {
            var store = new MemoryFileStore();
            Assert.That(MemoryFileStore.Plain("user://a//./b.json"), Is.EqualTo("user://a/b.json"));
            Assert.That(MemoryFileStore.Plain("user://a\\b.json"), Is.EqualTo("user://a/b.json"));
            Assert.That(MemoryFileStore.Plain("user://x/"), Is.EqualTo("user://x"));
            Assert.That(MemoryFileStore.Plain("user://"), Is.EqualTo("user://"));
            Assert.That(MemoryFileStore.Plain("user://a/../b"), Is.Null);
            Assert.That(MemoryFileStore.Plain("res://a"), Is.Null);
            Assert.That(MemoryFileStore.Plain(null), Is.Null);
            Assert.That(store.WriteText("user://./p.json", "p"), Is.True);
            Assert.That(store.Paths(), Is.EqualTo(new[] { "user://p.json" }), "Files keeps the plain path");
            Assert.That(store.WriteText(null, "x"), Is.False);
            Assert.That(store.WriteText("user://n.txt", null), Is.False, "a null text writes nothing");
            Assert.That(store.Ops, Is.EqualTo(new[] { "write user://./p.json", "write ", "write user://n.txt" }), "Ops as the calls gave them");
            Assert.That(store.Paths(), Is.EqualTo(new[] { "user://p.json" }));
        }
    }

    /// IFileStore's contract (Services.cs) as tests that any store runs: a subclass gives the store (Make) and makes
    /// a folder in it (MakeFolder: IFileStore makes none). MemoryFileStoreContractTests runs them on the tests' fake;
    /// the game's store (the data lane's WolfArena.App.FileStore, on a folder of its own) can run them the same way.
    public abstract class FileStoreContract
    {
        /// What the store logs (also registered in Services, where GodotLog writes).
        protected RecordingLog Log { get; private set; }

        /// A new, empty store that logs to log.
        protected abstract IFileStore Make(RecordingLog log);

        /// Makes the folder userDir (a plain user:// path) in the store.
        protected abstract void MakeFolder(IFileStore store, string userDir);

        IFileStore store;

        [SetUp]
        public void SetUpStore()
        {
            Log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(Log);
            store = Make(Log);
        }

        [TearDown]
        public void TearDownStore() => Services.Reset();

        static string Hex(byte[] b)
        {
            if (b == null) return null;
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append("0123456789abcdef"[x >> 4]).Append("0123456789abcdef"[x & 0xF]);
            return sb.ToString();
        }

        [Test]
        public void AWriteReplacesTheWholeFileAsUtf8WithoutABom()
        {
            Assert.That(store.WriteText("user://a.json", "{\"n\":\"\u00e9\U0001F600\"}"), Is.True);
            Assert.That(Hex(store.ReadBytes("user://a.json")), Is.EqualTo("7b226e223a22c3a9f09f9880227d"));
            Assert.That(store.WriteText("user://a.json", "1"), Is.True);
            Assert.That(Hex(store.ReadBytes("user://a.json")), Is.EqualTo("31"), "replaced whole, not over the start");
            Assert.That(store.WriteBytes("user://a.json", new byte[0]), Is.True);
            Assert.That(store.ReadText("user://a.json"), Is.EqualTo(""));
            Assert.That(store.Exists("user://a.json"), Is.True, "an empty file is a file");
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "a.json" }), "and a write leaves no other file");
        }

        [Test]
        public void ReadTextIsGodotsGetFileAsString()
        {
            store.WriteBytes("user://bom.txt", new byte[] { 0xEF, 0xBB, 0xBF, (byte)'x' });
            store.WriteBytes("user://nul.txt", new byte[] { (byte)'a', 0, (byte)'b' });
            store.WriteBytes("user://bad.txt", new byte[] { (byte)'a', 0xFF, (byte)'b', 0xC3 });
            Assert.That(store.ReadText("user://bom.txt"), Is.EqualTo("x"), "a byte order mark is skipped");
            Assert.That(store.ReadText("user://nul.txt"), Is.EqualTo("a"), "a NUL byte ends the text");
            Assert.That(Hex(store.ReadBytes("user://nul.txt")), Is.EqualTo("610062"));
            Assert.That(store.ReadText("user://bad.txt"), Is.EqualTo("a\uFFFDb\uFFFD"), "bad UTF-8 as U+FFFD");
            Assert.That(store.ReadText("user://none.txt"), Is.Null);
            Assert.That(store.ReadBytes("user://none.txt"), Is.Null);
            Assert.That(Log.Problems, Is.Empty);
        }

        [Test]
        public void ANullTextOrNullBytesWriteNothing()
        {
            Assert.That(store.WriteText("user://n.txt", null), Is.False);
            Assert.That(store.WriteBytes("user://n.bin", null), Is.False);
            Assert.That(store.Exists("user://n.txt") || store.Exists("user://n.bin"), Is.False, "no empty file is made");
            store.WriteText("user://k.txt", "kept");
            Assert.That(store.WriteText("user://k.txt", null), Is.False);
            Assert.That(store.WriteBytes("user://k.txt", null), Is.False);
            Assert.That(store.ReadText("user://k.txt"), Is.EqualTo("kept"), "the file is left as it was");
        }

        [Test]
        public void AFileGoesOnlyIntoAFolderThereIsAndNeverOntoAFolder()
        {
            Assert.That(store.WriteText("user://sub/a.txt", "a"), Is.False, "its folder is not there");
            Assert.That(store.Exists("user://sub/a.txt"), Is.False);
            MakeFolder(store, "user://sub");
            Assert.That(store.WriteText("user://sub/a.txt", "a"), Is.True);
            Assert.That(store.WriteText("user://sub", "x"), Is.False, "onto a folder");
            Assert.That(store.WriteBytes("user://sub/", new byte[] { 1 }), Is.False, "onto a folder");
            Assert.That(store.WriteText("user://", "x"), Is.False, "user:// is the folder");
            Assert.That(store.Exists("user://sub"), Is.False, "a folder is not a file");
            Assert.That(store.ReadText("user://sub"), Is.Null);
            Assert.That(store.ReadBytes("user://sub"), Is.Null);
            Assert.That(store.Exists("user://"), Is.False);
            Assert.That(store.ReadText("user://sub/a.txt"), Is.EqualTo("a"));
        }

        [Test]
        public void RenameReplacesItsTarget()
        {
            MakeFolder(store, "user://sub");
            store.WriteText("user://a.txt", "one");
            store.WriteText("user://b.txt", "two");
            Assert.That(store.Rename("user://a.txt", "user://b.txt"), Is.True);
            Assert.That(store.Exists("user://a.txt"), Is.False);
            Assert.That(store.ReadText("user://b.txt"), Is.EqualTo("one"));
            Assert.That(store.Rename("user://b.txt", "user://b.txt"), Is.True, "a file renamed to itself");
            Assert.That(store.ReadText("user://b.txt"), Is.EqualTo("one"));
            Assert.That(store.Rename("user://missing.txt", "user://c.txt"), Is.False, "a source that is not there");
            Assert.That(store.Rename("user://missing.txt", "user://missing.txt"), Is.False);
            Assert.That(store.Rename("user://sub", "user://sub2"), Is.False, "a folder is not renamed");
            Assert.That(store.Rename("user://b.txt", "user://sub"), Is.False, "onto a folder");
            Assert.That(store.Rename("user://b.txt", "user://nowhere/b.txt"), Is.False, "into a folder that is not there");
            Assert.That(store.Rename("user://b.txt", "user://sub/b.txt"), Is.True);
            Assert.That(store.ReadText("user://sub/b.txt"), Is.EqualTo("one"));
            Assert.That(store.List("user://"), Is.Empty);
            Assert.That(store.List("user://sub"), Is.EqualTo(new[] { "b.txt" }));
        }

        [Test]
        public void RemoveRemovesFilesOnly()
        {
            MakeFolder(store, "user://sub");
            store.WriteText("user://sub/a.txt", "a");
            Assert.That(store.Remove("user://sub"), Is.False, "a folder with a file in it");
            Assert.That(store.Remove("user://sub/a.txt"), Is.True);
            Assert.That(store.Exists("user://sub/a.txt"), Is.False);
            Assert.That(store.Remove("user://sub/a.txt"), Is.False, "it is gone");
            Assert.That(store.Remove("user://sub"), Is.False, "an empty folder too: folders are never removed");
            Assert.That(store.WriteText("user://sub/b.txt", "b"), Is.True, "the folder is still there");
            Assert.That(store.Remove("user://"), Is.False);
        }

        [Test]
        public void ListGivesFileNamesInCodePointOrderAndNoneForAMissingFolder()
        {
            // U+FF5E (a fullwidth tilde) sorts before U+1F600 by code point, after it by UTF-16 unit; names that
            // differ in case only are left out (a disk may not tell them apart)
            foreach (string name in new[] { "c", "B.txt", "\uFF5E", "\U0001F600", "a.json", ".hidden", "10", "9" })
                Assert.That(store.WriteText("user://" + name, "x"), Is.True, name);
            MakeFolder(store, "user://sub");
            store.WriteText("user://sub/s.txt", "s");
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "10", "9", "B.txt", "a.json", "c", "\uFF5E", "\U0001F600" }),
                "no folders, no hidden names");
            Assert.That(store.Exists("user://.hidden"), Is.True, "a hidden file is a file");
            Assert.That(store.List("user://sub"), Is.EqualTo(new[] { "s.txt" }));
            Assert.That(store.List("user://sub/"), Is.EqualTo(new[] { "s.txt" }));
            Assert.That(store.List("user://none"), Is.Empty);
            Assert.That(store.List("user://a.json"), Is.Empty, "a file is not a folder");
            Assert.That(Log.Problems, Is.Empty, "a missing folder logs nothing");
        }

        [Test]
        public void PathsArePlainUserPaths()
        {
            MakeFolder(store, "user://sub");
            Assert.That(store.WriteText("user://sub//./a.txt", "a"), Is.True);
            Assert.That(store.ReadText("user://sub/a.txt"), Is.EqualTo("a"), "empty and \".\" parts are dropped");
            Assert.That(store.ReadText("user://sub\\a.txt"), Is.EqualTo("a"), "'\\' reads as '/'");
            Assert.That(store.Exists("user://./sub/a.txt"), Is.True);
            Assert.That(store.Rename("user://sub\\a.txt", "user://./b.txt"), Is.True);
            Assert.That(store.ReadText("user://b.txt"), Is.EqualTo("a"));
            Assert.That(store.List("user://./sub//"), Is.Empty);
            Assert.That(store.List("user:///"), Is.EqualTo(new[] { "b.txt" }));
            Assert.That(store.Remove("user:///b.txt"), Is.True);
            // refused: not user://, a ".." part, null; nothing is touched and nothing throws
            store.WriteText("user://k.txt", "k");
            foreach (string bad in new[] { "user://sub/../k.txt", "user://../k.txt", "res://k.txt", "k.txt", "/k.txt", "", null })
            {
                string label = bad ?? "null";
                Assert.That(store.Exists(bad), Is.False, label);
                Assert.That(store.ReadText(bad), Is.Null, label);
                Assert.That(store.ReadBytes(bad), Is.Null, label);
                Assert.That(store.WriteText(bad, "x"), Is.False, label);
                Assert.That(store.WriteBytes(bad, new byte[] { 1 }), Is.False, label);
                Assert.That(store.Rename(bad, "user://r.txt"), Is.False, label);
                Assert.That(store.Rename("user://k.txt", bad), Is.False, label);
                Assert.That(store.Remove(bad), Is.False, label);
                Assert.That(store.List(bad), Is.Empty, label);
            }
            Assert.That(store.ReadText("user://k.txt"), Is.EqualTo("k"));
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "k.txt" }));
        }

        [Test]
        public void AbsPutsAUserPathBelowRoot()
        {
            Assert.That(store.Abs("user://a.json"), Is.EqualTo(store.Root + "/a.json"));
            Assert.That(store.Abs("user://sub/a.json"), Is.EqualTo(store.Root + "/sub/a.json"));
            Assert.That(store.Abs("user://"), Is.EqualTo(store.Root + "/"));
            Assert.That(store.Abs("res://a.json"), Is.EqualTo("res://a.json"), "any other path as it is");
            Assert.That(store.Abs(null), Is.Null);
        }
    }

    [TestFixture]
    [Category("Golden")]
    public sealed class MemoryFileStoreContractTests : FileStoreContract
    {
        protected override IFileStore Make(RecordingLog log) => new MemoryFileStore();

        protected override void MakeFolder(IFileStore store, string userDir) =>
            Assert.That(((MemoryFileStore)store).MakeDir(userDir), Is.True, "MakeDir " + userDir);
    }
}
