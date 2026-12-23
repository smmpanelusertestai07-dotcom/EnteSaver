// The sp-secure lane: Assets/WolfArena/Scripts/Editor/ReleaseHardening.cs. What a release build of the game is made with
// beyond the settings every APK has (ProjectSetup), so the APK gives a reverse engineer as little as it can:
//   - managed stripping High: the Unity linker removes every class, method and field of our assemblies and of the class
//     libraries that nothing calls (Assets/WolfArena/link.xml keeps what is only reached by name: the crypto classes, the
//     types JsonUtility fills), so the APK holds less code and fewer names to read;
//   - IL2CPP's C++ compiler configuration Master (every optimisation: the machine code is the furthest from the C# it came
//     from) and stack traces without file names and line numbers (MethodOnly: no source path in the APK);
//   - no development build, no script debugging, no profiler, no wait for a debugger (and Strip Engine Code, cleartext not
//     allowed and IL2CPP checked: ProjectSetup sets them for every APK);
//   - the scripting define WA_HARDENED, by which App's ReleaseLog keeps the phone's log to warnings and errors without
//     personal data (a release package's player does so without it too);
//   - Google's text input library without its debug log lines (QuietTextInputSetup): what a player types is not in the log.
// Every release build is hardened: the release package (BuildInfo.ReleasePackage, the switch-over) or the release keys in
// the project (THE RELEASE FENCE). A test APK is hardened when asked: WA_HARDEN=1 Tools/build_apk.sh <worktree> <out.apk>
// (or uwrun apk), for THE SMOKE RUN on a cloud phone before every release (Tools/AGENTS.txt: RELEASE BUILD; stripping High
// can remove what only reflection reaches: a fault shows only in a stripped player). Never the goldens APK (its test runner
// needs the reflection High removes, GoldenBuild keeps Minimal), never a fast test APK (IL2CPP Debug), never a development
// build: Prepare refuses them. Set for one build after ProjectSetup.Check and put back by Restore, as PrepareFast and
// GoldenBuild do (the worktree's ProjectSettings never change: `uwrun setup` and ProjectSetup are the integrator's).
// Debug symbols: the native libraries Unity packs into the APK are stripped (a test APK of 5 Dec read with readelf: no
// .symtab, no .debug sections in libil2cpp.so, libgame.so or lib_burst_generated.so); a check of the release APK for
// that in Tools/build_apk.sh is the integrator's.
// Tests: Tests/Editor/ReleaseHardeningTests.cs.
using System;
using UnityEditor;
using UnityEditor.Build;
using WolfArena.Core;

namespace WolfArena.EditorTools
{
    /// <summary>The hardened settings of a release build (and of a test APK built with WA_HARDEN=1): see the file's head.</summary>
    public static class ReleaseHardening
    {
        /// <summary>The scripting define a hardened build's scripts are compiled with (BuildPlayerOptions.extraScriptingDefines).</summary>
        public const string Define = "WA_HARDENED";

        /// <summary>The environment variable that asks for a hardened test APK: "1" (or "0", or not set: only a release build).</summary>
        public const string Ask = "WA_HARDEN";

        /// <summary>What Prepare changed, for Restore.</summary>
        public sealed class Saved
        {
            internal ManagedStrippingLevel Stripping;
            internal Il2CppCompilerConfiguration Compiler;
            internal Il2CppStacktraceInformation Stacktrace;
            internal bool AllowDebugging, ConnectProfiler, DeepProfiling, WaitForDebugger;
            internal bool Changed;

            /// <summary>Whether Prepare changed the settings (and Restore has not put them back yet).</summary>
            public bool IsChanged => Changed;
        }

        /// <summary>Whether the project builds a release: the release package, or the release keys' file in the project.</summary>
        public static bool IsRelease(string package, bool keysInProject)
        {
            return BuildInfo.IsReleasePackage(package) || keysInProject;
        }

        /// <summary>
        /// Whether a build is hardened: every release build, whatever `ask` says; a test build when `ask` (WA_HARDEN's
        /// value) is "1". Throws for a value that is not "1", "0", empty or null (a typo never builds an APK that is not
        /// what was asked for).
        /// </summary>
        public static bool Wanted(bool release, string ask)
        {
            if (string.IsNullOrEmpty(ask) || ask == "0")
                return release;
            if (ask == "1")
                return true;
            throw new ArgumentException(Ask + " must be 1 (a test APK built as a release is: managed stripping High, IL2CPP "
                                        + "Master) or 0, not '" + ask + "'");
        }

