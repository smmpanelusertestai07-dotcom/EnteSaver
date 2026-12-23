// Data lane: PLAN 2.5d at run time. A release build (the real game's package, com.lonewolf.arena: IPlatform's
// "template_release") whose Guard has no save secret of its own (WolfArena.App.BuildKeys without its release file, or a
// SAVE_SECRET shorter than 32 characters: guard.gd then signs with "dev") writes no profile, and says
// "[LoneWolf] no save secret". A profile signed with "dev" there would fail the real secret's check in every later
// build and in the Godot fallback build. The Godot game has no such check (its tools/build_apk.sh refuses to build
// without the secret); the port adds it as the last fence after Tools/build_apk.sh --release's own check.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class SaveSecretTests
    {
        const string Path0 = "user://profile.json";
        const string NoSecret = "print: [LoneWolf] no save secret";
        /// A secret of 33 characters for these tests only (GuardTests uses it too): never a build's.
        const string TestSecret = "TEST-ONLY-NOT-A-SECRET-0123456789";

        static GoldenObject Cases => (GoldenObject)GuardTests.Profiles["cases"];

        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void AReleaseBuildWithoutItsSaveSecretNeverWritesTheProfile()
        {
            // A new install (no files), and a played phone whose profile the test Guard verifies (Godot signed it with
            // the test id and "dev"): the carry-over guards find nothing wrong, so only the missing secret stops the
            // writes. The player still plays with the profile in memory; the line is said once, at the load.
            foreach (string name in new[] { "a new install", "played" })
            {
                CarryOver.ResetForTests();
                MemoryFiles files = name == "played" ? SettingsTests.Phone((GoldenObject)Cases["played"]) : new MemoryFiles();
                var log = new RecordingLog();
                var gs = new GameState(files, ProfileTests.Clock(), ProfileTests.TestGuard(log), log) { ReleaseBuild = true };
                gs.LoadProfile();
                Assert.That(log.Lines, Is.EqualTo(new[] { NoSecret }), name + ": said at the load");
                Assert.That(gs.ProfileReadOnly, Is.False, name + ": nothing read-only (PLAN 2.5 b, c)");
                Assert.That(gs.ProfileVerified, Is.True, name);
                SortedDictionary<string, byte[]> loaded = files.Snapshot();
                files.Ops.Clear();
                long matches = GV.Int(gs.Profile["matches"]);
                string friend = ProfileTests.Id("friend"), foe = ProfileTests.Id("foe");

                gs.SaveProfile();
                gs.AddFriend(friend, "BUDDY");
                gs.Block(foe, "FOE");
                gs.CountMatch("lonewolf");
                gs.RecordMatch(ProfileTests.Dict("won", true, "kills", 2L, "xp", 50L, "mode_id", "lonewolf", "enemy", "RIVAL",
                    "enemy_id", ProfileTests.Id("rival"), "score_player", 5L, "score_bot", 1L));
                Assert.That(gs.IsFriend(friend) && gs.IsBlocked(foe), name + ": the changes are in memory");
                Assert.That(gs.Profile["matches"], Is.EqualTo(matches + 1), name);
                gs.Profile = GameState.DefaultProfile();          // DELETE MY DATA: a new install's profile
                gs.SaveProfile();

                Assert.That(gs.Profile["created"], Is.EqualTo(0L), name + ": nothing stamped, nothing saved");
                Assert.That(files.Ops, Is.Empty, name + ": nothing was even tried");
                Assert.That(files.Files.Keys, Is.EquivalentTo(loaded.Keys), name);
                foreach (KeyValuePair<string, byte[]> e in loaded)
                    Assert.That(files.Files[e.Key], Is.EqualTo(e.Value), name + ": " + e.Key + " is as it was");
                Assert.That(log.Lines, Is.EqualTo(new[] { NoSecret }), name + ": said once");
            }
        }

        [Test]
        public void AReleaseBuildWithItsSaveSecretWritesTheProfileSignedWithIt()
        {
            var files = new MemoryFiles();
            var log = new RecordingLog();
            var guard = new Guard(GuardTests.TestId, TestSecret, null, null, log);
            var gs = new GameState(files, ProfileTests.Clock(), guard, log) { ReleaseBuild = true };
            gs.LoadProfile();
            gs.AddFriend(ProfileTests.Id("friend"), "BUDDY");      // saved at once

            Assert.That(files.Files.ContainsKey(Path0), Is.True, "written");
            var saved = (GDict)GodotJson.ParseString(files.Text(Path0));
            Assert.That(Ok(guard.VerifyDict(saved)), Is.True, "signed with the build's secret");
            Assert.That(Ok(ProfileTests.TestGuard(null).VerifyDict(saved)), Is.False, "not with \"dev\"");
            Assert.That(log.Lines, Is.Empty);
        }

        [Test]
        public void ATestBuildWritesTheProfileSignedWithDev()
        {
            // The Editor, the tests and every test build (com.lonewolf.arena.unity): guard.gd's "dev", as Godot's editor
            // and test runs sign.
            var files = new MemoryFiles();
            var log = new RecordingLog();
            Guard guard = ProfileTests.TestGuard(log);
            var gs = new GameState(files, ProfileTests.Clock(), guard, log);
            Assert.That(gs.ReleaseBuild, Is.False, "the tests' and tools' GameState is a test build's");
            gs.LoadProfile();
            gs.AddFriend(ProfileTests.Id("friend"), "BUDDY");

            Assert.That(Ok(guard.VerifyDict((GDict)GodotJson.ParseString(files.Text(Path0)))), Is.True);
            Assert.That(log.Lines, Is.Empty);
        }

        [Test]
        public void TheGamesGameStateIsAReleaseBuildUntilItIsToldOtherwise()
        {
            // Fail closed: GameState(files, clock, guard) is how the app makes it, and RegisterData then sets
            // ReleaseBuild from IPlatform.HasFeature("template_release"). Until then it writes no profile with "dev".
            Services.Reset();
            try
            {
                var log = new RecordingLog();
                Services.Register<ILog>(log);
                var files = new MemoryFiles();
                var gs = new GameState(files, ProfileTests.Clock(), ProfileTests.TestGuard(null));
                Assert.That(gs.ReleaseBuild, Is.True);
                gs.LoadProfile();
                gs.SaveProfile();
                Assert.That(files.Ops, Is.Empty);
                Assert.That(log.Lines, Is.EqualTo(new[] { NoSecret }));

                gs.ReleaseBuild = false;                            // a test build, as RegisterData says on one
                gs.SaveProfile();
                Assert.That(files.Files.ContainsKey(Path0), Is.True);
                Assert.That(log.Lines, Is.EqualTo(new[] { NoSecret }));
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void WithoutAGuardThereIsNothingToSign()
        {
            // A GameState without a Guard (tools, the settings tests) never reads or writes the profile: nothing to say.
            MemoryFiles files = SettingsTests.Phone((GoldenObject)Cases["played"]);
            var log = new RecordingLog();
            var gs = new GameState(files, ProfileTests.Clock(), null, log) { ReleaseBuild = true };
            gs.LoadProfile();
            gs.SaveProfile();
            Assert.That(files.Ops, Is.Empty);
            Assert.That(log.Lines, Is.Empty);
        }

        static bool Ok(GDict check) => check.Get("ok") is bool ok && ok;
    }
}
