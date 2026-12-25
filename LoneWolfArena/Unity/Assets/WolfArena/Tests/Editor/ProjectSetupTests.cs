using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// The settings every build depends on (ProjectSetup.Check runs before each APK too) and the package
    /// rules, with packages that must be refused.
    /// </summary>
    public class ProjectSetupTests
    {
        [Test]
        public void TheProjectSettingsCheckOut()
        {
            Assert.That(ProjectSetup.Check(), Is.Empty);
        }

        [Test]
        public void TheTestAppNumbersItsBuilds()
        {
            // versionCode 1000 + n and "1.14.1-unity.n" (PLAN 4, core STEP 2a); minSdk 25, the test package. The stored
            // version is a test build's (`uwrun setup` stores BuildInfo.UnityVersionName / UnityVersionCode); each APK build
            // stamps its own (ReleaseMode, ReleaseModeTests). [sp-release]
            Assert.That(PlayerSettings.bundleVersion, Does.StartWith("1.14.1-unity."));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.GreaterThan(BuildInfo.TestCodeBase));
            Assert.That((int)PlayerSettings.Android.minSdkVersion, Is.EqualTo(25));
            Assert.That(PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android), Is.EqualTo("com.lonewolf.arena.unity"));
        }

        [Test]
        public void BothInputSystemsAreOn()
        {
            // Active Input Handling "Both": the Editor that compiled this test defines both (PLAN 2.4).
#if ENABLE_INPUT_SYSTEM && ENABLE_LEGACY_INPUT_MANAGER
            const bool both = true;
#else
            const bool both = false;
#endif
            Assert.That(both, Is.True, "ENABLE_INPUT_SYSTEM and ENABLE_LEGACY_INPUT_MANAGER");
        }

        [Test]
        public void OnlyAPlainLogLineHasNoStackTrace()
        {
            Assert.That(PlayerSettings.GetStackTraceLogType(LogType.Log), Is.EqualTo(StackTraceLogType.None));
            foreach (LogType type in new[] { LogType.Warning, LogType.Error, LogType.Assert, LogType.Exception })
                Assert.That(PlayerSettings.GetStackTraceLogType(type), Is.EqualTo(StackTraceLogType.ScriptOnly), type.ToString());
            // the check before every APK says when one is not so
            try
            {
                PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.ScriptOnly);
                PlayerSettings.SetStackTraceLogType(LogType.Exception, StackTraceLogType.None);
                Assert.That(ProjectSetup.Check().Where(p => p.Contains("stack trace after")).ToArray(), Has.Length.EqualTo(2));
            }
            finally
            {
                PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                PlayerSettings.SetStackTraceLogType(LogType.Exception, StackTraceLogType.ScriptOnly);
            }
        }

        [Test]
        public void PhysicsTicksAsGodots()
        {
            // project.godot: 60 physics ticks a second, at most 6 a frame.
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(1f / 60f).Within(1e-7f));
            Assert.That(Time.maximumDeltaTime, Is.EqualTo(0.1f).Within(1e-7f));
        }

        [Test]
        public void ThePhysicsWorldIsGodots()
        {
            // Godot 4.7.2's defaults (project.godot sets neither): physics/3d/default_gravity 9.8 down, and ray and
            // shape queries that skip areas unless asked (collide_with_areas false).
            Assert.That(Physics.gravity, Is.EqualTo(new Vector3(0f, -9.8f, 0f)), "not Unity's 9.81");
            Assert.That(Physics.queriesHitTriggers, Is.False);
            // A hit box (a trigger on Hitbox) in front of a wall: a plain ray passes the hit box and hits the wall,
            // as a Godot ray does; a ray that asks for triggers (fighter.gd trace(): collide_with_areas) hits it.
            var hitbox = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                hitbox.layer = Layers.Hitbox;
                hitbox.GetComponent<BoxCollider>().isTrigger = true;
                hitbox.transform.position = new Vector3(0f, 0f, 5f);
                wall.layer = Layers.World;
                wall.transform.position = new Vector3(0f, 0f, 10f);
                Physics.SyncTransforms();
                var ray = new Ray(Vector3.zero, Vector3.forward);
                int mask = (1 << Layers.Hitbox) | (1 << Layers.World);
                Assert.That(Physics.Raycast(ray, out var plain, 100f, mask), Is.True);
                Assert.That(plain.collider.gameObject, Is.SameAs(wall), "a plain query skips the trigger");
                Assert.That(Physics.Raycast(ray, out var asked, 100f, mask, QueryTriggerInteraction.Collide), Is.True);
                Assert.That(asked.collider.gameObject, Is.SameAs(hitbox), "a query that asks for triggers hits it");
            }
            finally
            {
                Object.DestroyImmediate(hitbox);
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void TheLayersAreLayersCs()
        {
            Assert.That(ProjectSetup.LayerProblems(), Is.Empty);
            var expected = new[] { (6, "World"), (7, "Roof"), (8, "Walls"), (9, "Actors"), (10, "Body"), (11, "Hitbox"), (12, "Shield"), (13, "Grenade") };
            Assert.That(ProjectSetup.LayerTable().Select(p => (p.Key, p.Value)), Is.EqualTo(expected));
            foreach (var (layer, name) in expected)
                Assert.That(LayerMask.NameToLayer(name), Is.EqualTo(layer), name);
            Assert.That(LayerMask.LayerToName(14), Is.Empty, "14-19 stay free for the world and arena lanes");
        }

        [Test]
        public void BodiesAndGrenadesCollideAsInGodot()
        {
            bool Collide(int a, int b) => !Physics.GetIgnoreLayerCollision(a, b);
            // A body hits the map, other bodies and shields; a grenade the map and shields; nothing else of ours.
            Assert.That(Collide(Layers.Body, Layers.World), Is.True);
            Assert.That(Collide(Layers.Body, Layers.Body), Is.True);
            Assert.That(Collide(Layers.Body, Layers.Shield), Is.True);
            Assert.That(Collide(Layers.Grenade, Layers.World), Is.True);
            Assert.That(Collide(Layers.Grenade, Layers.Shield), Is.True);
            Assert.That(Collide(Layers.Grenade, Layers.Body), Is.False);
            Assert.That(Collide(Layers.Grenade, Layers.Grenade), Is.False);
            Assert.That(Collide(Layers.Body, Layers.Hitbox), Is.False);
            Assert.That(Collide(Layers.Hitbox, Layers.Hitbox), Is.False);
            Assert.That(Collide(Layers.World, Layers.World), Is.False);
            Assert.That(Collide(Layers.Actors, Layers.World), Is.False);
            Assert.That(Collide(Layers.Roof, Layers.Body), Is.False);
            Assert.That(Collide(Layers.Body, 0), Is.True, "Unity's own layers keep Unity's default");
        }

        [Test]
        public void EverySceneIsInTheBuildBootstrapFirst()
        {
            var built = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(built, Is.EqualTo(SceneNames.All.Select(n => "Assets/WolfArena/Scenes/" + n + ".unity").ToArray()));
            Assert.That(built[0], Is.EqualTo(ProjectSetup.BootstrapScene));
        }

        [Test]
        public void EveryOtherSceneHoldsACameraAndASceneEntry()
        {
            foreach (string name in SceneNames.All.Where(n => n != SceneNames.Bootstrap))
            {
                var scene = EditorSceneManager.OpenScene(ProjectSetup.ScenePath(name), OpenSceneMode.Additive);
                try
                {
                    var roots = scene.GetRootGameObjects();
                    Assert.That(roots.Select(r => r.name), Is.EquivalentTo(new[] { "Main Camera", "SceneEntry" }), name);
                    var camera = roots.First(r => r.name == "Main Camera");
                    Assert.That(camera.CompareTag("MainCamera") && camera.GetComponent<Camera>() != null, Is.True, name);
                    Assert.That(roots.First(r => r.name == "SceneEntry").GetComponent<SceneEntry>(), Is.Not.Null, name);
                    // What stands behind a page that is coming: the start's own ground (Godot's default_clear_color is a near-black).
                    var lens = camera.GetComponent<Camera>();
                    Assert.That(lens.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor), name);
                    Assert.That(lens.backgroundColor == Ground, Is.True, name + " clears to " + lens.backgroundColor);
                    Assert.That(ProjectSetup.SceneClearColor(name) == Ground, Is.True, name);
                }
                finally
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        // The pages' own ink, from the tap on the icon to the first page (Godot has two near-blacks: project.godot boot_splash/bg_color and
        // environment/defaults/default_clear_color).
        static readonly Color Ground = new Color(14f / 255f, 35f / 255f, 41f / 255f, 1f);
        static readonly Color GodotClearColor = new Color(0.02f, 0.02f, 0.03f, 1f);

        /// The phone's own first picture, the start's picture up to its edges and every scene behind its page have one colour: nothing
        /// flashes up, and no square is seen round the sign.
        [Test]
        public void TheStartHasOneColourFromItsFirstPictureOn()
        {
            Assert.That(PlayerSettings.SplashScreen.backgroundColor == Ground, Is.True, "the phone's own picture: " + PlayerSettings.SplashScreen.backgroundColor);
            var picture = new Texture2D(2, 2);
            try
            {
                Assert.That(picture.LoadImage(System.IO.File.ReadAllBytes(Application.dataPath + "/WolfArena/Resources/Boot/boot_splash.png")), Is.True);
                Assert.That((picture.width, picture.height), Is.EqualTo((512, 512)));
                Color32 ink = Ground;
                for (int i = 0; i < 512; i++)
                    foreach (Color32 at in new Color32[] { picture.GetPixel(i, 0), picture.GetPixel(i, 511), picture.GetPixel(0, i), picture.GetPixel(511, i) })
                        Assert.That((at.r, at.g, at.b), Is.EqualTo((ink.r, ink.g, ink.b)), "the picture's edge at " + i);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }

        [Test]
        public void TheBootstrapClearsToTheBootSplashColour()
        {
            var scene = EditorSceneManager.OpenScene(ProjectSetup.BootstrapScene, OpenSceneMode.Additive);
            try
            {
                var lens = scene.GetRootGameObjects().First(r => r.name == "Main Camera").GetComponent<Camera>();
                Assert.That(lens.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
                Assert.That(lens.backgroundColor == Ground, Is.True, "clears to " + lens.backgroundColor);
                Assert.That(ProjectSetup.SceneClearColor(SceneNames.Bootstrap) == Ground, Is.True);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheCheckReadsEachScenesClearColourFromItsFile()
        {
            string Scene(string flags, string color) =>
                "--- !u!20 &1\nCamera:\n  m_ClearFlags: " + flags + "\n  m_BackGroundColor: " + color + "\n";
            const string Lobby = "Assets/WolfArena/Scenes/Lobby.unity";
            const string Godot = "{r: 0.02, g: 0.02, b: 0.03, a: 1}";
            Assert.That(ProjectSetup.SceneClearColorProblem(Lobby, Scene("2", Godot), GodotClearColor), Is.Null);
            StringAssert.Contains("must clear to a solid (0.02, 0.02, 0.03, 1), not a solid (0.05, 0.05, 0.07, 1)",
                ProjectSetup.SceneClearColorProblem(Lobby, Scene("2", "{r: 0.05, g: 0.05, b: 0.07, a: 1}"), GodotClearColor));
            StringAssert.Contains("not clear flags 1 with",
                ProjectSetup.SceneClearColorProblem(Lobby, Scene("1", Godot), GodotClearColor));
            StringAssert.Contains("one camera expected",
                ProjectSetup.SceneClearColorProblem(Lobby, Scene("2", Godot) + Scene("2", Godot), GodotClearColor));
            StringAssert.Contains("one camera expected", ProjectSetup.SceneClearColorProblem(Lobby, "", GodotClearColor));
            StringAssert.Contains("unreadable",
                ProjectSetup.SceneClearColorProblem(Lobby, Scene("2", "{r: x, g: 0.02, b: 0.03, a: 1}"), GodotClearColor));
        }

        // A field of a graphics level's URP asset, as the asset holds it (this assembly does not know URP).
        static SerializedProperty Field(int level, string name) => Field(QualitySettings.GetRenderPipelineAssetAt(level), name);

        static SerializedProperty Field(UnityEngine.Object asset, string name)
        {
            var property = new SerializedObject(asset).FindProperty(name);
            Assert.That(property, Is.Not.Null, name);
            return property;
        }

        /// <summary>The levels' one renderer copies the whole picture only where something needs it in a texture (the glow, a 3D
        /// picture smaller than the screen: both ask for it themselves), and stretches a smaller one smoothly at every size.</summary>
        [Test]
        public void TheRendererMakesNoCopyThatNothingNeeds()
        {
            var renderer = AssetDatabase.LoadMainAssetAtPath(ProjectSetup.RendererPath);
            Assert.That(renderer, Is.Not.Null);
            for (int g = 0; g < 4; g++)
            {
                Assert.That(Field(g, "m_RendererDataList").arraySize, Is.EqualTo(1), QualitySettings.names[g]);
                Assert.That(Field(g, "m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue, Is.SameAs(renderer), QualitySettings.names[g]);
                Assert.That(Field(g, "m_UpscalingFilter").intValue, Is.EqualTo(1), QualitySettings.names[g] + ": bilinear");
            }
            Assert.That(Field(renderer, "m_IntermediateTextureMode").intValue, Is.EqualTo(0), "Auto");
            var mode = Field(renderer, "m_IntermediateTextureMode");
            try
            {
                mode.intValue = 1;
                mode.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(ProjectSetup.Check().Single(), Does.StartWith("the renderer").And.Contain("m_IntermediateTextureMode must be 0"));
            }
            finally
            {
                mode.intValue = 0;
                mode.serializedObject.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [Test]
        public void TheShadowsAndLightsOfEachLevelAreGodots()
        {
            for (int g = 0; g < 4; g++)
            {
                string what = QualitySettings.names[g] + ": ";
                bool shadows = g >= 1;
                // arena.gd apply_graphics: sun.shadow_enabled = g >= 1; the atlas 4096 if g >= 3 else 2048 (Unity's own: the
                // asset holds what every phone can take, and a match gives a strong phone EXTREME's: GraphicsLevels.SunShadowMap)
                Assert.That(ArenaLookRules.SunShadow(g), Is.EqualTo(shadows));
                Assert.That(Field(g, "m_MainLightShadowsSupported").boolValue, Is.EqualTo(shadows), what + "the sun's shadow");
                Assert.That(Field(g, "m_MainLightShadowmapResolution").intValue, Is.EqualTo(ArenaLookRules.SunShadowMap(g, false)), what + "its map");
                // map_builder.gd: two splits over 48 m, the first to 0.22 of them, fading from 0.8 (Godot's default) on
                Assert.That(Field(g, "m_ShadowDistance").floatValue, Is.EqualTo(48f), what + "its reach");
                Assert.That(Field(g, "m_ShadowCascadeCount").intValue, Is.EqualTo(2), what + "its splits");
                Assert.That(Field(g, "m_Cascade2Split").floatValue, Is.EqualTo(0.22f), what + "the first split");
                Assert.That(Field(g, "m_CascadeBorder").floatValue, Is.EqualTo(0.2f).Within(1e-6f), what + "its fading end");
                // apply_quality: soft on every level that has it (the finer filter goes with EXTREME's big map: SunShadow)
                Assert.That(Field(g, "m_SoftShadowsSupported").boolValue, Is.EqualTo(shadows), what + "soft");
                Assert.That(Field(g, "m_SoftShadowQuality").intValue,
                    Is.EqualTo(ArenaLookRules.SunShadowFilter(g, false) == ArenaLookRules.SoftFilter.SoftMedium ? 2 : 1), what + "the filter");
                // lobby.gd _apply_quality: key_light.shadow_enabled = g >= 1
                Assert.That(LobbyLookRules.KeyShadow(g), Is.EqualTo(shadows));
                Assert.That(Field(g, "m_AdditionalLightShadowsSupported").boolValue, Is.EqualTo(shadows), what + "the lobby's key light");
                Assert.That(Field(g, "m_AdditionalLightsShadowmapResolution").intValue,
                    Is.EqualTo(Field(g, "m_AdditionalLightsShadowResolutionTierHigh").intValue), what + "its one shadow fits its map");
                // a match's lamps (Unity's own; the lobby's hero stands in five besides the sun, on LOW too, and the lobby asks for
                // them while it is open: LobbySceneTests); each worked out for every pixel, a cheaper kind is not built
                Assert.That(Field(g, "m_AdditionalLightsPerObjectLimit").intValue, Is.EqualTo(ArenaLookRules.Lamps(g)), what + "lights an object takes");
                Assert.That(Field(g, "m_AdditionalLightsRenderingMode").intValue, Is.EqualTo(1), what + "a light for each pixel");
            }
        }

        [Test]
        public void TheCheckSaysWhichFieldOfALevelsAssetIsWrong()
        {
            var distance = Field(1, "m_ShadowDistance");
            var soft = Field(2, "m_SoftShadowsSupported");
            float was = distance.floatValue;
            try
            {
                distance.floatValue = was + 1f;
                distance.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                soft.boolValue = false;
                soft.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                var problems = ProjectSetup.Check();
                Assert.That(problems, Has.Count.EqualTo(2));
                Assert.That(problems[0], Does.StartWith("MEDIUM").And.Contain("m_ShadowDistance must be 48"));
                Assert.That(problems[1], Does.StartWith("HIGH").And.Contain("m_SoftShadowsSupported must be True"));
            }
            finally
            {
                distance.floatValue = was;
                distance.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                soft.boolValue = true;
                soft.serializedObject.ApplyModifiedPropertiesWithoutUndo();
            }
            Assert.That(ProjectSetup.Check(), Is.Empty);
        }

        [Test]
        public void SavesStayInInternalStorage()
        {
            // As the Godot game's user://: never Android/data/<package>/files, which other apps can read
            // on Android 7.1 to 9.
            Assert.That(PlayerSettings.Android.preferredDataLocation, Is.EqualTo(AndroidPreferredDataLocation.ForceInternal));
            Assert.That(PlayerSettings.Android.forceSDCardPermission, Is.False, "write access must stay internal");
        }

        [Test]
        public void TheGameTurnsAsThePhonesAutoRotateAllowsAndNeverSplits()
        {
            // The mobile lane: the Godot game's APK asks for userLandscape (both landscapes, as the phone's auto-rotate
            // setting allows); no split screen (the screens are made for a whole landscape screen).
            Assert.That(ProjectSetup.AutoRotation, Is.EqualTo(AndroidAutoRotationBehavior.User));
            Assert.That(ProjectSetup.NoSplitScreen, Is.True);
            Assert.That(PlayerSettings.Android.autoRotationBehavior, Is.EqualTo(AndroidAutoRotationBehavior.User));
            Assert.That(PlayerSettings.Android.resizeableActivity, Is.False);
            Assert.That(PlayerSettings.allowedAutorotateToLandscapeLeft && PlayerSettings.allowedAutorotateToLandscapeRight, Is.True);
            Assert.That(PlayerSettings.allowedAutorotateToPortrait || PlayerSettings.allowedAutorotateToPortraitUpsideDown, Is.False);
        }

        [Test]
        public void UnityNeverHoldsASigningKey()
        {
            // Unity would write them in plain text into the build slot and Gradle's caches.
            Assert.That(PlayerSettings.Android.useCustomKeystore, Is.False);
            Assert.That(PlayerSettings.Android.keystoreName, Is.Empty);
            Assert.That(PlayerSettings.Android.keyaliasName, Is.Empty);
            Assert.That(PlayerSettings.Android.keystorePass, Is.Empty);
            Assert.That(PlayerSettings.Android.keyaliasPass, Is.Empty);
        }

        [TestCase("com.unity.services.core")]
        [TestCase("com.unity.services.analytics")]
        [TestCase("com.unity.analytics")]
        [TestCase("com.unity.modules.unityanalytics")]
        [TestCase("com.unity.remote-config-runtime")]
        [TestCase("com.unity.purchasing.udp")]
        [TestCase("com.unity.ads")]
        [TestCase("com.unity.collab-proxy")]
        [TestCase("com.unity.cloud.diagnostics")]
        [TestCase("com.unity.ai")]
        [TestCase("com.unity.ai.assistant")]
        [TestCase("com.unity.ai.generators")]
        [TestCase("com.unity.muse.chat")]
        [TestCase("com.unity.multiplayer.center")]
        public void ServicesCloudAndAiPackagesAreRefused(string name)
        {
            Assert.That(ProjectSetup.IsForbiddenPackage(name), Is.True, name);
            Assert.That(ProjectSetup.PackageProblem(name, PackageSource.Registry, ProjectSetup.UnityRegistry), Is.Not.Null, name);
        }

        [TestCase("com.unity.ai.navigation")]
        [TestCase("com.unity.cloud.gltfast")]
        [TestCase("com.unity.render-pipelines.universal")]
        [TestCase("com.unity.addressables")]
        [TestCase("com.unity.animation.rigging")]
        public void OrdinaryPackagesPass(string name)
        {
            Assert.That(ProjectSetup.IsForbiddenPackage(name), Is.False, name);
            Assert.That(ProjectSetup.PackageProblem(name, PackageSource.Registry, ProjectSetup.UnityRegistry), Is.Null, name);
            Assert.That(ProjectSetup.PackageProblem(name, PackageSource.BuiltIn, null), Is.Null, name);
        }

        [Test]
        public void PackagesComeOnlyFromUnity()
        {
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Git, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Local, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.LocalTarball, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Embedded, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Registry, "https://package.openupm.com"), Is.Not.Null);
        }

        [Test]
        public void TheManifestTakesOnlyRegistryVersions()
        {
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.unity.ugui\": \"2.0.0\", \"com.unity.ai.navigation\": \"2.0.9\"}}"), Is.Empty);
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.example.a\": \"https://github.com/example/a.git\"}}"), Has.Count.EqualTo(1));
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.example.b\": \"file:../b\"}}"), Has.Count.EqualTo(1));
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.unity.muse.chat\": \"1.0.0\"}}"), Has.Count.EqualTo(1));
            Assert.That(ProjectSetup.ManifestProblems("{\"scopedRegistries\": [{\"url\": \"https://package.openupm.com\"}], \"dependencies\": {}}"), Has.Count.EqualTo(1));
        }
    }
}
