// Data lane: the FileStore (Scripts/App/Platform/FileStore.cs) reads, writes, lists and renames the Godot game's
// files as Godot 4.7.2's FileAccess and DirAccess do (Goldens/Save/filestore.json, made by make_filestore.gd), and
// game.gd's safe save and PLAN 2.5b's quarantine work on a real folder through it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class FileStoreTests
    {
        string dir;
        TestLines log;
        FileStore store;

        [SetUp]
        public void MakeFolder()
        {
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            store = new FileStore(dir, log);
            CarryOver.ResetForTests();
        }

        [TearDown]
        public void RemoveFolder()
        {
            CarryOver.ResetForTests();
            PlatformTestKit.RemoveFolder(dir);
        }

        static GDict Golden => (GDict)PlatformTestKit.Golden("Save", "filestore.json");

        [Test]
        public void EveryTextReadsAsGodotReadsIt()
        {
            // FileAccess.get_file_as_string on 1236 files: whole texts, a byte order mark, carriage returns, a NUL that
            // ends the text (a file whose end a crash filled with zeros), and every kind of broken UTF-8.
            var reads = (List<object>)Golden["reads"];
            Assert.That(reads.Count, Is.GreaterThan(1200));
            var wrong = new List<string>();
            foreach (object o in reads)
            {
                var c = (GDict)o;
                string name = (string)c["name"];
                byte[] bytes = PlatformTestKit.Bytes((string)c["in"]);
                string path = "user://read_" + name + ".json";
                File.WriteAllBytes(Path.Combine(dir, "read_" + name + ".json"), bytes);
                string got = store.ReadText(path);
                if (got == null || PlatformTestKit.Hex(got) != (string)c["out"])
                    wrong.Add(name + ": " + c["in"] + " read as [" + (got == null ? "null" : PlatformTestKit.Hex(got)) + "], Godot [" + c["out"] + "]");
                Assert.That(store.ReadBytes(path), Is.EqualTo(bytes), name + ": the bytes as they are");
            }
            Assert.That(wrong, Is.Empty);
        }

        [Test]
        public void EveryTextIsWrittenAsGodotWritesIt()
        {
            // FileAccess.open(WRITE) + store_string: UTF-8 without a byte order mark, nothing added.
            foreach (object o in (List<object>)Golden["writes"])
            {
                var c = (GDict)o;
                string name = (string)c["name"];
                string path = "user://write_" + name + ".json";
                Assert.That(store.WriteText(path, PlatformTestKit.CodePoints((string)c["text"])), Is.True, name);
                Assert.That(PlatformTestKit.HexBytes(File.ReadAllBytes(Path.Combine(dir, "write_" + name + ".json"))),
                    Is.EqualTo((string)c["bytes"]), name);
            }
        }

        [Test]
        public void FilesAreListedFoundAndRenamedAsGodotDoes()
        {
            var folder = (GDict)Golden["folder"];
            Directory.CreateDirectory(Path.Combine(dir, "folder", "sub"));
            foreach (object n in (List<object>)folder["written"])
                Assert.That(store.WriteText("user://folder/" + n, (string)n), Is.True, (string)n);
            // DirAccess.get_files_at: code point order, no folders, no hidden names.
            Assert.That(store.List("user://folder"), Is.EqualTo(((List<object>)folder["get_files_at"]).ConvertAll(x => (string)x)));
            Assert.That(store.List("user://folder/"), Is.EqualTo(store.List("user://folder")));
            Assert.That(store.Exists("user://folder/sub"), Is.EqualTo((bool)folder["file_exists_on_a_folder"]), "file_exists on a folder");
            Assert.That(store.List("user://folder/missing"), Is.Empty);
            Assert.That(((List<object>)folder["get_files_at_missing"]).Count, Is.Zero);
            // rename_absolute over a file replaces it; from a missing file it fails.
            Assert.That(store.Rename("user://folder/a.json", "user://folder/b.json"), Is.EqualTo(Convert.ToDouble(folder["rename_over_a_file"]) == 0.0));
            Assert.That(store.ReadText("user://folder/b.json"), Is.EqualTo((string)folder["text_after_rename"]));
            Assert.That(store.Exists("user://folder/a.json"), Is.EqualTo((bool)folder["source_left_after_rename"]));
            Assert.That(store.Rename("user://folder/missing.json", "user://folder/b.json"), Is.EqualTo(Convert.ToDouble(folder["rename_from_missing"]) == 0.0));
            // FileAccess.open(WRITE) in a missing folder fails (no folder is made).
            Assert.That(store.WriteText("user://folder/missing/x.json", "{}"), Is.EqualTo((bool)folder["open_write_in_missing_folder"]));
            Assert.That(Directory.Exists(Path.Combine(dir, "folder", "missing")), Is.False);
        }

        [Test]
        public void UserPathsStayInTheFilesFolder()
        {
            Assert.That(store.Root, Is.EqualTo(Path.GetFullPath(dir)));
            Assert.That(store.Abs("user://settings.json"), Is.EqualTo(store.Root + "/settings.json"));
            Assert.That(store.Abs("user://"), Is.EqualTo(store.Root + "/"));
            Assert.That(store.Abs("res://x.json"), Is.EqualTo("res://x.json"), "globalize_path leaves other paths");
            string outside = Path.Combine(Path.GetDirectoryName(store.Root), Path.GetFileName(store.Root) + "-outside.json");
            try
            {
                File.WriteAllText(outside, "{}");
                string up = "user://../" + Path.GetFileName(outside);
                Assert.That(store.Exists(up), Is.False);
                Assert.That(store.ReadText(up), Is.Null);
                Assert.That(store.ReadBytes(up), Is.Null);
                Assert.That(store.WriteText(up, "x"), Is.False);
                Assert.That(store.Remove(up), Is.False);
                Assert.That(store.Rename(up, "user://in.json"), Is.False);
                Assert.That(File.ReadAllText(outside), Is.EqualTo("{}"), "nothing outside the files folder is touched");
                Assert.That(store.WriteText(outside, "x"), Is.False, "an absolute path is not user://");
                Assert.That(store.WriteText("settings.json", "x"), Is.False, "nor is a bare name");
                Assert.That(File.Exists(Path.Combine(dir, "in.json")), Is.False);
                Assert.That(log.Lines, Has.Count.EqualTo(5).And.All.StartWith("error: [FileStore] refused: "), "each refused write is a port bug: logged");
                Assert.That(log.Lines[4], Is.EqualTo("error: [FileStore] refused: write settings.json (not a path inside user://)"));
            }
            finally
            {
                File.Delete(outside);
            }
            // fix_path: '\' is '/', and "." and empty parts drop out.
            Directory.CreateDirectory(Path.Combine(dir, "a"));
            Assert.That(store.WriteText("user://./a//b.json", "1"), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(dir, "a", "b.json")), Is.EqualTo("1"));
            Assert.That(store.ReadText("user://a\\b.json"), Is.EqualTo("1"));
            Assert.That(store.List("user://a"), Is.EqualTo(new[] { "b.json" }));
        }

        [Test]
        public void AWriteReplacesTheFileWholeAndLeavesNothingElse()
        {
            Assert.That(store.WriteText("user://settings.json", "{\"a\": 1}"), Is.True);
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);
            Assert.That(store.ReadText("user://settings.json"), Is.EqualTo("{}"));
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "settings.json" }), "no part file is left");
            Assert.That(store.WriteBytes("user://k.bin", new byte[] { 0, 1, 2, 255 }), Is.True);
            Assert.That(store.ReadBytes("user://k.bin"), Is.EqualTo(new byte[] { 0, 1, 2, 255 }));
            Assert.That(store.WriteBytes("user://k.bin", null), Is.False);
            Assert.That(store.WriteText("user://k.bin", null), Is.False);
            Assert.That(store.ReadBytes("user://k.bin"), Is.EqualTo(new byte[] { 0, 1, 2, 255 }), "a refused write changes nothing");
            Directory.CreateDirectory(Path.Combine(dir, "logs"));
            Assert.That(store.WriteText("user://logs", "x"), Is.False, "a folder is never written over");
            Assert.That(store.Remove("user://logs"), Is.False, "nor removed");
            Assert.That(Directory.Exists(Path.Combine(dir, "logs")), Is.True);
            Assert.That(store.Remove("user://settings.json"), Is.True);
            Assert.That(store.Remove("user://settings.json"), Is.False);
            Assert.That(store.ReadText("user://settings.json"), Is.Null);
            Assert.That(store.Rename("user://k.bin", "user://k.bin"), Is.True, "rename(2) onto itself");
            Assert.That(log.Lines, Is.Empty);
        }

        [Test]
        public void AWriteThatFailsIsToldAndLeavesTheFileAsItWas()
        {
            // The mobile lane's PhoneHost tells the player when the phone's storage is full (FileStore.WriteFailed).
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);
            Directory.CreateDirectory(Path.Combine(dir, "settings.json" + FileStore.WRITING));   // its part cannot be made
            var failed = new List<string>();
            Action<string> heard = failed.Add;
            Action<string> broken = _ => throw new InvalidOperationException("a listener's own trouble");
            FileStore.WriteFailed += heard;
            FileStore.WriteFailed += broken;
            try
            {
                Assert.That(store.WriteText("user://settings.json", "{\"a\": 1}"), Is.False);
                Assert.That(store.WriteText("user://nofolder/x.json", "{}"), Is.False);
            }
            finally
            {
                FileStore.WriteFailed -= heard;
                FileStore.WriteFailed -= broken;
            }
            Assert.That(failed, Is.EqualTo(new[] { "user://settings.json" }), "a refused write (no folder) is no failure");
            Assert.That(store.ReadText("user://settings.json"), Is.EqualTo("{}"), "the old file, whole");
        }

        [Test]
        public void GameStatesSafeSaveLeavesTheFilesGodotsLeaves()
        {
            // game.gd write_json: the new text through path.tmp, the old file kept as path.bak, no .tmp left.
            var first = new GDict();
            first["settings_version"] = 11L;
            var second = new GDict();
            second["settings_version"] = 11L;
            second["fps"] = 90L;
            Assert.That(GameState.WriteJson(store, "user://settings.json", first), Is.True);
            Assert.That(GameState.WriteJson(store, "user://settings.json", second), Is.True);
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "settings.json", "settings.json.bak" }));
            Assert.That(store.ReadText("user://settings.json"), Is.EqualTo(GodotJson.Stringify(second, "\t")));
            Assert.That(store.ReadText("user://settings.json.bak"), Is.EqualTo(GodotJson.Stringify(first, "\t")));
        }

        [Test]
        public void AFileCutShortIsQuarantinedAndKeptAsItWas()
        {
            // PLAN 2.5b on a real folder: a settings.json a crash cut short reads from its .bak (game.gd read_json); the
            // cut file gets a byte-for-byte copy beside it and stays exactly as it was.
            byte[] cut = Encoding.UTF8.GetBytes("{\n\t\"fps\": 9");
            File.WriteAllBytes(Path.Combine(dir, "settings.json"), cut);
            File.WriteAllText(Path.Combine(dir, "settings.json.bak"), "{\n\t\"fps\": 90\n}");
            var clock = new StillClock { UnixTime = 1780000000.25 };
            GDict read = CarryOver.ReadJson(store, clock, log, "user://settings.json", out bool unreadable, out string from);
            Assert.That(unreadable, Is.True);
            Assert.That(from, Is.EqualTo("user://settings.json.bak"));
            Assert.That(read["fps"], Is.EqualTo(90L).Or.EqualTo(90.0));
            Assert.That(File.ReadAllBytes(Path.Combine(dir, "settings.json")), Is.EqualTo(cut));
            Assert.That(File.ReadAllBytes(Path.Combine(dir, "settings.json.unreadable-1780000000250")), Is.EqualTo(cut));
            Assert.That(log.Lines[0], Does.StartWith("print: [LoneWolf] unreadable settings.json is not JSON"));
        }

        [Test]
        public void AZeroFilledTailReadsAsGodotReadsIt()
        {
            // A file whose end a power cut left as zeros: Godot's text stops at the first NUL, so the save before
            // them still reads (the Unity game must not quarantine what the Godot game read).
            File.WriteAllBytes(Path.Combine(dir, "profile.json"), Encoding.UTF8.GetBytes("{\"name\": \"WOLF\"}\0\0\0\0"));
            Assert.That(store.ReadText("user://profile.json"), Is.EqualTo("{\"name\": \"WOLF\"}"));
            GDict read = CarryOver.ReadJson(store, new StillClock(), log, "user://profile.json", out bool unreadable, out string _);
            Assert.That(unreadable, Is.False);
            Assert.That(read["name"], Is.EqualTo("WOLF"));
        }
    }
}
