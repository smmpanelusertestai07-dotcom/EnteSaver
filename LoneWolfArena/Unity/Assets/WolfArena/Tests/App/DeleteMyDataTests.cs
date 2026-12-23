// ui lane: DELETE MY DATA on the game's own FileStore, over a phone the Godot game used: settings_account.gd 19eeff1
// run_delete's forget_everything and erase_files, with the data lane's carry-over steps (Tools/ported_from/data.txt,
// rules 2 and 3): SettingsAccount.ForgetEverything and EraseAll. Every file the game writes on the phone goes, the Godot
// game's and the Unity app's, and with them the snapshot the Unity app's first start made of the Godot files
// (godot_snapshot_<versionCode>/, its late and half-made copies); what DELETE MY DATA keeps by design stays; the next
// start is a first run; a file it could not delete is named, so the notice never says it is gone; the app's frame loop
// erases the files when the lobby's scene goes during FLUSH_S (SettingsAccount.Step in App's Pump). The port's own: the
// crash reports' log (CrashLog, Unity only) keeps no line logged before DELETE MY DATA, and a player's OFF. The panel's
// half (asking twice, CANCEL, the lobby only, the waits, the notices) is Tests/UI/SettingsAccountTests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class DeleteMyDataTests
    {
        const long Version = 1001;
        const string Snapshot = "godot_snapshot_1001";
        const string User = "user://";

        /// Every save the game keeps on the phone, by the names its code writes them under: GameState's, NetChat's,
        /// ServerApi's, DeviceRestore's state, the crash reports' choice and running marker, Cloud's identity key and
        /// session file (also as a test run's role names them: LW_NET_ROLE, an Editor's or a Godot debug build's), and the
        /// key store's note of an account whose key is in the phone's key store (IdentityKeys.NotePath of the key file's
        /// path), and the match server's seat an app closed in a match comes back to (MatchResume.PATH: a .json at the
        /// top of user://, so EraseAll's extensions take it). EveryFileTheGamesCodeNamesIsOneThisTestKnows holds the
        /// game's code to this list.
        static readonly string[] Saves =
        {
            GameState.SETTINGS_PATH, GameState.PROFILE_PATH, GameState.HUD_PATH, NetChat.CHAT_PATH,
            ServerApi.ORDER_PATH, ServerApi.BONUS_PATH, ServerApi.RECOVERY_PATH, DeviceRestore.STATE_PATH,
            DiagPrefs.PATH, DiagLog.MARKER, MatchResume.PATH,
            "user://net_identity.key", "user://net_identity_host.key", "user://match_resume.bin", "user://match_resume_host.bin",
            "user://net_identity_keystore.json", "user://net_identity_host_keystore.json",
        };

        /// What DELETE MY DATA keeps by design: the forgets the game's server still owes (DeviceRestore sends them
        /// later), the snapshot's marker (it says the snapshot is erased, so no later start takes the new guest's files
        /// for the Godot game's), the engine's current log (CacheCleaner's rule), a file the game does not write, a
        /// hidden file.
        static readonly string[] Kept =
        {
            ".hidden", "logs/godot.log", "notes.txt", "restore_forget.owed", FileStore.SNAPSHOT_MARKER,
        };

        string dir;
        TestLines log;
        StillClock clock;

        [SetUp]
        public void MakeFolder()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            NetChat.ResetForTest();
            NoHooks();
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            clock = new StillClock { UnixTime = 1780000000.5 };
        }

        [TearDown]
        public void RemoveFolder()
        {
            NoHooks();
            NetChat.ResetForTest();
            CarryOver.ResetForTests();
            Services.Reset();
            PlatformTestKit.RemoveFolder(dir);
        }

        static void NoHooks()
        {
            FileStore.SnapshotCopyHookForTests = null;
            FileStore.SnapshotOpenHookForTests = null;
            FileStore.SnapshotCopiedHookForTests = null;
            FileStore.SnapshotEraseHookForTests = null;
        }

        static string Rel(string userPath) => userPath.Substring(User.Length);

        GameState NewGame(IFileStore store) =>
            new GameState(store, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);

        /// A phone the Godot game used: each save (settings.json that this build cannot read, a profile.json that does
        /// not verify) with its .bak and a .tmp a write left, the owed forgets, the engine's caches and logs, a file the
        /// game does not write, a hidden file. Returns its files.
        SortedDictionary<string, byte[]> GodotPhone()
        {
            foreach (string save in Saves.Concat(new[] { DeviceRestore.OWED_PATH }))
            {
                string rel = Rel(save);
                string text = save == GameState.SETTINGS_PATH ? "{not json" : save == GameState.PROFILE_PATH ? "{\"name\": \"WOLF\"}" : "{\"a\": 1}";
                PlatformTestKit.Put(dir, rel, text);
                PlatformTestKit.Put(dir, rel + ".bak", text);
                PlatformTestKit.Put(dir, rel + ".tmp", "{\"cut");
            }
            PlatformTestKit.Put(dir, "shader_cache/2f/a1.cache", "s");
            PlatformTestKit.Put(dir, "vulkan/pipelines.cache", "v");
            PlatformTestKit.Put(dir, "logs/godot2026-11-01T10.00.00.log", "old\n");
            PlatformTestKit.Put(dir, "logs/godot.log", "line\n");
            PlatformTestKit.Put(dir, "notes.txt", "not the game's");
            PlatformTestKit.Put(dir, ".hidden", "h");
            return PlatformTestKit.Files(dir);
        }

        /// The files below the top-level folder `folder` (paths relative to it).
        SortedDictionary<string, byte[]> In(string folder)
        {
            var inside = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in PlatformTestKit.Files(dir))
            {
                if (e.Key.StartsWith(folder + "/", StringComparison.Ordinal))
                    inside[e.Key.Substring(folder.Length + 1)] = e.Value;
            }
            return inside;
        }

        /// The entries at the top of the files folder named godot_snapshot_* (any letter case).
        string[] SnapshotEntries() => Directory.GetFileSystemEntries(dir).Select(Path.GetFileName)
            .Where(n => n.StartsWith(FileStore.SNAPSHOT_PREFIX, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();

        [Test]
        public void TheSnapshotsNameIsFileStores()
        {
            // The UI assembly cannot see FileStore (App's): SettingsAccount keeps its own copy of the prefix for Left.
            Assert.That(SettingsAccount.SNAPSHOT_PREFIX, Is.EqualTo(FileStore.SNAPSHOT_PREFIX));
        }

        [Test]
        public void EveryFileTheGameWritesIsGoneAndTheNextStartIsAFirstRun()
        {
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(store.SnapshotMade, Is.True);
            foreach (string cache in new[] { "shader_cache/2f/a1.cache", "vulkan/pipelines.cache" })
                Assert.That(godot.Remove(cache), Is.True, cache);
            Assert.That(In(Snapshot), Is.EqualTo(godot), "the snapshot holds every Godot file but the engine's caches (SnapshotTests)");
            Services.Register<IFileStore>(store);
            GameState game = NewGame(store);
            Services.Register(game);
            game.LoadAll();
            Assert.That(game.SettingsReadOnly && game.ProfileReadOnly, Is.True,
                "the Godot saves this build could not take in are kept read-only (and quarantined) in the migration window");
            // The Unity app's own: a write its store left cut short, a quarantine copy of each save, a late copy of the
            // snapshot, a copy an earlier start left half made, one in another letter case.
            var written = new List<string>();
            foreach (string save in Saves)
            {
                string rel = Rel(save);
                PlatformTestKit.Put(dir, rel + FileStore.WRITING, "{\"cut");
                string copy = CarryOver.Quarantine(store, clock, log, save, "a test's");
                Assert.That(copy, Does.StartWith(save + CarryOver.COPY_MARK));
                written.AddRange(new[] { rel, rel + ".bak", rel + ".tmp", rel + FileStore.WRITING, Rel(copy) });
            }
            written.AddRange(new[] { "restore_forget.owed.bak", "restore_forget.owed.tmp", "shader_cache/2f/a1.cache",
                "vulkan/pipelines.cache", "logs/godot2026-11-01T10.00.00.log" });
            PlatformTestKit.Put(dir, Snapshot + FileStore.LATE + "1780000060500/chat.json", "{}");
            PlatformTestKit.Put(dir, Snapshot + ".partial-1779999999000/settings.json", "{\"half\": 1}");
            PlatformTestKit.Put(dir, "GODOT_SNAPSHOT_7/profile.json", "{}");
            SortedDictionary<string, byte[]> before = PlatformTestKit.Files(dir);
            foreach (string rel in written)
                Assert.That(before.ContainsKey(rel), Is.True, rel + " is on the phone before");
            Assert.That(SnapshotEntries(), Is.EqualTo(new[] { "GODOT_SNAPSHOT_7", Snapshot, Snapshot + ".late-1780000060500",
                Snapshot + ".partial-1779999999000" }));

            // run_delete: forget_everything, then (FLUSH_S later) the files.
            log.Lines.Clear();
            SettingsAccount.ForgetEverything();
            int erased = SettingsAccount.EraseAll(store);

            SortedDictionary<string, byte[]> after = PlatformTestKit.Files(dir);
            foreach (string rel in written)
                Assert.That(after.ContainsKey(rel), Is.False, rel + " is gone");
            Assert.That(SnapshotEntries(), Is.Empty, "the snapshot of the Godot files is gone, with its late and half-made copies");
            Assert.That(after.Keys, Is.EqualTo(Kept), "nothing but what DELETE MY DATA keeps by design");
            Assert.That(after["restore_forget.owed"], Is.EqualTo(before["restore_forget.owed"]));
            Assert.That(erased, Is.EqualTo(before.Count - after.Count), "the count is the files that went");
            Assert.That(File.ReadAllText(Path.Combine(dir, FileStore.SNAPSHOT_MARKER)),
                Is.EqualTo(Snapshot + "\n" + FileStore.ERASED + "1780000000500 " + FileStore.BY_DELETE_MY_DATA + "\n"),
                "the marker stays and says the snapshot is erased, when and why");
            Assert.That(SettingsAccount.Left(store), Is.Empty, "the notice may say everything is deleted");
            Assert.That(CarryOver.Lines(), Is.Empty, "no unreadable file is left to tell of");
            Assert.That(game.SettingsReadOnly || game.ProfileReadOnly, Is.False, "the new guest's saves are written again");
            Assert.That(GameScenes.GuestOk(game), Is.False, "the guest login comes back");

            // The next start makes no snapshot of the new guest's files and is a first run.
            Services.Reset();
            log.Lines.Clear();
            FileStore next = FileStore.OpenForGame(dir, Version, clock, log);
            Assert.That(next.ClosedWhy, Is.Null);
            Assert.That(next.SnapshotMade, Is.False);
            Assert.That(next.SnapshotErased, Is.True);
            Assert.That(SnapshotEntries(), Is.Empty);
            GameState restarted = NewGame(next);
            restarted.LoadAll();
            string empty = PlatformTestKit.NewFolder();
            try
            {
                GameState fresh = NewGame(FileStore.OpenForGame(empty, Version, clock, new TestLines()));
                fresh.LoadAll();
                Assert.That(GodotJson.Stringify(restarted.Profile), Is.EqualTo(GodotJson.Stringify(fresh.Profile)), "a new install's profile");
                Assert.That(GodotJson.Stringify(restarted.Settings), Is.EqualTo(GodotJson.Stringify(fresh.Settings)), "a new install's settings");
            }
            finally
            {
                PlatformTestKit.RemoveFolder(empty);
            }
            Assert.That(GameScenes.GuestOk(restarted), Is.False);
            Assert.That(restarted.SettingsReadOnly || restarted.ProfileReadOnly, Is.False);
            Assert.That(CarryOver.Lines(), Is.Empty);
        }

        [Test]
        public void ASaveTheSnapshotLeftOutStaysOnceAndIsNamed()
        {
            // data.txt rule 3: a file the first start could not copy is held back from the game's writes until the
            // snapshot is erased, and erase_files runs before that erase: DELETE MY DATA leaves it once (Left names it,
            // so the notice is LEFT_TEXT's), and the next DELETE MY DATA deletes it.
            GodotPhone();
            FileStore.SnapshotOpenHookForTests = (path, attempt) =>
            {
                if (path == NetChat.CHAT_PATH)
                    throw new IOException("cannot be read");
            };
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            FileStore.SnapshotOpenHookForTests = null;
            Assert.That(store.LeftOut, Is.EqualTo(new[] { Rel(NetChat.CHAT_PATH) }));
            Services.Register<IFileStore>(store);

            SettingsAccount.EraseAll(store);
            Assert.That(SettingsAccount.Left(store), Is.EqualTo(new[] { NetChat.CHAT_PATH }));
            Assert.That(File.Exists(Path.Combine(dir, Rel(NetChat.CHAT_PATH))), Is.True);
            Assert.That(SnapshotEntries(), Is.Empty);
            Assert.That(SettingsAccount.DoneText(false, true, false), Does.StartWith(SettingsAccount.LEFT_TEXT));

            Assert.That(SettingsAccount.EraseAll(store), Is.EqualTo(1));
            Assert.That(SettingsAccount.Left(store), Is.Empty);
            Assert.That(PlatformTestKit.Files(dir).Keys, Is.EqualTo(Kept));
        }

        [Test]
        public void ARunThatWritesNothingDeletesNothingAndSaysSo()
        {
            // A run whose snapshot could not be made writes and removes nothing (FileStore.ClosedWhy): DELETE MY DATA
            // deletes no file there (erase_files' count, Godot's, still counts what CLEAR CACHE's scan found), and Left
            // names the saves still there, so the notice does not say they are gone.
            SortedDictionary<string, byte[]> godot = GodotPhone();
            FileStore.SnapshotCopyHookForTests = path => throw new IOException("No space left on device");
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            FileStore.SnapshotCopyHookForTests = null;
            Assert.That(store.ClosedWhy, Does.Contain("No space left on device"));
            Services.Register<IFileStore>(store);

            SettingsAccount.EraseAll(store);
            Assert.That(PlatformTestKit.Files(dir), Is.EqualTo(godot), "every file as it was");
            List<string> left = SettingsAccount.Left(store);
            foreach (string save in Saves)
                Assert.That(left, Does.Contain(save));
            Assert.That(left, Does.Contain("user://shader_cache/2f/a1.cache"));
        }

        // ------------------------------------------------------------ the app's frame loop

        [Test]
        public void TheAppsFrameLoopErasesTheFilesWhenTheLobbyGoesDuringFlushS()
        {
            // run_delete awaits the SceneTree's timers, which outlive the panel and its scene: a match found during
            // FLUSH_S changes the scene (lobby.gd close_layers leaves a busy panel to it), and erase_files() still runs,
            // with no notice. In the app those waits are SettingsAccount.Step, which RegisterUi puts in App's Pump: the
            // app as it starts (AppRoot.Start on a files folder of its own), the panel on a lobby's document, the lobby
            // gone during FLUSH_S, then a frame of the app's loop (nobody steps the panel any more).
            int frameRate = Application.targetFrameRate;
            var lobby = new GameObject("Lobby");
            try
            {
                ResetTheApp();
                PlatformServices.GivenFolder = dir;
                AppRoot.Start();
                Assert.That(Services.Get<IFileStore>().Root, Is.EqualTo(Path.GetFullPath(dir)), "the test's own files folder");
                // The game's files after a while of play.
                foreach (string save in Saves)
                    PlatformTestKit.Put(dir, Rel(save), "{\"a\": 1}");
                PlatformTestKit.Put(dir, "shader_cache/2f/a1.cache", "s");
                PlatformTestKit.Put(dir, "logs/godot2026-11-01T10.00.00.log", "old\n");
                var p = new SettingsPanel();
                p.Ready(new Vector2(1280f, 720f));
                UiRoot.Create(lobby.transform).rootVisualElement.Add(p);
                p.ShowTab(5);
                ((UiButton)p.Q("DeleteData")).EmitPressed();
                ((UiButton)p.Question.Q("ConfirmOk")).EmitPressed();
                ((UiButton)p.Question.Q("ConfirmOk")).EmitPressed();     // DELETE FOREVER
                var text = p.Q<Label>("EraseText");
                Assert.That(text.text, Is.EqualTo("Deleting your data..."), "no relay to wait for: forget_everything ran");
                Assert.That(SettingsAccount.Deleting, Is.True);

                UnityEngine.Object.DestroyImmediate(lobby);             // the lobby's scene goes, the panel with it
                Assert.That(p.panel, Is.Null);
                foreach (string save in new[] { GameState.PROFILE_PATH, NetChat.CHAT_PATH, "user://net_identity.key" })
                    Assert.That(File.Exists(Path.Combine(dir, Rel(save))), Is.True, save + " is there during FLUSH_S (erase_files' to delete)");
                Pump.StepForTests(SettingsAccount.FLUSH_S);

                Assert.That(SettingsAccount.Deleting, Is.False, "the run is over");
                foreach (string save in Saves)
                    Assert.That(File.Exists(Path.Combine(dir, Rel(save))), Is.False, save + " is gone");
                Assert.That(File.Exists(Path.Combine(dir, "shader_cache", "2f", "a1.cache")), Is.False, "the caches too");
                Assert.That(File.Exists(Path.Combine(dir, "logs", "godot2026-11-01T10.00.00.log")), Is.False, "and the old logs");
                Assert.That(SnapshotEntries(), Is.Empty, "and the snapshot the app's first start made");
                Assert.That(text.text, Is.EqualTo("Deleting your data..."), "no notice: the panel is gone");
                Assert.That(UiLayout.IsVisible(p.Q("EraseOk")), Is.False);
            }
            finally
            {
                if (lobby != null)
                    UnityEngine.Object.DestroyImmediate(lobby);
                ResetTheApp();
                PlatformServices.GivenFolder = null;
                Application.targetFrameRate = frameRate;
            }
        }

        /// What AppRoot.Start made goes (AppRootDataStepsTests' reset, with the ui lane's), so the next start, this
        /// test's or another's, starts the app again; no run of DELETE MY DATA is left.
        static void ResetTheApp()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            DataAppEvents.ResetForTests();
            WolfArena.Game.Audio.ResetForTests();
            CarryOver.ResetForTests();
            NetChat.ResetForTest();
            KeyboardLift.ResetForTests();
            SettingsAccount.ResetForTests();
            CrashLog.Stop();
        }

        // ------------------------------------------------------------ the crash reports (Unity only)

        /// The crash reports' log over the game's own files (CrashLog, its switch SettingsCrash's): DELETE MY DATA leaves
        /// no line logged before it in a file, neither in a queued report nor in the running marker, and the notice may
        /// still say everything is deleted; a frame later a player's OFF is written again with fresh counters (ON is a
        /// new install's: no file), and this run's marker with only what was logged since.
        [TestCase(false)]
        [TestCase(true)]
        public void DeleteMyDataLeavesNoCrashLineFromBeforeIt(bool on)
        {
            FileStore store = FileStore.OpenForGame(dir, Version, clock, log);
            Services.Register<IFileStore>(store);
            try
            {
                DiagLog diag = CrashLog.Start(store, clock, null);
                Debug.Log("WolfArena: SECRET-LINE logged");
                LogAssert.Expect(LogType.Exception, new Regex("SECRET-LINE thrown"));
                try
                {
                    throw new InvalidOperationException("SECRET-LINE thrown");
                }
                catch (InvalidOperationException e)
                {
                    Debug.LogException(e);
                }
                Pump.StepForTests(0.0);                     // the exception made into a report
                diag.SceneChanged("Lobby");                 // the marker written with the ring's tail
                Assert.That(diag.Queue.Files(), Has.Count.EqualTo(1), "a report waits to be sent");
                Assert.That(File.ReadAllText(Path.Combine(dir, Rel(diag.Queue.Files()[0]))), Does.Contain("SECRET-LINE"), "the report's log");
                Assert.That(File.ReadAllText(Path.Combine(dir, Rel(DiagLog.MARKER))), Does.Contain("SECRET-LINE"), "the marker's tail");
                if (!on)
                {
                    SettingsCrash.SetOn(false);             // the player's OFF (the day's counters stay till DELETE MY DATA)
                    Assert.That(diag.Queue.Files(), Is.Empty);
                    Assert.That(DiagPrefs.Load(store).MadeToday, Is.EqualTo(1));
                }

                // run_delete: forget_everything, then the files; the crash log's writes wait for the next frame.
                SettingsAccount.ForgetEverything();
                SettingsAccount.EraseAll(store);
                Assert.That(SettingsAccount.Left(store), Is.Empty, "the notice may say everything is deleted");
                Assert.That(File.Exists(Path.Combine(dir, Rel(DiagPrefs.PATH))), Is.False, "the choice goes with the files");
                Debug.Log("WolfArena: logged after the delete");
                Pump.StepForTests(0.0);                     // ICrashReports.AfterDeleteMyData's writes

                foreach (KeyValuePair<string, byte[]> f in PlatformTestKit.Files(dir))
                    Assert.That(Encoding.UTF8.GetString(f.Value), Does.Not.Contain("SECRET-LINE"), f.Key + ": no line from before DELETE MY DATA");
                Assert.That(diag.Queue.Files(), Is.Empty, "no report waits to be sent");
                DiagMarker marker = DiagMarker.Load(store);
                Assert.That(marker, Is.Not.Null, "this run's marker is written again");
                Assert.That(marker.Tail, Has.Some.Match("I WolfArena: logged after the delete$"), "with what was logged since");
                DiagPrefs prefs = DiagPrefs.Load(store);
                Assert.That(prefs.On, Is.EqualTo(on), on ? "ON" : "the player's OFF stays");
                Assert.That(File.Exists(Path.Combine(dir, Rel(DiagPrefs.PATH))), Is.EqualTo(!on),
                    on ? "ON is a new install's: no file" : "OFF written again");
                Assert.That(prefs.MadeToday, Is.EqualTo(0), "fresh counters");
                Assert.That(prefs.HashesToday, Is.Empty);
                Assert.That(SettingsCrash.On, Is.EqualTo(on), "the switch shows it");
            }
            finally
            {
                CrashLog.Stop();
                Pump.ResetForTests();
            }
        }

        // ------------------------------------------------------------ the game's files are this test's

        [Test]
        public void EveryFileTheGamesCodeNamesIsOneThisTestKnows()
        {
            // A lane that gives the game a new file on the phone adds it to Saves here, and DELETE MY DATA must delete it
            // (SettingsAccount.EraseAll): a user:// path in the game's code (comments left out) is user:// itself (a
            // folder the code lists), a save of Saves, the owed forgets, or the start of a role's key or session file.
            if (!Application.isEditor)
                Assert.Ignore("reads the project's source: the Editor only");
            Assert.That(Literals("a(\"user://x\"); // \"user://y\"\n/* \"user://z\" */ b('\"', @\"q\"\"r\", $\"{c(\"user://w\")}{{\");"),
                Is.EqualTo(new[] { "user://x", "q\"r", "user://w", "{}{" }), "the reader");
            var known = new HashSet<string>(Saves, StringComparer.Ordinal)
            {
                User, DeviceRestore.OWED_PATH, "user://net_identity", "user://match_resume",
            };
            string scripts = Path.Combine(Application.dataPath, "WolfArena", "Scripts");
            var seen = new SortedSet<string>(StringComparer.Ordinal);
            var unknown = new List<string>();
            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                foreach (string text in Literals(File.ReadAllText(file)))
                {
                    if (!text.StartsWith(User, StringComparison.Ordinal))
                        continue;
                    seen.Add(text);
                    if (!known.Contains(text))
                        unknown.Add(file.Substring(scripts.Length + 1).Replace('\\', '/') + ": " + text);
                }
            }
            Assert.That(unknown, Is.Empty, "a file of the game this test does not know: DELETE MY DATA must delete it");
            // (the code names a key and a session file by their start: "user://net_identity" + role + ".key", and the
            // key store's note by its key file's path: IdentityKeys.NotePath)
            Assert.That(seen, Is.SupersetOf(known.Where(p => !p.EndsWith(".key", StringComparison.Ordinal)
                && !p.EndsWith(".bin", StringComparison.Ordinal) && !p.EndsWith("_keystore.json", StringComparison.Ordinal))),
                "the reader finds every path the game's code names");
            Assert.That(IdentityKeys.NotePath("user://net_identity.key"), Is.EqualTo("user://net_identity_keystore.json"));
            Assert.That(IdentityKeys.NotePath("user://net_identity_host.key"), Is.EqualTo("user://net_identity_host_keystore.json"));
        }

        /// The texts of a C# source's string literals ("...", @"...", $"...", $@"..." and @$"..."; an interpolated
        /// string's holes read as code, each hole "{}" in its text), comments and character literals left out.
        static List<string> Literals(string s)
        {
            var found = new List<string>();
            int i = 0;
            ReadCode(s, ref i, found, false);
            return found;
        }

        /// Reads code from s[i] on (Literals); inside an interpolated string's hole (hole true) it stops after the '}'
        /// that closes it.
        static void ReadCode(string s, ref int i, List<string> found, bool hole)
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
                }
                else if (c == '/' && d == '*')
                {
                    int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? s.Length : end + 2;
                }
                else if (c == '\'')
                {
                    for (i++; i < s.Length && s[i] != '\'' && s[i] != '\n'; i++)
                    {
                        if (s[i] == '\\')
                            i++;
                    }
                    i++;
                }
                else if (c == '"' || ((c == '@' || c == '$') && (d == '"' || d == '@' || d == '$')))
                {
                    var text = new StringBuilder();
                    ReadString(s, ref i, found, text);
                    found.Add(text.ToString());
                }
                else
                {
                    i++;
                    if (hole && c == '{')
                        depth++;
                    else if (hole && c == '}' && depth-- == 0)
                        return;
                }
            }
        }

        /// Reads the string literal at s[i] into text, the literals in its holes into found (before it).
        static void ReadString(string s, ref int i, List<string> found, StringBuilder text)
        {
            bool verbatim = false, interpolated = false;
            for (; i < s.Length && s[i] != '"'; i++)
            {
                verbatim |= s[i] == '@';
                interpolated |= s[i] == '$';
            }
            i++;
            while (i < s.Length)
            {
                char c = s[i];
                char d = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '"' && verbatim && d == '"')
                {
                    text.Append('"');
                    i += 2;
                }
                else if (c == '"')
                {
                    i++;
                    return;
                }
                else if (!verbatim && c == '\\')
                {
                    text.Append(c).Append(d);
                    i += 2;
                }
                else if (!verbatim && c == '\n')
                    return;
                else if (interpolated && (c == '{' || c == '}') && d == c)
                {
                    text.Append(c);
                    i += 2;
                }
                else if (interpolated && c == '{')
                {
                    i++;
                    text.Append("{}");
                    ReadCode(s, ref i, found, true);
                }
                else
                {
                    text.Append(c);
                    i++;
                }
            }
        }
    }
}
