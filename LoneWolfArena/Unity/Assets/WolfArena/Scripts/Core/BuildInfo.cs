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
    }
}
