using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// The batch-mode entry points of Tools/uwrun.sh (-executeMethod). Each one ends the Editor with an
    /// exit code a script can trust (0 ok, 1 not) and writes one "WOLFARENA ..." summary line to the log.
    /// </summary>
    public static class BuildTools
    {
        const string Tag = "WOLFARENA ";

        /// <summary>The release keys' file (uwrun's KEYS_FILE): in a slot only, for a release build (THE RELEASE
        /// FENCE in Tools/uwrun.sh).</summary>
        const string ReleaseKeysFile = "Assets/WolfArena/Scripts/App/BuildKeys.Release.cs";

        /// <summary>
        /// uwrun setup: ProjectSetup.Apply, then exit. The core lane's (and the integrator's) tool.
        /// </summary>
        public static void Setup()
        {
            int code = 1;
            try
            {
                ProjectSetup.Apply();
                code = 0;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                Debug.Log(Tag + "setup " + (code == 0 ? "ok" : "FAILED"));
                EditorApplication.Exit(code);
            }
        }

        /// <summary>
        /// uwrun compile: the Editor has compiled every assembly when this runs (errors stop it before);
        /// this also compiles the player scripts for Android, where UNITY_EDITOR is not defined and
        /// UnityEditor does not exist, which catches Editor-only code in runtime assemblies.
        /// </summary>
        public static void CompileCheck()
        {
            int code = 1;
            try
            {
                string output = Path.Combine("Temp", "WolfArenaPlayerScripts");
                if (Directory.Exists(output))
                    Directory.Delete(output, true);
                Directory.CreateDirectory(output);
                var settings = new ScriptCompilationSettings
                {
                    target = BuildTarget.Android,
                    group = BuildTargetGroup.Android,
                    options = ScriptCompilationOptions.None,
                };
                var result = PlayerBuildInterface.CompilePlayerScripts(settings, output);
                int assemblies = result.assemblies == null ? 0 : result.assemblies.Count;
                bool ours = result.assemblies != null && result.assemblies.Any(a => a.StartsWith("WolfArena.", StringComparison.Ordinal));
                code = assemblies > 0 && ours ? 0 : 1;
                Debug.Log(Tag + "player scripts (Android): " + (code == 0 ? assemblies + " assemblies compiled" : "FAILED"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                EditorApplication.Exit(code);
            }
        }

        /// <summary>
        /// uwrun apk (through the Unity CLI's build command, which passes -buildOutput): checks the
        /// project settings (ProjectSetup.Check), then builds the Android APK, always signed with Unity's
        /// debug key. The release key never comes near Unity: Unity writes a build's signing settings,
        /// password included, in plain text into the slot (Bee's input data, the generated build.gradle)
        /// and Gradle compiles them into its shared caches. Tools/build_apk.sh --release signs the finished
        /// APK with apksigner instead, and Check refuses a build while PlayerSettings hold a keystore.
        /// WA_DEVELOPMENT=1 makes a development build; WA_FAST=1 (uwrun apk &lt;worktree&gt; &lt;out.apk&gt; fast) a fast
        /// test APK (PrepareFast); WA_NO_PACING=1 (uwrun apk &lt;worktree&gt; &lt;out.apk&gt; nopacing) a test APK without
        /// Android's frame pacing (FramePacingOff). WA_GRADLE_HEAP_MB (uwrun's UW_GRADLE_HEAP_MB) is Gradle's heap for the build. Every
        /// release build is hardened, and a test APK with WA_HARDEN=1 (ReleaseHardening: never a development build). Every
        /// build's package, version name and versionCode are stamped by ReleaseMode: the test app's, or the real game's for the
        /// one release build Tools/build_apk.sh --release makes (its keys in the slot and its version given), or the test-world
        /// build's own (Tools/build_apk.sh --test-world).
        /// </summary>
        public static void BuildApk()
        {
            Build(false);
        }

        /// <summary>
        /// uwrun apk &lt;worktree&gt; &lt;out.apk&gt; goldens: the goldens APK (GoldenBuild, PLAN 3.6), the test app that
        /// runs the engine-free golden suites on a phone under IL2CPP in German. The same checks and debug key as
        /// BuildApk, always a development build (Build says why); its own package (com.lonewolf.arena.unity.goldens),
        /// its one scene (the runner) and, for this build only, the test assemblies uwrun prepared in the slot and the
        /// packed Goldens.
        /// </summary>
        public static void BuildGoldensApk()
        {
            Build(true);
        }

        static void Build(bool goldens)
        {
            int code = 1;
            var saved = goldens ? new GoldenBuild.Saved() : null;
            // (never the goldens APK: uwrun refuses that, and it is ARM64 alone already)
            var fast = !goldens && Environment.GetEnvironmentVariable("WA_FAST") == "1" ? new FastSaved() : null;
            FramePacingOff.Saved pacing = null;
            ReleaseHardening.Saved harden = null;
            var stamp = new ReleaseMode.Saved();   // (every build's package and version: ReleaseMode, the sp-release lane)
            try
            {
                string output = Argument("-buildOutput") ?? Environment.GetEnvironmentVariable("WA_APK_OUT");
                if (string.IsNullOrEmpty(output) || !output.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("give the APK's path: -buildOutput <file.apk>");
                var problems = ProjectSetup.Check();
                foreach (var problem in problems)
                    Debug.LogError(Tag + "settings: " + problem);
                if (problems.Count > 0)
                    throw new InvalidOperationException("the project settings do not check out: nothing built");
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                // The goldens APK is always a development build, as the Test Framework makes every test player (PLAN
                // 3.6: "a dev APK"): the packages' own test code that UNITY_INCLUDE_TESTS brings into a player needs
                // DEBUG, which only a development player defines (the Input System's test hooks use its DEBUG-only
                // remote connection: a release build of them does not compile).
                bool development = goldens || Environment.GetEnvironmentVariable("WA_DEVELOPMENT") == "1";
                // Every release build is hardened (ReleaseHardening: managed stripping High, IL2CPP Master, no debugging);
                // a test APK when WA_HARDEN=1 (the goldens APK, whose package GoldenBuild changes, is never a release).
                bool release = !goldens && ReleaseHardening.IsRelease(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                    File.Exists(ReleaseKeysFile));
                if (ReleaseHardening.Wanted(release, Environment.GetEnvironmentVariable(ReleaseHardening.Ask)))
                    harden = new ReleaseHardening.Saved();
                if (FramePacingOff.Wanted(Environment.GetEnvironmentVariable(FramePacingOff.Ask)))
                    pacing = new FramePacingOff.Saved();
                var options = new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = output,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                // THE ONE RELEASE SWITCH (ReleaseMode, the sp-release lane): every build's package, version name and versionCode,
                // stamped for this build only: the test app's (BuildInfo.UnityVersionCode), or, only with the release keys in
                // the project and the version Tools/build_apk.sh --release gave, the real game's with the live-writes define.
                // (before GoldenBuild, which gives the goldens APK its own package) The live-test build's accounts, set only
                // by Tools/build_apk.sh --live-test through uwrun apk, make it the live-test build (ReleaseMode) [sp-release]; the
                // file with a test world's address, set only by Tools/build_apk.sh --test-world the same way, the test-world build (its
                // --test-money: that build's kind with money).
                // A release names its grievance officer in the texts it shows (OfficerVariable).
                var plan = ReleaseMode.Decide(File.Exists(ReleaseKeysFile), goldens, fast != null, development,
                    Environment.GetEnvironmentVariable(ReleaseMode.CodeVariable), Environment.GetEnvironmentVariable(ReleaseMode.NameVariable),
                    Environment.GetEnvironmentVariable(ReleaseMode.LiveTestVariable),
                    ReleaseMode.TestWorldText(Environment.GetEnvironmentVariable(ReleaseMode.TestWorldVariable)),
                    ReleaseMode.OfficerName(Environment.GetEnvironmentVariable(ReleaseMode.OfficerVariable)),
                    testMoney: Environment.GetEnvironmentVariable(ReleaseMode.TestMoneyVariable));
                string what = ", " + ReleaseMode.Apply(plan, stamp);
                if (goldens)
                {
                    what += ", " + GoldenBuild.Prepare(saved);
                    options.scenes = new[] { GoldenBuild.ScenePath };
                    // The test assemblies (and NUnit, which the Test Framework otherwise filters out of a player).
                    options.options |= BuildOptions.IncludeTestAssemblies;
                    options.extraScriptingDefines = GoldenBuild.Defines;
                }
                if (fast != null)
                    what += ", " + PrepareFast(fast);
                if (pacing != null)
                {
                    what += ", " + FramePacingOff.Prepare(pacing, File.Exists(ReleaseKeysFile), goldens, fast != null, plan.LiveTest, plan.TestWorld);
                    options.extraScriptingDefines = FramePacingOff.WithDefine(options.extraScriptingDefines);
                }
                if (harden != null)
                {
                    what += ", " + ReleaseHardening.Prepare(harden, development, fast != null, goldens);
                    options.extraScriptingDefines = ReleaseHardening.WithDefine(options.extraScriptingDefines);
                }
                // (the release's live writes: ServerConfig.LiveWrites; a test build's defines never hold it. The live-test
                // build's define, ServerConfig.LiveTest, and the test-world build's, ServerConfig.TestWorld: each that build's
                // alone [sp-release])
                options.extraScriptingDefines = ReleaseMode.WithDefines(options.extraScriptingDefines, plan);
                int heap = GradleHeapMb();
                if (heap > 0)
                {
                    // (a preference every Editor of the user shares: set for every build, never put back, so no build
                    // depends on what an earlier one, or a killed one, left there)
                    UnityEditor.Android.AndroidExternalToolsSettings.maxJvmHeapSize = heap;
                    what += ", Gradle heap " + heap.ToString(CultureInfo.InvariantCulture) + " MB";
                }
                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                code = summary.result == BuildResult.Succeeded && File.Exists(output) ? 0 : 1;
                long bytes = File.Exists(output) ? new FileInfo(output).Length : 0;
                Debug.Log(Tag + "apk " + summary.result + ": " + output + ", " + bytes + " bytes, "
                    + (int)summary.totalTime.TotalSeconds + " s, " + summary.totalErrors + " errors, "
                    + summary.totalWarnings + " warnings, debug key"
                    + (development ? ", development build" : "") + what);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.Log(Tag + "apk FAILED: " + e.Message);
            }
            finally
            {
                if (saved != null)
                {
                    try
                    {
                        GoldenBuild.Restore(saved);
                    }
                    catch (Exception e)
                    {
                        // (the next run's mirror puts the slot back in any case)
                        Debug.LogException(e);
                    }
                }
                if (fast != null)
                {
                    try
                    {
                        RestoreFast(fast);
                    }
                    catch (Exception e)
                    {
                        // (as above)
                        Debug.LogException(e);
                    }
                }
                if (pacing != null)
                {
                    try
                    {
                        FramePacingOff.Restore(pacing);
                    }
                    catch (Exception e)
                    {
                        // (as above)
                        Debug.LogException(e);
                    }
                }
                if (harden != null)
                {
                    try
                    {
                        ReleaseHardening.Restore(harden);
                    }
                    catch (Exception e)
                    {
                        // (as above)
                        Debug.LogException(e);
                    }
                }
                try
                {
                    ReleaseMode.Restore(stamp);
                }
                catch (Exception e)
                {
                    // (as above)
                    Debug.LogException(e);
                }
                EditorApplication.Exit(code);
            }
        }

        /// <summary>What PrepareFast changed, for RestoreFast.</summary>
        sealed class FastSaved
        {
            internal AndroidArchitecture Architectures;
            internal Il2CppCompilerConfiguration Compiler;
            internal Il2CppCodeGeneration CodeGeneration;
            internal bool Changed;
        }

        /// <summary>
        /// A fast test APK (WA_FAST=1: uwrun apk &lt;worktree&gt; &lt;out.apk&gt; fast), for the cloud phones (ARM64 Pixels):
        /// for this build only ARM64 alone (IL2CPP compiles one ABI, not two) and IL2CPP's C++ compiler configuration
        /// Debug (quicker to build, slower to run), with IL2CPP's code generation for faster (smaller) builds. Set
        /// after ProjectSetup.Check (which checks the settings every APK has) and put back by RestoreFast, as
        /// GoldenBuild does. Never a release build: refused for the release package (BuildInfo.ReleasePackage) and
        /// while the release keys are in the project (Tools/build_apk.sh --release and uwrun refuse it before).
        /// </summary>
        static string PrepareFast(FastSaved saved)
        {
            string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            if (BuildInfo.IsReleasePackage(package))
                throw new InvalidOperationException("a fast test APK is never a release build, and this project builds " + package + ": nothing built");
            if (File.Exists(ReleaseKeysFile))
                throw new InvalidOperationException("a fast test APK is never a release build, and the release keys are in the project: nothing built");
            saved.Architectures = PlayerSettings.Android.targetArchitectures;
            saved.Compiler = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android);
            saved.CodeGeneration = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.Android);
            saved.Changed = true;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Debug);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
            return "fast test APK: ARM64 only, IL2CPP C++ Debug, IL2CPP code for faster (smaller) builds";
        }

        /// <summary>Puts back what PrepareFast changed (the slot's settings are the worktree's again).</summary>
        static void RestoreFast(FastSaved saved)
        {
            if (!saved.Changed)
                return;
            PlayerSettings.Android.targetArchitectures = saved.Architectures;
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, saved.Compiler);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, saved.CodeGeneration);
        }

        /// <summary>
        /// Gradle's heap for this build in MB: WA_GRADLE_HEAP_MB (uwrun's UW_GRADLE_HEAP_MB, 4096 for its 0: Unity's
        /// default; 512 to 16384), which uwrun gives every build; 0 when it is not set (Unity's setting as it is). Unity
        /// gives Gradle -Xmx from its Android external tools setting (maxJvmHeapSize, an Editor preference every Editor
        /// of the user shares): Build sets it for every build and does not put it back (a killed build could not).
        /// </summary>
        static int GradleHeapMb()
        {
            string value = Environment.GetEnvironmentVariable("WA_GRADLE_HEAP_MB");
            if (string.IsNullOrEmpty(value))
                return 0;
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int mb) || mb < 512 || mb > 16384)
                throw new ArgumentException("WA_GRADLE_HEAP_MB must be Gradle's heap in MB, 512 to 16384, not '" + value + "'");
            return mb;
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
