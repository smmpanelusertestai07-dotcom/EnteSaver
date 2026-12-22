// THE TEST APK WITHOUT FRAME PACING: Assets/WolfArena/Scripts/Editor/FramePacingOff.cs. Every build of the game has its
// frames paced by Android's frame pacing library (Swappy: the player setting Optimized Frame Pacing, which ProjectSetup
// turns on and Check holds). Whether that is what keeps a phone below the frame rate the game asks for (B-01, the phone
// test of 21 Dec: 30 FPS on a 60 Hz phone) shows only side by side on that phone: the usual test APK, and the same APK with
// frame pacing off. WA_NO_PACING=1 (uwrun apk <worktree> <out.apk> nopacing) builds the second: for that build only the
// setting is off (set after ProjectSetup.Check and put back by Restore, as PrepareFast, GoldenBuild and ReleaseHardening
// do) and the scripting define WA_PACING_OFF has App's FrameRateLog say so in the phone's log; nothing else differs, and
// the project's setting never changes.
// For tests on a phone, never for players: never a release build (the release package or the release keys in the project:
// refused here, by uwrun and by build_apk.sh, as a fast test APK is), never the goldens APK, the live-test build or the
// test-world build, and never a fast test APK (IL2CPP C++ Debug is slower code: its frame rate says nothing about the game's).
// Tests: Tests/Editor/FramePacingOffTests.cs; Tools/test_uwrun.sh, test_build_apk.sh and test_build_apk_args.sh.
using System;
using UnityEditor;
using UnityEditor.Build;
using WolfArena.Core;

namespace WolfArena.EditorTools
{
    /// <summary>The test APK without Android's frame pacing (WA_NO_PACING=1): see the file's head.</summary>
    public static class FramePacingOff
    {
        /// <summary>The scripting define this build's scripts are compiled with (App's FrameRateLog.FramePacing).</summary>
        public const string Define = "WA_PACING_OFF";

        /// <summary>The environment variable that asks for this build: "1" (or "0", or not set: every other build).</summary>
        public const string Ask = "WA_NO_PACING";

        /// <summary>What Prepare changed, for Restore.</summary>
        public sealed class Saved
        {
            internal bool Pacing;
            internal bool Changed;

            /// <summary>Whether Prepare changed the setting (and Restore has not put it back yet).</summary>
            public bool IsChanged => Changed;
        }

        /// <summary>
        /// Whether `ask` (WA_NO_PACING's value) asks for this build. Throws for a value that is not "1", "0", empty or null
        /// (a typo never builds an APK that is not what was asked for).
        /// </summary>
        public static bool Wanted(string ask)
        {
            if (string.IsNullOrEmpty(ask) || ask == "0")
                return false;
            if (ask == "1")
                return true;
            throw new ArgumentException(Ask + " must be 1 (a test APK without Android's frame pacing) or 0, not '" + ask + "': nothing built");
        }

        /// <summary>
        /// Turns frame pacing off for this build (Restore puts it back) and says so. Refuses, before it changes anything,
        /// every build the file's head names: a release, the goldens APK, the live-test and the test-world build, a fast test APK.
        /// </summary>
        public static string Prepare(Saved saved, bool keysInProject, bool goldens, bool fast, bool liveTest, bool testWorld = false)
        {
            if (saved == null)
                throw new ArgumentNullException(nameof(saved));
            string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            if (BuildInfo.IsReleasePackage(package))
                throw new InvalidOperationException("a test APK without frame pacing is never a release build, and this project builds " + package + ": nothing built");
            if (keysInProject)
                throw new InvalidOperationException("a test APK without frame pacing is never a release build, and the release keys are in the project: nothing built");
            if (goldens)
                throw new InvalidOperationException("the goldens APK has no build without frame pacing (it draws no game): nothing built");
            if (liveTest)
                throw new InvalidOperationException("the live-test build is never built without frame pacing: nothing built");
            if (testWorld)
                throw new InvalidOperationException("the test-world build is never built without frame pacing: nothing built");
            if (fast)
                throw new InvalidOperationException("a test APK without frame pacing is never a fast test APK (IL2CPP C++ Debug is slower code, "
                                                    + "and this APK is for comparing frame rates): nothing built");
            saved.Pacing = PlayerSettings.Android.optimizedFramePacing;
            saved.Changed = true;
            PlayerSettings.Android.optimizedFramePacing = false;
            return "test APK without frame pacing (Optimized Frame Pacing off, " + Define + ")";
        }

        /// <summary>Puts back what Prepare changed (the slot's setting is the worktree's again). Twice is harmless.</summary>
        public static void Restore(Saved saved)
        {
            if (saved == null || !saved.Changed)
                return;
            PlayerSettings.Android.optimizedFramePacing = saved.Pacing;
            saved.Changed = false;
        }

        /// <summary>The build's scripting defines with Define added (once): `defines` may be null.</summary>
        public static string[] WithDefine(string[] defines)
        {
            return defines != null && Array.IndexOf(defines, Define) >= 0 ? defines : ReleaseMode.Added(defines, Define);
        }
    }
}
