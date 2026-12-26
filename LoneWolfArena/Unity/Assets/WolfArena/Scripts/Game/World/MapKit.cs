// World lane: scripts/map_kit.gd at the pin 19eeff1 (lanes/world.txt STEP 1d: the batches; STEP 1e: the prop sets).
// "Geometry + material toolkit used by MapBuilder (the "CARGO CAGE" warehouse):
//  - a material library by key (tiled textures, saturated colours, emissive lamps),
//  - merged static meshes ("batches": boxes / quads / triangles with world-scaled UVs, one surface per material, one
//    draw call per material),
//  - MultiMesh prop sets made from the GLB props in assets/props (materials overridden by the material NAME,
//    optional per-instance colours that multiply the Paint albedo), with simple fallback meshes while a prop file
//    does not exist yet.
// Everything is built once at load; nothing here runs per frame."
// The geometry is made in Godot space with Godot's own formulas (the same vertices, normals, UVs and colours, in the
// same order: Goldens/World/map_dump.json fingerprints every surface) and converted once, when a batch becomes a
// Unity mesh: positions and normals by GodotSpace (z -> -z), UVs to Unity's V-up texture space (v -> 1 - v, as
// glTFast imports the prop GLBs). The triangles keep their order: Godot draws clockwise front faces in its
// right-handed space, Unity clockwise front faces in its left-handed one, and the mirror keeps a triangle's turn on
// the screen, so a front face stays a front face.
// The prop sets: Godot draws each mesh part of a set's prop as one MultiMesh, every placement an instance (one draw call
// per surface for all of them); here the part becomes one static mesh holding every placement's copy, a submesh per
// surface (one draw call per surface as well), built once from the GLB glTFast imported (or the fallback mesh) read
// into Godot space and placed with Godot's instance transforms.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;

namespace WolfArena.Game.World
{
    public sealed class MapKit
    {
        /// res://assets/props/ and res://assets/textures/ as Resources paths (core and STEP 1b copied them there).
        public const string PROPS = "Art/props/";
        public const string TEX = "Art/Textures/";

        /// One surface of a batch: the vertices of one material, in Godot space and Godot's order.
        public sealed class Surface
        {
            public readonly string Mat;
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            /// Godot UVs (V runs down the image).
            public readonly List<Vector2> Uvs = new List<Vector2>();
            /// Vertex colours; empty when the surface has none ("a surface must either always or never get colours").
            public readonly List<Color> Colors = new List<Color>();
            /// The index list once a primitive mesh (with indices) was appended (SurfaceTool.append_from); while it is
            /// empty, every three vertices are one triangle, as Godot's non-indexed surfaces.
            public readonly List<int> Indices = new List<int>();

            public Surface(string mat) { Mat = mat; }

            public bool Indexed => Indices.Count > 0;
            public int TriangleCount => (Indexed ? Indices.Count : Positions.Count) / 3;
        }

        /// A declared batch: one MeshInstance3D (here one renderer with one submesh per material).
        public sealed class Batch
        {
            public readonly string Name;
            /// Godot visual layers (1 floor / minimap, 2 LAYER_ROOF, 4 LAYER_FX, 16 LAYER_WALLS).
            public int Layers;
            public bool Shadow;
            public readonly List<Surface> Surfaces = new List<Surface>();

            public Batch(string name, int layers, bool shadow)
            {
                Name = name;
                Layers = layers;
                Shadow = shadow;
            }

            public Surface Get(string mat)
            {
                for (int i = 0; i < Surfaces.Count; i++)
                    if (string.Equals(Surfaces[i].Mat, mat, StringComparison.Ordinal))
                        return Surfaces[i];
                var s = new Surface(mat);
                Surfaces.Add(s);
                return s;
            }
        }

        public enum FallbackKind { Box, Cylinder, Sphere }

        /// One piece of a prop set's fallback mesh, in the prop's own space (map_kit.gd set_fallback): a box of Size at
        /// Centre; a cylinder of Radius and Length along Axis ("x", "y", "z") at Centre; a sphere of Radius at Centre,
        /// squashed by Scale.
        public readonly struct FallbackPart
        {
            public readonly string Mat;
            public readonly FallbackKind Kind;
            public readonly Vector3 Size, Centre, Scale;
            public readonly float Radius, Length;
            public readonly string Axis;

            FallbackPart(string mat, FallbackKind kind, Vector3 size, Vector3 centre, Vector3 scale, float radius,
                float length, string axis)
            {
                Mat = mat;
                Kind = kind;
                Size = size;
                Centre = centre;
                Scale = scale;
                Radius = radius;
                Length = length;
                Axis = axis;
            }

            public static FallbackPart Box(string mat, Vector3 size, Vector3 centre) =>
                new FallbackPart(mat, FallbackKind.Box, size, centre, Vector3.one, 0f, 0f, null);

            public static FallbackPart Cyl(string mat, float radius, float length, Vector3 centre, string axis) =>
                new FallbackPart(mat, FallbackKind.Cylinder, Vector3.zero, centre, Vector3.one, radius, length, axis);

            public static FallbackPart Sph(string mat, float radius, Vector3 centre, Vector3 scale) =>
                new FallbackPart(mat, FallbackKind.Sphere, Vector3.zero, centre, scale, radius, 0f, null);
        }

        /// A declared prop set (map_kit.gd set_config): the GLB it draws, its material overrides by material name,
        /// its shadow and layers, and every placement (add()) with its colour.
        public sealed class PropSet
        {
            public readonly string Name, File;
            /// {material name: mat key} in Godot's order (exact names first, then "contains").
            public readonly KeyValuePair<string, string>[] Overrides;
            /// 0 off, 1 on.
            public readonly int Shadow;
            public readonly int Layers;
            public readonly bool ColorsOn;
            public FallbackPart[] Fallback = Array.Empty<FallbackPart>();
            public readonly List<GodotXform> Xforms = new List<GodotXform>();
            public readonly List<Color> Colors = new List<Color>();
            /// The mesh parts BuildSets drew, in order (its GLB's, or the fallback mesh; empty before BuildSets or when
            /// it drew nothing).
            public PropPart[] Parts = Array.Empty<PropPart>();

            public PropSet(string name, string file, KeyValuePair<string, string>[] overrides, int shadow, int layers,
                bool colorsOn)
            {
                Name = name;
                File = file;
                Overrides = overrides;
                Shadow = shadow;
                Layers = layers;
                ColorsOn = colorsOn;
            }
        }

