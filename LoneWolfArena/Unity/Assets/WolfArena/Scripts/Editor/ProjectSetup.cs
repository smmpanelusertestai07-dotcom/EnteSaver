using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WolfArena.App;
using WolfArena.Core;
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
        /// A SEPARATE app until the Unity game plays like the Godot one (com.lonewolf.arena), so the Godot
        /// game on players' phones is never replaced by accident.
        /// </summary>
        public const string AndroidId = "com.lonewolf.arena.unity";

        /// <summary>
        /// The Godot export's SDK levels: export_presets.cfg sets none, so Godot 4.7.2's defaults apply,
        /// read from its exported APK with aapt: minSdkVersion 24, targetSdkVersion 36. Unity 6.3 cannot go
        /// below API 25 ("Minimum supported Android API level is 25 (Android 7.1)"), so the Unity game
        /// needs Android 7.1: phones on Android 7.0 (API 24) that run the Godot game cannot install it.
        /// </summary>
        public const int GodotMinSdk = 24;
        public const int MinSdk = 25;
        public const int TargetSdk = 36;

        public const string SettingsDir = "Assets/WolfArena/Settings/URP";
        public const string RendererPath = SettingsDir + "/WolfArena_Renderer.asset";
        public const string BootstrapScene = "Assets/WolfArena/Scenes/Bootstrap.unity";
        public const string FontsDir = "Assets/WolfArena/Fonts";

        /// <summary>The graphics levels, named as the game names them (autoload/game.gd GRAPHICS_NAMES).</summary>
        public static readonly string[] QualityNames = { "LOW", "MEDIUM", "HIGH", "EXTREME" };

        /// <summary>MEDIUM: autoload/game.gd DEFAULT_SETTINGS.graphics (1).</summary>
        public const int DefaultQuality = 1;

        /// <summary>Packages that report to Unity, link the project to Unity's cloud or bring AI tools: never.</summary>
        static readonly Regex ForbiddenPackage = new Regex(
            "\"(com\\.unity\\.(collab-proxy|analytics|ads|ads\\.[^\"]*|purchasing|services\\.[^\"]*|ai\\.[^\"]*|ai|"
            + "multiplayer\\.center|modules\\.unityanalytics|remote-config|cloud\\.(?!gltfast\")[^\"]*|vcs[^\"]*|"
            + "learn\\.[^\"]*|connect[^\"]*|adaptiveperformance[^\"]*))\"\\s*:");

        [MenuItem("Wolf Arena/Apply project settings")]
        public static void Apply()
        {
            ApplyPlayer();
            ApplyServicesOff();
            var levels = ApplyRendering();
            ApplyQuality(levels);
            ApplyBootstrapScene();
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
            PlayerSettings.bundleVersion = BuildInfo.Version;
            PlayerSettings.Android.bundleVersionCode = BuildInfo.VersionCode;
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
            // The sensor turns it (Godot's sensorLandscape), whatever the phone's rotation lock says.
            PlayerSettings.Android.autoRotationBehavior = AndroidAutoRotationBehavior.Sensor;
            // The system chooses where it installs (the Godot APK's installLocation="auto"); no app backup:
            // AndroidManifestSetup (the Godot APK's allowBackup="false").
            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.forceInternetPermission = true;   // the game's server (UnityWebRequest)
            PlayerSettings.Android.optimizedFramePacing = true;      // steady 60 FPS (Android frame pacing)
            PlayerSettings.Android.startInFullscreen = true;         // export_presets.cfg screen/immersive_mode
            PlayerSettings.Android.androidTVCompatibility = false;   // package/show_in_android_tv=false
#pragma warning disable CS0618 // (its successor, appCategory, takes a type 6.3 does not make public)
            PlayerSettings.Android.androidIsGame = true;             // package/app_category=2 (game)
#pragma warning restore CS0618
            PlayerSettings.Android.useCustomKeystore = false;        // debug key; Tools/build_apk.sh signs a release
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

        /// <summary>
        /// URP for low and mid Android phones: one forward renderer, one pipeline asset per graphics level.
        /// HDR off everywhere, MSAA off (LOW, MEDIUM) or 2x (HIGH, EXTREME), modest shadows.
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
            Set(rso, "m_RenderingMode", 0);           // Forward
            Set(rso, "m_DepthPrimingMode", 0);        // off
            rso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);

            var levels = new UniversalRenderPipelineAsset[QualityNames.Length];
            for (int i = 0; i < levels.Length; i++)
            {
                string path = SettingsDir + "/WolfArena_" + QualityNames[i] + ".asset";
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (asset == null)
                {
                    asset = UniversalRenderPipelineAsset.Create(renderer);
                    AssetDatabase.CreateAsset(asset, path);
                }
                var so = new SerializedObject(asset);
                Set(so, "m_SupportsHDR", false);
                Set(so, "m_MSAA", i >= 2 ? 2 : 1);
                Set(so, "m_RenderScale", i == 0 ? 0.8f : 1f);
                Set(so, "m_MainLightShadowsSupported", i > 0);
                Set(so, "m_MainLightShadowmapResolution", i >= 2 ? 2048 : 1024);
                Set(so, "m_SoftShadowsSupported", i >= 2);
                Set(so, "m_ShadowDistance", new[] { 20f, 30f, 40f, 50f }[i]);
                Set(so, "m_ShadowCascadeCount", i == 3 ? 2 : 1);
                Set(so, "m_AdditionalLightsPerObjectLimit", i == 0 ? 2 : 4);
                Set(so, "m_AdditionalLightShadowsSupported", false);
                Set(so, "m_RequireDepthTexture", false);
                Set(so, "m_RequireOpaqueTexture", false);
                Set(so, "m_UseSRPBatcher", true);
                Set(so, "m_UseAdaptivePerformance", false);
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
                SetRelative(level, "skinWeights", i == 0 ? 2 : 4);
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

        /// <summary>The bootstrap scene (made once; edit it in the Editor afterwards) as the first scene.</summary>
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
                var boot = new GameObject("Bootstrap").AddComponent<Bootstrap>();
                var so = new SerializedObject(boot);
                SetFont(so, "titleFont", "title.ttf");
                SetFont(so, "textFont", "ui_semibold.ttf");
                SetFont(so, "numberFont", "number.ttf");
                so.ApplyModifiedPropertiesWithoutUndo();
                if (!EditorSceneManager.SaveScene(scene, BootstrapScene))
                    throw new InvalidOperationException("could not save " + BootstrapScene);
            }
            if (!EditorBuildSettings.scenes.Any(s => s.enabled))
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(BootstrapScene, true) };
        }

        static void SetFont(SerializedObject so, string field, string file)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontsDir + "/" + file);
            if (font == null)
                throw new InvalidOperationException("no font " + FontsDir + "/" + file);
            so.FindProperty(field).objectReferenceValue = font;
        }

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
            Expect(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) == AndroidId,
                "Android package id must be " + AndroidId + " until the port replaces the Godot game");
            Expect(PlayerSettings.bundleVersion == BuildInfo.Version, "version must be BuildInfo.Version (" + BuildInfo.Version + ")");
            Expect(PlayerSettings.Android.bundleVersionCode == BuildInfo.VersionCode, "version code must be BuildInfo.VersionCode (" + BuildInfo.VersionCode + ")");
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
            Expect(PlayerSettings.Android.autoRotationBehavior == AndroidAutoRotationBehavior.Sensor,
                "Android rotation must follow the sensor (sensorLandscape, as the Godot game)");
            Expect(PlayerSettings.Android.preferredInstallLocation == AndroidPreferredInstallLocation.Auto,
                "Android install location must be auto (as the Godot game)");
            Expect(!PlayerSettings.SplashScreen.show, "the splash screen must be off");
            Expect(PlayerSettings.Android.forceInternetPermission, "Android must ask for INTERNET (the game's server)");
            Expect(EditorBuildSettings.scenes.Any(s => s.enabled), "no scene in the build");
            Expect(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset, "the render pipeline must be URP");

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
            string manifest = ReadProjectFile("Packages/manifest.json");
            foreach (Match m in ForbiddenPackage.Matches(manifest))
                problems.Add("Packages/manifest.json: " + m.Groups[1].Value + " is not allowed (Unity services, analytics or AI)");
            return problems;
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
