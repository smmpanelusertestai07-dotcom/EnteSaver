// Data lane: WolfArena.App.BuildKeys (res://build_keys.gd: autoload/guard.gd at the pin 19eeff1) as every build but a
// release build has it: the Editor's, the tests' and every test build's (only Tools/build_apk.sh --release writes
// BuildKeys.Release.cs, and only into its build slot: PLAN 2.11). PLAN 2.5d's run-time rule itself (a release build
// whose Guard has no save secret writes no profile) is Tests/Save/SaveSecretTests.cs.
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class BuildKeysTests
    {
        const string TestId = "test-device-0001";

        /// The data lane's contract with core (Tools/AGENTS.txt RELEASE BUILD): core's Tools/build_apk.sh --release refuses
        /// a project whose BuildKeys.cs has no line holding this text (KEYS_DECLARING, KEYS_METHOD: grep -F, so character
        /// for character), and the release half it gives uwrun implements exactly this method in `partial class
        /// BuildKeys` of namespace WolfArena.App.
        const string KEYS_METHOD = "static partial void Release(ref string saveSecret, ref string[] signers);";

        [Test]
        public void BuildKeysDeclaresTheMethodCoresReleaseHalfImplements()
        {
            // A partial method nobody implements leaves nothing in the assembly, so the source is read, as build_apk.sh
            // reads it. With another name or signature a release build stops: build_apk.sh at its check, or the release
            // half at CS0759 (an implementation without its declaration).
            if (!UnityEngine.Application.isEditor)
                Assert.Ignore("reads the project's source: the Editor only");
            string path = Path.Combine(UnityEngine.Application.dataPath, "WolfArena", "Scripts", "App", "BuildKeys.cs");
            string[] lines = File.ReadAllLines(path);
            Assert.That(Array.FindAll(lines, l => l.Contains(KEYS_METHOD)), Is.EqualTo(new[] { "        " + KEYS_METHOD }),
                "BuildKeys.cs declares, once and on a line of its own: " + KEYS_METHOD);
            Type keys = typeof(BuildKeys);
            Assert.That(keys.FullName, Is.EqualTo("WolfArena.App.BuildKeys"));
            Assert.That(keys.Assembly.GetName().Name, Is.EqualTo("WolfArena.App"), "the release half lands in Scripts/App's assembly");
            Assert.That(keys.IsAbstract && keys.IsSealed && keys.IsPublic, Is.True, "public static partial class BuildKeys");
        }

        [Test]
        public void ABuildWithoutTheReleaseFileHasTheDevSecretAndNoSigners()
        {
            // As Godot's editor and test runs (build_keys() is {}, guard.gd's "dev"). Failing here means a
            // BuildKeys.Release.cs, or keys typed into BuildKeys.cs, is in this worktree: it must never be (PLAN 2.11).
            Assert.That(BuildKeys.DEV_SECRET, Is.EqualTo("dev"));
            Assert.That(BuildKeys.SAVE_SECRET, Is.EqualTo(BuildKeys.DEV_SECRET));
            Assert.That(BuildKeys.SIGNERS, Is.Empty);
        }

        [Test]
        public void TheSignerListCannotBeChanged()
        {
            IList<string> signers = BuildKeys.SIGNERS;
            Assert.That(signers.IsReadOnly, Is.True);
            Assert.Throws<NotSupportedException>(() => signers.Add(new string('a', 64)));
            Assert.That(BuildKeys.SIGNERS, Is.Empty);
        }

        [Test]
        public void AGuardWithTheseKeysSignsWithDevAndHasNoSaveSecret()
        {
            // So a release build that got no keys writes no profile (GameState.ReleaseBuild, PLAN 2.5d), while the Editor
            // and the test builds sign as Godot's editor does.
            var guard = new Guard(TestId, BuildKeys.SAVE_SECRET, BuildKeys.SIGNERS, null, null);
            Assert.That(guard.HasSaveSecret, Is.False);
            Assert.That(guard.SignText("probe"), Is.EqualTo(new Guard(TestId, "dev", null, null, null).SignText("probe")));
        }

        [Test]
        public void OnAPhoneTheseKeysSaySignatureUnknownAndAReleaseBuildWithThemIsFlagged()
        {
            // STEP 2e's logcat line on the debug-key test build, and guard.gd's rule for a release build without its
            // list ("Every official release build carries the list, so a release without it was altered").
            var lines = new TestLines();
            var guard = new Guard(TestId, BuildKeys.SAVE_SECRET, BuildKeys.SIGNERS, null, lines);
            guard.CheckSignature(new Platform(new PlatformTests.FakeOs { Facts = PlatformTests.Phone() }, null));
            Assert.That(lines.Lines, Is.EqualTo(new[] { "print: [LoneWolf] signature unknown (no signer list)" }));
            Assert.That(guard.Flags, Is.Empty);

            lines = new TestLines();
            guard = new Guard(TestId, BuildKeys.SAVE_SECRET, BuildKeys.SIGNERS, null, lines);
            var release = PlatformTests.Phone(System.Runtime.InteropServices.Architecture.Arm64, BuildInfo.ReleasePackage);
            guard.CheckSignature(new Platform(new PlatformTests.FakeOs { Facts = release }, null));
            Assert.That(guard.SignatureState, Is.EqualTo("mismatch (no signer list)"));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "signature" }));
        }
    }
}