        /// One surface of a prop part in Godot's mesh space (the data Godot's mesh holds): vertices, normals, UVs (V down
        /// the image), the triangles (front faces clockwise in Godot space, Godot's order), and its material: Key for a
        /// fallback surface (map_kit.gd gives it mat(key)), else the GLB material's name (the overrides pick by it) and
        /// the material glTFast made of it (what Godot draws when no override fits).
        public sealed class PartSurface
        {
            public string Key;
            public string GlbMaterial;
            public Material Own;
            public Vector3[] Positions, Normals;
            public Vector2[] Uvs;
            public int[] Indices;
        }

        /// "Mesh parts of a prop GLB: [[Mesh, local Transform3D], ...]": one part's surfaces and its transform under
        /// the prop's root (Godot space).
        public sealed class PropPart
        {
            public readonly string Node;
            public readonly GodotXform Local;
            public readonly PartSurface[] Surfaces;

            public PropPart(string node, GodotXform local, PartSurface[] surfaces)
            {
                Node = node;
                Local = local;
                Surfaces = surfaces;
            }
        }

        readonly List<Batch> batches = new List<Batch>();
        readonly List<PropSet> sets = new List<PropSet>();
        readonly Dictionary<string, PropPart[]> parts = new Dictionary<string, PropPart[]>(StringComparer.Ordinal);
        MapMaterials materials;

        /// The material library (map_kit.gd mat()): one per kit, made on first use.
        public MapMaterials Materials => materials ?? (materials = new MapMaterials());

        /// The batches declared so far, in Godot's order (emptied by BuildBatches, as Godot's _batches.clear()).
        public IReadOnlyList<Batch> Batches => batches;

        /// The prop sets, in the order they were declared.
        public IReadOnlyList<PropSet> Sets => sets;

        // ---------------------------------------------------------------- merged static meshes

        /// "Declares a batch: every primitive added to it ends up in ONE MeshInstance3D with one surface per material.
        /// layers = visual layers (2 = roof/ceiling, hidden from the minimap camera)."
        public void BatchConfig(string batch, int layers = 1, bool shadow = true)
        {
            Batch b = FindBatch(batch);
            if (b == null)
            {
                batches.Add(new Batch(batch, layers, shadow));
            }
            else
            {
                b.Layers = layers;
                b.Shadow = shadow;
            }
        }

        Batch FindBatch(string batch)
        {
            for (int i = 0; i < batches.Count; i++)
                if (string.Equals(batches[i].Name, batch, StringComparison.Ordinal))
                    return batches[i];
            return null;
        }

        Surface St(string batch, string matKey)
        {
            if (FindBatch(batch) == null)
                BatchConfig(batch);
            return FindBatch(batch).Get(matKey);
        }

        /// "One triangle facing `n` (the winding is fixed up so the front face points along n). col: optional vertex
        /// colour (used by the decal material for its strength); a surface must either always or never get colours."
        public void Tri(string batch, string matKey, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc,
            Vector3 n, Color? col = null)
        {
            Surface st = St(batch, matKey);
            // Godot treats clockwise triangles as front faces: (c - a) x (b - a) must point along n.
            if (Vector3.Dot(Vector3.Cross(c - a, b - a), n) < 0f)
            {
                Vector3 t = b;
                b = c;
                c = t;
                Vector2 tu = ub;
                ub = uc;
                uc = tu;
            }
            Vertex(st, a, ua, n, col);
            Vertex(st, b, ub, n, col);
            Vertex(st, c, uc, n, col);
        }

        static void Vertex(Surface st, Vector3 p, Vector2 uv, Vector3 n, Color? col)
        {
            if (col.HasValue)
                st.Colors.Add(col.Value);
            st.Normals.Add(n);
            st.Uvs.Add(uv);
            st.Positions.Add(p);
            if (st.Indexed)
                st.Indices.Add(st.Positions.Count - 1);
        }

        /// "Quad p0..p3 (in order around the edge) facing n."
        public void Quad(string batch, string matKey, Vector3[] p, Vector2[] uv, Vector3 n, Color? col = null)
        {
            Tri(batch, matKey, p[0], p[1], p[2], uv[0], uv[1], uv[2], n, col);
            Tri(batch, matKey, p[0], p[2], p[3], uv[0], uv[2], uv[3], n, col);
        }

        /// "A primitive mesh (cylinder, sphere ...) baked into a batch with transform xf" (SurfaceTool.append_from:
        /// positions by xf, normals by xf's basis, the mesh's own indices).
        public void Prim(string batch, string matKey, GodotCylinder mesh, GodotXform xf)
        {
            Surface st = St(batch, matKey);
            if (!st.Indexed)
                for (int i = 0; i < st.Positions.Count; i++)
                    st.Indices.Add(i);
            int from = st.Positions.Count;
            mesh.Arrays(out List<Vector3> points, out List<Vector3> normals, out List<Vector2> uvs, out List<int> indices);
            for (int i = 0; i < points.Count; i++)
            {
                st.Positions.Add(xf * points[i]);
                st.Normals.Add(xf.Basis * normals[i]);
                st.Uvs.Add(uvs[i]);
            }
            for (int i = 0; i < indices.Count; i++)
                st.Indices.Add(indices[i] + from);
        }

