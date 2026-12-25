// Looks lane: a far fighter drawn with fewer triangles (scripts/bundle_body.gd FAR_LOD_BIAS, lod_bias_for, update_detail; the
// levels of detail Godot's import makes and its renderer picks). Each look has its simpler meshes, made once, the first
// time another fighter wears it: the triangle lists come from the import (CharacterDetail, BodyLods), the vertices are the
// full mesh's own, only the ones a level uses (skinning runs on the CPU, vertex by vertex), so places, skin weights, bones,
// materials and the outline's hull are what they were. Each frame the model picks one by Godot's numbers (FarDetail: the
// distance from the camera to the fighter's box, the view's width, the body's bias on LOW and MEDIUM), for the shadow too,
// as Godot. A body has its GLB's levels; an outfit of character.glb is one mesh of all its pieces, so it has a mesh per
// step (FarDetail.OutfitSteps), each piece at the coarsest level that is no further off.
// On LOW each point of a far fighter follows two bones, not four, which is less work for the processor; near him that would
// tear coats and shirts open (FarDetail.TwoBones). The level itself allows four (ProjectSetup): a level's number is a limit no
// renderer can go over.
// Only another fighter's model: the player's own is a few metres from the camera, and the lobby's, the line-up's, the
// wardrobe's and the warm-up's are looked at closely; they always draw the full mesh. The hit zones follow the bones, the
// soles are the full mesh's: neither sees a level.
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using WolfArena.Core;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.Online;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>Far fighters drawn simpler: false draws every one in full (what the bench compares with).</summary>
        public static bool DetailEnabled { get; set; } = true;

        /// <summary>The camera the fighters are drawn by: the scene's main one, unless a test sets its own.</summary>
        public static Camera DetailCamera { get; set; }

        /// <summary>What the model draws: 0 the full mesh of its look, 1 and up its simpler ones, finest first.</summary>
        public int Detail { get; private set; }

        /// <summary>His points follow two bones now instead of four: another fighter far off, on LOW (FarDetail.TwoBones).</summary>
        public bool TwoBones { get; private set; }

        /// <summary>How many simpler meshes the look worn has (made with the first other fighter that wears it).</summary>
        public int DetailLevels => look?.Far != null ? look.Far.Length : 0;

        /// <summary>One of the look's simpler meshes (1: the finest).</summary>
        public Mesh FarMesh(int level) => look.Far[level - 1];

        // one piece's surface in an outfit's mesh
        struct Part
        {
            public string Name;             // its node in character.glb
            public Mesh Mesh;
            public int Submesh, BaseVertex, Surface;
            public bool Hull;
        }

        Bounds poseBox;                     // the renderer's box (Wear), set again with each mesh

        // whose model it is, looked up when its parent changes
        Transform holder;
        FighterBase fighter;
        OnlineFighters online;

        // the view the fighters are drawn in, looked up once a frame for all of them
        static int eyeFrame = -1;
        static bool eyeOpen;
        static Vector3 eyeAt;
        static double eyeWidth;             // how wide it is a metre ahead (m)
        static int eyePixels, eyeGraphics;

        /// <summary>bundle_body.gd lod_bias_for's question: is this the model of a fighter other than the player's own?</summary>
        public bool AnotherFighters()
        {
            Transform parent = transform.parent;
            if (!ReferenceEquals(parent, holder))
            {
                holder = parent;
                fighter = parent != null ? parent.GetComponent<FighterBase>() : null;
                online = parent != null && fighter == null ? parent.GetComponentInParent<OnlineFighters>(true) : null;
            }
            if (fighter != null)
                return !(fighter is Player);
            if (online == null)
                return false;
            MatchSession session = online.Arena != null ? online.Arena.Session : null;
            return session == null || session.Client == null || online.PlaceOf(session.Client.View.Slot) != parent;
        }

        static bool OpenEye()
        {
            int frame = Time.frameCount;
            if (eyeFrame == frame && Application.isPlaying)
                return eyeOpen;
            eyeFrame = frame;
            Camera cam = DetailCamera != null ? DetailCamera : Camera.main;
            eyeOpen = cam != null;
            OpenLine(cam);                              // (the line round an enemy: CharacterModel.Line.cs)
            if (!eyeOpen)
                return false;
            eyeAt = cam.transform.position;
            eyeWidth = FarDetail.WidthAtOne(cam.fieldOfView, cam.aspect);
            eyePixels = cam.pixelWidth;
            eyeGraphics = (int)Player.Setting("graphics", 1.0);
            return true;
        }

        /// <summary>
        /// The renderer's pick of a level for this frame, with the body's bias of the graphics level now (update_detail).
        /// LateUpdate runs it; nothing is allocated once the look's meshes are made.
        /// </summary>
        public void UpdateDetail()
        {
            if (look == null)
                return;
            UpdateLine();
            int level = 0;
            bool two = false;
            if (DetailEnabled && AnotherFighters() && OpenEye())
            {
                if (!HasFar(look))
                    MakeFar(look);
                Vector3 d = transform.InverseTransformPoint(eyeAt);     // (a model's scale is 1)
                double away = FarDetail.Distance(d.x, d.y, d.z);
                level = FarDetail.Next(look.FarEdges, FarDetail.Allowed(away, eyeWidth, eyePixels, FarDetail.Bias(look.IsBody, eyeGraphics)), Detail);
                two = FarDetail.TwoBones(away, eyeWidth, eyePixels, eyeGraphics, TwoBones);
            }
            if (two != TwoBones)
            {
                TwoBones = two;
                body.quality = two ? SkinQuality.Bone2 : SkinQuality.Auto;
            }
            if (level == Detail)
                return;
            Detail = level;
            body.sharedMesh = level == 0 ? look.Mesh : look.Far[level - 1];
            body.localBounds = poseBox;
        }

        // ------------------------------------------------------------------ a look's simpler meshes

        // made, and none destroyed since (a test's teardown may have)
        static bool HasFar(Look l)
        {
            if (l.Far == null)
                return false;
            foreach (Mesh m in l.Far)
                if (m == null)
                    return false;
            return true;
        }

        static void FreeFar(Look l)
        {
            if (l.Far == null)
                return;
            foreach (Mesh m in l.Far)
            {
                if (m == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(m);
                else
                    DestroyImmediate(m);
            }
            l.Far = null;
            l.FarEdges = null;
        }

        static void MakeFar(Look l)
        {
            var meshes = new List<Mesh>();
            var edges = new List<float>();
            FrameMarks.Set(FrameMarks.Asset);
            var detail = Resources.Load<CharacterDetail>(l.IsBody ? l.Path + "_far" : GlbPath + "_far");
            if (detail != null)
            {
                using var source = new Vertices(l.Mesh);
                if (l.IsBody)
                {
                    // a body is one surface (LoadBody), its outline the same one drawn again
                    foreach (CharacterDetail.Level level in detail.Surfaces.Length > 0 ? detail.Surfaces[0].Levels : Array.Empty<CharacterDetail.Level>())
                    {
                        meshes.Add(source.Only(l.Mesh.name + " far " + (meshes.Count + 1), new[] { Array.ConvertAll(level.Indices, i => (int)i) }));
                        edges.Add(level.Edge);
                    }
                }
                else
                {
                    foreach (float step in FarDetail.OutfitSteps)
                    {
                        meshes.Add(source.Only(l.Mesh.name + " far " + (meshes.Count + 1), OutfitSurfaces(l, detail, step)));
                        edges.Add(step);
                    }
                }
                Resources.UnloadAsset(detail);
            }
            l.Far = meshes.ToArray();
            l.FarEdges = edges.ToArray();
        }

        // an outfit's surfaces (and its hull, the last) with each piece at its coarsest level no further off than `step`
        static int[][] OutfitSurfaces(Look l, CharacterDetail detail, float step)
        {
            var lists = new List<int>[l.Mesh.subMeshCount];
            for (int s = 0; s < lists.Length; s++)
                lists[s] = new List<int>();
            var full = new List<int>();
            foreach (Part p in l.Parts)
            {
                ushort[] pick = null;
                foreach (CharacterDetail.Level level in detail.Of(p.Name, p.Submesh))
                    if (level.Edge <= step)
                        pick = level.Indices;
                full.Clear();
                if (pick == null)
                    p.Mesh.GetIndices(full, p.Submesh, true);
                int count = pick != null ? pick.Length : full.Count;
                for (int i = 0; i < count; i++)
                {
                    int v = (pick != null ? pick[i] : full[i]) + p.BaseVertex;
                    lists[p.Surface].Add(v);
                    if (p.Hull)
                        lists[l.Surfaces].Add(v);
                }
            }
            return Array.ConvertAll(lists, x => x.ToArray());
        }

        // a mesh's vertices, read once for all its levels
        sealed class Vertices : IDisposable
        {
            readonly Mesh mesh;
            NativeArray<Vector3> positions, normals;
            NativeArray<Vector2> uvs;
            NativeArray<Vector4> tangents;
            readonly NativeArray<byte> perVertex;       // (the mesh's own memory)
            readonly NativeArray<BoneWeight1> weights;
            readonly int[] firstWeight;

            public Vertices(Mesh mesh)
            {
                this.mesh = mesh;
                int count = mesh.vertexCount;
                positions = new NativeArray<Vector3>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                normals = new NativeArray<Vector3>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                uvs = new NativeArray<Vector2>(count, Allocator.TempJob);
                using (Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    data[0].GetVertices(positions);
                    data[0].GetNormals(normals);
                    if (mesh.HasVertexAttribute(VertexAttribute.TexCoord0))
                        data[0].GetUVs(0, uvs);
                    if (mesh.HasVertexAttribute(VertexAttribute.Tangent))
                    {
                        tangents = new NativeArray<Vector4>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                        data[0].GetTangents(tangents);
                    }
                }
                perVertex = mesh.GetBonesPerVertex();
                weights = mesh.GetAllBoneWeights();
                firstWeight = new int[count];
                for (int i = 0, at = 0; i < count && i < perVertex.Length; at += perVertex[i++])
                    firstWeight[i] = at;
            }

            public void Dispose()
            {
                positions.Dispose();
                normals.Dispose();
                uvs.Dispose();
                if (tangents.IsCreated)
                    tangents.Dispose();
            }

            /// <summary>A mesh of these triangles (a list per submesh) on the vertices they use, in the order they use them.</summary>
            public Mesh Only(string name, int[][] surfaces)
            {
                var number = new int[positions.Length];     // a vertex' number here, plus one
                var used = new List<int>();
                int weightCount = 0;
                foreach (int[] list in surfaces)
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        int v = list[i];
                        if (number[v] == 0)
                        {
                            used.Add(v);
                            number[v] = used.Count;
                            weightCount += perVertex[v];
                        }
                        list[i] = number[v] - 1;
                    }
                }
                int count = used.Count;
                var far = new Mesh { name = name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                using (var p = new NativeArray<Vector3>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory))
                using (var n = new NativeArray<Vector3>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory))
                using (var uv = new NativeArray<Vector2>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory))
                using (var bones = new NativeArray<byte>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory))
                using (var ws = new NativeArray<BoneWeight1>(weightCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory))
                {
                    NativeArray<Vector3> pw = p, nw = n;
                    NativeArray<Vector2> uw = uv;
                    NativeArray<byte> bw = bones;
                    NativeArray<BoneWeight1> ww = ws;
                    for (int i = 0, at = 0; i < count; i++)
                    {
                        int v = used[i];
                        pw[i] = positions[v];
                        nw[i] = normals[v];
                        uw[i] = uvs[v];
                        bw[i] = perVertex[v];
                        for (int k = 0; k < perVertex[v]; k++)
                            ww[at++] = weights[firstWeight[v] + k];
                    }
                    far.SetVertices(p);
                    far.SetNormals(n);
                    far.SetUVs(0, uv);
                    far.SetBoneWeights(bones, ws);
                }
                if (tangents.IsCreated)
                {
                    using var t = new NativeArray<Vector4>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                    NativeArray<Vector4> tw = t;
                    for (int i = 0; i < count; i++)
                        tw[i] = tangents[used[i]];
                    far.SetTangents(t);
                }
                far.bindposes = mesh.bindposes;
                far.subMeshCount = surfaces.Length;
                for (int s = 0; s < surfaces.Length; s++)
                    far.SetIndices(surfaces[s], MeshTopology.Triangles, s, false);
                far.bounds = mesh.bounds;
                return far;
            }
        }
    }
}
