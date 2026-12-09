// Data lane: PLAN 2.5a, the snapshot. On the Unity app's first start FileStore.OpenForGame copies every file of the
// files folder into godot_snapshot_<versionCode>/ before anything writes; nothing ever changes a snapshot; a snapshot
// that cannot be made leaves no copy and lets nothing be written in that run.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class SnapshotTests
    {
        const long Version = 1001;
        const string Snapshot = "godot_snapshot_1001";

        string dir;
        TestLines log;
        StillClock clock;

        [SetUp]
        public void MakeFolder()
        {
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            clock = new StillClock { UnixTime = 1780000000.5 };
            FileStore.SnapshotCopyHookForTests = null;
        }

        [TearDown]
        public void RemoveFolder()
        {
            FileStore.SnapshotCopyHookForTests = null;
            PlatformTestKit.RemoveFolder(dir);
        }

        /// A Godot player's files folder: the saves with their .bak and .tmp, the identity key, the session file, the
        /// server's and the restore's files, a hidden file and the engine's logs folder.
        SortedDictionary<string, byte[]> GodotPhone()
        {
            PlatformTestKit.Put(dir, "settings.json", "{\n\t\"settings_version\": 11\n}");
            PlatformTestKit.Put(dir, "settings.json.bak", "{\n\t\"settings_version\": 10\n}");
            PlatformTestKit.Put(dir, "profile.json", "{\n\t\"_sig\": \"ab\",\n\t\"name\": \"ÉLAN\"\n}");
            PlatformTestKit.Put(dir, "profile.json.tmp", "{\n\t\"name\": \"EL");
            PlatformTestKit.Put(dir, "hud_layout.json", "{}");
            PlatformTestKit.Put(dir, "chat.json", "{}");
            PlatformTestKit.Put(dir, "net_identity.key", "-----BEGIN PRIVATE KEY-----\nTEST\n-----END PRIVATE KEY-----\n");
            PlatformTestKit.Put(dir, "match_resume.bin", new byte[] { 0, 1, 2, 3, 0xFF, 0xFE });
            PlatformTestKit.Put(dir, "server_bonus.json", "{}");
            PlatformTestKit.Put(dir, "restore_forget.owed", "");
            PlatformTestKit.Put(dir, ".hidden", "h");
            PlatformTestKit.Put(dir, "logs/godot.log", "line\n");
            PlatformTestKit.Put(dir, "logs/old/godot_2026.log", "old\n");
            return PlatformTestKit.Files(dir);
        }

        SortedDictionary<string, byte[]> In(string folder)
        {
            var all = PlatformTestKit.Files(dir);
            var inside = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in all)
            {
                if (e.Key.StartsWith(folder + "/", StringComparison.Ordinal))
                    inside[e.Key.Substring(folder.Length + 1)] = e.Value;
            }
            return inside;
        }

        [Test]
        public void TheFirstStartCopiesEveryFileBeforeAnythingWrites()
        {
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(store.SnapshotFolder, Is.EqualTo(Snapshot));
            Assert.That(In(Snapshot), Is.EqualTo(godot), "every file, byte for byte, in every folder, hidden ones too");
            Assert.That(File.Exists(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.StartWith(Snapshot + "\n13 files, "));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + ": 13 files, " + Bytes(godot) + " bytes" }));
            // The game's own writes change the files; the snapshot keeps the Godot game's.
            var settings = new GDict();
            settings["settings_version"] = 11L;
            settings["fps"] = 90L;
            Assert.That(GameState.WriteJson(store, "user://settings.json", settings), Is.True);
            Assert.That(store.Remove("user://profile.json.tmp"), Is.True);
            Assert.That(store.WriteText("user://net_identity.key", "other"), Is.True);
            Assert.That(In(Snapshot), Is.EqualTo(godot));
            foreach (string name in Directory.GetDirectories(dir))
                Assert.That(Path.GetFileName(name), Is.EqualTo("logs").Or.EqualTo(Snapshot), "no other copy is left");
        }

        static string Bytes(SortedDictionary<string, byte[]> files)
        {
            long n = 0;
            foreach (byte[] b in files.Values)
                n += b.Length;
            return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        [Test]
        public void LaterStartsKeepTheFirstSnapshot()
        {
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore.OpenForGame(dir, Version, clock, log).WriteText("user://settings.json", "{}");
            // The next start, and the first start of the next build: the snapshot stays the first one, alone.
            foreach (long version in new[] { Version, Version + 1 })
            {
                log.Lines.Clear();
                FileStore store = FileStore.OpenForGame(dir, version, clock, log);
                Assert.That(store.ClosedWhy, Is.Null);
                Assert.That(store.SnapshotMade, Is.False);
                Assert.That(store.SnapshotFolder, Is.EqualTo(Snapshot));
                Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)" }));
                Assert.That(Directory.Exists(Path.Combine(dir, "godot_snapshot_1002")), Is.False);
                Assert.That(In(Snapshot), Is.EqualTo(godot));
                Assert.That(store.WriteText("user://settings.json", "{\"v\": 2}"), Is.True);
            }
        }

        [Test]
        public void NothingChangesASnapshotOrItsMarker()
        {
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            byte[] marker = File.ReadAllBytes(Path.Combine(dir, FileStore.SNAPSHOT_MARKER));
            log.Lines.Clear();
            string inside = "user://" + Snapshot + "/settings.json";
            Assert.That(store.WriteText(inside, "{}"), Is.False);
            Assert.That(store.WriteBytes("user://" + Snapshot + "/new.bin", new byte[] { 1 }), Is.False);
            Assert.That(store.Remove(inside), Is.False);
            Assert.That(store.Remove("user://" + Snapshot + "/logs/godot.log"), Is.False);
            Assert.That(store.Rename(inside, "user://settings.json"), Is.False, "out of the snapshot");
            Assert.That(store.Rename("user://settings.json", inside), Is.False, "over a file in it");
            Assert.That(store.Rename("user://chat.json", "user://" + Snapshot + "/chat2.json"), Is.False, "into it");
            Assert.That(store.WriteText("user://GODOT_SNAPSHOT_1001/x.json", "{}"), Is.False, "whatever the letter case");
            Assert.That(store.WriteText("user://godot_snapshot_1002/x.json", "{}"), Is.False, "nor any other snapshot's");
            Assert.That(store.WriteText("user://" + FileStore.SNAPSHOT_MARKER, ""), Is.False);
            Assert.That(store.Remove("user://" + FileStore.SNAPSHOT_MARKER), Is.False);
            Assert.That(store.Rename("user://chat.json", "user://" + FileStore.SNAPSHOT_MARKER), Is.False);
            Assert.That(In(Snapshot), Is.EqualTo(godot));
            Assert.That(File.ReadAllBytes(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Is.EqualTo(marker));
            Assert.That(File.Exists(Path.Combine(dir, "chat.json")), Is.True);
            Assert.That(log.Lines, Has.Count.EqualTo(12));
            Assert.That(log.Lines, Has.All.StartWith("error: [FileStore] refused: "));
            Assert.That(log.Lines[0], Is.EqualTo("error: [FileStore] refused: write " + Snapshot + "/settings.json (a snapshot is never changed: PLAN 2.5a)"));
            // Reading a snapshot is fine (a later restore or a rehearsal tool).
            Assert.That(store.ReadBytes(inside), Is.EqualTo(godot["settings.json"]));
        }

        [Test]
        public void ASnapshotThatCannotBeMadeLeavesNoCopyAndWritesNothing()
        {
            SortedDictionary<string, byte[]> godot = GodotPhone();
            int copies = 0;
            FileStore.SnapshotCopyHookForTests = path =>
            {
                if (++copies == 5)
                    throw new IOException("No space left on device");
            };
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Does.Contain("No space left on device"));
            Assert.That(store.SnapshotFolder, Is.Null);
            Assert.That(PlatformTestKit.Files(dir), Is.EqualTo(godot), "the Godot files as they were, and no copy, no marker");
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(1), "only logs/: the half-made copy is gone");
            Assert.That(log.Lines, Is.EqualTo(new[] { "error: [LoneWolf] snapshot failed: IOException: No space left on device; nothing is written in this run" }));
            // Nothing is written in this run: not a save, not a rename, not a removal (the first refusal is logged).
            log.Lines.Clear();
            Assert.That(GameState.WriteJson(store, "user://settings.json", new GDict()), Is.False);
            Assert.That(store.WriteText("user://new.json", "{}"), Is.False);
            Assert.That(store.Rename("user://settings.json", "user://settings.json.bak"), Is.False);
            Assert.That(store.Remove("user://profile.json.tmp"), Is.False);
            Assert.That(PlatformTestKit.Files(dir), Is.EqualTo(godot));
            Assert.That(log.Lines, Is.EqualTo(new[] { "error: [FileStore] nothing is written in this run: " + store.ClosedWhy + " (first refused: write settings.json.tmp)" }));
            Assert.That(store.ReadText("user://settings.json"), Is.EqualTo("{\n\t\"settings_version\": 11\n}"), "reading goes on");
            // The next start makes it.
            FileStore.SnapshotCopyHookForTests = null;
            log.Lines.Clear();
            FileStore next = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(next.ClosedWhy, Is.Null);
            Assert.That(next.SnapshotMade, Is.True);
            Assert.That(In(Snapshot), Is.EqualTo(godot));
        }

        [Test]
        public void ACopyMadeWholeBeforeItsMarkerIsTheSnapshot()
        {
            // A start that renamed its whole copy into place and stopped before the marker: the next start writes the
            // marker and copies nothing over that snapshot (the files may have changed since).
            GodotPhone();
            PlatformTestKit.Put(dir, Snapshot + "/settings.json", "{\"from\": \"godot\"}");
            SortedDictionary<string, byte[]> before = In(Snapshot);
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.False);
            Assert.That(store.SnapshotFolder, Is.EqualTo(Snapshot));
            Assert.That(In(Snapshot), Is.EqualTo(before));
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.StartWith(Snapshot + "\n"));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)" }));
        }

        [Test]
        public void AnEarlierBuildsSnapshotWithoutItsMarkerIsStillTheSnapshot()
        {
            // Build 1001 made the snapshot and then its run wrote, but the marker is gone (it could not be written, or
            // was lost): the first start of build 1002 finds the Unity game's files, which are never kept as the
            // Godot game's, so it makes no second copy.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore first = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(first.WriteText("user://settings.json", "{\"from\": \"unity\"}"), Is.True);
            File.Delete(Path.Combine(dir, FileStore.SNAPSHOT_MARKER));
            log.Lines.Clear();
            FileStore store = FileStore.OpenForGame(dir, Version + 1, clock, log);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.False);
            Assert.That(store.SnapshotFolder, Is.EqualTo(Snapshot));
            Assert.That(Directory.Exists(Path.Combine(dir, "godot_snapshot_1002")), Is.False, "no copy of the Unity game's files");
            Assert.That(In(Snapshot), Is.EqualTo(godot));
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.StartWith(Snapshot + "\n"));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)" }));
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);
            // Of two snapshots (only a build before this rule could leave two) the earlier build's is the snapshot; a
            // folder whose name only begins like one is none.
            File.Delete(Path.Combine(dir, FileStore.SNAPSHOT_MARKER));
            PlatformTestKit.Put(dir, "godot_snapshot_999/settings.json", "{\"from\": \"godot\"}");
            PlatformTestKit.Put(dir, "godot_snapshot_99x/settings.json", "{}");
            log.Lines.Clear();
            store = FileStore.OpenForGame(dir, Version + 1, clock, log);
            Assert.That(store.SnapshotFolder, Is.EqualTo("godot_snapshot_999"));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot godot_snapshot_999 (made before)" }));
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(4), "logs/ and the three godot_snapshot_ folders: no new copy");
        }

        [Test]
        public void AnEmptyFolderGetsAnEmptySnapshot()
        {
            // The test app's first start (or a phone that never had the Godot game): an empty snapshot and its marker.
            FileStore store = FileStore.OpenForGame(Path.Combine(dir, "files"), Version, clock, log);
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(Directory.Exists(Path.Combine(dir, "files", Snapshot)), Is.True);
            Assert.That(Directory.GetFileSystemEntries(Path.Combine(dir, "files", Snapshot)), Is.Empty);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + ": 0 files, 0 bytes" }));
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);
        }

        [Test]
        public void ACopyLeftHalfMadeIsNeitherCopiedNorRemoved()
        {
            // An earlier start killed in the middle of its copy left godot_snapshot_<n>.partial-<ms>/: the next copy
            // leaves it out and leaves it alone (only the copy a start makes itself is ever removed).
            SortedDictionary<string, byte[]> godot = GodotPhone();
            PlatformTestKit.Put(dir, Snapshot + ".partial-1779999999000/settings.json", "{\"half\": 1}");
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(In(Snapshot), Is.EqualTo(godot));
            Assert.That(File.ReadAllText(Path.Combine(dir, Snapshot + ".partial-1779999999000", "settings.json")), Is.EqualTo("{\"half\": 1}"));
            Assert.That(store.WriteText("user://" + Snapshot + ".partial-1779999999000/settings.json", "{}"), Is.False);
        }

        [Test]
        public void AFileThatCannotBeReadIsLeftOutAndNamed()
        {
            // The game cannot read it either; it stays as it is, and the snapshot is made of the rest.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store;
            using (new FileStream(Path.Combine(dir, "chat.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(log.Lines, Has.Count.EqualTo(2), "the lock kept the snapshot from reading chat.json");
            Assert.That(log.Lines[0], Does.StartWith("print: [LoneWolf] snapshot " + Snapshot + ": 12 files, "));
            Assert.That(log.Lines[1], Is.EqualTo("warn: [LoneWolf] snapshot: chat.json could not be read; it is left as it is"));
            Assert.That(PlatformTestKit.Files(dir)["chat.json"], Is.EqualTo(godot["chat.json"]));
            godot.Remove("chat.json");
            Assert.That(In(Snapshot), Is.EqualTo(godot));
        }
    }
}
