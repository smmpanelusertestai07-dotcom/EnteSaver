// Data lane: PLAN 2.5a, the snapshot. On the Unity app's first start FileStore.OpenForGame copies every file of the
// files folder into godot_snapshot_<versionCode>/ before anything writes; the game's writes never change a snapshot; a
// snapshot that cannot be made (a full phone, a copy that is not its file) leaves no copy and lets nothing be written in
// that run; a file it cannot read is named in the marker and never written until a later start has copied it.
// The decision of 10 Dec 2026 (Tools/ported_from/data.txt, carry-over rule 3), PLAN 2.5a's one exception: the
// snapshot is erased (a) by DELETE MY DATA (CarryOver.EraseSnapshot, its last step) and (b) by the first start of a build
// whose migration window has ended; its marker stays, so no later start snapshots the files again. Nothing else erases
// it (NothingButDeleteMyDataAndTheWindowsEndReachesTheErase).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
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
            NoHooks();
            StorageGate.ResetForTests();
        }

        [TearDown]
        public void RemoveFolder()
        {
            NoHooks();
            StorageGate.ResetForTests();
            PlatformTestKit.RemoveFolder(dir);
        }

        static void NoHooks()
        {
            FileStore.SnapshotCopyHookForTests = null;
            FileStore.SnapshotOpenHookForTests = null;
            FileStore.SnapshotReadHookForTests = null;
            FileStore.SnapshotCopiedHookForTests = null;
            FileStore.SnapshotEraseHookForTests = null;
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

        /// settings_account.gd 19eeff1 erase_files' own deletes (CacheCleaner clears only shader_cache, vulkan and logs):
        /// every file at the top of user:// whose extension (after the name's last ".") is a save's.
        static readonly string[] SaveExtensions = { "json", "key", "bak", "tmp", "bin" };

        /// The files folder's own files: every file but the snapshots' (godot_snapshot_* at the top, any letter case)
        /// and the marker.
        SortedDictionary<string, byte[]> Outside()
        {
            var outside = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in PlatformTestKit.Files(dir))
            {
                if (!FileStore.InSnapshot(e.Key))
                    outside[e.Key] = e.Value;
            }
            return outside;
        }

        /// The names of the folders at the top of the files folder, in ordinal order.
        string[] Folders() => Directory.GetDirectories(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        string Marker() => File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER));

        [Test]
        public void DeleteMyDataErasesTheSnapshotAndKeepsItsMarker()
        {
            // The decision (a) of 10 Dec 2026 (Tools/ported_from/data.txt, carry-over rule 3: PLAN 2.5a's one
            // exception): settings_account.gd's DELETE_TEXT promises to delete "everything Wolf Arena keeps on this phone:
            // your profile and player ID, level, stats and match history, friends, blocked players and chats, your settings
            // and HUD layout", and the snapshot holds every one of them, so DELETE MY DATA erases it too: the ui lane's
            // port of run_delete calls CarryOver.EraseSnapshot last, after erase_files, EraseCopies and
            // GameState.AfterDeleteMyData. The marker stays: without it the next start would snapshot the new guest's
            // files as the Godot game's.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            int erased = 0;
            foreach (string name in store.List("user://"))
            {
                int dot = name.LastIndexOf('.');
                if (Array.IndexOf(SaveExtensions, dot < 0 ? "" : name.Substring(dot + 1)) >= 0 && store.Remove("user://" + name))
                    erased++;
            }
            erased += CarryOver.EraseCopies(store);
            Assert.That(erased, Is.EqualTo(9), "the saves with their .bak and .tmp, the identity key, the session file");
            Assert.That(In(Snapshot), Is.EqualTo(godot), "erase_files and EraseCopies leave the snapshot to its own step");
            SortedDictionary<string, byte[]> kept = Outside();

            log.Lines.Clear();
            clock.UnixTime += 10;
            Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(godot.Count), "every file of the snapshot");
            Assert.That(store.SnapshotErased, Is.True);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased (DELETE MY DATA): 13 files" }));
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }), "no snapshot folder is left (logs/ is CacheCleaner's, the ui lane's)");
            Assert.That(Outside(), Is.EqualTo(kept), "only the snapshot goes");
            Assert.That(store.List("user://"), Is.EqualTo(new[] { "restore_forget.owed", FileStore.SNAPSHOT_MARKER }));
            Assert.That(Marker(), Is.EqualTo(Snapshot + "\n" + FileStore.ERASED + "1780000010500 DELETE MY DATA\n"),
                "the marker stays and says the snapshot is erased, when and why");
            // The game's writes still never touch the marker or a snapshot's path: nothing makes a snapshot again.
            Assert.That(store.Remove("user://" + FileStore.SNAPSHOT_MARKER), Is.False);
            Assert.That(store.WriteText("user://" + Snapshot + "/profile.json", "{}"), Is.False);

            // The new guest's files are never snapshotted: the next start, and the next build's first, make none.
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);
            foreach (long version in new[] { Version, Version + 1 })
            {
                log.Lines.Clear();
                FileStore next = FileStore.OpenForGame(dir, version, clock, log);
                Assert.That(next.ClosedWhy, Is.Null);
                Assert.That(next.SnapshotMade, Is.False);
                Assert.That(next.SnapshotErased, Is.True);
                Assert.That(next.SnapshotFolder, Is.EqualTo(Snapshot));
                Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased before (DELETE MY DATA)" }));
                Assert.That(next.WriteText("user://settings.json", "{\"v\": 2}"), Is.True);
            }
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            // A second DELETE MY DATA finds nothing more to erase and keeps the first erase's record.
            log.Lines.Clear();
            Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(0));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased (DELETE MY DATA): 0 files" }));
            Assert.That(Marker(), Is.EqualTo(Snapshot + "\n" + FileStore.ERASED + "1780000010500 DELETE MY DATA\n"));
        }

        [Test]
        public void DeleteMyDataErasesTheLateAndHalfMadeCopiesAndTheGuardOfWhatTheSnapshotLeftOut()
        {
            // Every godot_snapshot_* folder at the top goes, whatever its letter case: the snapshot, its late copy, a copy
            // an earlier start left half made. A file the snapshot left out (it could not be read) was guarded only for
            // the snapshot's sake: with the snapshot erased the guard goes too and no later start copies it, so the game
            // writes and erases it as any other file.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            PlatformTestKit.Put(dir, Snapshot + ".partial-1779999999000/settings.json", "{\"half\": 1}");
            PlatformTestKit.Put(dir, "GODOT_SNAPSHOT_7/chat.json", "{}");
            FileStore.SnapshotOpenHookForTests = (path, attempt) =>
            {
                if (path == "user://chat.json" || path == "user://logs/godot.log")
                    throw new IOException("cannot be read");
            };
            FileStore.OpenForGame(dir, Version, clock, log);
            // The next start copies chat.json late; logs/godot.log still cannot be read.
            FileStore.SnapshotOpenHookForTests = (path, attempt) =>
            {
                if (path == "user://logs/godot.log")
                    throw new IOException("cannot be read");
            };
            clock.UnixTime += 60;
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            FileStore.SnapshotOpenHookForTests = null;
            const string Late = Snapshot + ".late-1780000060500";
            Assert.That(Folders(), Is.EqualTo(new[] { "GODOT_SNAPSHOT_7", Snapshot, Snapshot + ".late-1780000060500",
                Snapshot + ".partial-1779999999000", "logs" }));
            Assert.That(In(Late).Keys, Is.EqualTo(new[] { "chat.json" }));
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "logs/godot.log" }));
            Assert.That(store.WriteText("user://logs/godot.log", "x"), Is.False, "guarded while no snapshot has a copy of it");
            SortedDictionary<string, byte[]> kept = Outside();

            log.Lines.Clear();
            Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(11 + 1 + 1 + 1),
                "the snapshot's 11 files, the late copy's, the half-made copy's and GODOT_SNAPSHOT_7's");
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased (DELETE MY DATA): 14 files" }));
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            Assert.That(Outside(), Is.EqualTo(kept));
            Assert.That(store.LeftOut, Is.Empty, "the guard went with the snapshot");
            Assert.That(Marker(), Does.Not.Contain(FileStore.LEFT_OUT));
            Assert.That(store.WriteText("user://logs/godot.log", "x"), Is.True);
            Assert.That(store.Remove("user://logs/godot.log"), Is.True);

            // Later starts copy nothing late: no file is kept for a snapshot any more.
            PlatformTestKit.Put(dir, "logs/godot.log", "line\n");
            clock.UnixTime += 60;
            log.Lines.Clear();
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased before (DELETE MY DATA)" }));
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            Assert.That(store.WriteText("user://logs/godot.log", "y"), Is.True);
        }

        [Test]
        public void TheEndOfTheMigrationWindowErasesTheSnapshotAndKeepsItsMarker()
        {
            // The decision (b): the snapshot is kept for the migration window only (PLAN 2.5b). The window ends
            // with a build whose CarryOver.MIGRATION_WINDOW is false (RegisterPlatform hands it to OpenForGame): that
            // build's first start erases every godot_snapshot_* folder before anything else touches a file, and keeps
            // the marker; its later starts find nothing more to erase.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            PlatformTestKit.Put(dir, Snapshot + ".partial-1779999999000/settings.json", "{\"half\": 1}");
            Assert.That(FileStore.OpenForGame(dir, Version, clock, log).WriteText("user://settings.json", "{\"from\": \"unity\"}"), Is.True);
            SortedDictionary<string, byte[]> kept = Outside();
            Assert.That(In(Snapshot), Is.EqualTo(godot), "kept while the window is open");

            log.Lines.Clear();
            clock.UnixTime += 86400;
            FileStore store = FileStore.OpenForGame(dir, Version + 1, clock, log, migrationWindow: false);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.False);
            Assert.That(store.SnapshotErased, Is.True);
            Assert.That(store.SnapshotFolder, Is.EqualTo(Snapshot));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased (the migration window ended): 14 files" }));
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            Assert.That(Marker(), Is.EqualTo(Snapshot + "\n" + FileStore.ERASED + "1780086400500 the migration window ended\n"));
            Assert.That(Outside(), Is.EqualTo(kept), "only the snapshot goes: the player's files stay as they are");
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);

            // The later starts of builds after the window: nothing more to erase, the first erase's record kept.
            foreach (long version in new[] { Version + 1, Version + 2 })
            {
                log.Lines.Clear();
                clock.UnixTime += 60;
                store = FileStore.OpenForGame(dir, version, clock, log, migrationWindow: false);
                Assert.That(store.SnapshotErased, Is.True);
                Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased before (the migration window ended)" }));
                Assert.That(Marker(), Is.EqualTo(Snapshot + "\n" + FileStore.ERASED + "1780086400500 the migration window ended\n"));
                Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            }
        }

        [Test]
        public void ABuildAfterTheWindowMakesNoSnapshot()
        {
            // A build whose window has ended makes none: the window's guards and its snapshot end together (a player who
            // updates from the Godot app straight to such a build gets none). It erases a whole snapshot an earlier build
            // left without its marker, and writes the marker, so no later start takes the files for the Godot game's.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log, migrationWindow: false);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.False);
            Assert.That(store.SnapshotErased, Is.True);
            Assert.That(store.SnapshotFolder, Is.EqualTo(""));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot: none (the migration window ended)" }));
            Assert.That(Outside(), Is.EqualTo(godot), "the files as they were");
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            Assert.That(Marker(), Is.EqualTo("\n" + FileStore.ERASED + "1780000000500 the migration window ended\n"));
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);

            File.Delete(Path.Combine(dir, FileStore.SNAPSHOT_MARKER));
            PlatformTestKit.Put(dir, "godot_snapshot_999/profile.json", "{}");
            log.Lines.Clear();
            store = FileStore.OpenForGame(dir, Version, clock, log, migrationWindow: false);
            Assert.That(store.SnapshotFolder, Is.EqualTo("godot_snapshot_999"));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot godot_snapshot_999 erased (the migration window ended): 1 file" }));
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
            Assert.That(Marker(), Is.EqualTo("godot_snapshot_999\n" + FileStore.ERASED + "1780000000500 the migration window ended\n"));
        }

        [Test]
        public void AnEraseCutShortIsFinishedByTheNextStart()
        {
            // The marker says the snapshot is erased before its first file goes: an erase cut short (the app stopped, a
            // file that would not go) is finished by the next start, with the window open or not, and no start copies
            // the files again.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            var tried = new List<string>();
            FileStore.SnapshotEraseHookForTests = path =>
            {
                tried.Add(path);
                if (tried.Count > 4)
                    throw new IOException("the app was stopped");
            };
            log.Lines.Clear();
            Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(4));
            Assert.That(tried, Has.Count.EqualTo(godot.Count), "each file is tried");
            Assert.That(tried, Has.All.StartWith(Snapshot + "/"));
            Assert.That(log.Lines, Is.EqualTo(new[] {
                "print: [LoneWolf] snapshot " + Snapshot + " erased (DELETE MY DATA): 4 files",
                "error: [LoneWolf] snapshot: 9 files could not be erased (first: " + tried[4] + "); the next start erases them" }));
            Assert.That(Marker(), Is.EqualTo(Snapshot + "\n" + FileStore.ERASED + "1780000000500 DELETE MY DATA\n"));
            Assert.That(In(Snapshot), Has.Count.EqualTo(9));
            Assert.That(store.WriteText("user://" + Snapshot + "/profile.json", "{}"), Is.False, "what is left stays out of the game's reach");

            FileStore.SnapshotEraseHookForTests = null;
            log.Lines.Clear();
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.SnapshotMade, Is.False);
            Assert.That(store.SnapshotErased, Is.True);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " erased before (DELETE MY DATA); 9 files it left are erased now" }));
            Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
        }

        [Test]
        public void ARunThatWritesNothingErasesNoSnapshotEither()
        {
            // A run whose snapshot could not be made writes nothing (its DELETE MY DATA removes no save either: the next
            // start makes the snapshot and the player can ask again): its erase is refused and logged once, with the
            // store's other refusals, and a copy an earlier start left half made stays for a later erase.
            GodotPhone();
            PlatformTestKit.Put(dir, Snapshot + ".partial-1779999999000/settings.json", "{\"half\": 1}");
            SortedDictionary<string, byte[]> before = PlatformTestKit.Files(dir);
            FileStore.SnapshotCopyHookForTests = path => throw new IOException("No space left on device");
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            FileStore.SnapshotCopyHookForTests = null;
            Assert.That(store.ClosedWhy, Does.Contain("No space left on device"));
            log.Lines.Clear();
            Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(0));
            Assert.That(store.SnapshotErased, Is.False);
            Assert.That(PlatformTestKit.Files(dir), Is.EqualTo(before), "nothing erased, no marker written");
            Assert.That(log.Lines, Is.EqualTo(new[] { "error: [FileStore] nothing is written in this run: " + store.ClosedWhy
                + " (first refused: erase the snapshot)" }));
            Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(0));
            Assert.That(store.Remove("user://settings.json"), Is.False);
            Assert.That(log.Lines, Has.Count.EqualTo(1), "said once in the run");
        }

        [Test]
        public void TheEraseRemovesALinkAndNeverWhatItPointsTo()
        {
            // Nothing in a snapshot is a link (its copy leaves links out), but an erase must never reach through one: a
            // link in a snapshot folder, or one at the top named like a snapshot folder, is removed itself, and what it
            // points to stays (here a folder outside the files folder, a file there, and the files folder itself).
            if (Application.platform != RuntimePlatform.LinuxEditor)
                Assert.Ignore("makes its links with ln -s: the Linux Editor only");
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            string outside = PlatformTestKit.NewFolder();
            try
            {
                PlatformTestKit.Put(outside, "keep.txt", "keep");
                string[] links =
                {
                    Link(outside, Path.Combine(dir, Snapshot, "outside")),
                    Link(Path.Combine(outside, "keep.txt"), Path.Combine(dir, Snapshot, "keep_link.txt")),
                    Link(dir, Path.Combine(dir, "godot_snapshot_link")),
                };
                Assert.That(File.Exists(Path.Combine(dir, Snapshot, "outside", "keep.txt")), "the links lead out");
                Assert.That(File.Exists(Path.Combine(dir, "godot_snapshot_link", "settings.json")), "and back to the files folder");

                Assert.That(CarryOver.EraseSnapshot(store), Is.EqualTo(godot.Count), "the snapshot's files; a link is no file of it");
                foreach (string link in links)
                    Assert.That(File.Exists(link) || Directory.Exists(link), Is.False, link + " is removed");
                Assert.That(File.ReadAllText(Path.Combine(outside, "keep.txt")), Is.EqualTo("keep"), "what the links pointed to stays");
                Assert.That(Folders(), Is.EqualTo(new[] { "logs" }));
                Assert.That(Outside(), Is.EqualTo(godot), "and so do the files folder's own files");
            }
            finally
            {
                PlatformTestKit.RemoveFolder(outside);
            }
        }

        /// A symbolic link at `link` to `target` (ln -s); returns the link's path.
        static string Link(string target, string link)
        {
            var start = new System.Diagnostics.ProcessStartInfo("ln", "-s \"" + target + "\" \"" + link + "\"") { UseShellExecute = false };
            using (System.Diagnostics.Process ln = System.Diagnostics.Process.Start(start))
            {
                ln.WaitForExit();
                Assert.That(ln.ExitCode, Is.EqualTo(0), "ln -s " + target + " " + link);
            }
            return link;
        }

        // ------------------------------------------------------------ no other path reaches the erase

        /// The game's code (the C# of Assets/WolfArena/Scripts, every lane's) without comments and texts: path below
        /// Scripts/ -> the code.
        static SortedDictionary<string, string> GameCode()
        {
            string scripts = Path.Combine(Application.dataPath, "WolfArena", "Scripts");
            var code = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
                code[file.Substring(scripts.Length + 1).Replace('\\', '/')] = CodeOnly(File.ReadAllText(file));
            return code;
        }

        /// Where the game's code names `name` (as a whole word): path -> how often.
        static SortedDictionary<string, int> Uses(SortedDictionary<string, string> code, string name)
        {
            var word = new Regex(@"(?<![\w@])" + Regex.Escape(name) + @"(?!\w)", RegexOptions.CultureInvariant);
            var uses = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> f in code)
            {
                int n = word.Matches(f.Value).Count;
                if (n > 0)
                    uses[f.Key] = n;
            }
            return uses;
        }

        /// C# text without its comments, and with the text of its string and character literals left out (what an
        /// interpolated string's holes hold stays: it is code), so a name in a comment or a message is no use of it.
        static string CodeOnly(string s)
        {
            var code = new StringBuilder(s.Length);
            int i = 0;
            CopyCode(s, ref i, code, false);
            return code.ToString();
        }

        /// Copies code from s[i] on (CodeOnly); inside an interpolated string's hole (hole true) it stops after the '}'
        /// that closes it.
        static void CopyCode(string s, ref int i, StringBuilder code, bool hole)
        {
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                char d = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '/' && d == '/')
                {
                    while (i < s.Length && s[i] != '\n')
                        i++;
                    continue;
                }
                if (c == '/' && d == '*')
                {
                    int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? s.Length : end + 2;
                    code.Append(' ');
                    continue;
                }
                if (c == '\'')
                {
                    for (i++; i < s.Length && s[i] != '\'' && s[i] != '\n'; i++)
                    {
                        if (s[i] == '\\')
                            i++;
                    }
                    i++;
                    code.Append("' '");
                    continue;
                }
                if (c == '"' || ((c == '@' || c == '$') && (d == '"' || d == '@' || d == '$')))
                {
                    SkipString(s, ref i, code);
                    continue;
                }
                if (hole && c == '{')
                    depth++;
                else if (hole && c == '}' && depth-- == 0)
                {
                    i++;
                    return;
                }
                code.Append(c);
                i++;
            }
        }

        /// Skips a string literal at s[i] ("...", @"...", $"...", $@"..." or @$"..."), its holes copied as code.
        static void SkipString(string s, ref int i, StringBuilder code)
        {
            bool verbatim = false, interpolated = false;
            for (; i < s.Length && s[i] != '"'; i++)
            {
                verbatim |= s[i] == '@';
                interpolated |= s[i] == '$';
            }
            i++;
            code.Append("\"\"");
            while (i < s.Length)
            {
                char c = s[i];
                char d = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '"')
                {
                    if (verbatim && d == '"')
                    {
                        i += 2;
                        continue;
                    }
                    i++;
                    return;
                }
                if (!verbatim && c == '\\')
                {
                    i += 2;
                    continue;
                }
                if (!verbatim && c == '\n')
                    return;
                if (interpolated && (c == '{' || c == '}') && d == c)
                {
                    i += 2;
                    continue;
                }
                if (interpolated && c == '{')
                {
                    i++;
                    code.Append(' ');
                    CopyCode(s, ref i, code, true);
                    code.Append(' ');
                    continue;
                }
                i++;
            }
        }

        [Test]
        public void TheCodeReaderSeesCodeAndNotCommentsOrTexts()
        {
            string src = "a(); // b()\n/* c() */ d(\"e() // f\", @\"g\"\"h()\", 'i', '\\'', $\"{j()} k() {{l()}}\", $@\"{m(\"n()\")}\");\n"
                + "var x = \"user://o\"; p();";
            string code = CodeOnly(src);
            foreach (string seen in new[] { "a(", "d(", "j(", "m(", "p(" })
                Assert.That(code, Does.Contain(seen));
            foreach (string unseen in new[] { "b(", "c(", "e(", "f", "g", "h(", "k(", "l(", "n(", "o" })
                Assert.That(Regex.IsMatch(code, @"\b" + Regex.Escape(unseen)), Is.False, unseen + " in " + code);
        }

        [Test]
        public void NothingButDeleteMyDataAndTheWindowsEndReachesTheErase()
        {
            // The condition the exception comes with: no other path can call the erase. The game's writes,
            // renames and removes refuse every snapshot path (NothingChangesASnapshotOrItsMarker), EraseCopies and
            // Godot's erase_files leave it (DeleteMyDataErasesTheSnapshotAndKeepsItsMarker), and in the game's code
            // (every lane's, comments and texts left out):
            //  - FileStore's one routine that removes a snapshot, EraseSnapshotFolders, is private and called twice: by
            //    DELETE MY DATA's erase and by OpenForGame (a build whose migration window has ended, an erase to finish);
            //  - DELETE MY DATA's erase is ISnapshotKeeper's, which FileStore implements explicitly (no method of its own
            //    to call), and only CarryOver.EraseSnapshot calls it;
            //  - CarryOver.EraseSnapshot is called only by DELETE MY DATA: the ui lane's port of settings_account.gd
            //    run_delete, one file of Scripts/UI that also runs DELETE MY DATA's other data steps (CarryOver.EraseCopies
            //    and GameState.AfterDeleteMyData).
            if (!Application.isEditor)
                Assert.Ignore("reads the project's source: the Editor only");
            SortedDictionary<string, string> code = GameCode();
            Assert.That(code.Count, Is.GreaterThan(100), "the game's code was read");
            Assert.That(code.Keys, Does.Contain("App/Platform/FileStore.cs").And.Contain("Save/GameState.cs"));

            Assert.That(Uses(code, "EraseSnapshotFolders"), Is.EqualTo(new SortedDictionary<string, int> { { "App/Platform/FileStore.cs", 3 } }),
                "declared once, called by the DELETE MY DATA erase and by OpenForGame");
            Assert.That(Uses(code, "EraseSnapshotForDeleteMyData"),
                Is.EqualTo(new SortedDictionary<string, int> { { "App/Platform/FileStore.cs", 1 }, { "Save/GameState.cs", 2 } }),
                "ISnapshotKeeper declares it, FileStore implements it, CarryOver.EraseSnapshot calls it: nothing else");
            MethodInfo own = typeof(FileStore).GetMethod("EraseSnapshotForDeleteMyData", BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
            Assert.That(own, Is.Null, "FileStore implements it explicitly: a FileStore alone does not offer it");
            InterfaceMapping map = typeof(FileStore).GetInterfaceMap(typeof(ISnapshotKeeper));
            Assert.That(map.TargetMethods, Has.Length.EqualTo(1));
            Assert.That(map.TargetMethods[0].IsPrivate, Is.True);
            Assert.That(typeof(FileStore).GetMethod("EraseSnapshotFolders", BindingFlags.NonPublic | BindingFlags.Instance), Is.Not.Null);
            Assert.That(typeof(FileStore).GetMethod("EraseSnapshotFolders", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static), Is.Null);

            SortedDictionary<string, int> callers = Uses(code, "EraseSnapshot");
            Assert.That(callers.TryGetValue("Save/GameState.cs", out int inCarryOver) ? inCarryOver : 0, Is.EqualTo(1), "CarryOver declares it");
            callers.Remove("Save/GameState.cs");
            Assert.That(callers.Count, Is.LessThanOrEqualTo(1), "one DELETE MY DATA flow calls it: " + string.Join(", ", callers.Keys));
            foreach (KeyValuePair<string, int> caller in callers)
            {
                Assert.That(caller.Key, Does.StartWith("UI/"), "the ui lane's port of settings_account.gd run_delete");
                Assert.That(caller.Value, Is.EqualTo(1), caller.Key + ": once, at the end of run_delete");
                Assert.That(Uses(code, "EraseCopies").ContainsKey(caller.Key), Is.True, caller.Key + " runs DELETE MY DATA: EraseCopies");
                Assert.That(Uses(code, "AfterDeleteMyData").ContainsKey(caller.Key), Is.True, caller.Key + " runs DELETE MY DATA: AfterDeleteMyData");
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
        public void ASnapshotThatCannotBeMadeIsToldUntilAStartMakesIt()
        {
            // Nothing is saved in such a run, and nobody said so: a player played, bought coins, and all of it was gone.
            GodotPhone();
            FileStore.SnapshotCopyHookForTests = path => throw new IOException("No space left on device");
            for (int start = 0; start < 2; start++)
            {
                Assert.That(FileStore.OpenForGame(dir, Version, clock, log).ClosedWhy, Is.Not.Null);
                Assert.That(StorageGate.Copy, Is.EqualTo("NOTHING IS SAVED NOW: FREE SOME SPACE, THEN START THE GAME AGAIN"), "start " + start);
                Assert.That(StorageGate.Why, Is.EqualTo(StorageGate.Copy), "what shuts BUY and the paid rooms (ServerApi.FollowStorage)");
            }
            FileStore.SnapshotCopyHookForTests = null;
            Assert.That(FileStore.OpenForGame(dir, Version, clock, log).SnapshotMade, Is.True, "there is room again: this start makes it");
            Assert.That(StorageGate.Why, Is.EqualTo(""), "and everything is open");
        }

        [Test]
        public void ALateCopyThatCannotBeMadeIsToldToo()
        {
            // profile.json could not be read at the first start; at the next one it can, and the phone is full: nothing
            // writes it in this run (the player's progress), so the player must know.
            GodotPhone();
            FileStore.SnapshotOpenHookForTests = (path, attempt) =>
            {
                if (path == "user://profile.json")
                    throw new IOException("cannot be read");
            };
            Assert.That(FileStore.OpenForGame(dir, Version, clock, log).LeftOut, Is.EqualTo(new[] { "profile.json" }));
            Assert.That(StorageGate.Why, Is.EqualTo(""), "a file that cannot be read is the carry-over notice's (CarryOver)");
            FileStore.SnapshotOpenHookForTests = null;
            FileStore.SnapshotCopiedHookForTests = (path, copy) => throw new IOException("No space left on device");
            clock.UnixTime += 60;
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.WriteText("user://profile.json", "{}"), Is.False);
            Assert.That(StorageGate.Why, Is.EqualTo(StorageGate.NOT_COPIED));
            FileStore.SnapshotCopiedHookForTests = null;
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(StorageGate.Why, Is.EqualTo(""));
            Assert.That(store.WriteText("user://profile.json", "{}"), Is.True);
        }

        [Test]
        public void TheEnginesCachesAreLeftOutOfTheCopyAndStayWhereTheyAre()
        {
            // The compiled shaders are the only big folders of a Godot phone and the engine makes them again: a phone with
            // little room left keeps the player's own files without them.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            PlatformTestKit.Put(dir, "shader_cache/2f/a1.cache", new byte[4096]);
            PlatformTestKit.Put(dir, "vulkan/pipelines.cache", new byte[4096]);
            // (only those folders, and only at the top: a file or a folder of that name anywhere else is copied)
            PlatformTestKit.Put(dir, "logs/vulkan/note.txt", "n");
            PlatformTestKit.Put(dir, "vulkan.json", "{}");
            godot["logs/vulkan/note.txt"] = Encoding.UTF8.GetBytes("n");
            godot["vulkan.json"] = Encoding.UTF8.GetBytes("{}");
            var asked = new List<string>();
            FileStore.SnapshotCopyHookForTests = path => asked.Add(path);
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(In(Snapshot), Is.EqualTo(godot), "every file of the player's");
            Assert.That(asked.FindAll(p => p.StartsWith("user://shader_cache", StringComparison.Ordinal) || p.StartsWith("user://vulkan/", StringComparison.Ordinal)), Is.Empty, "not even read");
            Assert.That(new FileInfo(Path.Combine(dir, "shader_cache", "2f", "a1.cache")).Length, Is.EqualTo(4096), "and left alone (CLEAR CACHE's)");
            Assert.That(new FileInfo(Path.Combine(dir, "vulkan", "pipelines.cache")).Length, Is.EqualTo(4096));
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.Not.Contain("cache"), "no file the game is held back from");
            Assert.That(store.Remove("user://vulkan/pipelines.cache"), Is.True);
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

        [TestCase("one byte changed")]
        [TestCase("cut short")]
        [TestCase("one byte more")]
        public void ASnapshotWhoseCopyIsNotTheFileIsNotMade(string how)
        {
            // Each copy is checked byte for byte against its file: one that differs fails the snapshot as a full phone
            // does (no copy, no marker, nothing written in this run), and the next start makes it.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore.SnapshotCopiedHookForTests = (path, copy) =>
            {
                if (path != "user://profile.json")
                    return;
                byte[] b = File.ReadAllBytes(copy);
                if (how == "one byte changed")
                    b[b.Length / 2] ^= 0x20;
                else
                    Array.Resize(ref b, how == "cut short" ? b.Length - 1 : b.Length + 1);
                File.WriteAllBytes(copy, b);
            };
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            const string Why = "IOException: the copy of profile.json is not the file";
            Assert.That(store.ClosedWhy, Is.EqualTo("the snapshot of the Godot files could not be made (" + Why + ")"));
            Assert.That(store.SnapshotFolder, Is.Null);
            Assert.That(PlatformTestKit.Files(dir), Is.EqualTo(godot), "the Godot files as they were, and no copy, no marker");
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(1), "only logs/: the copy and its .partial folder are gone");
            Assert.That(log.Lines, Is.EqualTo(new[] { "error: [LoneWolf] snapshot failed: " + Why + "; nothing is written in this run" }));
            Assert.That(GameState.WriteJson(store, "user://settings.json", new GDict()), Is.False);
            Assert.That(store.Rename("user://settings.json", "user://settings.json.bak"), Is.False);
            Assert.That(store.Remove("user://profile.json.tmp"), Is.False);
            Assert.That(PlatformTestKit.Files(dir), Is.EqualTo(godot), "nothing written");

            FileStore.SnapshotCopiedHookForTests = null;
            FileStore next = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(next.ClosedWhy, Is.Null);
            Assert.That(next.SnapshotMade, Is.True);
            Assert.That(In(Snapshot), Is.EqualTo(godot));
        }

        [Test]
        public void AFileThatCannotBeOpenedAtFirstIsTriedAgain()
        {
            // A file another program holds for a moment: the snapshot tries SNAPSHOT_OPEN_TRIES times before it leaves
            // it out.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            var tries = new List<int>();
            FileStore.SnapshotOpenHookForTests = (path, attempt) =>
            {
                if (path != "user://profile.json")
                    return;
                tries.Add(attempt);
                if (attempt < FileStore.SNAPSHOT_OPEN_TRIES - 1)
                    throw new IOException("held by another program");
            };
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(tries, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(In(Snapshot), Is.EqualTo(godot), "copied at the last try");
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.Not.Contain(FileStore.LEFT_OUT));
            Assert.That(log.Lines, Has.Count.EqualTo(1));
        }

        [Test]
        public void AFileThatCannotBeReadIsLeftOutNeverWrittenAndCopiedByALaterStart()
        {
            // The game cannot read it either. The snapshot is made of the rest and names it in its marker, and nothing
            // writes, replaces or removes it until a later start has copied it beside the snapshot
            // (godot_snapshot_<n>.late-<ms>/): the Unity game never writes over a Godot file the snapshot has no copy of.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store;
            using (new FileStream(Path.Combine(dir, "chat.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(log.Lines, Has.Count.EqualTo(2), "the lock kept the snapshot from reading chat.json");
            Assert.That(log.Lines[0], Does.StartWith("print: [LoneWolf] snapshot " + Snapshot + ": 12 files, "));
            Assert.That(log.Lines[1], Is.EqualTo("warn: [LoneWolf] snapshot: chat.json could not be read; it is left as it is, "
                + "and nothing writes it until a later start copies it"));
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.EndWith("\n" + FileStore.LEFT_OUT + "chat.json\n"));
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "chat.json" }));
            var snapshot = new SortedDictionary<string, byte[]>(godot, StringComparer.Ordinal);
            snapshot.Remove("chat.json");
            Assert.That(In(Snapshot), Is.EqualTo(snapshot));
            log.Lines.Clear();
            Assert.That(store.WriteText("user://chat.json", "{\"new\": 1}"), Is.False);
            Assert.That(store.Rename("user://chat.json", "user://chat.json.bak"), Is.False, "nor moved away");
            Assert.That(store.Rename("user://hud_layout.json", "user://chat.json"), Is.False, "nor replaced");
            Assert.That(store.Remove("user://chat.json"), Is.False);
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True, "the other files are written as before");
            Assert.That(PlatformTestKit.Files(dir)["chat.json"], Is.EqualTo(godot["chat.json"]));
            Assert.That(PlatformTestKit.Files(dir)["hud_layout.json"], Is.EqualTo(godot["hud_layout.json"]));
            Assert.That(log.Lines, Is.EqualTo(new[] { "error: [FileStore] refused: write chat.json (the snapshot has no copy of it yet: PLAN 2.5a)" }),
                "said once");

            // A start that still cannot read it copies nothing and still writes nothing over it.
            log.Lines.Clear();
            clock.UnixTime += 60;
            using (new FileStream(Path.Combine(dir, "chat.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)",
                "warn: [LoneWolf] snapshot: chat.json could not be read again; nothing writes it until a later start copies it" }));
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "chat.json" }));
            Assert.That(store.WriteText("user://chat.json", "{}"), Is.False);
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(2), "logs/ and the snapshot: no late copy, no .partial");

            // The first start that can read it copies it, byte for byte, beside the snapshot; from then on it is written.
            log.Lines.Clear();
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            const string Late = Snapshot + ".late-1780000120500";
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)",
                "print: [LoneWolf] snapshot: chat.json copied late into " + Late }));
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(In(Late), Is.EqualTo(new SortedDictionary<string, byte[]>(StringComparer.Ordinal) { { "chat.json", godot["chat.json"] } }));
            Assert.That(In(Snapshot), Is.EqualTo(snapshot), "the snapshot itself is never changed");
            Assert.That(store.WriteText("user://" + Late + "/chat.json", "{}"), Is.False, "a late copy is a snapshot's too");
            Assert.That(store.WriteText("user://chat.json", "{\"new\": 1}"), Is.True);

            // Later starts find the late copy and make none.
            log.Lines.Clear();
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)" }));
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(3), "logs/, the snapshot and its late copy");
            Assert.That(store.WriteText("user://chat.json", "{}"), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFileWithAReadErrorIsLeftOutAndTheGameSavesAllTheSame(bool whileTheCopyIsChecked)
        {
            // Storage that wears out: a file of the old game opens, and one part of it cannot be read (into its copy, or
            // when the copy is compared with it). The first copy failed as on a full phone, at every start, so the game
            // never saved again. Such a file is left out like one that does not open, with no half of a copy beside.
            var big = new byte[100000];                     // (more than one read)
            for (int i = 0; i < big.Length; i++)
                big[i] = (byte)(i * 31 + (i >> 8));
            GodotPhone();
            PlatformTestKit.Put(dir, "chat.json", big);
            SortedDictionary<string, byte[]> godot = PlatformTestKit.Files(dir);
            int reads = 0, passes = 0;                      // (a pass: from the file's start; the second one checks the copy)
            FileStore.SnapshotReadHookForTests = (path, before) =>
            {
                if (path != "user://chat.json")
                    return;
                reads++;
                if (before == 0)
                    passes++;
                if (before > 0 && (!whileTheCopyIsChecked || passes % 2 == 0))
                    throw new IOException("Input/output error");
            };
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Is.Null, "the game saves");
            Assert.That(StorageGate.Why, Is.EqualTo(""), "and nothing says that it does not");
            Assert.That(store.SnapshotMade, Is.True);
            Assert.That(reads, Is.GreaterThanOrEqualTo(2 * FileStore.SNAPSHOT_OPEN_TRIES), "tried again as a file that does not open");
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "chat.json" }));
            var rest = new SortedDictionary<string, byte[]>(godot, StringComparer.Ordinal);
            rest.Remove("chat.json");
            Assert.That(In(Snapshot), Is.EqualTo(rest), "every other file, and no part of this one");
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.EndWith("\n" + FileStore.LEFT_OUT + "chat.json\n"));
            Assert.That(log.Lines[1], Is.EqualTo("warn: [LoneWolf] snapshot: chat.json could not be read; it is left as it is, "
                + "and nothing writes it until a later start copies it"));
            Assert.That(store.WriteText("user://settings.json", "{}"), Is.True);
            Assert.That(store.WriteText("user://chat.json", "{}"), Is.False, "never written over: nothing has a copy of it");
            Assert.That(PlatformTestKit.Files(dir)["chat.json"], Is.EqualTo(big));

            // A later start that still cannot read it saves as well; the first one that can keeps its copy.
            clock.UnixTime += 60;
            log.Lines.Clear();
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.ClosedWhy, Is.Null);
            Assert.That(StorageGate.Why, Is.EqualTo(""));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)",
                "warn: [LoneWolf] snapshot: chat.json could not be read again; nothing writes it until a later start copies it" }));
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(2), "logs/ and the snapshot: no late copy, no .partial");
            FileStore.SnapshotReadHookForTests = null;
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(In(Snapshot + ".late-1780000120500"),
                Is.EqualTo(new SortedDictionary<string, byte[]>(StringComparer.Ordinal) { { "chat.json", big } }));
            Assert.That(store.WriteText("user://chat.json", "{}"), Is.True);
        }

        [Test]
        public void AReadThatFailsOnceIsTriedAgainAndTheFileIsCopiedWhole()
        {
            GodotPhone();
            PlatformTestKit.Put(dir, "profile.json", new byte[100000]);
            SortedDictionary<string, byte[]> godot = PlatformTestKit.Files(dir);
            bool failed = false;
            FileStore.SnapshotReadHookForTests = (path, before) =>
            {
                if (failed || path != "user://profile.json" || before == 0)
                    return;
                failed = true;
                throw new IOException("Input/output error");
            };
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(failed, Is.True);
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(In(Snapshot), Is.EqualTo(godot));
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)), Does.Not.Contain(FileStore.LEFT_OUT));
            Assert.That(log.Lines, Has.Count.EqualTo(1));
        }

        /// A file that cannot be read: a read of it fails, or it does not open.
        static void Unreadable(string name, bool opens)
        {
            if (opens)
                FileStore.SnapshotReadHookForTests = (path, before) =>
                {
                    if (path == "user://" + name)
                        throw new IOException("Input/output error");
                };
            else
                FileStore.SnapshotOpenHookForTests = (path, attempt) =>
                {
                    if (path == "user://" + name)
                        throw new IOException("cannot be opened");
                };
        }

        [Test]
        public void WhatASaveLeftBehindAndCannotBeReadKeepsNoSaveBack([Values("settings.json", "profile.json")] string save,
            [Values(".bak", ".tmp")] string ending, [Values(true, false)] bool opens)
        {
            // Every save goes to its .tmp first, then makes the old file its .bak (game.gd write_json; Godot puts them over
            // whatever is there: an older save, or a write that was cut short). One of them that the first copy left out is
            // never written over: then the save beside it, which reads well (so that nothing told the player), was never
            // written again, at any start. It is moved beside the snapshot.
            string bak = save + ending;
            GodotPhone();
            PlatformTestKit.Put(dir, bak, "{\n\t\"old\": 1\n}");
            SortedDictionary<string, byte[]> godot = PlatformTestKit.Files(dir);
            var snapshot = new SortedDictionary<string, byte[]>(godot, StringComparer.Ordinal);
            snapshot.Remove(bak);
            Unreadable(bak, opens);
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.LeftOut, Is.EqualTo(new[] { bak }));
            Assert.That(In(Snapshot), Is.EqualTo(snapshot));
            if (ending == ".bak")
                Assert.That(store.WriteText("user://" + bak, "{}"), Is.False, "nothing else takes its place");
            Assert.That(store.Rename("user://hud_layout.json", "user://" + bak), Is.False);
            Assert.That(store.Remove("user://" + bak), Is.False);
            Assert.That(store.Rename("user://nothing.json", "user://nothing.json.bak"), Is.False);
            Assert.That(PlatformTestKit.Files(dir)[bak], Is.EqualTo(godot[bak]), "it stays where it is until the save needs its place");

            log.Lines.Clear();
            var first = new GDict { ["v"] = 1L };
            Assert.That(GameState.WriteJson(store, "user://" + save, first), Is.True, "the game saves");
            const string Late = Snapshot + ".late-1780000000500";
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot: " + bak + ", which could not be read, is kept as it is in " + Late }));
            Assert.That(In(Late), Is.EqualTo(new SortedDictionary<string, byte[]>(StringComparer.Ordinal) { { bak, godot[bak] } }), "byte for byte, never read");
            Assert.That(In(Snapshot), Is.EqualTo(snapshot), "the snapshot itself is never changed");
            Assert.That(PlatformTestKit.Files(dir)[save + ".bak"], Is.EqualTo(godot[save]), "the old save is the .bak now, as in Godot");
            Assert.That(store.ReadText("user://" + save), Is.EqualTo(GodotJson.Stringify(first, "\t")));
            Assert.That(File.Exists(Path.Combine(dir, save + ".tmp")), Is.False, "no .tmp is left");
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(store.WriteText("user://" + Late + "/" + bak, "{}"), Is.False, "a snapshot's file, never written");
            Assert.That(GameState.WriteJson(store, "user://" + save, new GDict { ["v"] = 2L }), Is.True, "and again");
            Assert.That(PlatformTestKit.Files(dir)[save + ".bak"], Is.EqualTo(Encoding.UTF8.GetBytes(GodotJson.Stringify(first, "\t"))));

            // The next start finds it there: nothing is left out, and the save is written.
            log.Lines.Clear();
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)" }));
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(GameState.WriteJson(store, "user://" + save, new GDict { ["v"] = 3L }), Is.True);
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(3), "logs/, the snapshot and the one beside it");
        }

        [Test]
        public void WhatCannotBeMovedStaysLeftOut()
        {
            // Nothing of the Godot game's is written over: where the .bak cannot go beside the snapshot, or the save itself is
            // left out too, all stay as they are and the save is refused, as before.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            Unreadable("settings.json.bak", true);
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            FileStore.SnapshotCopyHookForTests = path => throw new IOException(path + " cannot be moved");
            log.Lines.Clear();
            for (int k = 0; k < 2; k++)
                Assert.That(GameState.WriteJson(store, "user://settings.json", new GDict()), Is.False);
            Assert.That(log.Lines, Is.EqualTo(new[] {
                "error: [LoneWolf] snapshot: settings.json.bak could not be moved: IOException: user://settings.json.bak cannot be moved",
                "error: [FileStore] refused: rename settings.json.bak (the snapshot has no copy of it yet: PLAN 2.5a)" }), "said once");
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "settings.json.bak" }));
            foreach (string name in new[] { "settings.json", "settings.json.bak" })
                Assert.That(PlatformTestKit.Files(dir)[name], Is.EqualTo(godot[name]), name);
            Assert.That(File.Exists(Path.Combine(dir, "settings.json.tmp")), Is.False);
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(2), "logs/ and the snapshot: no empty folder beside it");
            FileStore.SnapshotCopyHookForTests = null;
            Assert.That(GameState.WriteJson(store, "user://settings.json", new GDict()), Is.True, "the next save tries again");

            // The save unreadable too: nothing is touched (the player reads why: CarryOver).
            PlatformTestKit.RemoveFolder(dir);
            dir = PlatformTestKit.NewFolder();
            GodotPhone();
            PlatformTestKit.Put(dir, "settings.json.tmp", "{\n\t\"cut");
            godot = PlatformTestKit.Files(dir);
            var all = new[] { "settings.json", "settings.json.bak", "settings.json.tmp" };
            FileStore.SnapshotReadHookForTests = (path, before) =>
            {
                if (path.StartsWith("user://settings.json", StringComparison.Ordinal))
                    throw new IOException("Input/output error");
            };
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.LeftOut, Is.EqualTo(all));
            Assert.That(GameState.WriteJson(store, "user://settings.json", new GDict()), Is.False);
            foreach (string name in all)
                Assert.That(PlatformTestKit.Files(dir)[name], Is.EqualTo(godot[name]), name);
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(2));

            // It reads again at a later start, the two beside it do not: each goes beside the snapshot, and the save is written.
            FileStore.SnapshotReadHookForTests = (path, before) =>
            {
                if (path == "user://settings.json.bak" || path == "user://settings.json.tmp")
                    throw new IOException("Input/output error");
            };
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "settings.json.bak", "settings.json.tmp" }));
            Assert.That(GameState.WriteJson(store, "user://settings.json", new GDict()), Is.True);
            Assert.That(PlatformTestKit.Files(dir)["settings.json.bak"], Is.EqualTo(godot["settings.json"]));
            var beside = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string folder in Directory.GetDirectories(dir, Snapshot + ".late-*"))
                foreach (KeyValuePair<string, byte[]> e in In(Path.GetFileName(folder)))
                    beside.Add(e.Key, e.Value);
            Assert.That(beside.Keys, Is.EqualTo(all), "the save's own late copy, and the two");
            foreach (string name in all)
                Assert.That(beside[name], Is.EqualTo(godot[name]), name);
            Assert.That(FileStore.OpenForGame(dir, Version, clock, log).LeftOut, Is.Empty);
        }

        [Test]
        public void ALateCopyThatFailsLeavesNothingAndTheFileStaysLeftOut()
        {
            // Like the snapshot, a late copy that is not its file (or a full phone) is removed again; the file it was
            // for is still never written, and a later start tries again. A file that is gone needs no copy.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore.SnapshotOpenHookForTests = (path, attempt) =>
            {
                if (path == "user://chat.json" || path == "user://logs/godot.log")
                    throw new IOException("cannot be read");
            };
            FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)),
                Does.EndWith("\n" + FileStore.LEFT_OUT + "chat.json\n" + FileStore.LEFT_OUT + "logs/godot.log\n"));
            FileStore.SnapshotOpenHookForTests = null;
            FileStore.SnapshotCopiedHookForTests = (path, copy) => File.WriteAllText(copy, "not the file");
            log.Lines.Clear();
            clock.UnixTime += 60;
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)",
                "error: [LoneWolf] snapshot: the late copy failed: IOException: the copy of chat.json is not the file",
                "warn: [LoneWolf] snapshot: chat.json was not copied; nothing writes it until a later start copies it",
                "warn: [LoneWolf] snapshot: logs/godot.log was not copied; nothing writes it until a later start copies it" }));
            Assert.That(store.LeftOut, Is.EqualTo(new[] { "chat.json", "logs/godot.log" }));
            Assert.That(Directory.GetDirectories(dir), Has.Length.EqualTo(2), "logs/ and the snapshot: the late copy is gone");
            Assert.That(store.WriteText("user://logs/godot.log", "x"), Is.False);
            Assert.That(PlatformTestKit.Files(dir)["logs/godot.log"], Is.EqualTo(godot["logs/godot.log"]));

            // The next start: the log is gone (nothing to copy), chat.json is copied.
            FileStore.SnapshotCopiedHookForTests = null;
            File.Delete(Path.Combine(dir, "logs", "godot.log"));
            log.Lines.Clear();
            clock.UnixTime += 60;
            store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] snapshot " + Snapshot + " (made before)",
                "print: [LoneWolf] snapshot: chat.json copied late into " + Snapshot + ".late-1780000120500" }));
            Assert.That(store.LeftOut, Is.Empty);
            Assert.That(store.WriteText("user://logs/godot.log", "x"), Is.True);
        }
    }
}
