// World lane: the GLB models as glTFast imports them (lanes/world.txt STEP 1c, PLAN 2.8) against
// Goldens/World/glb_dump.json, made by Goldens/World/make_glb_dump.gd with Godot 4.7.2 at the pin: every prop GLB of
// Resources/Art/props and every gun's of Resources/Art/weapons (Godot keeps both in assets/props), loaded by name, is the model Godot shows (scale 1, the same size: the crate is map_builder.gd's
// CRATE), and turned by GodotSpace.GlbTurn into GodotSpace it has Godot's every surface (vertex and triangle counts,
// bounds within 1 mm, the sums of positions, normals and UVs, the triangles' turn against their normals), Godot's
// nodes placed and turned as Godot's (a gun's Muzzle and LeftHand markers among them) and its materials as URP
// materials with Godot's values and textures.
// glTFast has no scale or axis settings: glTF metres are Unity metres, and its import always mirrors glTF's X, which
// GlbTurn undoes together with GodotSpace's Z mirror. The settings it has sit in each GLB's .meta (glTFast's own
// defaults, which are what Godot does: TheGlbImportSettingsAreGodots); WorldImport.cs says why it sets none.
// When a test here fails after the pin moved: make glb_dump.json again, copy each changed GLB over its copy in
// Resources/Art/props or, a gun's, Resources/Art/weapons (keep the .meta: its GUID is the asset's identity), then read
// what still differs. One copy of each GLB (sp-fixnow: the five older gun copies in Art/props went, 524c5cd).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game.Tests.World
{
    // glb_dump.json as JsonUtility reads it (the golden's own snake_case names; make_glb_dump.gd explains each).
    [Serializable]
    public sealed class GlbGolden
    {
        public GlbGoldenMeta meta;
        public GlbGoldenFile[] glbs;
        public GlbGoldenNode[] nodes;
        public GlbGoldenSurface[] surfaces;
        public GlbGoldenMaterial[] materials;
    }

    [Serializable]
    public sealed class GlbGoldenMeta
    {
        public string pin, godot;
    }

    [Serializable]
    public sealed class GlbGoldenFile
    {
        public string file, sha256;
        public int bytes;
        public GlbGoldenImport import;
    }

    [Serializable]
    public sealed class GlbGoldenImport
    {
        public float root_scale;
        public bool apply_root_scale, ensure_tangents, generate_lods, create_shadow_meshes, force_disable_compression,
            deduplicate_surfaces;
        public int light_baking, embedded_image_handling, materials_extract;
    }

    [Serializable]
    public sealed class GlbGoldenNode
    {
        public string file, path, name, @class;
        public float[] pos, basis;
    }

    [Serializable]
    public sealed class GlbGoldenSurface
    {
        public string file, node, material;
        public int surface, verts, indices, tris, tris_cw, tris_ccw;
        public double area;
        public double[] aabb, sum_pos, sum_pos2, sum_nrm, sum_uv;
    }

    [Serializable]
    public sealed class GlbGoldenMaterial
    {
        public string file, name, albedo_texture, metallic_texture, roughness_texture, emission_texture, normal_texture;
        public float[] albedo_color, emission;
        public float metallic, roughness, metallic_specular, emission_energy_multiplier, alpha_scissor_threshold,
            emissive_strength;
        public bool emission_enabled, normal_enabled, vertex_color_use_as_albedo;
        public int transparency, cull_mode, shading_mode, texture_filter;
    }

    public class GlbImportTests
    {
        const string PropsFolder = "Assets/WolfArena/Resources/Art/props/";
        /// The guns' GLBs (Godot's assets/props/weapon_*.glb, every gun's own model: Weapons.models()), where the game
        /// loads them (CharacterModel.WeaponsPath).
        const string WeaponsFolder = "Assets/WolfArena/Resources/" + CharacterModel.WeaponsPath;
        const string CharacterFolder = "Assets/WolfArena/Resources/Art/character/";
        const string Regenerate = " (after a pin move: make Goldens/World/glb_dump.json again with make_glb_dump.gd)";

        /// glTFast's metallic-roughness Shader Graph, which its URP material generator gives every glTF material
        /// (com.unity.cloud.gltfast 6.21 UniversalRPMaterialGenerator; the Built-In one would be "glTF/...": pink here).
        const string UrpGltfShader = "Shader Graphs/glTF-pbrMetallicRoughness";

        /// map_builder.gd CRATE: a crate's edge in metres (Goldens/World/map_dump.json "constants").
        const float Crate = 1.2f;
        const double Mm = 0.001;

        /// Godot keeps a material's KHR_materials_emissive_strength as its emission energy; glTFast 6.21 ignores the
        /// extension on import, so these two glow 4x and 1.5x less in Unity than in Godot. map_kit.gd replaces both
        /// wherever the game draws them (its sets "lamps" and "bay" override them with its lamp and window materials:
        /// Goldens/World/map_dump.json), so no screen shows the difference.
        static readonly string[] EmissiveStrengthDropped = { "lamp_tube.glb/Lamp", "wall_bay.glb/Glass" };

        /// GLBs whose shape is not symmetric front to back or left to right: without GlbTurn they would show turned.
        /// Every gun's is too (IsGun: its barrel points to the front).
        static readonly string[] Asymmetric = { "fire_cabinet.glb", "rollup_door.glb" };

        /// A gun's GLB: every gun's own model (Weapons.models()), which Unity keeps in WeaponsFolder.
        static bool IsGun(string file) => Weapons.Models().Contains(Path.GetFileNameWithoutExtension(file));

        /// The folder that holds a GLB of the golden.
        static string FolderOf(string file) => IsGun(file) ? WeaponsFolder : PropsFolder;

        /// A texture of the golden, "(<class> <resource name>)", as its name (the glTF image's, which glTFast's
        /// texture is named after too); null for an empty slot.
        static string TextureName(string golden)
        {
            if (string.IsNullOrEmpty(golden))
                return null;
            int space = golden.IndexOf(' ');
            return space > 0 && golden.EndsWith(")", StringComparison.Ordinal) ? golden.Substring(space + 1, golden.Length - space - 2) : golden;
        }

        static GlbGolden golden;
        static string goldenText;

        static GlbGolden G
        {
            get
            {
                if (golden == null)
                {
                    goldenText = File.ReadAllText(Path.Combine(GoldensFolder(), "World", "glb_dump.json"), Encoding.UTF8);
                    golden = JsonUtility.FromJson<GlbGolden>(goldenText);
                }
                return golden;
            }
        }

        /// LoneWolfArena/Unity/Goldens: the first folder up from the working folder (the project folder) that has it.
        static string GoldensFolder()
        {
            for (DirectoryInfo d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
            {
                string goldens = Path.Combine(d.FullName, "Goldens");
                if (Directory.Exists(goldens))
                    return goldens;
            }
            throw new DirectoryNotFoundException("no Goldens folder above the working folder");
        }

        /// A path under the project folder ("Assets/...") on disk.
        static string Full(string assetPath) =>
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);

        static string Sha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(File.ReadAllBytes(path));
            StringBuilder sb = new StringBuilder(64);
            foreach (byte b in hash)
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        static string Num(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);

        static string Vec(double[] v)
        {
            StringBuilder sb = new StringBuilder("(");
            for (int i = 0; i < v.Length; i++)
                sb.Append(i > 0 ? ", " : "").Append(Num(v[i]));
            return sb.Append(')').ToString();
        }

        /// The model glTFast made of a GLB, loaded by name as the game loads it.
        static GameObject Model(string file)
        {
            string at = (IsGun(file) ? CharacterModel.WeaponsPath : "Art/props/") + Path.GetFileNameWithoutExtension(file);
            GameObject go = Resources.Load<GameObject>(at);
            Assert.That(go, Is.Not.Null, at + " loads (Resources.Load<GameObject>)");
            return go;
        }

        static List<T> Of<T>(T[] all, string file, Func<T, string> fileOf)
        {
            List<T> list = new List<T>();
            foreach (T x in all)
                if (string.Equals(fileOf(x), file, StringComparison.Ordinal))
                    list.Add(x);
            return list;
        }

        /// A point of the imported model in Godot's model space: GlbTurn, then GodotSpace (or GodotSpace alone, which
        /// is what a model placed without the turn would show).
        static double[] ToGodot(Vector3 p, bool turn)
        {
            GVec3 g = GodotSpace.ToGodot(turn ? GodotSpace.GlbTurn * p : p);
            return new[] { (double)g.x, g.y, g.z };
        }

        static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };

        static double[] Cross(double[] a, double[] b) =>
            new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        static double Len(double[] a) => Math.Sqrt(Dot(a, a));

        /// One surface (a submesh) of the imported model measured in Godot's model space, as make_glb_dump.gd
        /// measures Godot's: counts, AABB, area, the sums, and the triangles' turn seen from their normals' side.
        sealed class Stats
        {
            public int Verts, Indices, Tris, Cw, Ccw, Flat;
            public double Area;
            public readonly double[] Min = { double.MaxValue, double.MaxValue, double.MaxValue };
            public readonly double[] Max = { double.MinValue, double.MinValue, double.MinValue };
            public readonly double[] SumPos = new double[3], SumNrm = new double[3], SumUv = new double[2];
            public double[] Size => new[] { Max[0] - Min[0], Max[1] - Min[1], Max[2] - Min[2] };
            public double[] Aabb => new[] { Min[0], Min[1], Min[2], Max[0] - Min[0], Max[1] - Min[1], Max[2] - Min[2] };
        }

        static Stats Measure(MeshFilter mf, int sub, bool turn)
        {
            Mesh mesh = mf.sharedMesh;
            // the node's place in the model (glTFast: the model's root is the glTF scene or its only root node)
            Matrix4x4 toModel = mf.transform.localToWorldMatrix;
            SubMeshDescriptor sm = mesh.GetSubMesh(sub);
            Vector3[] v = mesh.vertices;
            Vector3[] n = mesh.normals;
            Vector2[] uv = mesh.uv;
            int[] idx = mesh.GetIndices(sub, true);
            Assert.That(sm.topology, Is.EqualTo(MeshTopology.Triangles), mf.name + " submesh " + sub + ": triangles");
            Assert.That(n.Length == v.Length && uv.Length == v.Length, mf.name + ": a normal and a UV per vertex");
            Stats s = new Stats { Verts = sm.vertexCount, Indices = idx.Length, Tris = idx.Length / 3 };
            double[][] p = new double[v.Length][];
            double[][] nn = new double[v.Length][];
            for (int i = sm.firstVertex; i < sm.firstVertex + sm.vertexCount; i++)
            {
                p[i] = ToGodot(toModel.MultiplyPoint3x4(v[i]), turn);
                nn[i] = ToGodot(toModel.MultiplyVector(n[i]).normalized, turn);
                for (int k = 0; k < 3; k++)
                {
                    s.Min[k] = Math.Min(s.Min[k], p[i][k]);
                    s.Max[k] = Math.Max(s.Max[k], p[i][k]);
                    s.SumPos[k] += p[i][k];
                    s.SumNrm[k] += nn[i][k];
                }
                // glTFast flips V (glTF's and Godot's V runs down from the top of the image, Unity's up from its foot)
                s.SumUv[0] += uv[i].x;
                s.SumUv[1] += 1.0 - uv[i].y;
            }
            foreach (int i in idx)
                if (i < sm.firstVertex || i >= sm.firstVertex + sm.vertexCount)
                    Assert.Fail(mf.name + " submesh " + sub + ": an index outside its vertex range");
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                double[] cr = Cross(Sub(p[b], p[a]), Sub(p[c], p[a]));
                s.Area += 0.5 * Len(cr);
                double[] ns = { nn[a][0] + nn[b][0] + nn[c][0], nn[a][1] + nn[b][1] + nn[c][1], nn[a][2] + nn[b][2] + nn[c][2] };
                double l = Len(cr) * Len(ns);
                double cos = l > 0.0 ? Dot(cr, ns) / l : 0.0;
                // clockwise seen from the normals' side (Godot's front faces) / counter-clockwise / too flat to say
                if (cos < -1e-6)
                    s.Cw++;
                else if (cos > 1e-6)
                    s.Ccw++;
                else
                    s.Flat++;
            }
            return s;
        }

        /// Every (MeshFilter, submesh) of the model whose material has the name.
        static List<(MeshFilter, int)> Surfaces(GameObject model, string material)
        {
            List<(MeshFilter, int)> found = new List<(MeshFilter, int)>();
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                Material[] mats = mr != null ? mr.sharedMaterials : new Material[0];
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++)
                    if (i < mats.Length && mats[i] != null && string.Equals(mats[i].name, material, StringComparison.Ordinal))
                        found.Add((mf, i));
            }
            return found;
        }

        static int SubmeshCount(GameObject model)
        {
            int n = 0;
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
                n += mf.sharedMesh.subMeshCount;
            return n;
        }

        /// The model's node that is Godot's node n. Godot puts a GLB's root nodes under a scene root named after the
        /// file; glTFast does so only when there are several (sceneObjectCreation WhenMultipleRootNodes): a lone root
        /// node is the model itself, which Unity names after the file (AssetImportContext.SetMainObject), its
        /// transform the model root's own. The others keep their glTF names.
        static Transform Node(GameObject model, GlbGoldenNode n, bool loneRoot)
        {
            if (loneRoot && string.Equals(n.path, n.name, StringComparison.Ordinal))
                return model.transform;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                if (t != model.transform && string.Equals(t.name, n.name, StringComparison.Ordinal))
                    return t;
            return null;
        }

        /// Fails with every difference found (NUnit's own list would show the first ten).
        static void NoProblems(List<string> problems)
        {
            if (problems.Count > 0)
                Assert.Fail(problems.Count.ToString(CultureInfo.InvariantCulture) + " differences from Godot's import:\n  "
                    + string.Join("\n  ", problems) + "\n" + Regenerate);
        }

        /// Every GLB in the folder, as its asset path.
        static List<string> Glbs(string folder)
        {
            List<string> list = new List<string>();
            foreach (string path in Directory.GetFiles(Full(folder), "*.glb"))
                list.Add(folder + Path.GetFileName(path));
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        [Test]
        public void TheGoldenIsGodotsAndEveryPropGlbIsInIt()
        {
            Assert.That(G.meta.pin, Is.Not.Null.And.Not.Empty, "meta.pin");
            Assert.That(G.meta.godot, Does.StartWith("4.7.2"), "made by Godot 4.7.2");
            // JsonUtility leaves a field it does not find at its default: every field must be in the file
            foreach (Type type in new[] { typeof(GlbGoldenFile), typeof(GlbGoldenImport), typeof(GlbGoldenNode),
                typeof(GlbGoldenSurface), typeof(GlbGoldenMaterial) })
                foreach (FieldInfo f in type.GetFields())
                    Assert.That(goldenText, Does.Contain("\"" + f.Name + "\":"), "the golden has " + type.Name + "." + f.Name);
            SortedSet<string> inGolden = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GlbGoldenFile f in G.glbs)
                inGolden.Add(f.file);
            SortedSet<string> copied = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string path in Glbs(PropsFolder))
            {
                Assert.That(IsGun(Path.GetFileName(path)), Is.False, path + ": a gun's model is " + WeaponsFolder + "'s, one copy");
                copied.Add(Path.GetFileName(path));
            }
            foreach (string path in Glbs(WeaponsFolder))
            {
                Assert.That(IsGun(Path.GetFileName(path)), path + ": a gun's model (Weapons.models())");
                copied.Add(Path.GetFileName(path));
            }
            Assert.That(copied, Is.EqualTo(inGolden), PropsFolder + " and " + WeaponsFolder + " hold the pin's prop GLBs" + Regenerate);
            foreach (GlbGoldenFile f in G.glbs)
            {
                string path = Full(FolderOf(f.file) + f.file);
                Assert.That(new FileInfo(path).Length == f.bytes && string.Equals(Sha256(path), f.sha256, StringComparison.Ordinal),
                    f.file + ": the pin's file (copy LoneWolfArena/assets/props/" + f.file + " over it, keep its .meta)" + Regenerate);
                // the Godot import settings the comparisons below rely on: no scale, Godot's own glTF materials
                Assert.That(f.import.root_scale, Is.EqualTo(1f), f.file + ": nodes/root_scale");
                Assert.That(f.import.apply_root_scale, f.file + ": nodes/apply_root_scale");
                Assert.That(f.import.materials_extract, Is.EqualTo(0), f.file + ": materials/extract (the GLB's own materials)");
                Assert.That(f.import.light_baking, Is.LessThanOrEqualTo(1), f.file + ": meshes/light_baking (no lightmap UV2)");
            }
        }

        [Test]
        public void TheGlbImportSettingsAreGodots()
        {
            List<string> all = Glbs(PropsFolder);
            all.AddRange(Glbs(WeaponsFolder));
            all.AddRange(Glbs(CharacterFolder));
            Assert.That(all, Is.Not.Empty, "GLB files");
            foreach (string path in all)
            {
                string at = path + ": ";
                AssetImporter imp = AssetImporter.GetAtPath(path);
                Assert.That(imp, Is.InstanceOf<ScriptedImporter>(), at + "imported by a scripted importer");
                Assert.That(imp.GetType().FullName, Is.EqualTo("GLTFast.Editor.GltfImporter"), at + "imported by glTFast");
                SerializedObject so = new SerializedObject(imp);
                int Int(string p)
                {
                    SerializedProperty sp = so.FindProperty(p);
                    Assert.That(sp, Is.Not.Null, at + p + " (a glTFast setting renamed? follow it here)");
                    return sp.propertyType == SerializedPropertyType.Boolean ? (sp.boolValue ? 1 : 0) : sp.intValue;
                }
                // Godot keeps the glTF node names (a gun's "Muzzle" is found by name) and makes clashing ones unique
                Assert.That(Int("importSettings.nodeNameMethod"), Is.EqualTo(1), at + "node names: OriginalUnique");
                // Godot imports every glTF node (meshes, lights, cameras) and the animations (animation/import=true)
                Assert.That(Int("instantiationSettings.mask"), Is.EqualTo(-1), at + "every component type");
                Assert.That(Int("importSettings.animationMethod"), Is.EqualTo(2), at + "animation clips for the Animator (Mecanim)");
                // meshes/light_baking=1 (static, no lightmaps): Godot makes no second UV set
                Assert.That(Int("editorImportSettings.generateSecondaryUVSet"), Is.EqualTo(0), at + "no lightmap UVs");
                // one root node: the model is that node; several (a gun and its markers): under one scene object, as in
                // Godot's scene (GlbPlusYUpAndGodotSpaceAgree finds the nodes either way)
                Assert.That(Int("instantiationSettings.sceneObjectCreation"), Is.EqualTo(2), at + "a scene object when there are several roots");
                Assert.That(so.FindProperty("instantiationSettings.lightIntensityFactor").floatValue, Is.EqualTo(1f), at + "lights as they are");
                // glTFast's report: no error (it would leave a part of the model out)
                SerializedProperty items = so.FindProperty("reportItems");
                Assert.That(items, Is.Not.Null, at + "reportItems");
                for (int i = 0; i < items.arraySize; i++)
                {
                    int type = items.GetArrayElementAtIndex(i).FindPropertyRelative("type").intValue;
                    Assert.That(type != (int)LogType.Error && type != (int)LogType.Exception && type != (int)LogType.Assert,
                        at + "glTFast reported an error (code " + items.GetArrayElementAtIndex(i).FindPropertyRelative("code").intValue
                        .ToString(CultureInfo.InvariantCulture) + ")");
                }
            }
        }

        [Test]
        public void TheCrateIsTheSizeGodotSays()
        {
            // map_builder.gd's CRATE (1.2 m), the size Godot's import gives crate.glb, in Unity metres (scale 1)
            GameObject crate = Model("crate.glb");
            double[] min = { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] max = { double.MinValue, double.MinValue, double.MinValue };
            foreach (MeshFilter mf in crate.GetComponentsInChildren<MeshFilter>(true))
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++)
                {
                    Stats s = Measure(mf, i, true);
                    for (int k = 0; k < 3; k++)
                    {
                        min[k] = Math.Min(min[k], s.Min[k]);
                        max[k] = Math.Max(max[k], s.Max[k]);
                    }
                }
            double[] godotMin = { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] godotMax = { double.MinValue, double.MinValue, double.MinValue };
            foreach (GlbGoldenSurface g in Of(G.surfaces, "crate.glb", x => x.file))
                for (int k = 0; k < 3; k++)
                {
                    godotMin[k] = Math.Min(godotMin[k], g.aabb[k]);
                    godotMax[k] = Math.Max(godotMax[k], g.aabb[k] + g.aabb[3 + k]);
                }
            double half = Crate / 2.0;
            Assert.That(godotMin, Is.EqualTo(new[] { -half, 0.0, -half }).Within(Mm), "Godot: a CRATE cube standing on its origin");
            Assert.That(godotMax, Is.EqualTo(new[] { half, (double)Crate, half }).Within(Mm), "Godot: a CRATE cube standing on its origin");
            Assert.That(min, Is.EqualTo(godotMin).Within(Mm), "the crate's lowest corner in Unity: " + Vec(min));
            Assert.That(max, Is.EqualTo(godotMax).Within(Mm), "the crate's highest corner in Unity: " + Vec(max));
        }

        [Test]
        public void GlbTurnUndoesTheTwoMirrors()
        {
            // glTFast imports the glTF point (x, y, z) as (-x, y, z); Godot shows it where glTF has it
            Vector3 gltf = new Vector3(0.25f, 1.5f, -0.75f);
            double[] back = ToGodot(new Vector3(-gltf.x, gltf.y, gltf.z), true);
            Assert.That(back, Is.EqualTo(new double[] { gltf.x, gltf.y, gltf.z }), "glTFast's mirror, the turn and GodotSpace give Godot's point");
            Assert.That(GodotSpace.GlbTurn * Vector3.up, Is.EqualTo(Vector3.up), "the turn keeps +Y up");
            Assert.That(Quaternion.Angle(GodotSpace.GlbTurn, Quaternion.Euler(0f, 180f, 0f)), Is.LessThan(1e-3f), "half a turn about +Y");
        }

        [Test]
        public void GlbPlusYUpAndGodotSpaceAgree()
        {
            List<string> problems = new List<string>();
            int surfaces = 0;
            foreach (GlbGoldenFile f in G.glbs)
            {
                GameObject model = Model(f.file);
                List<GlbGoldenSurface> godot = Of(G.surfaces, f.file, x => x.file);
                Assert.That(SubmeshCount(model), Is.EqualTo(godot.Count), f.file + ": as many surfaces as Godot's");
                bool turnedMatches = true, unturnedMatches = true;
                foreach (GlbGoldenSurface g in godot)
                {
                    string at = f.file + " " + g.node + "/" + g.material + ": ";
                    List<(MeshFilter, int)> found = Surfaces(model, g.material);
                    if (found.Count != 1)
                    {
                        problems.Add(at + found.Count.ToString(CultureInfo.InvariantCulture) + " surfaces with this material (Godot: 1)");
                        continue;
                    }
                    surfaces++;
                    Stats s = Measure(found[0].Item1, found[0].Item2, true);
                    Stats raw = Measure(found[0].Item1, found[0].Item2, false);
                    double[] size = { g.aabb[3], g.aabb[4], g.aabb[5] };
                    if (s.Verts != g.verts || s.Indices != g.indices || s.Tris != g.tris)
                        problems.Add(at + "verts / indices / tris " + s.Verts + " / " + s.Indices + " / " + s.Tris
                            + " (Godot " + g.verts + " / " + g.indices + " / " + g.tris + ")");
                    bool aabbOk = true, rawOk = true;
                    for (int k = 0; k < 6; k++)
                    {
                        aabbOk &= Math.Abs(s.Aabb[k] - g.aabb[k]) <= Mm;
                        rawOk &= Math.Abs(raw.Aabb[k] - g.aabb[k]) <= Mm;
                    }
                    turnedMatches &= aabbOk;
                    unturnedMatches &= rawOk;
                    if (!aabbOk)
                        problems.Add(at + "AABB " + Vec(s.Aabb) + " (Godot " + Vec(g.aabb) + ")");
                    for (int k = 0; k < 3; k++)
                    {
                        // Godot keeps positions in 16-bit steps of the surface's AABB (mesh compression,
                        // meshes/force_disable_compression=false): each vertex may sit up to one step from the GLB's
                        double tol = g.verts * (size[k] / 65535.0 + 1e-6);
                        if (Math.Abs(s.SumPos[k] - g.sum_pos[k]) > tol)
                            problems.Add(at + "sum of positions " + Vec(s.SumPos) + " (Godot " + Vec(g.sum_pos) + ")");
                        // normals: Godot's octahedral compression
                        if (Math.Abs(s.SumNrm[k] - g.sum_nrm[k]) > g.verts * 2e-4)
                            problems.Add(at + "sum of normals " + Vec(s.SumNrm) + " (Godot " + Vec(g.sum_nrm) + ")");
                    }
                    for (int k = 0; k < 2; k++)
                        if (Math.Abs(s.SumUv[k] - g.sum_uv[k]) > g.verts * 5e-4)
                            problems.Add(at + "sum of UVs " + Vec(s.SumUv) + " (Godot " + Vec(g.sum_uv) + ")");
                    if (Math.Abs(s.Area - g.area) > g.area * 1e-3 + 1e-6)
                        problems.Add(at + "area " + Num(s.Area) + " (Godot " + Num(g.area) + ")");
                    // the triangles turn as Godot's against their normals: front faces stay front faces
                    int godotFlat = g.tris - g.tris_cw - g.tris_ccw;
                    if (s.Ccw > g.tris_ccw + godotFlat || s.Cw < g.tris_cw - s.Flat)
                        problems.Add(at + "triangles clockwise / counter-clockwise / flat " + s.Cw + " / " + s.Ccw + " / "
                            + s.Flat + " (Godot " + g.tris_cw + " / " + g.tris_ccw + " / " + godotFlat + ")");
                }
                // the marker nodes (and every other node) where Godot has them, turned as Godot's
                List<GlbGoldenNode> nodes = Of(G.nodes, f.file, x => x.file);
                bool loneRoot = nodes.FindAll(x => x.path.IndexOf('/') < 0).Count == 1;
                if (loneRoot)
                    Assert.That(model.name, Is.EqualTo(Path.GetFileNameWithoutExtension(f.file)),
                        f.file + ": its lone root node is the model, named after the file");
                foreach (GlbGoldenNode n in nodes)
                {
                    Transform t = Node(model, n, loneRoot);
                    if (t == null)
                    {
                        problems.Add(f.file + ": no node " + n.name);
                        continue;
                    }
                    MeshFilter mf = t.GetComponent<MeshFilter>();
                    bool hasMesh = mf != null && mf.sharedMesh != null;
                    if (hasMesh != string.Equals(n.@class, "MeshInstance3D", StringComparison.Ordinal))
                        problems.Add(f.file + " node " + n.name + ": " + (hasMesh ? "a mesh" : "no mesh") + " (Godot: " + n.@class + ")");
                    double[] pos = ToGodot(t.localToWorldMatrix.MultiplyPoint3x4(Vector3.zero), true);
                    for (int k = 0; k < 3; k++)
                        if (Math.Abs(pos[k] - n.pos[k]) > Mm)
                        {
                            problems.Add(f.file + " node " + n.name + " at " + Vec(pos) + " (Godot " + Vec(new double[] { n.pos[0], n.pos[1], n.pos[2] }) + ")");
                            break;
                        }
                    // its axes: glTF's local +X is the imported node's -X (glTFast's mirror), +Y and +Z stay
                    Vector3[] axes = { Vector3.left, Vector3.up, Vector3.forward };
                    for (int k = 0; k < 3; k++)
                    {
                        double[] axis = ToGodot(t.localToWorldMatrix.MultiplyVector(axes[k]), true);
                        if (Math.Abs(axis[0] - n.basis[3 * k]) > 1e-4 || Math.Abs(axis[1] - n.basis[3 * k + 1]) > 1e-4
                            || Math.Abs(axis[2] - n.basis[3 * k + 2]) > 1e-4)
                        {
                            problems.Add(f.file + " node " + n.name + ": axis " + "XYZ"[k] + " " + Vec(axis) + " (Godot "
                                + Vec(new double[] { n.basis[3 * k], n.basis[3 * k + 1], n.basis[3 * k + 2] }) + ")");
                            break;
                        }
                    }
                    if (string.Equals(n.name, "Muzzle", StringComparison.Ordinal))
                    {
                        // the barrel points to Godot's front (-Z); placed without the turn it would point backwards
                        Assert.That(pos[2], Is.LessThan(-0.1), f.file + ": the muzzle is in front of the grip");
                        Assert.That(ToGodot(t.localToWorldMatrix.MultiplyPoint3x4(Vector3.zero), false)[2], Is.GreaterThan(0.1),
                            f.file + ": without GlbTurn the muzzle would be behind the grip");
                    }
                }
                // the proof needs models that show a turn: these do, so GodotSpace alone (no GlbTurn) must not match
                if (Array.IndexOf(Asymmetric, f.file) >= 0 || IsGun(f.file))
                    Assert.That(turnedMatches && !unturnedMatches, f.file + ": matches Godot with GlbTurn, and only with it");
            }
            NoProblems(problems);
            Assert.That(surfaces, Is.EqualTo(G.surfaces.Length), "every Godot surface compared");
        }

        [Test]
        public void TheGlbMaterialsAreUrpMaterialsWithGodotsValues()
        {
            List<string> problems = new List<string>();
            List<string> strength = new List<string>();
            foreach (GlbGoldenMaterial m in G.materials)
            {
                string at = m.file + "/" + m.name + ": ";
                // the props' GLBs carry no images (map_kit.gd textures them); a gun's carries its palette (the base
                // colour) and the palette's metal and roughness (glTF's one metallicRoughness texture, which Godot sets
                // as both its metallic and its roughness texture): compared below. Any other needs comparing here too.
                Assert.That(string.IsNullOrEmpty(m.normal_texture) && string.IsNullOrEmpty(m.emission_texture),
                    at + "has a normal or emission texture: compare it here too");
                Assert.That(m.metallic_texture ?? "", Is.EqualTo(m.roughness_texture ?? ""),
                    at + "Godot's metallic and roughness textures are the glTF's one metallicRoughness texture");
                List<(MeshFilter, int)> found = Surfaces(Model(m.file), m.name);
                Assert.That(found.Count, Is.EqualTo(1), at + "one surface has it");
                Material mat = found[0].Item1.GetComponent<MeshRenderer>().sharedMaterials[found[0].Item2];
                if (mat.shader == null || !string.Equals(mat.shader.name, UrpGltfShader, StringComparison.Ordinal) || !mat.shader.isSupported)
                {
                    problems.Add(at + "shader " + (mat.shader != null ? mat.shader.name : "none") + " (expected URP's " + UrpGltfShader
                        + ": was the GLB imported before the URP asset was set? reimport it)");
                    continue;
                }
                // baseColorFactor holds the colour in sRGB (glTFast stores the glTF's linear factor .gamma), as Godot's albedo
                Color c = mat.GetColor("baseColorFactor");
                float[] unity = { c.r, c.g, c.b, c.a };
                for (int k = 0; k < 4; k++)
                    if (Math.Abs(unity[k] - m.albedo_color[k]) > 1f / 255f)
                    {
                        problems.Add(at + "base colour " + c + " (Godot albedo " + Vec(Array.ConvertAll(m.albedo_color, x => (double)x)) + ")");
                        break;
                    }
                // the textures: glTFast's, named after the glTF image as Godot's are, sampled as Godot samples them
                // (Godot's texture_filter 0, 2, 4: the nearest texel, with or without mipmaps; 1, 3, 5: blended)
                foreach (var (slot, godotTexture) in new[] { ("baseColorTexture", m.albedo_texture), ("metallicRoughnessTexture", m.metallic_texture) })
                {
                    Texture t = mat.HasProperty(slot) ? mat.GetTexture(slot) : null;
                    string want = TextureName(godotTexture);
                    if (!string.Equals(t != null ? t.name : null, want, StringComparison.Ordinal))
                        problems.Add(at + slot + " " + (t != null ? t.name : "none") + " (Godot " + (want ?? "none") + ")");
                    else if (t != null && (t.filterMode == FilterMode.Point) != (m.texture_filter % 2 == 0))
                        problems.Add(at + slot + " filter " + t.filterMode + " (Godot texture_filter "
                            + m.texture_filter.ToString(CultureInfo.InvariantCulture) + ")");
                }
                if (Math.Abs(mat.GetFloat("metallicFactor") - m.metallic) > 1e-4f || Math.Abs(mat.GetFloat("roughnessFactor") - m.roughness) > 1e-4f)
                    problems.Add(at + "metallic / roughness " + Num(mat.GetFloat("metallicFactor")) + " / " + Num(mat.GetFloat("roughnessFactor"))
                        + " (Godot " + Num(m.metallic) + " / " + Num(m.roughness) + ")");
                // Godot's cull_mode: 0 back, 1 front, 2 disabled (a double-sided glTF material) -> URP's _Cull
                CullMode cull = m.cull_mode == 2 ? CullMode.Off : m.cull_mode == 1 ? CullMode.Front : CullMode.Back;
                if (!mat.HasProperty("_Cull") || (int)mat.GetFloat("_Cull") != (int)cull)
                    problems.Add(at + "culling " + (mat.HasProperty("_Cull") ? Num(mat.GetFloat("_Cull")) : "none") + " (Godot cull_mode "
                        + m.cull_mode.ToString(CultureInfo.InvariantCulture) + ")");
                // Godot: opaque (transparency 0) -> URP's opaque queue
                Assert.That(m.transparency, Is.EqualTo(0), at + "Godot draws it with transparency: compare its alpha mode here");
                if (mat.renderQueue != (int)RenderQueue.Geometry)
                    problems.Add(at + "render queue " + mat.renderQueue.ToString(CultureInfo.InvariantCulture) + " (opaque: 2000)");
                // emission: glTFast keeps the glTF's linear emissive factor; Godot the sRGB colour and the strength as energy
                Color e = mat.HasProperty("emissiveFactor") ? mat.GetColor("emissiveFactor") : Color.black;
                bool emits = mat.IsKeywordEnabled("_EMISSIVE") && (e.r > 0f || e.g > 0f || e.b > 0f);
                if (emits != m.emission_enabled)
                    problems.Add(at + "emission " + (emits ? "on" : "off") + " (Godot " + (m.emission_enabled ? "on" : "off") + ")");
                else if (emits)
                {
                    Color eg = e.gamma;
                    float[] ue = { eg.r, eg.g, eg.b };
                    for (int k = 0; k < 3; k++)
                        if (Math.Abs(ue[k] - m.emission[k]) > 1.5f / 255f)
                        {
                            problems.Add(at + "emission colour " + eg + " (Godot " + Vec(Array.ConvertAll(m.emission, x => (double)x)) + ")");
                            break;
                        }
                    Assert.That(m.emission_energy_multiplier, Is.EqualTo(m.emissive_strength), at + "Godot's energy is the glTF's strength");
                    if (m.emissive_strength != 1f)
                        strength.Add(m.file + "/" + m.name);
                }
            }
            NoProblems(problems);
            Assert.That(strength, Is.EqualTo(EmissiveStrengthDropped),
                "the materials whose emissive strength glTFast drops (each must be replaced wherever the game draws it)");
        }
    }
}
