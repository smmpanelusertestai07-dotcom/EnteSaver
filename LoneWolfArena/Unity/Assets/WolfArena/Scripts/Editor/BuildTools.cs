using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// The batch-mode entry points of Tools/uwrun.sh (-executeMethod). Each one ends the Editor with an
    /// exit code a script can trust (0 ok, 1 not) and writes one "WOLFARENA ..." summary line to the log.
    /// </summary>
    public static class BuildTools
    {
        const string Tag = "WOLFARENA ";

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
        /// WA_DEVELOPMENT=1 makes a development build.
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
                var options = new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = output,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                string what = "";
                if (goldens)
                {
                    what = ", " + GoldenBuild.Prepare(saved);
                    options.scenes = new[] { GoldenBuild.ScenePath };
                    // The test assemblies (and NUnit, which the Test Framework otherwise filters out of a player).
                    options.options |= BuildOptions.IncludeTestAssemblies;
                    options.extraScriptingDefines = new[] { "UNITY_INCLUDE_TESTS" };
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
                EditorApplication.Exit(code);
            }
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
