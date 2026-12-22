using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// FramePacingOff, the test APK without Android's frame pacing (WA_NO_PACING=1): who asks for it, that it turns the one
    /// setting off for its own build and puts it back, and the builds it refuses. The settings are the Editor's (the
    /// slot's); each test puts them back. The APK itself, on a phone beside the usual one: the integrator's.
    /// </summary>
    public class FramePacingOffTests
    {
        bool pacing;
        string identifier;
        FramePacingOff.Saved saved;

        [SetUp]
        public void Remember()
        {
            pacing = PlayerSettings.Android.optimizedFramePacing;
            identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            saved = new FramePacingOff.Saved();
        }

        [TearDown]
        public void PutBack()
        {
            FramePacingOff.Restore(saved);
            PlayerSettings.Android.optimizedFramePacing = pacing;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
        }

        [Test]
        public void OnlyOneAsksForIt()
        {
            Assert.That(FramePacingOff.Ask, Is.EqualTo("WA_NO_PACING"), "what uwrun apk <worktree> <out.apk> nopacing sets (Tools/uwrun.sh)");
            foreach (string no in new[] { null, "", "0" })
                Assert.That(FramePacingOff.Wanted(no), Is.False, no ?? "null");
            Assert.That(FramePacingOff.Wanted("1"), Is.True);
            foreach (string typo in new[] { "yes", "true", " 1", "2", "off" })
                Assert.Throws<ArgumentException>(() => FramePacingOff.Wanted(typo), typo);
        }

        [Test]
        public void EveryOtherBuildPacesItsFrames()
        {
            // the default stays: ProjectSetup.Check, which runs before every APK, holds the setting; the log says the same
            Assert.That(PlayerSettings.Android.optimizedFramePacing, Is.True);
            Assert.That(FrameRateLog.FramePacing, Is.True, "no " + FramePacingOff.Define + " in the Editor or in any other build");
            PlayerSettings.Android.optimizedFramePacing = false;
            Assert.That(ProjectSetup.Check(), Has.Some.Contains("frame pacing must be on"));
        }

        [Test]
        public void ItsOwnBuildHasNoFramePacingAndTheSettingIsPutBack()
        {
            string what = FramePacingOff.Prepare(saved, false, false, false, false);
            Assert.That(what, Does.Contain("without frame pacing").And.Contain(FramePacingOff.Define));
            Assert.That(saved.IsChanged, Is.True);
            Assert.That(PlayerSettings.Android.optimizedFramePacing, Is.False);
            FramePacingOff.Restore(saved);
            Assert.That(saved.IsChanged, Is.False);
            Assert.That(PlayerSettings.Android.optimizedFramePacing, Is.True);
            PlayerSettings.Android.optimizedFramePacing = false;
            FramePacingOff.Restore(saved);   // (twice: nothing more)
            Assert.That(PlayerSettings.Android.optimizedFramePacing, Is.False);
            FramePacingOff.Restore(null);
        }

        [Test]
        public void AReleaseTheGoldensAFastTheLiveTestAndTheTestWorldBuildAreRefusedBeforeAnythingChanges()
        {
            void Refused(Func<string> prepare, string why)
            {
                var e = Assert.Throws<InvalidOperationException>(() => prepare());
                Assert.That(e.Message, Does.Contain(why).And.EndWith("nothing built"));
                Assert.That(saved.IsChanged, Is.False);
                Assert.That(PlayerSettings.Android.optimizedFramePacing, Is.True, why);
            }
            Refused(() => FramePacingOff.Prepare(saved, true, false, false, false), "the release keys are in the project");
            Refused(() => FramePacingOff.Prepare(saved, false, true, false, false), "the goldens APK");
            Refused(() => FramePacingOff.Prepare(saved, false, false, true, false), "never a fast test APK");
            Refused(() => FramePacingOff.Prepare(saved, false, false, false, true), "the live-test build");
            Refused(() => FramePacingOff.Prepare(saved, false, false, false, false, true), "the test-world build");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BuildInfo.ReleasePackage);
            Refused(() => FramePacingOff.Prepare(saved, false, false, false, false), "this project builds com.lonewolf.arena");
        }

        [Test]
        public void TheDefineIsAddedOnceToTheBuildsDefines()
        {
            Assert.That(FramePacingOff.WithDefine(null), Is.EqualTo(new[] { "WA_PACING_OFF" }));
            Assert.That(FramePacingOff.WithDefine(new string[0]), Is.EqualTo(new[] { "WA_PACING_OFF" }));
            Assert.That(FramePacingOff.WithDefine(new[] { "A" }), Is.EqualTo(new[] { "A", "WA_PACING_OFF" }));
            Assert.That(FramePacingOff.WithDefine(new[] { "WA_PACING_OFF", "A" }), Is.EqualTo(new[] { "WA_PACING_OFF", "A" }));
        }
    }
}
