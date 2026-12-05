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
        /// project settings (ProjectSetup.Check), then builds the Android APK. Signed with the debug key,
        /// unless Tools/build_apk.sh --release sets WA_KEYSTORE, WA_KEY_ALIAS and WA_KEY_PASS_FILE: the
        /// release key is then used for this build only and forgotten after it (never saved in the
        /// project; the password is read from its file here, never passed on a command line).
        /// WA_DEVELOPMENT=1 makes a development build.
        /// </summary>
        public static void BuildApk()
        {
            int code = 1;
            bool releaseKey = false;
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
                bool development = Environment.GetEnvironmentVariable("WA_DEVELOPMENT") == "1";
                releaseKey = UseReleaseKey();
                var options = new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = output,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                code = summary.result == BuildResult.Succeeded && File.Exists(output) ? 0 : 1;
                long bytes = File.Exists(output) ? new FileInfo(output).Length : 0;
                Debug.Log(Tag + "apk " + summary.result + ": " + output + ", " + bytes + " bytes, "
                    + (int)summary.totalTime.TotalSeconds + " s, " + summary.totalErrors + " errors, "
                    + summary.totalWarnings + " warnings, " + (releaseKey ? "release" : "debug") + " key"
                    + (development ? ", development build" : ""));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.Log(Tag + "apk FAILED: " + e.Message);
            }
            finally
            {
                if (releaseKey)
                    ForgetReleaseKey();
                EditorApplication.Exit(code);
            }
        }

        static bool UseReleaseKey()
        {
            string keystore = Environment.GetEnvironmentVariable("WA_KEYSTORE");
            if (string.IsNullOrEmpty(keystore))
                return false;
            string alias = Environment.GetEnvironmentVariable("WA_KEY_ALIAS");
            string passFile = Environment.GetEnvironmentVariable("WA_KEY_PASS_FILE");
            if (string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(passFile) || !File.Exists(keystore) || !File.Exists(passFile))
                throw new InvalidOperationException("WA_KEYSTORE needs WA_KEY_ALIAS and WA_KEY_PASS_FILE, and both files must exist");
            string pass = File.ReadAllText(passFile).Trim();
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keystore;
            PlayerSettings.Android.keystorePass = pass;
            PlayerSettings.Android.keyaliasName = alias;
            PlayerSettings.Android.keyaliasPass = pass;
            return true;
        }

        static void ForgetReleaseKey()
        {
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.keystoreName = "";
            PlayerSettings.Android.keystorePass = "";
            PlayerSettings.Android.keyaliasName = "";
            PlayerSettings.Android.keyaliasPass = "";
            AssetDatabase.SaveAssets();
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
