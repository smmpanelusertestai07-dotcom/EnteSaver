using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.UI;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// The project's settings as code. Apply() sets them (the core lane ran it once through
    /// `uwrun setup`; the result is what ProjectSettings/ and Assets/WolfArena/Settings hold in git);
    /// Check() is run before every build, so a stray click in the Editor can never ship a wrong package
    /// id, a project linked to Unity Cloud or a service that reports to Unity.
    /// </summary>
    public static class ProjectSetup
    {
        public const string Company = "Wolf Arena";
        public const string Product = "Wolf Arena";

        /// <summary>
        /// The test app's package, a SEPARATE app from the Godot game (com.lonewolf.arena), so the Godot game on
        /// players' phones is never replaced by accident: the only package the project ever holds (Check). A release
        /// build gets BuildInfo.ReleasePackage for that one build from the release mode (ReleaseMode: only
        /// Tools/build_apk.sh --release, with the release keys and the version it is given). [sp-release]
        /// </summary>
        public const string AndroidId = "com.lonewolf.arena.unity";

        /// <summary>
        /// The Godot export's SDK levels: export_presets.cfg sets no min SDK in any preset and no target SDK
        /// but the AAB preset's 36, so Godot 4.7.2's defaults apply, read from its exported APK with aapt:
        /// minSdkVersion 24, targetSdkVersion 36. Unity 6.3 cannot go below API 25 ("Minimum supported
        /// Android API level is 25 (Android 7.1)"), so the Unity game needs Android 7.1: phones on Android
        /// 7.0 (API 24) that run the Godot game cannot install it.
        /// </summary>
        public const int GodotMinSdk = 24;
        public const int MinSdk = 25;
        public const int TargetSdk = 36;

        /// <summary>
        /// How the game turns between its two landscapes: as the phone's auto-rotate setting allows (Unity's User:
        /// userLandscape), as the Godot game. Its APK (1.13.0, aapt2 dump xmltree) asks for screenOrientation 11,
        /// userLandscape: Godot 4.7.2 exports project.godot's window/handheld/orientation 4 (sensor landscape) so. With
        /// auto-rotate off the game keeps the phone's usual landscape instead of turning over in the player's hands
        /// (Unity's Sensor, sensorLandscape, turns whatever the setting says).
        /// </summary>
        public const AndroidAutoRotationBehavior AutoRotation = AndroidAutoRotationBehavior.User;

        /// <summary>
        /// Split screen and resizable windows off (resizeableActivity false; the mobile lane): the HUD, the sticks and
        /// every screen are laid out for a whole landscape screen, and a window half a phone's size (often taller than
        /// wide: Android ignores the orientation in split screen) would put the buttons over each other. Android 7 to
        /// 16 then keep the game full screen on phones, and letterbox it on tablets and unfolded foldables (a game is
        /// exempt from Android 16's large-screen resizing: android:appCategory="game"). The Godot game's activity is
        /// resizable (Godot's display/window/size/resizable default); its canvas stretches to any window.
        /// </summary>
        public const bool NoSplitScreen = true;

        public const string SettingsDir = "Assets/WolfArena/Settings/URP";
        public const string RendererPath = SettingsDir + "/WolfArena_Renderer.asset";
        public const string ScenesDir = "Assets/WolfArena/Scenes";
        public const string BootstrapScene = ScenesDir + "/" + SceneNames.Bootstrap + ".unity";

        /// <summary>
        /// Active Input Handling "Both" (PlayerSettings activeInputHandler: 0 the old Input Manager, 1 the
        /// Input System package, 2 both): the lanes' temporary touch drivers and the Editor keyboard read
        /// UnityEngine.Input while the HUD moves to the Input System's EnhancedTouch (PLAN 2.4). "Input
        /// System only" needs a check_project ban on UnityEngine.Input first: it throws at run time then.
        /// </summary>
        public const int ActiveInputHandler = 2;

        /// <summary>
        /// Godot runs 60 physics ticks a second (project.godot physics/common/physics_ticks_per_second) and
        /// at most 6 a frame (max_physics_steps_per_frame): Unity's fixed timestep 1/60 s, at most 0.1 s of
        /// them a frame. Unity keeps the timestep as a count of ticks of 1/141120000 s: 1/60 s exactly.
        /// </summary>
        public const long TimeTicksPerSecond = 141120000;
        public const long FixedTimestepTicks = TimeTicksPerSecond / 60;
        public const float MaximumAllowedTimestep = 0.1f;

        /// <summary>
        /// Godot's world gravity: physics/3d/default_gravity 9.8 straight down (Godot 4.7.2's default; project.godot
        /// sets none). grenade.gd's RigidBody3D falls under it, and player.gd grenade_arc and fighter.gd's throw
        /// solve read it; Unity's own default (9.81) would fly a grenade on another path than its arc shows.
        /// </summary>
        public static readonly Vector3 Gravity = new Vector3(0f, -9.8f, 0f);

        /// <summary>
        /// Godot's ray and shape queries skip areas unless the query asks for them (PhysicsRayQueryParameters3D
        /// and PhysicsShapeQueryParameters3D: collide_with_areas false), and the game's only areas are the fighters'
        /// hit boxes (trigger colliders on Layers.Hitbox). So Unity's queries skip trigger colliders unless asked
        /// (Queries Hit Triggers off): a port of a Godot query that sets collide_with_areas (fighter.gd trace())
        /// passes QueryTriggerInteraction.Collide; every other query keeps the default.
        /// </summary>
        public const bool QueriesHitTriggers = false;

        /// <summary>The graphics levels, named as the game names them (autoload/game.gd GRAPHICS_NAMES).</summary>
        public static readonly string[] QualityNames = { "LOW", "MEDIUM", "HIGH", "EXTREME" };

        /// <summary>MEDIUM: autoload/game.gd DEFAULT_SETTINGS.graphics (1).</summary>
        public const int DefaultQuality = 1;

        /// <summary>
        /// Packages that report to Unity, link the project to Unity's cloud or bring Unity AI: never. A name
        /// that starts with one of these is refused (com.unity.services.core, com.unity.remote-config-runtime,
        /// com.unity.purchasing.udp, com.unity.muse.chat ...), unless it is in AllowedPackages.
        /// Tools/check_project.py has the same lists.
        /// </summary>
        public static readonly string[] ForbiddenPackagePrefixes =
        {
            "com.unity.services", "com.unity.ugs", "com.unity.analytics", "com.unity.modules.unityanalytics",
            "com.unity.ads", "com.unity.purchasing", "com.unity.remote-config", "com.unity.collab-proxy",
            "com.unity.vcs", "com.unity.plastic", "com.unity.cloud", "com.unity.connect", "com.unity.learn",
            "com.unity.multiplayer.center", "com.unity.adaptiveperformance", "com.unity.ai", "com.unity.muse",
        };

        /// <summary>
        /// The exceptions: com.unity.ai.navigation is the NavMesh (not Unity AI); com.unity.cloud.gltfast
        /// imports the GLB models (Apache-2.0, nothing online).
        /// </summary>
        public static readonly string[] AllowedPackages = { "com.unity.ai.navigation", "com.unity.cloud.gltfast" };

        /// <summary>The only registry packages may come from.</summary>
        public const string UnityRegistry = "https://packages.unity.com";

        [MenuItem("Wolf Arena/Apply project settings")]
        public static void Apply()
        {
            ApplyPlayer();
            ProjectSetupIcons.Apply();      // export_presets.cfg's launcher icons (the smallui lane's ProjectSetupIcons.cs)
            ApplyServicesOff();
            var levels = ApplyRendering();
            ApplyQuality(levels);
            ApplyInputAndTime();
            ApplyPhysics();
            ApplyLayers();
            ApplyBootstrapScene();
            ApplyScenes();
            AssetDatabase.SaveAssets();
            var problems = Check();
            foreach (var problem in problems)
                Debug.LogError("WOLFARENA setup: " + problem);
            if (problems.Count > 0)
                throw new InvalidOperationException("the project settings do not check out (" + problems.Count + " problems)");
            Debug.Log("WOLFARENA setup: done, " + Check().Count + " problems");
        }

        static void ApplyPlayer()
        {
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidId);
            // The test app numbers its own builds (BuildInfo.UnityBuild): versionCode 1000 + n, "1.14.1-unity.n". (Each APK
            // build stamps its own version over these, for that build only: ReleaseMode. [sp-release])
            PlayerSettings.bundleVersion = BuildInfo.UnityVersionName;
            PlayerSettings.Android.bundleVersionCode = BuildInfo.UnityVersionCode;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Android, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)MinSdk;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)TargetSdk;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            // Landscape only, either way up (project.godot window/handheld/orientation=4: sensor landscape).
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // The sensor turns it between the two landscapes as the phone's auto-rotate setting allows: the Godot
            // game's APK asks for userLandscape (screenOrientation 11: Godot 4.7.2 exports orientation 4 so); with
            // auto-rotate off it keeps the phone's usual landscape (the mobile lane; AutoRotation's comment).
            PlayerSettings.Android.autoRotationBehavior = AutoRotation;
            // No split screen and no resizable window: the HUD, the sticks and every screen are made for a whole
            // landscape screen (the mobile lane; NoSplitScreen's comment).
            PlayerSettings.Android.resizeableActivity = !NoSplitScreen;
            // The system chooses where it installs (the Godot APK's installLocation="auto"); no app backup:
            // AndroidManifestSetup (the Godot APK's allowBackup="false").
            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = Palette.BootBackground;   // (the phone's own first picture)
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.forceInternetPermission = true;   // the game's server (UnityWebRequest)
            PlayerSettings.Android.optimizedFramePacing = true;      // steady 60 FPS (Android frame pacing)
            // The CPU and GPU time of each frame (FrameTimingManager) in every build, not only development ones:
            // PerfGovernor measures a phone for AUTO graphics and its dynamic resolution with them (perf_governor.gd
            // reads the viewport's measured render time); without them AUTO never steps a level up (sp-fixnow).
            PlayerSettings.enableFrameTimingStats = true;
            foreach (LogType type in LogTypes)
                PlayerSettings.SetStackTraceLogType(type, StackTraceAfter(type));
            PlayerSettings.Android.startInFullscreen = true;         // export_presets.cfg screen/immersive_mode
            PlayerSettings.Android.androidTVCompatibility = false;   // package/show_in_android_tv=false
