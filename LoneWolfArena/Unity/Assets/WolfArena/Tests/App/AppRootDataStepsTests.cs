// Data lane (STEP 2e): AppRoot's data steps as the app runs them. RegisterPlatform: ILog, IClock, the files folder's
// FileStore with its first-run snapshot of the Godot files made before anything reads or writes one, IPlatform.
// RegisterData: the Guard and Game autoloads (guard.gd's and game.gd's _ready: Save/DataStart.cs), the Guard's speed
// check in App's Pump, its APK check at the end of the first frame, the app's pause and resume, apply_settings' frame
// rate; the launch check of a test build on a phone. RegisterAudio: the app's Audio as IAudio, its buses the loaded
// settings'. WolfArena.App.Tests is a PlayMode assembly (the App's code runs in the Editor's play mode); the engine-free
// half is Tests/Save/DataStartTests (EditMode and dotnet) and RegisterAudio's Tests/Game/Audio/AudioRegisterTests
// (EditMode). Every test has a files folder of its own (PlatformServices.GivenFolder, or a FileStore on it); a phone is
// PlatformTests' stand-in for Android's Java calls.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class AppRootDataStepsTests
    {
        /// make_save.gd's TEST_ID: Godot signed the golden profiles for it with "dev".
        const string TestId = "test-device-0001";
        /// The snapshot folder of an app whose versionCode is BuildInfo.UnityVersionCode (every start off a phone).
        static readonly string Snapshot = FileStore.SNAPSHOT_PREFIX + BuildInfo.UnityVersionCode.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string folder;
        int frameRate;
        LogLines logs;

        [SetUp]
        public void Prepare()
        {
            frameRate = Application.targetFrameRate;
            ResetTheApp();
            folder = PlatformTestKit.NewFolder();
            PlatformServices.GivenFolder = folder;
            logs = new LogLines();
        }

        [TearDown]
        public void Restore()
        {
            logs.Dispose();
            ResetTheApp();
            PlatformServices.GivenFolder = null;
            LaunchCheck.AskedForTests = null;
            PlatformTestKit.RemoveFolder(folder);
            Application.targetFrameRate = frameRate;
        }

        /// The tests' reset of the app's services (PLAN 2.2) and of what the data steps keep for the app's whole run, so
        /// the next AppRoot.Start (this fixture's or another's) starts them again.
        static void ResetTheApp()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            DataAppEvents.ResetForTests();
            Audio.ResetForTests();
            CarryOver.ResetForTests();
            CrashLog.Stop();
        }

        // ------------------------------------------------------------------ AppRoot.Start

        [Test]
        public void AppRootStartsTheDataLanesServicesInGodotsAutoloadOrder()
        {
            AppRoot.Start();

            Assert.That(Services.Get<ILog>(), Is.InstanceOf<Log>());
            Assert.That(Services.Get<IClock>(), Is.InstanceOf<Clock>());
            var files = Services.Get<IFileStore>() as FileStore;
            Assert.That(files, Is.Not.Null, "IFileStore is the files folder's FileStore");
            Assert.That(files.Root, Is.EqualTo(Path.GetFullPath(folder)));
            Assert.That(files.SnapshotMade, Is.True, "the app's first start in this folder");
            Assert.That(files.SnapshotFolder, Is.EqualTo(Snapshot));
            Assert.That(files.ClosedWhy, Is.Null, "the snapshot is made: writes go ahead");
            Assert.That(File.Exists(Path.Combine(folder, FileStore.SNAPSHOT_MARKER)));
            Assert.That(Directory.Exists(Path.Combine(folder, Snapshot)));
            Assert.That(Services.Get<IPlatform>(), Is.InstanceOf<Platform>());

            Guard guard = Services.Get<Guard>();
            GameState game = Services.Get<GameState>();
            Assert.That(game.ReleaseBuild, Is.False, "the Editor is no release build");
            Assert.That(DataAppEvents.Instance, Is.Not.Null);
            Assert.That(DataAppEvents.Instance.Guard, Is.SameAs(guard));
            Assert.That(DataAppEvents.Instance.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"));

            var audio = Services.Get<IAudio>() as Audio;
            Assert.That(audio, Is.Not.Null, "IAudio is the app's Audio");
            Assert.That(Services.Get<Audio>(), Is.SameAs(audio));
            Assert.That(Audio.Ensure(), Is.SameAs(audio), "the one Audio of the app");
            Assert.That(audio.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"));

            int snapshot = logs.IndexOf("Log: [LoneWolf] snapshot " + Snapshot + ": 0 files, 0 bytes");
            int user = logs.IndexOf("Log: WolfArena: user:// = " + files.Root);
            Assert.That(snapshot, Is.GreaterThanOrEqualTo(0), logs.All);
            Assert.That(user, Is.GreaterThan(snapshot), "the folder's line comes once its snapshot is made");
        }

        [Test]
        public void TheSnapshotIsMadeBeforeTheDataStepReadsAGodotFile()
        {
            // A Godot settings file that cannot be read (cut short): the data step quarantines it (PLAN 2.5b: a copy beside
            // it, the file kept as it is). The snapshot has the file as Godot left it and not the copy: it was whole before
            // the first read.
            byte[] cut = Encoding.UTF8.GetBytes("{\"fps\": 120,");
            PlatformTestKit.Put(folder, "settings.json", cut);

            AppRoot.Start();

            Assert.That(File.ReadAllBytes(Path.Combine(folder, Snapshot, "settings.json")), Is.EqualTo(cut));
            Assert.That(PlatformTestKit.Files(Path.Combine(folder, Snapshot)).Keys, Is.EqualTo(new[] { "settings.json" }),
                "the snapshot holds the Godot file alone");
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "settings.json")), Is.EqualTo(cut), "never written over");
            string[] copies = Directory.GetFiles(folder, "settings.json.unreadable-*");
            Assert.That(copies.Length, Is.EqualTo(1), "its quarantine copy, beside it");
            Assert.That(File.ReadAllBytes(copies[0]), Is.EqualTo(cut));
            Assert.That(Services.Get<GameState>().SettingsReadOnly, Is.True, "PLAN 2.5b: read-only");
            int snapshot = logs.IndexOf("Log: [LoneWolf] snapshot " + Snapshot + ": 1 file, " + cut.Length + " bytes");
            int unreadable = logs.IndexOf("Log: [LoneWolf] unreadable settings.json ");
            Assert.That(snapshot, Is.GreaterThanOrEqualTo(0), logs.All);
            Assert.That(unreadable, Is.GreaterThan(snapshot), "the snapshot first, then the first read");
        }

        [Test]
        public void TheFilesFolderIsOpenedWithThisBuildsMigrationWindow()
        {
            // RegisterPlatform hands CarryOver.MIGRATION_WINDOW to FileStore.OpenForGame (the decision (b) of 10 Dec
            // 2026): while the window is open a later start keeps the snapshot an earlier start made; the first start of a
            // build after the window erases it and keeps its marker.
            PlatformTestKit.Put(folder, "settings.json", "{\"settings_version\": 11}");
            FileStore.OpenForGame(folder, BuildInfo.UnityVersionCode, new StillClock(), null);

            AppRoot.Start();

            var files = (FileStore)Services.Get<IFileStore>();
            Assert.That(files.SnapshotMade, Is.False, "an earlier start made it");
            Assert.That(files.SnapshotErased, Is.EqualTo(!CarryOver.MIGRATION_WINDOW));
            Assert.That(Directory.Exists(Path.Combine(folder, Snapshot)), Is.EqualTo(CarryOver.MIGRATION_WINDOW));
            Assert.That(File.Exists(Path.Combine(folder, FileStore.SNAPSHOT_MARKER)), Is.True, "the marker stays either way");
        }

        [Test]
        public void TheFilesFolderIsGetFilesDirOnAPhoneAndNoOtherFolder()
        {
            const string phone = "/data/user/0/com.lonewolf.arena.unity/files";
            Assert.That(PlatformServices.FolderFor(true, () => phone, null, "persistent"), Is.EqualTo(phone));
            Assert.That(PlatformServices.FolderFor(true, () => null, null, "persistent"), Is.Null,
                "Context.getFilesDir() unread: no other folder, where the player's files are not");
            Assert.That(PlatformServices.FolderFor(true, () => "", null, "persistent"), Is.Null);
            Assert.That(PlatformServices.FolderFor(false, () => phone, null, "persistent"),
                Is.EqualTo(Path.Combine("persistent", PlatformServices.EditorFolder)), "the Editor: a folder below persistentDataPath");
            Assert.That(PlatformServices.FolderFor(false, null, null, ""), Is.Null);
            Assert.That(PlatformServices.FolderFor(false, null, "given", "persistent"), Is.EqualTo("given"), "a test's own folder");
            Assert.That(PlatformServices.FolderFor(true, () => phone, "given", "persistent"), Is.EqualTo("given"));
        }

        // ------------------------------------------------------------------ RegisterData on a phone

        [Test]
        public void OnAPhoneTheGuardSignsWithTheRawAndroidIdAndTheBuildsSecret()
        {
            // Godot signed played.json with make_save.gd's test id and "dev": the Guard that RegisterData makes from the
            // phone's ANDROID_ID and BuildKeys verifies it as the Godot game on that phone did.
            RegisterPhone(PhoneOs());
            GameState game = DataServices.Register();
            Guard guard = Services.Get<Guard>();
            var played = (GDict)PlatformTestKit.Golden("Save", "profile/played.json");
            Assert.That(guard.VerifyDict(played)["ok"], Is.True);
            Assert.That(guard.HasSaveSecret, Is.False, "BuildKeys without its release file: \"dev\"");
            Assert.That(game, Is.SameAs(Services.Get<GameState>()));
            Assert.That(game.ReleaseBuild, Is.False, "com.lonewolf.arena.unity is a test build");
            Assert.That(DataAppEvents.Instance.Guard, Is.SameAs(guard));
        }

        [Test]
        public void OnAPhoneTheDataStepLoadsTheGodotFilesAndAppliesTheirSettings()
        {
            PlatformTestKit.Put(folder, "profile.json", PlatformTestKit.GoldenBytes("Save", "profile/played.json"));
            PlatformTestKit.Put(folder, "settings.json", PlatformTestKit.GoldenBytes("Save", "settings/changed.json"));
            SortedDictionary<string, byte[]> godot = PlatformTestKit.Files(folder);
            RegisterPhone(PhoneOs());

            GameState game = DataServices.Register();
            Audio audio = Audio.Register();

            Assert.That(game.ProfileVerified, Is.True);
            Assert.That(game.ProfileReadOnly || game.SettingsReadOnly, Is.False);
            Assert.That(game.Profile["name"], Is.EqualTo("NIGHT HOWLER"));
            Assert.That(game.Profile["matches"], Is.EqualTo(42L));
            Assert.That(Application.targetFrameRate, Is.EqualTo(120), "apply_settings: Engine.max_fps = int(settings.fps)");
            Assert.That(audio.BusGain(Audio.MUSIC), Is.EqualTo(1.0), "vol_music 100");
            Assert.That(audio.BusGain(Audio.SFX), Is.EqualTo(0.0), "vol_sfx 0: muted");
            Assert.That(audio.BusGain(Audio.VOICE), Is.EqualTo(Audio.BusGainFor(12)).Within(1e-12), "vol_voice 12");
            foreach (KeyValuePair<string, byte[]> f in godot)
            {
                Assert.That(File.ReadAllBytes(Path.Combine(folder, f.Key)), Is.EqualTo(f.Value), f.Key + " is only read");
                Assert.That(File.ReadAllBytes(Path.Combine(folder, Snapshot, f.Key)), Is.EqualTo(f.Value), f.Key + " in the snapshot");
            }
        }

        [Test]
        public void AReleaseBuildWithoutItsSaveSecretWritesNoProfile()
        {
            // PLAN 2.5d at run time: the real game's package without BuildKeys' release file would sign with "dev".
            RegisterPhone(PhoneOs(BuildInfo.ReleasePackage));
            GameState game = DataServices.Register();
            Assert.That(game.ReleaseBuild, Is.True);
            game.SaveProfile();
            game.SaveProfile();
            Assert.That(File.Exists(Path.Combine(folder, "profile.json")), Is.False);
            Assert.That(logs.Count("Log: [LoneWolf] no save secret"), Is.EqualTo(1), "said once");
        }

        [UnityTest]
        public IEnumerator TheApkSignatureIsCheckedOnceAtTheEndOfTheFirstFrame()
        {
            RegisterPhone(PhoneOs());
            DataServices.Register();
            Guard guard = Services.Get<Guard>();
            Assert.That(guard.SignatureState, Is.EqualTo("unchecked"), "guard.gd defers it from _ready");

            yield return FirstFrame(guard);
            Assert.That(guard.SignatureState, Is.EqualTo("unknown (no signer list)"), "a test build has no signer list");
            yield return null;
            yield return null;
            Assert.That(logs.Count("Log: [LoneWolf] signature "), Is.EqualTo(1), logs.All);
            Assert.That(logs.IndexOf("Log: [LoneWolf] signature unknown (no signer list)"), Is.GreaterThanOrEqualTo(0));
            Assert.That(guard.Flags, Is.Empty);
        }

        [UnityTest]
        public IEnumerator AnApkCheckThatFailsSaysSoOnlyInTheBuildsThatLogItsResults()
        {
            // A check that throws (here a listener of its flag) is logged as the check's results are (Guard.LogsMarks): in
            // a release build's log nothing of it; in a test build its error.
            RegisterPhone(PhoneOs(BuildInfo.ReleasePackage));
            IPlatform platform = Services.Get<IPlatform>();
            foreach (bool logged in new[] { false, true })
            {
                var guard = new Guard(TestId, "dev", null) { LogsMarks = logged };
                guard.Tampered += reason => throw new InvalidOperationException("a listener that fails");
                if (logged)
                    LogAssert.Expect(LogType.Error, new Regex("^\\[Guard\\] the APK signature check failed: "));
                DataAppEvents.Attach(guard, platform);
                yield return FirstFrame(guard);
                Assert.That(guard.SignatureState, Is.EqualTo("mismatch (no signer list)"), "a release build without its signer list");
                Assert.That(guard.Flags, Is.EqualTo(new[] { "signature" }), "flagged all the same");
                Assert.That(logs.Count("Error: [Guard] the APK signature check failed: "), Is.EqualTo(logged ? 1 : 0), logs.All);
                Assert.That(logs.Count("Log: [LoneWolf] signature "), Is.EqualTo(logged ? 1 : 0), logs.All);
            }
        }

        [Test]
        public void APhoneThatSleepsIsNoSpeedHack()
        {
            var clock = new StillClock { TicksUs = 1000000 };
            RegisterPhone(PhoneOs(), clock);
            DataServices.Register();
            Guard guard = Services.Get<Guard>();
            GameObject app = DataAppEvents.Instance.gameObject;
            for (int i = 0; i < 3; i++)
            {
                // guard.gd _notification: the app pauses, the phone sleeps a minute (its monotonic clock stands still,
                // the wall clock goes on), the app resumes; then 3.5 s of play, judged in the app's frame loop.
                app.SendMessage("OnApplicationPause", true);
                clock.UnixTime += 60.0;
                app.SendMessage("OnApplicationPause", false);
                clock.TicksUs += 3500000;
                clock.UnixTime += 3.5;
                Pump.StepForTests(0.016);
            }
            Assert.That(guard.Flags, Is.Empty, "each window starts when the app resumes");
            for (int i = 0; i < 2; i++)
            {
                // The same minute while the app runs (a game clock that stood still): two odd windows in a row.
                clock.UnixTime += 60.0;
                clock.TicksUs += 3500000;
                clock.UnixTime += 3.5;
                Pump.StepForTests(0.016);
            }
            Assert.That(guard.Flags, Is.EqualTo(new[] { "speed" }), "guard.gd _process runs in the Pump");
        }

        [Test]
        public void WithoutThePlatformsServicesTheDataStepStartsNothing()
        {
            LogAssert.Expect(LogType.Error,
                "WolfArena: data: Guard and GameState not started: no ILog, IClock, IFileStore, IPlatform registered (RegisterPlatform)");
            Assert.That(DataServices.Register(), Is.Null);
            Assert.That(Services.TryGet(out GameState _), Is.False);
            Assert.That(Services.TryGet(out Guard _), Is.False);
            Assert.That(DataAppEvents.Instance, Is.Null);
        }

        // ------------------------------------------------------------------ the launch check (a test build on a phone)

        [UnityTest]
        public IEnumerator ALaunchThatAsksBuzzesThePhoneAndPlaysASoundOnce()
        {
            LaunchCheck.AskedForTests = true;
            PlatformTests.FakeOs os = PhoneOs();
            RegisterPhone(os);
            var sounds = new Sounds();
            Services.Register<IAudio>(sounds);
            DataServices.Register();
            Assert.That(os.Buzzes, Is.Empty);

            yield return FirstFrame(Services.Get<Guard>());
            Assert.That(os.Buzzes, Is.EqualTo(new[] { "one shot 400 ms, amplitude -1" }), "VibrationEffect.createOneShot(400, -1)");
            Assert.That(sounds.Played, Is.EqualTo(new[] { "countdown_go" }));
            int buzz = logs.IndexOf("Log: WolfArena: launch check: vibrate 400 ms");
            int sound = logs.IndexOf("Log: WolfArena: launch check: sound countdown_go");
            Assert.That(buzz, Is.GreaterThanOrEqualTo(0), logs.All);
            Assert.That(sound, Is.GreaterThan(buzz));
            yield return null;
            yield return null;
            Assert.That(os.Buzzes.Count + sounds.Played.Count, Is.EqualTo(2), "once");
        }

        [Test]
        public void OnlyATestBuildWhoseLaunchAskedRunsTheLaunchCheck()
        {
            LaunchCheck.AskedForTests = true;
            Assert.That(LaunchCheck.Asked(new Platform(PhoneOs(), null)), Is.True);
            Assert.That(LaunchCheck.Asked(new Platform(PhoneOs(BuildInfo.ReleasePackage), null)), Is.False, "never in a release build");
            LaunchCheck.AskedForTests = false;
            Assert.That(LaunchCheck.Asked(new Platform(PhoneOs(), null)), Is.False);
            LaunchCheck.AskedForTests = null;
            Assert.That(LaunchCheck.Asked(Platform.ForThisApp(null)), Is.False, "the Editor's launch has no such extra");
        }

        // ------------------------------------------------------------------ helpers

        static PlatformTests.FakeOs PhoneOs(string package = "com.lonewolf.arena.unity") =>
            new PlatformTests.FakeOs { Facts = PlatformTests.Phone(package: package), AndroidIdText = TestId };

        /// RegisterPlatform on a phone: its services on this test's folder (the snapshot made), the phone a stand-in.
        void RegisterPhone(PlatformTests.FakeOs os, IClock clock = null)
        {
            var log = new Log();
            Services.Register<ILog>(log);
            clock ??= new Clock();
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(FileStore.OpenForGame(folder, BuildInfo.UnityVersionCode, clock, log));
            Services.Register<IPlatform>(new Platform(os, log));
        }

        /// Frames until the first frame's work of RegisterData's object has run (its APK check), 5 s at most.
        static IEnumerator FirstFrame(Guard guard)
        {
            float until = Time.realtimeSinceStartup + 5f;
            while (guard.SignatureState == "unchecked" && Time.realtimeSinceStartup < until)
                yield return null;
        }

        /// Every line logged while a test runs, as "<LogType>: <text>".
        sealed class LogLines : IDisposable
        {
            public readonly List<string> Lines = new List<string>();
            public LogLines() => Application.logMessageReceived += Take;
            void Take(string text, string stack, LogType type) => Lines.Add(type + ": " + text);
            public void Dispose() => Application.logMessageReceived -= Take;
            public int IndexOf(string start) => Lines.FindIndex(l => l.StartsWith(start, StringComparison.Ordinal));
            public int Count(string start) => Lines.Count(l => l.StartsWith(start, StringComparison.Ordinal));
            public string All => string.Join("\n", Lines);
        }

        /// IAudio that keeps the names of the sounds it was asked for.
        sealed class Sounds : IAudio
        {
            public readonly List<string> Played = new List<string>();
            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Played.Add(soundName);
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Played.Add("3D " + soundName);
            public void PlayMusic(string soundName, double volumeDb = -3.0) => Played.Add("music " + soundName);
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) => Played.Add("ambience " + soundName);
            public void StopAmbience() { }
        }
    }
}
