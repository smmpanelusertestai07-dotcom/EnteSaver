// Data lane (STEP 2e): DataStart, AppRoot's RegisterData without the engine (Save/DataStart.cs): guard.gd's and game.gd's
// _ready on the platform's services (RegisterPlatform's), in project.godot's autoload order (Guard, then Game). The
// engine half (the Pump, the first frame's APK check, the app's pause, the frame rate) is
// Tests/App/AppRootDataStepsTests (PlayMode).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class DataStartTests
    {
        /// A secret of 33 characters for tests only (SaveSecretTests' and GuardTests'): never a build's.
        const string TestSecret = "TEST-ONLY-NOT-A-SECRET-0123456789";

        MemoryFiles files;
        FakeClock clock;
        RecordingLog log;
        FakePlatform platform;

        [SetUp]
        public void Prepare()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            files = new MemoryFiles();
            clock = ProfileTests.Clock();
            log = new RecordingLog();
            platform = new FakePlatform { OsName = "Android" };
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        /// RegisterPlatform's services: the log, the clock, the files folder and a phone (UniqueId make_save.gd's TEST_ID).
        void RegisterPlatform()
        {
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            Services.Register<IPlatform>(platform);
        }

        [Test]
        public void TheDataStepNeedsThePlatformsServices()
        {
            Assert.That(DataStart.Missing(), Is.EqualTo("ILog, IClock, IFileStore, IPlatform"));
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IPlatform>(platform);
            Assert.That(DataStart.Missing(), Is.EqualTo("IFileStore"), "RegisterPlatform could not open the files folder");
            Assert.That(DataStart.MissingLine("IFileStore"),
                Is.EqualTo("WolfArena: data: Guard and GameState not started: no IFileStore registered (RegisterPlatform)"));
            Services.Register<IFileStore>(files);
            Assert.That(DataStart.Missing(), Is.EqualTo(""));
        }

        [Test]
        public void TheGuardIsKeyedWithThePhonesIdAndTheBuildsSecret()
        {
            // Godot signed played.json with make_save.gd's TEST_ID (the phone's UniqueId here) and "dev".
            var played = (GDict)GodotJson.ParseString(File.ReadAllText(Path.Combine(GoldenJson.Dir("Save"), "profile", "played.json"),
                new UTF8Encoding(false, true)));
            RegisterPlatform();
            DataStart.Start("dev", null, null, out Guard guard);
            Assert.That(Services.Get<Guard>(), Is.SameAs(guard), "guard.gd: the Guard autoload");
            Assert.That(Services.Get<IGuardLink>(), Is.SameAs(guard), "secure_num.gd's Guard: HP, ammo, the items");
            Assert.That(guard.VerifyDict(played)["ok"], Is.True);
            Assert.That(guard.HasSaveSecret, Is.False);

            Services.Reset();
            RegisterPlatform();
            DataStart.Start(TestSecret, null, null, out Guard secret);
            Assert.That(secret.HasSaveSecret, Is.True, "a secret of 32 characters or more keys the signer");
            Assert.That(secret.VerifyDict(played)["ok"], Is.False, "another key");
        }

        [Test]
        public void TheGuardChecksTheApkAgainstTheBuildsSigners()
        {
            RegisterPlatform();
            DataStart.Start("dev", null, null, out Guard none);
            Assert.That(none.SignatureState, Is.EqualTo("unchecked"), "guard.gd defers its check to the first frame (the App's)");
            Assert.That(none.SignatureStateNow(platform), Is.EqualTo("unknown (no signer list)"));
            Assert.That(platform.SigningAsked, Is.Empty);

            Services.Reset();
            RegisterPlatform();
            DataStart.Start("dev", new[] { new string('a', 64) }, null, out Guard listed);
            Assert.That(listed.SignatureStateNow(platform), Is.EqualTo("ok"), "the system's answer for the listed certificate");
            Assert.That(platform.SigningAsked.Count, Is.EqualTo(1));
        }

        [Test]
        public void AReleaseBuildIsThePlatformsWord()
        {
            RegisterPlatform();
            Assert.That(DataStart.Start("dev", null, null, out _).ReleaseBuild, Is.False, "a test build, the Editor");
            Services.Reset();
            RegisterPlatform();
            platform.Features.Add("template_release");
            Assert.That(DataStart.Start("dev", null, null, out _).ReleaseBuild, Is.True, "the real game's package (PLAN 2.5d)");
        }

        [Test]
        public void OnlyADebugOrQaBuildsGuardLogsItsResults()
        {
            RegisterPlatform();
            platform.Features.Add("template_release");
            GameState game = DataStart.Start("dev", null, null, out Guard guard);
            Assert.That(guard.LogsMarks, Is.False, "a player's release build");
            log.Lines.Clear();
            guard.Flag("memory");
            guard.CheckSignature(platform);
            game.Mark("lobby ready");
            Assert.That(guard.Flags, Is.EqualTo(new[] { "memory", "signature" }), "the flags count the same");
            Assert.That(log.Lines, Is.Empty, "no integrity result and no progress marker in the log");

            foreach (string tag in new[] { "debug", "qa" })
            {
                Services.Reset();
                platform = new FakePlatform { OsName = "Android" };
                platform.Features.Add(tag);
                RegisterPlatform();
                game = DataStart.Start("dev", null, null, out guard);
                Assert.That(guard.LogsMarks, Is.True, tag);
                log.Lines.Clear();
                guard.Flag("memory");
                game.Mark("lobby ready");
                Assert.That(log.Lines, Is.EqualTo(new[] {
                    "warn: [Guard] integrity check failed: memory", "print: [LoneWolf] integrity flag: memory",
                    "print: [LoneWolf] lobby ready" }), tag);
            }
        }

        [Test]
        public void TheGameStateIsThereBeforeItLoadsAndAppliesTheLoadedSettingsOnce()
        {
            files = SettingsTests.Phone(Case(SettingsTests.Expected, "changed"));
            foreach (KeyValuePair<string, byte[]> f in SettingsTests.Phone(Case(GuardTests.Profiles, "played")).Files)
                files.Files[f.Key] = f.Value;
            RegisterPlatform();
            var applied = new List<string>();
            GameState game = DataStart.Start("dev", null, g => applied.Add("fps " + GV.Int(g.Settings["fps"])
                + ", registered: " + (Services.TryGet(out GameState r) && ReferenceEquals(r, g))), out _);
            Assert.That(applied, Is.EqualTo(new[] { "fps 120, registered: True" }), "game.gd _ready: apply_settings() after the loads");
            Assert.That(game.SettingsReadOnly || game.ProfileReadOnly, Is.False);
            Assert.That(game.ProfileVerified, Is.True);
            Assert.That(game.Profile["name"], Is.EqualTo("NIGHT HOWLER"));
            Assert.That(files.Ops, Is.Empty, "the loads write nothing");
        }

        [Test]
        public void ALoadThatStopsIsAnErrorAndTheGameStateStaysTheAppsOwn()
        {
            RegisterPlatform();
            GameState game = DataStart.Start("dev", null, g => throw new InvalidOperationException("a port bug"), out _);
            Assert.That(Services.Get<GameState>(), Is.SameAs(game));
            Assert.That(log.Lines.FindAll(l => l.StartsWith("error: WolfArena: data: game.gd _ready's load stopped: "
                + "System.InvalidOperationException: a port bug", StringComparison.Ordinal)).Count, Is.EqualTo(1));
            Assert.That(files.Ops, Is.Empty);
        }

        [Test]
        public void AContractStubInTheLoadIsAWarningThatSaysWhereTheLoadStopped()
        {
            // The settings hook here is a contract stub (another lane's port that this build does not have yet).
            RegisterPlatform();
            GameState game = DataStart.Start("dev", null, g => Stub(), out _);
            List<string> warned = log.Lines.FindAll(l => l.StartsWith("warn: WolfArena: data: game.gd _ready's load stopped at a "
                + "contract stub (NotImplementedException at ", StringComparison.Ordinal));
            Assert.That(warned.Count, Is.EqualTo(1), string.Join("\n", log.Lines));
            Assert.That(warned[0], Does.Contain(" at DataStartTests.Stub)"));
            Assert.That(log.Lines.FindAll(l => l.StartsWith("error: ", StringComparison.Ordinal)), Is.Empty);
            Assert.That(Services.Get<GameState>(), Is.SameAs(game));
            Assert.That(files.Ops, Is.Empty, "nothing written");
        }

        [Test]
        public void TheStubWarningNamesWhereTheRuntimeSaysTheStubThrew()
        {
            Exception thrown = null;
            try
            {
                Stub();
            }
            catch (NotImplementedException e)
            {
                thrown = e;
            }
            Assert.That(DataStart.ThrownAt(thrown), Is.EqualTo("DataStartTests.Stub"));
            Assert.That(DataStart.ThrownAt(new NotImplementedException()), Is.Null, "never thrown: the runtime cannot say where");
            Assert.That(DataStart.StubLine("GMath.Clampi"), Is.EqualTo("WolfArena: data: game.gd _ready's load stopped at a contract "
                + "stub (NotImplementedException at GMath.Clampi): its lane's port is not merged into this build yet; what the load "
                + "did not read stays read-only"));
            Assert.That(DataStart.StubLine(null), Is.EqualTo("WolfArena: data: game.gd _ready's load stopped at a contract stub "
                + "(NotImplementedException): its lane's port is not merged into this build yet; what the load did not read stays "
                + "read-only"));
        }

        /// A contract stub of the test's own; never inlined, so every runtime reports the throw here.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Stub() => throw new NotImplementedException();

        static GoldenObject Case(GoldenObject golden, string name) => (GoldenObject)((GoldenObject)golden["cases"])[name];
    }
}