        /// <summary>
        /// Whether the build being made is a hardened one: Prepare's settings are in force (no other build has them), for the
        /// steps Unity runs inside the build (QuietTextInputSetup). Read from the settings, so it outlives a reload of the
        /// Editor's scripts.
        /// </summary>
        public static bool InForce => PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android) == ManagedStrippingLevel.High
            && PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android) == Il2CppCompilerConfiguration.Master;

        /// <summary>
        /// Sets the hardened settings for this build (Restore puts them back) and says what it set. Refuses, before it
        /// changes anything, a development build, a fast test APK, the goldens APK, and a project whose settings every APK
        /// has are not set (Strip Engine Code, cleartext not allowed, IL2CPP: `uwrun setup`).
        /// </summary>
        public static string Prepare(Saved saved, bool development, bool fast, bool goldens)
        {
            if (saved == null)
                throw new ArgumentNullException(nameof(saved));
            if (development)
                throw new InvalidOperationException("a hardened build (every release build) is never a development build: nothing built");
            if (fast)
                throw new InvalidOperationException("a hardened build (every release build) is never a fast test APK: nothing built");
            if (goldens)
                throw new InvalidOperationException("the goldens APK is never hardened (its test runner needs the reflection that "
                                                    + "managed stripping High removes): nothing built");
            if (!PlayerSettings.stripEngineCode)
                throw new InvalidOperationException("Strip Engine Code is off (ProjectSetup.Apply sets it: uwrun setup): nothing built");
            if (PlayerSettings.insecureHttpOption != InsecureHttpOption.NotAllowed)
                throw new InvalidOperationException("downloads over HTTP are allowed (ProjectSetup.Apply sets Not allowed: uwrun setup): "
                                                    + "nothing built");
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                throw new InvalidOperationException("the Android scripting backend is not IL2CPP (ProjectSetup.Apply: uwrun setup): nothing built");
            saved.Stripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android);
            saved.Compiler = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android);
            saved.Stacktrace = PlayerSettings.GetIl2CppStacktraceInformation(NamedBuildTarget.Android);
            saved.AllowDebugging = EditorUserBuildSettings.allowDebugging;
            saved.ConnectProfiler = EditorUserBuildSettings.connectProfiler;
            saved.DeepProfiling = EditorUserBuildSettings.buildWithDeepProfilingSupport;
            saved.WaitForDebugger = EditorUserBuildSettings.waitForManagedDebugger;
            saved.Changed = true;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Master);
            PlayerSettings.SetIl2CppStacktraceInformation(NamedBuildTarget.Android, Il2CppStacktraceInformation.MethodOnly);
            EditorUserBuildSettings.allowDebugging = false;
            EditorUserBuildSettings.connectProfiler = false;
            EditorUserBuildSettings.buildWithDeepProfilingSupport = false;
            EditorUserBuildSettings.waitForManagedDebugger = false;
            return "hardened: managed stripping High, IL2CPP Master, stack traces without file names, no script debugging, " + Define;
        }

        /// <summary>Puts back what Prepare changed (the slot's settings are the worktree's again). Twice is harmless.</summary>
        public static void Restore(Saved saved)
        {
            if (saved == null || !saved.Changed)
                return;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, saved.Stripping);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, saved.Compiler);
            PlayerSettings.SetIl2CppStacktraceInformation(NamedBuildTarget.Android, saved.Stacktrace);
            EditorUserBuildSettings.allowDebugging = saved.AllowDebugging;
            EditorUserBuildSettings.connectProfiler = saved.ConnectProfiler;
            EditorUserBuildSettings.buildWithDeepProfilingSupport = saved.DeepProfiling;
            EditorUserBuildSettings.waitForManagedDebugger = saved.WaitForDebugger;
            saved.Changed = false;
        }

        /// <summary>The build's scripting defines with Define added (once): `defines` may be null.</summary>
        public static string[] WithDefine(string[] defines)
        {
            if (defines == null || defines.Length == 0)
                return new[] { Define };
            if (Array.IndexOf(defines, Define) >= 0)
                return defines;
            var all = new string[defines.Length + 1];
            Array.Copy(defines, all, defines.Length);
            all[defines.Length] = Define;
            return all;
        }
    }
}
