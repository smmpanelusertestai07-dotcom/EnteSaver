using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// The goldens APK (PLAN 3.6), `uwrun apk &lt;worktree&gt; &lt;out.apk&gt; goldens`: com.lonewolf.arena.unity.goldens,
    /// a test app (a development build, signed with Unity's debug key) that runs the golden suites of the engine-free
    /// test assemblies on a phone, under IL2CPP and in German (Tests/GoldenRunner: the runner, its line in logcat per
    /// suite). In a worktree
    /// every test assembly but the PlayMode one is Editor-only, the runner's too. uwrun prepares the slot (only the
    /// slot) before the Editor starts: the engine-free areas' test assemblies and the runner's are built for the
    /// player there, every other test assembly stays in the Editor. Then BuildTools.BuildGoldensApk calls Prepare,
    /// builds the runner's scene alone with the test assemblies (BuildOptions.IncludeTestAssemblies, a development
    /// build) and calls Restore. Prepare, for this build only: packs the worktree's Goldens/ (mirrored into the slot) into
    /// StreamingAssets/GoldenRunner with run.txt (the test assemblies and the files: Tests/GoldenRunner/GoldenRunFile.cs
    /// reads it), makes the runner's scene (a camera and the GoldenRunner) and sets the goldens app's package, name and
    /// ABI (ARM64 only: the phones the integrator runs it on are ARM64, which never run an APK's ARMv7 code) and
    /// Unity's least code stripping (NUnit finds tests by reflection). Restore deletes what Prepare made and puts the
    /// settings back; the next run's mirror puts the slot back as the worktree is in any case. Nothing of this reaches
    /// a worktree: uwrun copies back only the .meta files of a worktree's own files.
    /// </summary>
    public static class GoldenBuild
    {
        public const string Package = "com.lonewolf.arena.unity.goldens";
        public const string ProductName = "Wolf Arena Goldens";

        /// <summary>The runner's test assembly (Tests/GoldenRunner) and its MonoBehaviour.</summary>
        public const string RunnerAssembly = "WolfArena.GoldenRunner.Tests";
        public const string RunnerType = "WolfArena.Goldens.GoldenRunner, " + RunnerAssembly;

        /// <summary>Where the packed files go: StreamingAssets/GoldenRunner (GoldenRunner.Folder), run.txt beside
        /// Goldens/ (GoldenRunFile.Name, GoldenRunFile.GoldensFolder).</summary>
        public const string StreamingAssets = "Assets/StreamingAssets";
        public const string Packed = StreamingAssets + "/GoldenRunner";
        public const string RunFileName = "run.txt";
        public const string RunHead = "wolfarena goldens 1";

        /// <summary>The define that says that this app is no player's build (ServerConfig.PlayerBuild): it holds tests, not the
        /// game, so its server is the one LW_SERVER_URL names, as in the Editor. The server suites name their stand-ins that
        /// way on a phone too, and without a name it is the dead port, never the live server. No other build has it: a
        /// player's can be sent to no other server than the live one (Dotnet/WolfArena.PlayerBuild.Tests).</summary>
        public const string Define = "WA_GOLDENS";

        /// <summary>The defines of this build's scripts, for this build alone (BuildPlayerOptions.extraScriptingDefines): the
        /// test code's own (NUnit's assemblies need it) and Define.</summary>
        public static readonly string[] Defines = { "UNITY_INCLUDE_TESTS", Define };

        /// <summary>The runner's scene, made for the build and deleted after it.</summary>
        public const string SceneFolder = "Assets/GoldenRunnerBuild";
        public const string ScenePath = SceneFolder + "/GoldenRunner.unity";

        /// <summary>Files of Goldens/ never packed: code and Unity's own kinds (Unity would compile or import them as
        /// such), and the scripts and tables that make or check the goldens (make_*.gd, *.py, *.mjs, *.sh, *.sql), which no
        /// suite of the app reads. Every other file is packed, whatever its name says (a test reads
        /// Goldens/Social/chat/*.json.bak, the game's own backups), but NotRead's.</summary>
        public static readonly string[] NotPacked =
            { ".meta", ".cs", ".dll", ".asmdef", ".asmref", ".rsp", ".gd", ".uid", ".py", ".mjs", ".sh", ".sql" };

        /// <summary>The golden files that only suites with the engine read (the screens, the world, the arena), or no suite: 5 MB
        /// of 20 that a phone would unpack for nothing. Paths under Goldens/, a "*" for any text. A suite of the app that
        /// comes to need one takes its line out of here (GoldenRunnerTests looks for their names in the app's suites).</summary>
        public static readonly string[] NotRead =
        {
            "App/*", "Tour/*", "UI/*", "Wardrobe/*",
            "Arena/camera.json", "Arena/dummy_spot.json", "Arena/facing.json", "Arena/greybox.json", "Arena/zone.json",
            "Hud/canvas_bounds.json", "Hud/canvas_pixels.json", "Hud/draw_arc_points.json", "Hud/hud_draw_calls.json",
            "Match/aim_rig.json", "Match/aim_rig_map.json", "Match/motion_vectors.json",
            "Relay/transport.txt",
            "Save/audio.json", "Save/filestore.json", "Save/platform.json", "Save/user_files.json",
            "World/blend_dump.json", "World/fx_dump.json", "World/fx_frames_*.json", "World/glb_dump.json", "World/look_dump.json",
            "World/map_tour.json", "World/nav_dump.json", "World/shared_art.json", "World/spawn_pair.json", "World/warmup_dump.json",
            "World/zone_dump.json",
        };

        /// <summary>What Prepare changed, for Restore.</summary>
        public sealed class Saved
        {
            internal string Identifier;
            internal string Product;
            internal AndroidArchitecture Architectures;
            internal ManagedStrippingLevel Stripping;
            internal bool MadeStreamingAssets;
            internal bool SettingsChanged;

            /// <summary>Prepare began to change the slot (Restore has something to undo).</summary>
            public bool Started { get; internal set; }
        }

        [Serializable]
        sealed class AsmdefPlatforms
        {
            public string name;
            public string[] includePlatforms;
            public string[] excludePlatforms;
        }

        /// <summary>
        /// The test assemblies (WolfArena.*.Tests under <paramref name="testsFolder"/>) a player build for Android
        /// compiles: those whose asmdef includes Android (every platform, or Android named) and does not exclude it.
        /// In a slot uwrun prepared for the goldens: the engine-free areas' and the runner's. Ordinal order.
        /// </summary>
        public static List<string> PlayerTestAssemblies(string testsFolder)
        {
            var names = new List<string>();
            if (!Directory.Exists(testsFolder))
                return names;
            foreach (string path in Directory.GetFiles(testsFolder, "*.Tests.asmdef", SearchOption.AllDirectories))
            {
                var asmdef = JsonUtility.FromJson<AsmdefPlatforms>(File.ReadAllText(path));
                if (asmdef == null || string.IsNullOrEmpty(asmdef.name) || !asmdef.name.StartsWith("WolfArena.", StringComparison.Ordinal))
                    continue;
                if (BuildsFor(asmdef.includePlatforms, asmdef.excludePlatforms, "Android"))
                    names.Add(asmdef.name);
            }
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        static bool BuildsFor(string[] include, string[] exclude, string platform)
        {
            if (include != null && include.Length > 0)
                return Array.IndexOf(include, platform) >= 0;
            return exclude == null || Array.IndexOf(exclude, platform) < 0;
        }

        /// <summary>Is the file (its path under Goldens/, "/" between folders) packed? Not a dot file or one in a dot
        /// folder, not one of NotPacked or NotRead.</summary>
        public static bool Packs(string path)
        {
            foreach (string part in path.Split('/'))
            {
                if (part.StartsWith(".", StringComparison.Ordinal))
                    return false;
            }
            string kind = Path.GetExtension(path);
            foreach (string not in NotPacked)
            {
                if (string.Equals(kind, not, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            foreach (string name in NotRead)
            {
                if (Fits(path, name))
                    return false;
            }
            return true;
        }

        /// <summary>Is `path` a file that `name`, a line of NotRead, stands for (at most one "*", for any text)?</summary>
        public static bool Fits(string path, string name)
        {
            int star = name.IndexOf('*');
            return star < 0 ? path == name
                : path.Length >= name.Length - 1 && path.StartsWith(name.Substring(0, star), StringComparison.Ordinal)
                  && path.EndsWith(name.Substring(star + 1), StringComparison.Ordinal);
        }

        /// <summary>
        /// Copies every file of <paramref name="goldens"/> that Packs into &lt;into&gt;/Goldens/ and returns them (path
        /// under Goldens/ and size) in ordinal order; none when there is no Goldens folder. A path the runner could
        /// not unpack (a "\", ":" or control character in it) stops the build.
        /// </summary>
        public static List<(string Path, long Bytes)> Pack(string goldens, string into)
        {
            var files = new List<(string Path, long Bytes)>();
            if (!Directory.Exists(goldens))
                return files;
            string root = Path.GetFullPath(goldens).TrimEnd(Path.DirectorySeparatorChar);
            string[] all = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            var relative = new List<(string Rel, string From)>(all.Length);
            foreach (string file in all)
                relative.Add((file.Substring(root.Length + 1).Replace(Path.DirectorySeparatorChar, '/'), file));
            relative.Sort((a, b) => string.CompareOrdinal(a.Rel, b.Rel));
            foreach (var (rel, from) in relative)
            {
                if (!Packs(rel))
                    continue;
                foreach (char c in rel)
                {
                    if (c == '\\' || c == ':' || char.IsControl(c))
                        throw new InvalidOperationException("Goldens/" + rel + ": the runner cannot unpack a path with \\, : or a control character; rename it");
                }
                string to = Path.Combine(into, "Goldens", rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
                files.Add((rel, new FileInfo(from).Length));
            }
            return files;
        }

        /// <summary>run.txt's text: the test assemblies whose suites the runner runs, then the packed files.</summary>
        public static string RunText(IEnumerable<string> assemblies, IEnumerable<(string Path, long Bytes)> files)
        {
            var text = new StringBuilder(RunHead).Append('\n');
            foreach (string assembly in assemblies)
                text.Append("assembly ").Append(assembly).Append('\n');
            foreach (var (path, bytes) in files)
                text.Append("file ").Append(bytes.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(path).Append('\n');
            return text.ToString();
        }

        /// <summary>
        /// Makes the build's own files and settings (see the class), noting in <paramref name="saved"/> what to undo (give
        /// it to Restore whatever happens, even when this throws halfway); returns what the APK holds. A slot uwrun did
        /// not prepare (the runner is not built for Android) fails here, before anything changes. A test assembly whose
        /// folder has no tests yet (an asmdef without scripts makes no assembly) is left out of run.txt.
        /// </summary>
        public static string Prepare(Saved saved)
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            List<string> player = PlayerTestAssemblies(Path.Combine(Application.dataPath, "WolfArena", "Tests"));
            if (!player.Contains(RunnerAssembly))
                throw new InvalidOperationException(RunnerAssembly + " is not built for Android: build the goldens APK with "
                                                    + "`uwrun apk <worktree> <out.apk> goldens` (uwrun prepares the slot for it)");
            player.Remove(RunnerAssembly);
            var compiled = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnityEditor.Compilation.Assembly assembly in CompilationPipeline.GetAssemblies(AssembliesType.Editor))
                compiled.Add(assembly.name);
            List<string> noTests = player.FindAll(name => !compiled.Contains(name));
            player.RemoveAll(name => !compiled.Contains(name));
            if (player.Count == 0)
                throw new InvalidOperationException("no engine-free test assembly is built for Android: nothing to run");
            Type runner = Type.GetType(RunnerType);
            if (runner == null || !typeof(MonoBehaviour).IsAssignableFrom(runner))
                throw new InvalidOperationException("no runner " + RunnerType + " in the Editor");

            saved.MadeStreamingAssets = !AssetDatabase.IsValidFolder(StreamingAssets);
            saved.Started = true;
            if (AssetDatabase.IsValidFolder(Packed))
                AssetDatabase.DeleteAsset(Packed);
            string into = Path.Combine(project, Packed.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(into);
            List<(string Path, long Bytes)> files = Pack(Path.Combine(project, "Goldens"), into);
            File.WriteAllText(Path.Combine(into, RunFileName), RunText(player, files), new UTF8Encoding(false));
            Directory.CreateDirectory(Path.Combine(project, SceneFolder.Replace('/', Path.DirectorySeparatorChar)));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            new GameObject("GoldenRunner").AddComponent(runner);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("could not save " + ScenePath);

            saved.Identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            saved.Product = PlayerSettings.productName;
            saved.Architectures = PlayerSettings.Android.targetArchitectures;
            saved.Stripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android);
            saved.SettingsChanged = true;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Package);
            PlayerSettings.productName = ProductName;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);

            long bytes = 0;
            foreach (var file in files)
                bytes += file.Bytes;
            return "goldens " + Package + " (ARM64; the runner, de-DE in the app): " + player.Count.ToString(CultureInfo.InvariantCulture)
                   + " test assemblies (" + string.Join(" ", player) + "), " + files.Count.ToString(CultureInfo.InvariantCulture)
                   + " golden files (" + bytes.ToString(CultureInfo.InvariantCulture) + " bytes)"
                   + (noTests.Count > 0 ? "; no tests yet in " + string.Join(" ", noTests) : "");
        }

        /// <summary>Deletes what Prepare made and puts the player settings back (the slot is the worktree's again).</summary>
        public static void Restore(Saved saved)
        {
            if (saved == null || !saved.Started)
                return;
            if (saved.SettingsChanged)
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, saved.Identifier);
                PlayerSettings.productName = saved.Product;
                PlayerSettings.Android.targetArchitectures = saved.Architectures;
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, saved.Stripping);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(SceneFolder);
            AssetDatabase.DeleteAsset(Packed);
            if (saved.MadeStreamingAssets)
                AssetDatabase.DeleteAsset(StreamingAssets);
        }
    }
}