#pragma warning disable CS0618 // (its successor, appCategory, takes a type 6.3 does not make public)
            PlayerSettings.Android.androidIsGame = true;             // package/app_category=2 (game)
#pragma warning restore CS0618
            // Unity's debug key, always: a keystore, alias or password given to Unity ends up in plain text
            // in the build slot (Bee's input data, the generated build.gradle) and in Gradle's shared caches.
            // Tools/build_apk.sh --release signs the finished APK itself, with apksigner.
            // (cleared only when set: an assignment writes Unity's '{inproject}: ' marker even for "")
            PlayerSettings.Android.useCustomKeystore = false;
            if (!string.IsNullOrEmpty(PlayerSettings.Android.keystoreName))
                PlayerSettings.Android.keystoreName = "";
            if (!string.IsNullOrEmpty(PlayerSettings.Android.keyaliasName))
                PlayerSettings.Android.keyaliasName = "";
            if (!string.IsNullOrEmpty(PlayerSettings.Android.keystorePass))
                PlayerSettings.Android.keystorePass = "";
            if (!string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass))
                PlayerSettings.Android.keyaliasPass = "";
            // The saves stay in internal storage, as the Godot game's user:// (the account key, the signed
            // profile, the restore copy): Unity's default (PreferExternal) puts Application.persistentDataPath
            // in Android/data/<package>/files, which other apps with the storage permission can read on
            // Android 7.1 to 9, and where the Godot game's files are not.
            PlayerSettings.Android.preferredDataLocation = AndroidPreferredDataLocation.ForceInternal;
            // Write access internal: no external storage permission (the game writes only its own files).
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.enableCrashReportAPI = false;
            // No hardware statistics to Unity (Player settings "submitAnalytics"; no API for it in 6.3).
            var player = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (player != null)
            {
                var pso = new SerializedObject(player);
                var stats = pso.FindProperty("submitAnalytics");
                if (stats != null)
                {
                    stats.boolValue = false;
                    pso.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed;
            PlayerSettings.stripEngineCode = true;
            EditorUserBuildSettings.buildAppBundle = false;
        }

        /// <summary>Every Unity service and data opt-in in UnityConnectSettings off.</summary>
        static void ApplyServicesOff()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/UnityConnectSettings.asset").FirstOrDefault();
            if (asset == null)
                throw new InvalidOperationException("no ProjectSettings/UnityConnectSettings.asset");
            var so = new SerializedObject(asset);
            foreach (var path in new[]
            {
                "m_Enabled", "m_TestMode", "InsightsSettings.m_Enabled", "InsightsSettings.m_EngineDiagnosticsEnabled",
                "CrashReportingSettings.m_EnableCloudDiagnosticsReporting", "CrashReportingSettings.m_CaptureEditorExceptions",
                "UnityPurchasingSettings.m_Enabled", "UnityAnalyticsSettings.m_Enabled",
                "UnityAnalyticsSettings.m_InitializeOnStartup", "UnityAdsSettings.m_Enabled",
                "UnityAdsSettings.m_InitializeOnStartup", "PerformanceReportingSettings.m_Enabled",
            })
            {
                var property = so.FindProperty(path);
                if (property == null)
                {
                    Debug.Log("WOLFARENA setup: UnityConnectSettings has no " + path + " (nothing to switch off)");
                    continue;
                }
                if (property.propertyType == SerializedPropertyType.Boolean)
                    property.boolValue = false;
                else if (property.propertyType == SerializedPropertyType.Integer)
                    property.intValue = 0;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.Analytics.AnalyticsSettings.enabled = false;
            UnityEditor.Analytics.PerformanceReportingSettings.enabled = false;
            UnityEditor.CrashReporting.CrashReportingSettings.enabled = false;
        }

        /// <summary>The URP asset of the graphics level `i`.</summary>
        static string LevelAsset(int i) => SettingsDir + "/WolfArena_" + QualityNames[i] + ".asset";

        /// <summary>
        /// The lobby's one shadow besides the sun's, its key light's: 1024 texels each way, what the Godot game gives it on a
        /// computer (a quarter of its 4096 atlas; on a phone 512, unfiltered).
        /// </summary>
        public const int KeyShadowTexels = 1024;

        /// <summary>
        /// What the URP asset of the graphics level `i` holds: ApplyRendering writes it, Check() holds the asset to it. HDR off
        /// everywhere, MSAA off (LOW, MEDIUM) or 2x (HIGH, EXTREME). A smaller 3D picture is stretched smoothly at every size
        /// (URP's own choice takes hard squares at exactly half of it, a size a slow phone does get to). The shadows are the
        /// Godot game's, from MEDIUM up: map_builder.gd's sun (48 m in two splits, the first to 0.22 of them, gone from 0.8 on),
        /// arena.gd apply_graphics' shadow map (2048; URP lays its two splits side by side in half of it), soft on each level
        /// (map_builder.gd apply_quality), and the shadow of the lobby's key light (lobby.gd _apply_quality). EXTREME's bigger map
        /// and finer filter are for the phones that hold them: a match gives them to the asset and the sun as it plays
        /// (ArenaLookRules.SunShadowMap, Game/World/GraphicsLevels.cs, SunShadow.cs). An object takes one light besides the sun, the
        /// map's fill light, and on EXTREME three more, for the lights of shots and blasts (ArenaLookRules.Lamps): each is
        /// worked out for every pixel of it. The lobby's hero stands in five, four of a kind as in
        /// the Godot game (project.godot max_lights_per_object) and the fill light beside them: the lobby asks for them while it
        /// is open (GraphicsLevels.Lamps).
        /// </summary>
        static (string field, object value)[] LevelValues(int i)
        {
            bool shadows = i > 0;
            return new (string, object)[]
            {
                ("m_SupportsHDR", false),
                ("m_MSAA", i >= 2 ? 2 : 1),
                ("m_RenderScale", i == 0 ? 0.8f : 1f),
                ("m_UpscalingFilter", (int)UpscalingFilterSelection.Linear),
                ("m_MainLightShadowsSupported", shadows),
                ("m_MainLightShadowmapResolution", 2048),
                ("m_SoftShadowsSupported", shadows),
                ("m_SoftShadowQuality", (int)SoftShadowQuality.Low),
                ("m_ShadowDistance", MapBuilder.SUN_SHADOW_MAX_DISTANCE),
                ("m_ShadowCascadeCount", MapBuilder.SUN_SHADOW_SPLITS),
                ("m_Cascade2Split", MapBuilder.SUN_SHADOW_SPLIT_1),
                ("m_CascadeBorder", (float)Math.Round(1.0 - MapBuilder.SUN_SHADOW_FADE_START, 3)),      // (the part that fades)
                ("m_AdditionalLightsPerObjectLimit", i >= 3 ? 4 : 1),
                ("m_AdditionalLightShadowsSupported", shadows),
                ("m_AdditionalLightsShadowmapResolution", KeyShadowTexels),
                ("m_AdditionalLightsShadowResolutionTierHigh", KeyShadowTexels),      // (what a light asks for by default)
                ("m_RequireDepthTexture", false),
                ("m_RequireOpaqueTexture", false),
                ("m_UseSRPBatcher", true),
                ("m_UseAdaptivePerformance", false),
            };
        }

        /// <summary>What a graphics level's URP asset holds otherwise than LevelValues: empty when all is well.</summary>
        static IEnumerable<string> LevelProblems(int i) =>
            AssetProblems(LevelAsset(i), QualityNames[i] + "'s URP asset", LevelValues(i));

        /// <summary>
        /// What the levels' one renderer holds. The whole picture is drawn into a texture of its own first only where something
        /// needs it there (Auto): the glow's passes ask for it themselves, and so does a 3D picture smaller than the screen. As
        /// URP makes it (Always), the first renderer feature anyone adds would bring that extra copy to every level, on LOW too.
        /// </summary>
        static readonly (string field, object value)[] RendererValues =
        {
            ("m_RenderingMode", 0),                     // Forward
            ("m_DepthPrimingMode", 0),                  // off
            ("m_IntermediateTextureMode", (int)IntermediateTextureMode.Auto),
        };

        // what the asset at `path` (`name` for people) holds otherwise than `values`
        static IEnumerable<string> AssetProblems(string path, string name, (string field, object value)[] values)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null)
            {
                yield return "no " + path + " (`uwrun setup` makes it)";
                yield break;
            }
            var so = new SerializedObject(asset);
            foreach (var (field, value) in values)
            {
                var property = so.FindProperty(field);
                if (property == null || !Holds(property, value))
                    yield return name + ": " + field + " must be "
                        + Convert.ToString(value, CultureInfo.InvariantCulture) + " (`uwrun setup` writes it)";
            }
        }

        /// <summary>
        /// URP for low and mid Android phones: one forward renderer, one pipeline asset per graphics level (LevelValues).
        /// </summary>
        static UniversalRenderPipelineAsset[] ApplyRendering()
        {
            Directory.CreateDirectory(SettingsDir);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                // What URP's own "Create > Rendering > URP Asset" does (UniversalRenderPipelineAsset.CreateRendererData).
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(renderer, RendererPath);
            }
            var rso = new SerializedObject(renderer);
            foreach (var (field, value) in RendererValues)
                Set(rso, field, value);
            rso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);

            var levels = new UniversalRenderPipelineAsset[QualityNames.Length];
            for (int i = 0; i < levels.Length; i++)
            {
                string path = LevelAsset(i);
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (asset == null)
                {
                    asset = UniversalRenderPipelineAsset.Create(renderer);
                    AssetDatabase.CreateAsset(asset, path);
                }
                var so = new SerializedObject(asset);
                foreach (var (field, value) in LevelValues(i))
                    Set(so, field, value);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                levels[i] = asset;
            }
            GraphicsSettings.defaultRenderPipeline = levels[DefaultQuality];
            // URP makes its global settings and default volume profile at the root of Assets: they live
            // with the rest of our render settings (moved with their .meta, so every reference holds).
            foreach (var name in new[] { "UniversalRenderPipelineGlobalSettings.asset", "DefaultVolumeProfile.asset" })
            {
                string from = "Assets/" + name, to = SettingsDir + "/" + name;
                if (File.Exists(from) && !File.Exists(to))
                {
                    string error = AssetDatabase.MoveAsset(from, to);
                    if (!string.IsNullOrEmpty(error))
                        throw new InvalidOperationException("could not move " + from + ": " + error);
                }
            }
            return levels;
        }

        /// <summary>The four graphics levels, each with its pipeline asset; MEDIUM by default everywhere.</summary>
        static void ApplyQuality(UniversalRenderPipelineAsset[] levels)
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
            if (asset == null)
                throw new InvalidOperationException("no ProjectSettings/QualitySettings.asset");
            var so = new SerializedObject(asset);
            var list = so.FindProperty("m_QualitySettings");
            while (list.arraySize < levels.Length)
                list.InsertArrayElementAtIndex(list.arraySize - 1);
            while (list.arraySize > levels.Length)
                list.DeleteArrayElementAtIndex(list.arraySize - 1);
            for (int i = 0; i < levels.Length; i++)
            {
                var level = list.GetArrayElementAtIndex(i);
                SetRelative(level, "name", QualityNames[i]);
                SetRelative(level, "customRenderPipeline", levels[i]);
                SetRelative(level, "vSyncCount", 0);                       // the frame rate is Application.targetFrameRate's
                SetRelative(level, "antiAliasing", 0);                     // URP's asset decides (m_MSAA)
                SetRelative(level, "lodBias", new[] { 0.7f, 1f, 1.5f, 2f }[i]);
                SetRelative(level, "globalTextureMipmapLimit", i == 0 ? 1 : 0);   // LOW: half-size textures
                SetRelative(level, "anisotropicTextures", i >= 2 ? 1 : 0);
                SetRelative(level, "skinWeights", 4);                      // (LOW: two for a far fighter alone, CharacterModel.Detail.cs)
                SetRelative(level, "softParticles", false);
                SetRelative(level, "realtimeReflectionProbes", false);
            }
            Set(so, "m_CurrentQuality", DefaultQuality);
            var defaults = so.FindProperty("m_PerPlatformDefaultQuality");
            if (defaults != null && defaults.isArray)
            {
                for (int i = 0; i < defaults.arraySize; i++)
                {
                    var value = defaults.GetArrayElementAtIndex(i).FindPropertyRelative("second");
                    if (value != null)
                        value.intValue = DefaultQuality;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Active Input Handling (no public API in 6.3: the Input System package sets the same property)
        /// and Godot's physics clock: 1/60 s fixed timestep, at most 0.1 s a frame. A new input handling
        /// takes effect when the Editor starts again (uwrun starts one for each run).
        /// </summary>
        static void ApplyInputAndTime()
        {
            var player = ProjectSettingsObject("ProjectSettings/ProjectSettings.asset");
            Set(player, "activeInputHandler", ActiveInputHandler);
            player.ApplyModifiedPropertiesWithoutUndo();
            var time = ProjectSettingsObject("ProjectSettings/TimeManager.asset");
            SetLong(time, "Fixed Timestep.m_Count", FixedTimestepTicks);
            SetLong(time, "Fixed Timestep.m_Rate.m_Numerator", TimeTicksPerSecond);
            SetLong(time, "Fixed Timestep.m_Rate.m_Denominator", 1);
            Set(time, "Maximum Allowed Timestep", MaximumAllowedTimestep);
            time.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Godot's physics world as the game has it: gravity 9.8 down and queries that skip trigger colliders
        /// unless asked (Gravity, QueriesHitTriggers), through the Physics settings page's own calls (they change
        /// ProjectSettings/DynamicsManager.asset).
        /// </summary>
        static void ApplyPhysics()
        {
            Physics.gravity = Gravity;
            Physics.queriesHitTriggers = QueriesHitTriggers;
            var dynamics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset").FirstOrDefault();
            if (dynamics == null)
                throw new InvalidOperationException("no ProjectSettings/DynamicsManager.asset");
            EditorUtility.SetDirty(dynamics);
        }

        /// <summary>
        /// Our layers, from WolfArena.Game.Layers (its int constants but the masks: World 6 ... Grenade 13),
        /// by number. Unity has one layer per object for physics and cameras; Layers.cs says how Godot's
        /// collision and visual layers map onto them.
        /// </summary>
        public static SortedDictionary<int, string> LayerTable()
        {
            var table = new SortedDictionary<int, string>();
            foreach (var field in typeof(Layers).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!field.IsLiteral || field.FieldType != typeof(int) || field.Name.EndsWith("Mask", StringComparison.Ordinal))
                    continue;
                int layer = (int)field.GetRawConstantValue();
                if (layer < 3 || layer == 4 || layer == 5 || layer > 31 || table.ContainsKey(layer))
                    throw new InvalidOperationException("Layers." + field.Name + " = " + layer + ": not a free user layer");
                table[layer] = field.Name;
            }
            return table;
        }

        /// <summary>
        /// The physics matrix between our layers (Layers.cs): a fighter's body hits the map, other bodies
        /// and shields (Layers.BodyMask), a grenade the map and shields (Layers.GrenadeMask); every other
        /// pair of our layers never collides (hit boxes and shields are hit by queries only). Pairs with
        /// Unity's own layers (Default, UI ...) keep Unity's default.
        /// </summary>
        public static bool LayersCollide(int a, int b)
        {
            bool Has(int mask, int layer) => (mask & (1 << layer)) != 0;
            return (a == Layers.Body && Has(Layers.BodyMask, b)) || (b == Layers.Body && Has(Layers.BodyMask, a))
                || (a == Layers.Grenade && Has(Layers.GrenadeMask, b)) || (b == Layers.Grenade && Has(Layers.GrenadeMask, a));
        }

        /// <summary>The TagManager's user layers and the physics collision matrix, from Layers.cs.</summary>
        static void ApplyLayers()
        {
            var table = LayerTable();
            var tags = ProjectSettingsObject("ProjectSettings/TagManager.asset");
            var names = tags.FindProperty("layers");
            if (names == null || names.arraySize != 32)
                throw new InvalidOperationException("TagManager has no 32 layers");
            for (int layer = 0; layer < 32; layer++)
            {
                if (IsUnityLayer(layer))
                    continue;
                names.GetArrayElementAtIndex(layer).stringValue = table.TryGetValue(layer, out var name) ? name : "";
            }
            tags.ApplyModifiedPropertiesWithoutUndo();
            // (the Physics settings page's own calls: they change ProjectSettings/DynamicsManager.asset)
            foreach (int a in table.Keys)
            {
                foreach (int b in table.Keys)
                    Physics.IgnoreLayerCollision(a, b, !LayersCollide(a, b));
            }
            var dynamics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset").FirstOrDefault();
            if (dynamics == null)
                throw new InvalidOperationException("no ProjectSettings/DynamicsManager.asset");
            EditorUtility.SetDirty(dynamics);
        }

        /// <summary>Unity's own layers (Default, TransparentFX, Ignore Raycast, Water, UI): never renamed.</summary>
        static bool IsUnityLayer(int layer) => layer <= 2 || layer == 4 || layer == 5;

        /// <summary>
        /// The scene of every SceneNames.All entry (Assets/WolfArena/Scenes/&lt;name&gt;.unity), made once: a
        /// camera that clears to SceneClearColor and a "SceneEntry" object whose SceneEntry adds the entry
        /// component its lane registered (lanes never make scenes, PLAN 2.3). A scene made before keeps
        /// everything but its camera's clear colour, which is set again (saved only when it changed). All of
        /// them in the build, in SceneNames.All's order (Bootstrap first). `uwrun setup` copies new and changed
        /// scenes back into the worktree.
        /// </summary>
        static void ApplyScenes()
        {
            foreach (string name in SceneNames.All)
            {
                string path = ScenePath(name);
                if (name == SceneNames.Bootstrap)
                    continue;
                if (File.Exists(path))
                {
                    ApplySceneClearColor(path, SceneClearColor(name));
                    continue;
                }
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = SceneClearColor(name);
                cameraObject.AddComponent<UniversalAdditionalCameraData>();
                new GameObject("SceneEntry").AddComponent<SceneEntry>();
                if (!EditorSceneManager.SaveScene(scene, path))
                    throw new InvalidOperationException("could not save " + path);
            }
            EditorBuildSettings.scenes = SceneNames.All.Select(n => new EditorBuildSettingsScene(ScenePath(n), true)).ToArray();
        }

        /// <summary>
        /// What a scene's camera clears to: the start picture's ground in the Bootstrap (Palette.BootBackground), what stands
        /// behind everything in every other scene (Palette.ClearColor). They are one colour; in Godot two near-blacks (project.godot
        /// boot_splash/bg_color, environment/defaults/default_clear_color).
        /// </summary>
        public static Color SceneClearColor(string sceneName) =>
            sceneName == SceneNames.Bootstrap ? Palette.BootBackground : Palette.ClearColor;

        /// <summary>Sets an existing scene's "Main Camera" to clear to the colour, saving the scene only when it
        /// changed.</summary>
        static void ApplySceneClearColor(string path, Color color)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var camera = scene.GetRootGameObjects().Where(r => r.name == "Main Camera")
                    .Select(r => r.GetComponent<Camera>()).FirstOrDefault(c => c != null);
                if (camera == null)
                    throw new InvalidOperationException(path + " has no \"Main Camera\" (ProjectSetup makes every scene's)");
                if (camera.clearFlags == CameraClearFlags.SolidColor && camera.backgroundColor == color)
                    return;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = color;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("could not save " + path);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        static readonly Regex SceneClearFlags = new Regex(@"^\s*m_ClearFlags:\s*(\S+)\s*$", RegexOptions.Multiline);
        static readonly Regex SceneBackground = new Regex(
            @"^\s*m_BackGroundColor:\s*\{r:\s*([^,}]+),\s*g:\s*([^,}]+),\s*b:\s*([^,}]+),\s*a:\s*([^,}]+)\}\s*$",
            RegexOptions.Multiline);

        /// <summary>
        /// Why a scene file's text (Unity's YAML) does not clear to the colour: its one camera must clear to a solid
        /// colour (m_ClearFlags 2) of these numbers (to 0.001); null when it does. Read as text: Check() opens no
        /// scene.
        /// </summary>
        public static string SceneClearColorProblem(string path, string sceneText, Color expected)
        {
            var flags = SceneClearFlags.Matches(sceneText);
            var colors = SceneBackground.Matches(sceneText);
            string want = "a solid " + ColorText(expected);
            if (flags.Count != 1 || colors.Count != 1)
                return path + ": one camera expected (its Main Camera), found " + colors.Count + "; it must clear to " + want;
            float[] rgba = new float[4];
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(colors[0].Groups[i + 1].Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rgba[i]))
                    return path + ": the camera's background colour is unreadable: " + colors[0].Value.Trim();
            }
            var found = new Color(rgba[0], rgba[1], rgba[2], rgba[3]);
            bool close = Mathf.Abs(found.r - expected.r) < 0.001f && Mathf.Abs(found.g - expected.g) < 0.001f
                && Mathf.Abs(found.b - expected.b) < 0.001f && Mathf.Abs(found.a - expected.a) < 0.001f;
            string clearFlags = flags[0].Groups[1].Value;
            if (clearFlags == "2" && close)
                return null;
            string now = clearFlags == "2" ? "a solid " + ColorText(found) : "clear flags " + clearFlags + " with " + ColorText(found);
            return path + ": the camera must clear to " + want + ", not " + now + " (`uwrun setup` sets it)";
        }

        static string ColorText(Color c) => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###}, {3:0.###})",
            c.r, c.g, c.b, c.a);

        public static string ScenePath(string sceneName) => ScenesDir + "/" + sceneName + ".unity";

        /// <summary>
        /// The bootstrap scene as the first scene, made once: a camera that clears to the boot splash's colour
        /// (Palette.BootBackground) and the Bootstrap, which draws the rest in
        /// code and needs nothing set here. A scene made before is saved again (reserialized), so it keeps no
        /// field the Bootstrap has dropped (the fonts of its old title screen).
        /// </summary>
        static void ApplyBootstrapScene()
        {
            if (!File.Exists(BootstrapScene))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BootstrapScene));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Palette.BootBackground;
                camera.cullingMask = 0;          // the bootstrap draws only its overlay canvas
                camera.orthographic = true;
                cameraObject.AddComponent<UniversalAdditionalCameraData>();
                new GameObject("Bootstrap").AddComponent<Bootstrap>();
                if (!EditorSceneManager.SaveScene(scene, BootstrapScene))
                    throw new InvalidOperationException("could not save " + BootstrapScene);
            }
            else
            {
                AssetDatabase.ForceReserializeAssets(new[] { BootstrapScene }, ForceReserializeAssetsOptions.ReserializeAssets);
            }
            if (!EditorBuildSettings.scenes.Any(s => s.enabled))
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(BootstrapScene, true) };
        }

        static readonly LogType[] LogTypes = { LogType.Error, LogType.Assert, LogType.Warning, LogType.Log, LogType.Exception };

        /// <summary>
        /// The stack trace the log has after a line of `type`: none after a plain one (Debug.Log), as Godot's print() has
        /// none; in the phone test of 21 Dec every FPS line brought its own (B-11). A warning, an error, an assert and an
        /// exception keep Unity's default, the scripts' frames.
        /// </summary>
        public static StackTraceLogType StackTraceAfter(LogType type) =>
            type == LogType.Log ? StackTraceLogType.None : StackTraceLogType.ScriptOnly;

        /// <summary>What must hold before any build: empty when all is well.</summary>
        public static List<string> Check()
        {
            var problems = new List<string>();
            void Expect(bool ok, string what)
            {
                if (!ok)
                    problems.Add(what);
            }
            Expect(PlayerSettings.companyName == Company, "company name must be \"" + Company + "\"");
            Expect(PlayerSettings.productName == Product, "product name must be \"" + Product + "\"");
            // (the project holds the test app alone: the release's package, version and live writes are the release mode's,
            // for its one build; each build's version is stamped by ReleaseMode, whatever version is stored here [sp-release])
            Expect(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) == AndroidId,
                "Android package id must be " + AndroidId + " (the test app's): the project never holds the real game's package; "
                + "only Tools/build_apk.sh --release makes a build of " + BuildInfo.ReleasePackage + " (ReleaseMode)");
            Expect(PlayerSettings.Android.bundleVersionCode > BuildInfo.TestCodeBase,
                "the stored version code must be a test build's (above " + BuildInfo.TestCodeBase + ": BuildInfo.UnityVersionCode, `uwrun setup`)");
            foreach (var target in new[] { NamedBuildTarget.Android, NamedBuildTarget.Standalone })
            {
                Expect(!ReleaseMode.HoldsLiveWrites(PlayerSettings.GetScriptingDefineSymbols(target)),
                    "the scripting define symbols (" + target.TargetName + ") must not hold " + BuildInfo.LiveWritesDefine
                    + ": only the release mode sets it, for the one release build (ServerConfig.LiveWrites)");
                // (nor the live-test build's: ServerConfig.LiveTest, LiveTestBuild [sp-release])
                Expect(!ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(target), BuildInfo.LiveTestDefine),
                    "the scripting define symbols (" + target.TargetName + ") must not hold " + BuildInfo.LiveTestDefine
                    + ": only the release mode sets it, for the one live-test build (ServerConfig.LiveTest)");
                // (nor the test-world build's: ServerConfig.TestWorld, TestWorldBuild)
                Expect(!ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(target), BuildInfo.TestWorldDefine),
                    "the scripting define symbols (" + target.TargetName + ") must not hold " + BuildInfo.TestWorldDefine
                    + ": only the release mode sets it, for the one test-world build (ServerConfig.TestWorld)");
                // (nor its kind with money's: ServerConfig.TestWorldMoney)
                Expect(!ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(target), BuildInfo.TestWorldMoneyDefine),
                    "the scripting define symbols (" + target.TargetName + ") must not hold " + BuildInfo.TestWorldMoneyDefine
                    + ": only the release mode sets it, for the one test-world build with money (ServerConfig.TestWorldMoney)");
            }
            Expect(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP, "Android scripting backend must be IL2CPP");
            Expect(PlayerSettings.Android.targetArchitectures == (AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7), "Android architectures must be ARM64 + ARMv7");
            Expect((int)PlayerSettings.Android.minSdkVersion == MinSdk, "Android min SDK must be " + MinSdk);
            Expect((int)PlayerSettings.Android.targetSdkVersion == TargetSdk, "Android target SDK must be " + TargetSdk);
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            Expect(!PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android) && apis.Length == 2
                && apis[0] == GraphicsDeviceType.Vulkan && apis[1] == GraphicsDeviceType.OpenGLES3,
                "Android graphics APIs must be Vulkan, then OpenGLES3");
            Expect(PlayerSettings.defaultInterfaceOrientation == UIOrientation.AutoRotation
                && !PlayerSettings.allowedAutorotateToPortrait && !PlayerSettings.allowedAutorotateToPortraitUpsideDown
                && PlayerSettings.allowedAutorotateToLandscapeLeft && PlayerSettings.allowedAutorotateToLandscapeRight,
                "orientation must be landscape only (either way up)");
            Expect(PlayerSettings.Android.autoRotationBehavior == AutoRotation,
                "Android rotation must follow the sensor as the phone's auto-rotate setting allows (userLandscape, as the "
                + "Godot game's APK)");
            Expect(PlayerSettings.Android.resizeableActivity == !NoSplitScreen,
                "Android split screen must be off (resizeableActivity false: the screens are made for a whole landscape screen)");
            Expect(PlayerSettings.Android.preferredInstallLocation == AndroidPreferredInstallLocation.Auto,
                "Android install location must be auto (as the Godot game)");
            Expect(!PlayerSettings.SplashScreen.show, "the splash screen must be off");
            Expect(PlayerSettings.SplashScreen.backgroundColor == Palette.BootBackground, "the splash screen's ground must be the start picture's (Palette.BootBackground)");
            Expect(PlayerSettings.Android.forceInternetPermission, "Android must ask for INTERNET (the game's server)");
            Expect(PlayerSettings.Android.optimizedFramePacing,
                "Android frame pacing must be on (steady 60 FPS; App's FrameRateLog tells the log so)");
            Expect(PlayerSettings.enableFrameTimingStats,
                "frame timing stats must be on (PerfGovernor's CPU and GPU frame times: AUTO graphics and dynamic resolution)");
            foreach (LogType type in LogTypes)
                Expect(PlayerSettings.GetStackTraceLogType(type) == StackTraceAfter(type),
                    "the log's stack trace after " + type + " must be " + StackTraceAfter(type) + " (none after a plain line, the "
                    + "scripts' frames after the others)");
            Expect(PlayerSettings.Android.preferredDataLocation == AndroidPreferredDataLocation.ForceInternal,
                "Android data location must be ForceInternal (internal storage, as the Godot game's user://): "
                + "the account key and the signed save never go where other apps can read them");
            Expect(!PlayerSettings.Android.forceSDCardPermission,
                "Android write access must be internal (no external storage permission: the game writes only its own files)");
            Expect(!PlayerSettings.Android.useCustomKeystore && string.IsNullOrEmpty(PlayerSettings.Android.keystoreName)
                && string.IsNullOrEmpty(PlayerSettings.Android.keyaliasName)
                && string.IsNullOrEmpty(PlayerSettings.Android.keystorePass)
                && string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass),
                "Android signing must stay Unity's debug key: no keystore, alias or password in Unity (it writes them "
                + "into the build slot in plain text); Tools/build_apk.sh --release signs the APK with apksigner");
            var player = ProjectSettingsObject("ProjectSettings/ProjectSettings.asset");
            Expect(player.FindProperty("activeInputHandler")?.intValue == ActiveInputHandler,
                "Active Input Handling must be Both (activeInputHandler " + ActiveInputHandler + "; PLAN 2.4)");
            var time = ProjectSettingsObject("ProjectSettings/TimeManager.asset");
            Expect(time.FindProperty("Fixed Timestep.m_Count")?.longValue == FixedTimestepTicks
                && time.FindProperty("Fixed Timestep.m_Rate.m_Numerator")?.longValue == TimeTicksPerSecond
                && time.FindProperty("Fixed Timestep.m_Rate.m_Denominator")?.longValue == 1,
                "the fixed timestep must be 1/60 s (Godot's 60 physics ticks a second)");
            Expect(time.FindProperty("Maximum Allowed Timestep")?.floatValue == MaximumAllowedTimestep,
                "the maximum allowed timestep must be 0.1 s (Godot's 6 physics ticks a frame at most)");
            Expect(Physics.gravity == Gravity, "gravity must be 9.8 down (Godot's physics/3d/default_gravity), not "
                + Physics.gravity.ToString("0.###", CultureInfo.InvariantCulture));
            Expect(Physics.queriesHitTriggers == QueriesHitTriggers, "physics queries must skip trigger colliders unless "
                + "asked (Queries Hit Triggers off: Godot's ray and shape queries skip areas, collide_with_areas false)");
            problems.AddRange(LayerProblems());
            var wanted = SceneNames.All.Select(ScenePath).ToArray();
            var built = EditorBuildSettings.scenes.Select(s => s.enabled ? s.path : "(off) " + s.path).ToArray();
            Expect(built.SequenceEqual(wanted), "the build's scenes must be SceneNames.All in order, Bootstrap first ("
                + string.Join(", ", wanted) + "), not " + string.Join(", ", built));
            foreach (string name in SceneNames.All)
            {
                string path = ScenePath(name);
                Expect(File.Exists(path), "no scene " + path + " (`uwrun setup` makes it)");
                if (!File.Exists(path))
                    continue;
                // (the Bootstrap on the boot splash's colour, every other scene on Godot's default clear colour)
                string clearProblem = SceneClearColorProblem(path, ReadProjectFile(path), SceneClearColor(name));
                Expect(clearProblem == null, clearProblem);
            }
            Expect(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset, "the render pipeline must be URP");
            for (int i = 0; i < QualityNames.Length; i++)
                problems.AddRange(LevelProblems(i));
            problems.AddRange(AssetProblems(RendererPath, "the renderer", RendererValues));

            string project = ReadProjectFile("ProjectSettings/ProjectSettings.asset");
            Expect(!Regex.IsMatch(project, @"^\s*cloudProjectId:[ \t]*\S", RegexOptions.Multiline),
                "ProjectSettings: cloudProjectId must stay empty (never link the project to Unity Cloud)");
            Expect(!Regex.IsMatch(project, @"^\s*organizationId:[ \t]*\S", RegexOptions.Multiline),
                "ProjectSettings: organizationId must stay empty (no Unity account or organization in the project)");
            Expect(!Regex.IsMatch(project, @"^\s*cloudEnabled:[ \t]*1", RegexOptions.Multiline),
                "ProjectSettings: cloudEnabled must stay 0");
            string connect = ReadProjectFile("ProjectSettings/UnityConnectSettings.asset");
            Expect(!Regex.IsMatch(connect, @"m_(Enabled|EngineDiagnosticsEnabled|EnableCloudDiagnosticsReporting):[ \t]*1"),
                "UnityConnectSettings: a Unity service or data opt-in is on (all must be off)");
            problems.AddRange(ManifestProblems(ReadProjectFile("Packages/manifest.json")));
            foreach (var package in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
            {
                string why = PackageProblem(package.name, package.source, package.registry?.url);
                if (why != null)
                    problems.Add(why);
            }
            problems.AddRange(ProjectSetupIcons.Check());   // the launcher icons (the smallui lane's ProjectSetupIcons.cs)
            return problems;
        }

        /// <summary>The TagManager's user layers and the physics matrix against Layers.cs: empty when they match.</summary>
        public static List<string> LayerProblems()
        {
            var problems = new List<string>();
            var table = LayerTable();
            var names = ProjectSettingsObject("ProjectSettings/TagManager.asset").FindProperty("layers");
            for (int layer = 0; layer < 32; layer++)
            {
                if (IsUnityLayer(layer))
                    continue;
                string want = table.TryGetValue(layer, out var name) ? name : "";
                string have = names != null && layer < names.arraySize ? names.GetArrayElementAtIndex(layer).stringValue : null;
                if (have != want)
                    problems.Add("layer " + layer + " must be " + (want == "" ? "unnamed" : "\"" + want + "\"") + " (Layers.cs), not \""
                        + have + "\" (ProjectSetup names the layers; ask core for a new one)");
            }
            foreach (int a in table.Keys)
            {
                foreach (int b in table.Keys)
                {
                    bool on = !Physics.GetIgnoreLayerCollision(a, b);
                    if (b >= a && on != LayersCollide(a, b))
                        problems.Add("physics: " + table[a] + " and " + table[b] + " must " + (on ? "not " : "") + "collide (Layers.cs)");
                }
            }
            return problems;
        }

        /// <summary>Is the package one that reports to Unity, links to Unity's cloud or brings Unity AI?</summary>
        public static bool IsForbiddenPackage(string name)
        {
            if (Array.IndexOf(AllowedPackages, name) >= 0)
                return false;
            return ForbiddenPackagePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
        }

        /// <summary>
        /// What is wrong with Packages/manifest.json: a scoped (third-party) registry, a dependency that is
        /// not a plain version (a git URL, a file: path, a tarball) or a forbidden package. Empty when all is well.
        /// </summary>
        public static List<string> ManifestProblems(string manifest)
        {
            var problems = new List<string>();
            if (Regex.IsMatch(manifest, "\"scopedRegistries\"\\s*:"))
                problems.Add("Packages/manifest.json: no scopedRegistries (packages come only from the Unity registry)");
            var block = Regex.Match(manifest, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
            foreach (Match entry in Regex.Matches(block.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:\\s*\"(?<value>[^\"]*)\""))
            {
                string name = entry.Groups["name"].Value, value = entry.Groups["value"].Value;
                if (!Regex.IsMatch(value, "^[0-9]+\\.[0-9]+\\.[0-9]+(-[0-9A-Za-z.-]+)?$"))
                    problems.Add("Packages/manifest.json: " + name + " is \"" + value + "\", not a version of the Unity registry (no git URL, file: path or tarball)");
                if (IsForbiddenPackage(name))
                    problems.Add("Packages/manifest.json: " + name + " is not allowed (Unity services, analytics, cloud or AI)");
            }
            return problems;
        }

        /// <summary>
        /// What is wrong with one resolved package (a dependency of a dependency too): it must come from
        /// Unity (built in, or the Unity registry) and must not be forbidden. Null when all is well.
        /// </summary>
        public static string PackageProblem(string name, UnityEditor.PackageManager.PackageSource source, string registryUrl)
        {
            if (IsForbiddenPackage(name))
                return "package " + name + " is not allowed (Unity services, analytics, cloud or AI)";
            bool fromUnity = source == UnityEditor.PackageManager.PackageSource.BuiltIn
                || (source == UnityEditor.PackageManager.PackageSource.Registry
                    && string.Equals((registryUrl ?? "").TrimEnd('/'), UnityRegistry, StringComparison.Ordinal));
            return fromUnity ? null : "package " + name + " comes from " + source + (string.IsNullOrEmpty(registryUrl) ? "" : " " + registryUrl)
                + ": packages come only from the Unity registry";
        }

        static SerializedObject ProjectSettingsObject(string path)
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath(path).FirstOrDefault();
            if (asset == null)
                throw new InvalidOperationException("no " + path);
            return new SerializedObject(asset);
        }

        static void SetLong(SerializedObject so, string path, long value)
        {
            var property = so.FindProperty(path);
            if (property == null)
                throw new InvalidOperationException(so.targetObject.GetType().Name + " has no field " + path);
            property.longValue = value;
        }

        static string ReadProjectFile(string path)
        {
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }

        static void Set(SerializedObject so, string path, object value)
        {
            var property = so.FindProperty(path);
            if (property == null)
                throw new InvalidOperationException(so.targetObject.GetType().Name + " has no field " + path);
            Assign(property, value);
        }

        static void SetRelative(SerializedProperty parent, string path, object value)
        {
            var property = parent.FindPropertyRelative(path);
            if (property == null)
                throw new InvalidOperationException("quality level has no field " + path);
            Assign(property, value);
        }

        /// <summary>Whether `property` holds what Assign(property, value) writes (a bool, an int or a float).</summary>
        static bool Holds(SerializedProperty property, object value)
        {
            switch (value)
            {
                case bool b when property.propertyType == SerializedPropertyType.Boolean:
                    return property.boolValue == b;
                case bool b:
                    return property.intValue == (b ? 1 : 0);
                case int n when property.propertyType == SerializedPropertyType.Float:
                    return property.floatValue == n;
                case int n:
                    return property.intValue == n;
                case float f:
                    return property.floatValue == f;
                default:
                    throw new InvalidOperationException("cannot compare " + property.propertyPath + " with " + value);
            }
        }

        static void Assign(SerializedProperty property, object value)
        {
            switch (value)
            {
                case bool b when property.propertyType == SerializedPropertyType.Boolean:
                    property.boolValue = b;
                    break;
                case bool b:
                    property.intValue = b ? 1 : 0;
                    break;
                case int n when property.propertyType == SerializedPropertyType.Float:
                    property.floatValue = n;
                    break;
                case int n:
                    property.intValue = n;   // an enum too: intValue is its value (enumValueIndex is not)
                    break;
                case float f:
                    property.floatValue = f;
                    break;
                case string s:
                    property.stringValue = s;
                    break;
                case UnityEngine.Object o:
                    property.objectReferenceValue = o;
                    break;
                default:
                    throw new InvalidOperationException("cannot set " + property.propertyPath + " to " + value);
            }
        }
    }
}
