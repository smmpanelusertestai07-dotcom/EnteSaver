using System;

namespace WolfArena.Core
{
    /// <summary>
    /// The game's version, the same numbers as the Godot game: project.godot application/config/version
    /// and the Android version code (export_presets.cfg version/code, scripts/server_api.gd VERSION_CODE:
    /// the number the server's cfg.min_version_code is compared with). They change together with every
    /// release. The Unity project's Player settings are set from these (WolfArena.EditorTools.ProjectSetup)
    /// and every build checks that they still match.
    /// </summary>
    public static class BuildInfo
    {
        public const string Version = "1.14.0";
        public const int VersionCode = 31;

        /// <summary>
        /// The Unity test app (com.lonewolf.arena.unity, a separate app until the switch-over) numbers its
        /// own builds: build n has the version code 1000 + n, above every Godot version code, and the
        /// version name "&lt;Version&gt;-unity.&lt;n&gt;" (PLAN 4, core STEP 2a). The switch-over build takes the
        /// Godot game's last version code + 1 or more instead, and VersionCode stays what the server sees.
        /// </summary>
        public const int UnityBuild = 1;
        public const int UnityVersionCode = 1000 + UnityBuild;
        public const string UnityVersionName = Version + "-unity.1";   // "-unity." + UnityBuild (a test checks)

        /// <summary>
        /// The real game's Android package (the Godot game's, export_presets.cfg package/unique_name). Only a
        /// RELEASE build has it: Tools/build_apk.sh --release builds nothing else, and only for the carry-over
        /// rehearsal and the switch-over (PLAN 2.11). Every test build is com.lonewolf.arena.unity (the golden
        /// runner com.lonewolf.arena.unity.goldens), a development build or not, so at run time the package
        /// (Application.identifier), not Debug.isDebugBuild, tells a release build from a test build.
        /// </summary>
        public const string ReleasePackage = "com.lonewolf.arena";

        /// <summary>True only for the real game's package, compared exactly (ordinal): a release build.</summary>
        public static bool IsReleasePackage(string packageId)
        {
            return string.Equals(packageId, ReleasePackage, StringComparison.Ordinal);
        }
    }
}