        // "+x", "-x", "+z", "-z", "+y", "-y": the face's normal, its U and V directions, and the half sizes along the
        // normal, U and V (indices into the half size: 0 x, 1 y, 2 z).
        static readonly string[] FaceNames = { "+x", "-x", "+z", "-z", "+y", "-y" };
        static readonly Vector3[,] FaceAxes =
        {
            { new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 0f) },
            { new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f) },
            { new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(0f, 1f, 0f) },
            { new Vector3(0f, 0f, -1f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f) },
            { new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, -1f) },
            { new Vector3(0f, -1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f) },
        };
        static readonly int[,] FaceHalves = { { 0, 2, 1 }, { 0, 2, 1 }, { 2, 0, 1 }, { 2, 0, 1 }, { 1, 0, 2 }, { 1, 0, 2 } };

        /// "Box of `size` placed by xf (centre). UVs in metres along each face (multiplied by uv_k), so tiled textures
        /// keep their scale. skip: faces to leave out ("+x", "-x", "+y", "-y", "+z", "-z")."
        /// (col: its paint, for a material that takes its colour from the vertices.)
        public void Box(string batch, string matKey, Vector3 size, GodotXform xf, double uvK = 1.0, string[] skip = null, Color? col = null)
        {
            Vector3 h = size * 0.5f;
            float k = (float)uvK;
            for (int f = 0; f < 6; f++)
            {
                if (skip != null && Array.IndexOf(skip, FaceNames[f]) >= 0)
                    continue;
                Vector3 n = FaceAxes[f, 0];
                Vector3 u = FaceAxes[f, 1];
                Vector3 v = FaceAxes[f, 2];
                float d = h[FaceHalves[f, 0]];
                float hu = h[FaceHalves[f, 1]];
                float hv = h[FaceHalves[f, 2]];
                Vector3 c = n * d;
                var wp = new[]
                {
                    xf * (c - u * hu - v * hv), xf * (c + u * hu - v * hv), xf * (c + u * hu + v * hv),
                    xf * (c - u * hu + v * hv),
                };
                var uvs = new[]
                {
                    new Vector2(0f, 2f * hv) * k, new Vector2(2f * hu, 2f * hv) * k, new Vector2(2f * hu, 0f) * k,
                    new Vector2(0f, 0f) * k,
                };
                Quad(batch, matKey, wp, uvs, (xf.Basis * n).normalized, col);
            }
        }

        /// Whether the sun lights what is on a Unity layer: everything but the walls of a map whose row keeps it off them.
        static bool SunReaches(int layer) => layer != Game.Layers.Walls || MapStyle.Current.WallsLit;

        /// Whether the fill light does: everything but the walls (its culling mask: MapBuilder.BuildEnvironment).
        static bool FillReaches(int layer) => layer != Game.Layers.Walls;

        /// The Unity layer of a renderer on these Godot visual layers (Layers.cs: one Unity layer per object).
        public static int UnityLayer(int godotLayers)
        {
            switch (godotLayers)
            {
                case 1: return Game.Layers.World;
                case MapBuilder.LAYER_ROOF: return Game.Layers.Roof;
                case MapBuilder.LAYER_FX: return Game.Layers.Actors;
                case MapBuilder.LAYER_WALLS: return Game.Layers.Walls;
            }
            throw new ArgumentOutOfRangeException(nameof(godotLayers), godotLayers, "WolfArena: no Unity layer for "
                + "these Godot visual layers (Layers.cs)");
        }

        /// "Builds every declared batch into MeshInstance3D nodes under parent. Returns name -> node." One GameObject
        /// "Batch_<name>" per batch with one submesh (and one material) per surface, on the Unity layer of its Godot
        /// visual layers; the walls' materials are the ones the sun and the fill light leave out where the map's row says so
        /// (SunReaches; map_builder.gd: their cull masks skip LAYER_WALLS).
        public Dictionary<string, MeshRenderer> BuildBatches(Transform parent)
        {
            var output = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
            foreach (Batch b in batches)
            {
                if (b.Surfaces.Count == 0)
                    continue;
                int layer = UnityLayer(b.Layers);
                var go = new GameObject("Batch_" + b.Name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                go.transform.SetParent(parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = BatchMesh(b);
                var mats = new Material[b.Surfaces.Count];
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = Materials.Get(b.Surfaces[i].Mat, SunReaches(layer), FillReaches(layer));
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = b.Shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = true;
                output[b.Name] = mr;
            }
            batches.Clear();
            return output;
        }

        /// A batch as one Unity mesh: the surfaces' vertices one after the other, a submesh per surface.
        static Mesh BatchMesh(Batch b)
        {
            int count = 0;
            bool colors = false;
            foreach (Surface s in b.Surfaces)
            {
                count += s.Positions.Count;
                colors |= s.Colors.Count > 0;
            }
            var pos = new List<Vector3>(count);
            var nrm = new List<Vector3>(count);
            var uv = new List<Vector2>(count);
            var col = colors ? new List<Color>(count) : null;
            var mesh = new Mesh { name = "Batch_" + b.Name };
            mesh.indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            var tris = new int[b.Surfaces.Count][];
            for (int si = 0; si < b.Surfaces.Count; si++)
            {
                Surface s = b.Surfaces[si];
                if (s.Colors.Count != 0 && s.Colors.Count != s.Positions.Count)
                    throw new InvalidOperationException("WolfArena: surface " + s.Mat + " of batch " + b.Name
                        + " has colours on some vertices only");
                int from = pos.Count;
                for (int i = 0; i < s.Positions.Count; i++)
                {
                    pos.Add(GodotVec.ToUnity(s.Positions[i]));
                    nrm.Add(GodotVec.ToUnity(s.Normals[i]));
                    uv.Add(new Vector2(s.Uvs[i].x, 1f - s.Uvs[i].y));
                    if (col != null)
                        col.Add(s.Colors.Count > 0 ? s.Colors[i] : Color.white);
                }
                int[] t = new int[s.TriangleCount * 3];
                for (int i = 0; i < t.Length; i++)
                    t[i] = from + (s.Indexed ? s.Indices[i] : i);
                tris[si] = t;
            }
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            if (col != null)
                mesh.SetColors(col);
            mesh.subMeshCount = tris.Length;
            for (int si = 0; si < tris.Length; si++)
                mesh.SetTriangles(tris[si], si, true);
            mesh.RecalculateBounds();
            // SurfaceTool.generate_tangents(): every batch surface has tangents in Godot (its normal maps use them)
            mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            return mesh;
        }

        // ---------------------------------------------------------------- GLB props as MultiMeshes

        /// "Declares a prop set (one MultiMeshInstance3D per mesh part of the file). overrides: {material name
        /// (case-insensitive, exact match first, then "contains"): mat key}. shadow: 0 off, 1 on. colors: per-instance
        /// colours (multiply the albedo of materials that use vertex colours, i.e. "paint" / "barrel_paint")."
        public void SetConfig(string setName, string file, KeyValuePair<string, string>[] overrides, int shadow = 1,
            int layers = 1, bool colors = false)
        {
            if (FindSet(setName) == null)
                sets.Add(new PropSet(setName, file, overrides, shadow, layers, colors));
        }

        /// "Fallback geometry for a set whose GLB is missing, in the prop's own space (origin = the prop's origin)."
        public void SetFallback(string setName, params FallbackPart[] parts) => FindSet(setName).Fallback = parts;

        public void Add(string setName, GodotXform xf) => Add(setName, xf, Color.white);

        public void Add(string setName, GodotXform xf, Color color)
        {
            PropSet s = FindSet(setName) ?? throw new KeyNotFoundException("WolfArena: no prop set " + setName);
            s.Xforms.Add(xf);
            s.Colors.Add(color);
        }

        public PropSet FindSet(string setName)
        {
            for (int i = 0; i < sets.Count; i++)
                if (string.Equals(sets[i].Name, setName, StringComparison.Ordinal))
                    return sets[i];
            return null;
        }

        /// "Mesh parts of a prop GLB: [[Mesh, local Transform3D], ...]; [] when the file is missing." The model glTFast
        /// imported (Resources Art/props/<file>, loaded by name), its mesh nodes in tree order (depth first, as Godot's
        /// find_children), each read into Godot's mesh space: a point p of the imported mesh is Godot's
        /// ToGodot(GlbTurn * p) (GodotSpace.GlbTurn: glTFast's mirror of glTF's X undone), the UVs' V back down the
        /// image, and the triangles in glTFast's order, which is Godot's front-face turn in Godot space. The part's
        /// local transform is its node's place in the model, turned the same way. The meshes must be readable
        /// (glTFast imports them so; GlbImportTests checks it): the map reads them at run time.
        public IReadOnlyList<PropPart> PropParts(string file)
        {
            if (parts.TryGetValue(file, out PropPart[] cached))
                return cached;
            var output = new List<PropPart>();
            GameObject model = Resources.Load<GameObject>(PROPS + file);
            if (model != null)
            {
                foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh mesh = mf.sharedMesh;
                    if (mesh == null)
                        continue;
                    if (!mesh.isReadable)
                        throw new InvalidOperationException("WolfArena: the mesh of " + PROPS + file + "/" + mf.name
                            + " is not readable: the map merges it at run time (reimport the GLB with glTFast's defaults)");
                    MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                    Material[] own = mr != null ? mr.sharedMaterials : Array.Empty<Material>();
                    Vector3[] v = mesh.vertices;
                    Vector3[] n = mesh.normals;
                    Vector2[] uv = mesh.uv;
                    var surfaces = new PartSurface[mesh.subMeshCount];
                    for (int sub = 0; sub < surfaces.Length; sub++)
                    {
                        Material m = sub < own.Length ? own[sub] : null;
                        surfaces[sub] = GlbSurface(mesh, sub, v, n, uv, m, file + "/" + mf.name);
                    }
                    output.Add(new PropPart(mf.name, ModelToGodot(mf.transform.localToWorldMatrix), surfaces));
                }
            }
            PropPart[] list = output.ToArray();
            parts[file] = list;
            return list;
        }

        /// A point or a direction of an imported GLB model in Godot's model space (GodotSpace.GlbTurn, then GodotSpace).
        static Vector3 GlbToGodot(Vector3 p) => GodotVec.ToGodot(GodotSpace.GlbTurn * p);

        /// A node's place in the imported model (its localToWorldMatrix in the prefab) as Godot's Transform3D of the
        /// node in the GLB's scene: the same map, seen through GlbToGodot on both sides.
        static GodotXform ModelToGodot(Matrix4x4 m)
        {
            Vector3 GodotAxis(Vector3 godotAxis) =>
                GlbToGodot(m.MultiplyVector(Quaternion.Inverse(GodotSpace.GlbTurn) * GodotVec.ToUnity(godotAxis)));
            return new GodotXform(GodotBasis.FromColumns(GodotAxis(new Vector3(1f, 0f, 0f)), GodotAxis(new Vector3(0f, 1f, 0f)),
                GodotAxis(new Vector3(0f, 0f, 1f))), GlbToGodot(m.MultiplyPoint3x4(Vector3.zero)));
        }

        static PartSurface GlbSurface(Mesh mesh, int sub, Vector3[] v, Vector3[] n, Vector2[] uv, Material own, string what)
        {
            SubMeshDescriptor sm = mesh.GetSubMesh(sub);
            if (sm.topology != MeshTopology.Triangles)
                throw new InvalidOperationException("WolfArena: " + what + " submesh " + sub + " is not made of triangles");
            if (n.Length != v.Length || uv.Length != v.Length)
                throw new InvalidOperationException("WolfArena: " + what + " needs a normal and a UV per vertex");
            int first = sm.firstVertex, count = sm.vertexCount;
            var s = new PartSurface
            {
                GlbMaterial = own != null ? own.name : "", Own = own, Positions = new Vector3[count], Normals = new Vector3[count],
                Uvs = new Vector2[count],
            };
            for (int k = 0; k < count; k++)
            {
                s.Positions[k] = GlbToGodot(v[first + k]);
                s.Normals[k] = GlbToGodot(n[first + k]);
                s.Uvs[k] = new Vector2(uv[first + k].x, 1f - uv[first + k].y);
            }
            int[] idx = mesh.GetIndices(sub, true);
            s.Indices = new int[idx.Length];
            for (int k = 0; k < idx.Length; k++)
            {
                int i = idx[k] - first;
                if (i < 0 || i >= count)
                    throw new InvalidOperationException("WolfArena: " + what + " submesh " + sub
                        + " uses a vertex of another submesh");
                s.Indices[k] = i;
            }
            return s;
        }

        /// map_kit.gd _override_key: the library key an override gives a GLB material's name (case-insensitive: an
        /// exact name first, then the first key the name contains, in the overrides' order); "" when none does.
        public static string OverrideKey(string mname, KeyValuePair<string, string>[] overrides)
        {
            string low = GStr.ToLower(mname ?? "");
            foreach (KeyValuePair<string, string> o in overrides)
                if (string.Equals(GStr.ToLower(o.Key), low, StringComparison.Ordinal))
                    return o.Value;
            foreach (KeyValuePair<string, string> o in overrides)
                if (low.IndexOf(GStr.ToLower(o.Key), StringComparison.Ordinal) >= 0)
                    return o.Value;
            return "";
        }

        /// map_kit.gd _fallback_mesh: the fallback parts as one mesh with a surface per material key, in the order the
        /// keys first come (SurfaceTool.append_from: each primitive's positions by its transform, its normals by the
        /// basis, which Godot's octahedral normal storage leaves unit length; its indices after the surface's).
        public static PropPart FallbackMesh(FallbackPart[] boxes)
        {
            var order = new List<string>();
            var byMat = new Dictionary<string, (List<Vector3> p, List<Vector3> n, List<Vector2> uv, List<int> idx)>(StringComparer.Ordinal);
            foreach (FallbackPart b in boxes)
            {
                if (!byMat.TryGetValue(b.Mat, out var st))
                {
                    st = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
                    byMat[b.Mat] = st;
                    order.Add(b.Mat);
                }
                List<Vector3> points, normals;
                List<Vector2> uvs;
                List<int> indices;
                GodotXform xf;
                switch (b.Kind)
                {
                    case FallbackKind.Box:
                        new GodotBox { Size = b.Size }.Arrays(out points, out normals, out uvs, out indices);
                        xf = new GodotXform(GodotBasis.Identity, b.Centre);
                        break;
                    case FallbackKind.Cylinder:
                        new GodotCylinder
                        {
                            TopRadius = b.Radius, BottomRadius = b.Radius, Height = b.Length, RadialSegments = 14, Rings = 1,
                        }.Arrays(out points, out normals, out uvs, out indices);
                        GodotBasis basis = GodotBasis.Identity;
                        if (string.Equals(b.Axis, "x", StringComparison.Ordinal))
                            basis = GodotBasis.FromAxisAngle(new Vector3(0f, 0f, 1f), Math.PI * 0.5);     // Vector3.BACK
                        else if (string.Equals(b.Axis, "z", StringComparison.Ordinal))
                            basis = GodotBasis.FromAxisAngle(new Vector3(1f, 0f, 0f), Math.PI * 0.5);     // Vector3.RIGHT
                        xf = new GodotXform(basis, b.Centre);
                        break;
                    default:
                        new GodotSphere { Radius = b.Radius, Height = b.Radius * 2f, RadialSegments = 14, Rings = 7 }
                            .Arrays(out points, out normals, out uvs, out indices);
                        xf = new GodotXform(GodotBasis.FromScale(b.Scale), b.Centre);
                        break;
                }
                int from = st.p.Count;
                for (int i = 0; i < points.Count; i++)
                {
                    st.p.Add(xf * points[i]);
                    st.n.Add((xf.Basis * normals[i]).normalized);
                    st.uv.Add(uvs[i]);
                }
                for (int i = 0; i < indices.Count; i++)
                    st.idx.Add(indices[i] + from);
            }
            var surfaces = new PartSurface[order.Count];
            for (int i = 0; i < surfaces.Length; i++)
            {
                var st = byMat[order[i]];
                surfaces[i] = new PartSurface
                {
                    Key = order[i], Positions = st.p.ToArray(), Normals = st.n.ToArray(), Uvs = st.uv.ToArray(),
                    Indices = st.idx.ToArray(),
                };
            }
            return new PropPart("", GodotXform.Identity, surfaces);
        }

        /// "Builds all declared prop sets under parent. Returns set name -> Array of MultiMeshInstance3D." A set with
        /// placements draws each part of its GLB (or, when the file is missing, its fallback mesh) as one GameObject
        /// "Props_<set>" with a MeshRenderer: one mesh with every placement's copy of the part (SetMesh), a material per
        /// surface (the override's key, or the GLB's own material), on the Unity layer of the set's Godot visual layers
        /// (the walls' materials the ones the sun leaves out, as the batches'), casting shadows when the set's shadow
        /// is 1.
        public Dictionary<string, MeshRenderer[]> BuildSets(Transform parent)
        {
            var output = new Dictionary<string, MeshRenderer[]>(StringComparer.Ordinal);
            foreach (PropSet s in sets)
            {
                if (s.Xforms.Count == 0)
                    continue;
                IReadOnlyList<PropPart> drawn = PropParts(s.File);
                if (drawn.Count == 0)
                {
                    if (s.Fallback.Length == 0)
                        continue;
                    drawn = new[] { FallbackMesh(s.Fallback) };
                }
                if (!MapStyle.Current.CrateBraces && string.Equals(s.Name, "crate", StringComparison.Ordinal))
                {
                    var straight = new PropPart[drawn.Count];
                    for (int pi = 0; pi < straight.Length; pi++)
                        straight[pi] = Straight(drawn[pi]);
                    drawn = straight;
                }
                int layer = UnityLayer(s.Layers);
                bool sunLit = SunReaches(layer), fillLit = FillReaches(layer);
                var nodes = new MeshRenderer[drawn.Count];
                for (int pi = 0; pi < drawn.Count; pi++)
                {
                    PropPart part = drawn[pi];
                    var mats = new Material[part.Surfaces.Length];
                    bool colors = s.ColorsOn, prop = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        PartSurface ps = part.Surfaces[i];
                        string key = ps.Key ?? OverrideKey(ps.GlbMaterial, s.Overrides);
                        if (key.Length == 0)
                        {
                            mats[i] = ps.Own;
                            continue;
                        }
                        mats[i] = Materials.Get(key, sunLit, fillLit);
                        // a material that reads vertex colours gets white where the set has none (Godot's COLOR)
                        colors |= MapMaterials.ReadsVertexColor(key);
                        prop |= MapMaterials.IsContainer(key);
                    }
                    var go = new GameObject("Props_" + s.Name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                    go.transform.SetParent(parent, false);
                    go.GetComponent<MeshFilter>().sharedMesh = SetMesh(s, part, colors, prop);
                    var mr = go.GetComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = s.Shadow == 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                    nodes[pi] = mr;
                }
                s.Parts = new PropPart[drawn.Count];
                for (int pi = 0; pi < drawn.Count; pi++)
                    s.Parts[pi] = drawn[pi];
                output[s.Name] = nodes;
            }
            return output;
        }

        /// What the props with a collider are made of, for a bullet that hits one (ImpactGroup: its sound, and what flies off:
        /// Effects.Impact); a set in neither list is concrete, as the floor and the walls are.
        static readonly string[] Steel =
            { "c40", "c20", "copen", "barrel", "forklift", "tank", "column", "door", "bollard", "fire_cabinet" };
        static readonly string[] Wooden = { "crate", "pallet" };

        /// Tells the map's colliders what they are (they have no names of their own): each whose middle lies in a prop of steel or
        /// of wood is put in the group "metal" or "wood" (or within 2 cm of one: two crates on each other have one collider, its
        /// middle where they touch). After BuildSets; `colliders` stand under the map's root.
        public void GroupColliders(IReadOnlyList<BoxCollider> colliders)
        {
            foreach (PropSet s in sets)
            {
                string group = Array.IndexOf(Steel, s.Name) >= 0 ? "metal" : Array.IndexOf(Wooden, s.Name) >= 0 ? "wood" : null;
                if (group == null || s.Parts.Length == 0)
                    continue;
                var low = Vector3.positiveInfinity;
                var high = Vector3.negativeInfinity;
                foreach (PropPart part in s.Parts)
                    foreach (PartSurface surface in part.Surfaces)
                        foreach (Vector3 v in surface.Positions)
                        {
                            Vector3 p = part.Local * v;
                            low = Vector3.Min(low, p);
                            high = Vector3.Max(high, p);
                        }
                foreach (GodotXform placed in s.Xforms)
                {
                    foreach (BoxCollider c in colliders)
                    {
                        Vector3 p = Within(placed, GodotVec.ToGodot(c.transform.localPosition));
                        if (p.x > low.x - 0.02f && p.y > low.y - 0.02f && p.z > low.z - 0.02f
                            && p.x < high.x + 0.02f && p.y < high.y + 0.02f && p.z < high.z + 0.02f)
                            ImpactGroup.Add(c.gameObject, group);
                    }
                }
            }
        }

        /// A point of the map in a placement's own space (a placement turns, leans and scales; its axes stay square).
        static Vector3 Within(GodotXform placed, Vector3 point)
        {
            Vector3 x = placed.Basis.X, y = placed.Basis.Y, z = placed.Basis.Z, d = point - placed.Origin;
            return new Vector3(Vector3.Dot(x, d) / x.sqrMagnitude, Vector3.Dot(y, d) / y.sqrMagnitude, Vector3.Dot(z, d) / z.sqrMagnitude);
        }

        /// A part without the planks that lie slantwise on it (a crate's braces): the triangles with two edges along the part's
        /// own axes stay, as every plank laid straight has them, and the vertices they use.
        static PropPart Straight(PropPart part)
        {
            var surfaces = new PartSurface[part.Surfaces.Length];
            for (int si = 0; si < surfaces.Length; si++)
            {
                PartSurface all = part.Surfaces[si];
                var kept = new List<int>();                      // the vertices that stay, by their number in `all`
                var number = new Dictionary<int, int>();         // ... and their new one
                var indices = new List<int>(all.Indices.Length);
                for (int t = 0; t + 2 < all.Indices.Length; t += 3)
                {
                    Vector3 a = all.Positions[all.Indices[t]], b = all.Positions[all.Indices[t + 1]], c = all.Positions[all.Indices[t + 2]];
                    if ((AlongAnAxis(b - a) ? 1 : 0) + (AlongAnAxis(c - b) ? 1 : 0) + (AlongAnAxis(a - c) ? 1 : 0) < 2)
                        continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int from = all.Indices[t + k];
                        if (!number.TryGetValue(from, out int to))
                        {
                            number[from] = to = kept.Count;
                            kept.Add(from);
                        }
                        indices.Add(to);
                    }
                }
                var s = new PartSurface
                {
                    Key = all.Key, GlbMaterial = all.GlbMaterial, Own = all.Own, Positions = new Vector3[kept.Count],
                    Normals = new Vector3[kept.Count], Uvs = new Vector2[kept.Count], Indices = indices.ToArray(),
                };
                for (int k = 0; k < kept.Count; k++)
                {
                    s.Positions[k] = all.Positions[kept[k]];
                    s.Normals[k] = all.Normals[kept[k]];
                    s.Uvs[k] = all.Uvs[kept[k]];
                }
                surfaces[si] = s;
            }
            return new PropPart(part.Node, part.Local, surfaces);
        }

        /// Whether an edge runs along one of the three axes (within a third of a millimetre).
        public static bool AlongAnAxis(Vector3 edge)
        {
            float x = Mathf.Abs(edge.x), y = Mathf.Abs(edge.y), z = Mathf.Abs(edge.z);
            return x + y + z - Mathf.Max(x, Mathf.Max(y, z)) < 0.0003f;
        }

        /// How far along the view outside a wall bay's windows begin (metres, added to its U): where the bay on their left ends, so
        /// the view goes on from window to window (MapStyle.WindowPicture). By whole bays, which the walls' own picture repeats by.
        public static float AlongTheView(PropSet s, GodotXform placed)
        {
            if (MapStyle.Current.WindowPicture == null || !string.Equals(s.Name, "bay", StringComparison.Ordinal))
                return 0f;
            // (U runs to the right of who looks at the wall: along the bay's own -X)
            double bays = Vector3.Dot(placed.Origin, placed.Basis * Vector3.left) / MapBuilder.BAY;
            int n = (int)Math.Floor(bays + 0.25) % MapMaterials.WINDOW_BAYS;
            return (float)((n < 0 ? n + MapMaterials.WINDOW_BAYS : n) * MapBuilder.BAY);
        }

        /// One part of a set as one Unity mesh: surface by surface (a submesh each), every placement's copy of the
        /// surface one after the other, placed by the placement's transform times the part's local one (Godot's
        /// set_instance_transform(i, xforms[i] * local)) and converted by GodotSpace; normals by the basis. colors: the
        /// placement's colour as every one of its vertices' colour (Godot's instance colour, which multiplies the
        /// vertex colour, white here: the props have none), white without colors_on. prop: the vertex's place and
        /// normal in the part's own space, Godot's axes, in uv1 and uv2 (the container shader's VERTEX and NORMAL). The
        /// CPU copy is dropped in a player (nothing reads it there: the navigation mesh bakes from the colliders).
        static Mesh SetMesh(PropSet s, PropPart part, bool colors, bool prop)
        {
            int n = s.Xforms.Count;
            var xfs = new GodotXform[n];
            for (int i = 0; i < n; i++)
                xfs[i] = s.Xforms[i] * part.Local;
            int count = 0;
            foreach (PartSurface ps in part.Surfaces)
                count += ps.Positions.Length * n;
            var pos = new Vector3[count];
            var nrm = new Vector3[count];
            var uv = new Vector2[count];
            Color32[] col = colors ? new Color32[count] : null;
            Vector3[] propPos = prop ? new Vector3[count] : null;
            Vector3[] propNrm = prop ? new Vector3[count] : null;
            var tris = new int[part.Surfaces.Length][];
            int at = 0;
            for (int si = 0; si < part.Surfaces.Length; si++)
            {
                PartSurface ps = part.Surfaces[si];
                int nv = ps.Positions.Length;
                int[] t = new int[ps.Indices.Length * n];
                int ti = 0;
                for (int i = 0; i < n; i++)
                {
                    GodotXform xf = xfs[i];
                    Color32 c = s.ColorsOn ? (Color32)s.Colors[i] : new Color32(255, 255, 255, 255);
                    float along = AlongTheView(s, s.Xforms[i]);
                    for (int k = 0; k < nv; k++)
                    {
                        pos[at + k] = GodotVec.ToUnity(xf * ps.Positions[k]);
                        nrm[at + k] = GodotVec.ToUnity((xf.Basis * ps.Normals[k]).normalized);
                        uv[at + k] = new Vector2(ps.Uvs[k].x + along, 1f - ps.Uvs[k].y);
                        if (col != null)
                            col[at + k] = c;
                        if (prop)
                        {
                            propPos[at + k] = ps.Positions[k];
                            propNrm[at + k] = ps.Normals[k];
                        }
                    }
                    foreach (int idx in ps.Indices)
                        t[ti++] = at + idx;
                    at += nv;
                }
                tris[si] = t;
            }
            var mesh = new Mesh { name = "Props_" + s.Name };
            mesh.indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            if (col != null)
                mesh.SetColors(col);
            if (prop)
            {
                mesh.SetUVs(1, propPos);
                mesh.SetUVs(2, propNrm);
            }
            mesh.subMeshCount = tris.Length;
            for (int si = 0; si < tris.Length; si++)
                mesh.SetTriangles(tris[si], si, true);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(!Application.isEditor);
            return mesh;
        }
    }

    /// Godot's CylinderMesh as PrimitiveMesh makes it (CylinderMesh::create_mesh_array at Godot 4.7: rows of
    /// radial_segments + 1 vertices from the top down, then the caps' fans), without UV2. Ported from the Godot Engine
    /// (scene/resources/3d/primitive_meshes.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors (see
    /// AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
    /// (Assets/WolfArena/Licences.txt, "Godot Engine").
    public sealed class GodotCylinder
    {
        public float TopRadius = 0.5f, BottomRadius = 0.5f, Height = 2f;
        public int RadialSegments = 64, Rings = 4;
        public bool CapTop = true, CapBottom = true;

        public void Arrays(out List<Vector3> points, out List<Vector3> normals, out List<Vector2> uvs, out List<int> indices)
        {
            points = new List<Vector3>();
            normals = new List<Vector3>();
            uvs = new List<Vector2>();
            indices = new List<int>();
            int point = 0, thisrow = 0, prevrow = 0;
            float sideNormalY = (BottomRadius - TopRadius) / Height;
            for (int j = 0; j <= Rings + 1; j++)
            {
                float v = j;
                v /= Rings + 1;
                float radius = TopRadius + (BottomRadius - TopRadius) * v;
                float y = Height * v;
                y = Height * 0.5f - y;
                for (int i = 0; i <= RadialSegments; i++)
                {
                    float u = i;
                    u /= RadialSegments;
                    float x = (float)Math.Sin(u * Math.PI * 2.0);
                    float z = (float)Math.Cos(u * Math.PI * 2.0);
                    points.Add(new Vector3(x * radius, y, z * radius));
                    normals.Add(new Vector3(x, sideNormalY, z).normalized);
                    uvs.Add(new Vector2(u, v * 0.5f));
                    point++;
                    if (i > 0 && j > 0)
                    {
                        indices.Add(prevrow + i - 1);
                        indices.Add(prevrow + i);
                        indices.Add(thisrow + i - 1);
                        indices.Add(prevrow + i);
                        indices.Add(thisrow + i);
                        indices.Add(thisrow + i - 1);
                    }
                }
                prevrow = thisrow;
                thisrow = point;
            }
            if (CapTop && TopRadius > 0f)
                Cap(points, normals, uvs, indices, ref point, Height * 0.5f, TopRadius, true);
            if (CapBottom && BottomRadius > 0f)
                Cap(points, normals, uvs, indices, ref point, Height * -0.5f, BottomRadius, false);
        }

        void Cap(List<Vector3> points, List<Vector3> normals, List<Vector2> uvs, List<int> indices, ref int point, float y,
            float radius, bool top)
        {
            int thisrow = point;
            points.Add(new Vector3(0f, y, 0f));
            normals.Add(new Vector3(0f, top ? 1f : -1f, 0f));
            uvs.Add(top ? new Vector2(0.25f, 0.75f) : new Vector2(0.75f, 0.75f));
            point++;
            for (int i = 0; i <= RadialSegments; i++)
            {
                float r = i;
                r /= RadialSegments;
                float x = (float)Math.Sin(r * Math.PI * 2.0);
                float z = (float)Math.Cos(r * Math.PI * 2.0);
                float u = top ? (x + 1f) * 0.25f : 0.5f + (x + 1f) * 0.25f;
                float v = top ? 0.5f + (z + 1f) * 0.25f : 1f - (z + 1f) * 0.25f;
                points.Add(new Vector3(x * radius, y, z * radius));
                normals.Add(new Vector3(0f, top ? 1f : -1f, 0f));
                uvs.Add(new Vector2(u, v));
                point++;
                if (i > 0)
                {
                    indices.Add(thisrow);
                    indices.Add(top ? point - 1 : point - 2);
                    indices.Add(top ? point - 2 : point - 1);
                }
            }
        }
    }

    /// Godot's BoxMesh as PrimitiveMesh makes it without subdivisions (BoxMesh::create_mesh_array at Godot 4.7 with
    /// subdivide_width / height / depth 0, as map_kit.gd's fallback boxes): the front and back faces, then right and
    /// left, then top and bottom, each pair's two rows of vertices interleaved, the UVs on Godot's 3 x 2 box layout;
    /// without UV2. Ported from the Godot Engine (scene/resources/3d/primitive_meshes.cpp), MIT: Copyright (c)
    /// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.
    /// The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
    public sealed class GodotBox
    {
        public Vector3 Size = Vector3.one;

        public void Arrays(out List<Vector3> points, out List<Vector3> normals, out List<Vector2> uvs, out List<int> indices)
        {
            var p = new List<Vector3>(24);
            var n = new List<Vector3>(24);
            var t = new List<Vector2>(24);
            var idx = new List<int>(36);
            float onethird = 1f / 3f, twothirds = 2f / 3f;
            Vector3 start = Size * -0.5f;
            int point = 0;
            // front + back
            float y = start.y;
            int thisrow = point, prevrow = 0;
            for (int j = 0; j <= 1; j++)
            {
                float v = j / 2f;
                float x = start.x;
                for (int i = 0; i <= 1; i++)
                {
                    float u = (float)(i / 3.0);
                    Add(p, n, t, new Vector3(x, -y, -start.z), new Vector3(0f, 0f, 1f), new Vector2(u, v));
                    Add(p, n, t, new Vector3(-x, -y, start.z), new Vector3(0f, 0f, -1f), new Vector2(twothirds + u, v));
                    point += 2;
                    if (i > 0 && j > 0)
                        Quads(idx, prevrow, thisrow, i * 2);
                    x += Size.x;
                }
                y += Size.y;
                prevrow = thisrow;
                thisrow = point;
            }
            // left + right
            y = start.y;
            thisrow = point;
            prevrow = 0;
            for (int j = 0; j <= 1; j++)
            {
                float v = j / 2f;
                float z = start.z;
                for (int i = 0; i <= 1; i++)
                {
                    float u = (float)(i / 3.0);
                    Add(p, n, t, new Vector3(-start.x, -y, -z), new Vector3(1f, 0f, 0f), new Vector2(onethird + u, v));
                    Add(p, n, t, new Vector3(start.x, -y, z), new Vector3(-1f, 0f, 0f), new Vector2(u, 0.5f + v));
                    point += 2;
                    if (i > 0 && j > 0)
                        Quads(idx, prevrow, thisrow, i * 2);
                    z += Size.z;
                }
                y += Size.y;
                prevrow = thisrow;
                thisrow = point;
            }
            // top + bottom
            float zz = start.z;
            thisrow = point;
            prevrow = 0;
            for (int j = 0; j <= 1; j++)
            {
                float v = j / 2f;
                float x = start.x;
                for (int i = 0; i <= 1; i++)
                {
                    float u = (float)(i / 3.0);
                    Add(p, n, t, new Vector3(-x, -start.y, -zz), new Vector3(0f, 1f, 0f), new Vector2(onethird + u, 0.5f + v));
                    Add(p, n, t, new Vector3(x, start.y, -zz), new Vector3(0f, -1f, 0f), new Vector2(twothirds + u, 0.5f + v));
                    point += 2;
                    if (i > 0 && j > 0)
                        Quads(idx, prevrow, thisrow, i * 2);
                    x += Size.x;
                }
                zz += Size.z;
                prevrow = thisrow;
                thisrow = point;
            }
            points = p;
            normals = n;
            uvs = t;
            indices = idx;
        }

        static void Add(List<Vector3> p, List<Vector3> n, List<Vector2> t, Vector3 point, Vector3 normal, Vector2 uv)
        {
            p.Add(point);
            n.Add(normal);
            t.Add(uv);
        }

        // the two faces of a pair between the rows: the first face's quad on the even vertices, the second's on the odd
        static void Quads(List<int> idx, int prevrow, int thisrow, int i2)
        {
            idx.Add(prevrow + i2 - 2);
            idx.Add(prevrow + i2);
            idx.Add(thisrow + i2 - 2);
            idx.Add(prevrow + i2);
            idx.Add(thisrow + i2);
            idx.Add(thisrow + i2 - 2);
            idx.Add(prevrow + i2 - 1);
            idx.Add(prevrow + i2 + 1);
            idx.Add(thisrow + i2 - 1);
            idx.Add(prevrow + i2 + 1);
            idx.Add(thisrow + i2 + 1);
            idx.Add(thisrow + i2 - 1);
        }
    }

    /// Godot's SphereMesh as PrimitiveMesh makes it (SphereMesh::create_mesh_array at Godot 4.7, not a hemisphere):
    /// rings + 2 rows of radial_segments + 1 vertices from the top pole down, the last row and the last column closed
    /// exactly (w 0, y -1; x 0, z 1), normals of the ellipsoid of radius x height / 2; without UV2. Ported from the
    /// Godot Engine (scene/resources/3d/primitive_meshes.cpp), MIT: Copyright (c) 2014-present Godot Engine
    /// contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the
    /// game (Assets/WolfArena/Licences.txt, "Godot Engine").
    public sealed class GodotSphere
    {
        public float Radius = 0.5f, Height = 1f;
        public int RadialSegments = 64, Rings = 32;

        public void Arrays(out List<Vector3> points, out List<Vector3> normals, out List<Vector2> uvs, out List<int> indices)
        {
            points = new List<Vector3>();
            normals = new List<Vector3>();
            uvs = new List<Vector2>();
            indices = new List<int>();
            float scale = Height * 0.5f;
            int point = 0, thisrow = 0, prevrow = 0;
            for (int j = 0; j <= Rings + 1; j++)
            {
                float v = j;
                v /= Rings + 1;
                float w, y;
                if (j == Rings + 1)
                {
                    w = 0f;
                    y = -1f;
                }
                else
                {
                    w = (float)Math.Sin(Math.PI * v);
                    y = (float)Math.Cos(Math.PI * v);
                }
                for (int i = 0; i <= RadialSegments; i++)
                {
                    float u = i;
                    u /= RadialSegments;
                    float x, z;
                    if (i == RadialSegments)
                    {
                        x = 0f;
                        z = 1f;
                    }
                    else
                    {
                        x = (float)Math.Sin(u * Math.PI * 2.0);
                        z = (float)Math.Cos(u * Math.PI * 2.0);
                    }
                    points.Add(new Vector3(x * Radius * w, y * scale, z * Radius * w));
                    normals.Add(new Vector3(x * w * scale, Radius * y, z * w * scale).normalized);
                    uvs.Add(new Vector2(u, v));
                    point++;
                    if (i > 0 && j > 0)
                    {
                        indices.Add(prevrow + i - 1);
                        indices.Add(prevrow + i);
                        indices.Add(thisrow + i - 1);
                        indices.Add(prevrow + i);
                        indices.Add(thisrow + i);
                        indices.Add(thisrow + i - 1);
                    }
                }
                prevrow = thisrow;
                thisrow = point;
            }
        }
    }
}
