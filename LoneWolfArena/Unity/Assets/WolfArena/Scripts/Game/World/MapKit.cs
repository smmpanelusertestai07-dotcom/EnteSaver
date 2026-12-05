// World lane: scripts/map_kit.gd at the pin 19eeff1 (lanes/world.txt STEP 1d; the prop sets' drawing is STEP 1e).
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
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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

        readonly List<Batch> batches = new List<Batch>();
        readonly List<PropSet> sets = new List<PropSet>();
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
        public void Box(string batch, string matKey, Vector3 size, GodotXform xf, double uvK = 1.0, string[] skip = null)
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
                Quad(batch, matKey, wp, uvs, (xf.Basis * n).normalized);
            }
        }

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
        /// visual layers; the walls' materials are the ones the sun and the fill light leave out (map_builder.gd:
        /// their cull masks skip LAYER_WALLS).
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
                    mats[i] = Materials.Get(b.Surfaces[i].Mat, layer != Game.Layers.Walls);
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

        // ---------------------------------------------------------------- GLB props as MultiMeshes (drawn in STEP 1e)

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
}
