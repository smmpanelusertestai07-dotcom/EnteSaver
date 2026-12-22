// Looks lane: the simpler meshes of the fighters, made at import. A small text file beside a character's GLB, named after it
// ("hero_75_far.detail" beside hero_75.glb), is imported as the levels of detail of that GLB's skinned meshes
// (CharacterDetail): for every surface the lists of triangles Godot's import would make (MeshDetail), as far as a fighter
// can ever be off its mesh on a phone (REACH). A new body needs only its own .detail file. The import reads nothing but
// the GLB and gives the same levels every time; a change of MeshDetail bumps VERSION, a change of the GLB imports its
// .detail again (a dependency on its artifact).
// Unity's own MeshLodUtility is not used: its Editor dies on one of the outfits (NEON's jacket), and its levels are not
// the ones the Godot game draws.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using WolfArena.Game;

namespace WolfArena.EditorTools
{
    [ScriptedImporter(VERSION, "detail")]
    public sealed class BodyLods : ScriptedImporter
    {
        const int VERSION = 1;

        /// <summary>The file's name after its GLB's.</summary>
        public const string Suffix = "_far.detail";

        /// <summary>
        /// Levels further off than this (metres) are left out: no fighter is far enough for them. The map's diagonal is
        /// 60 m; at the smallest window (1280 wide) and the largest bias a body there may be off by 0.24 m.
        /// </summary>
        public const float REACH = 0.25f;

        /// <summary>The GLB a .detail file is for.</summary>
        public static string GlbOf(string path) => path.Substring(0, path.Length - Suffix.Length) + ".glb";

        static string[] GatherDependenciesFromSourceFile(string path) =>
            path.EndsWith(Suffix, StringComparison.Ordinal) ? new[] { GlbOf(path) } : Array.Empty<string>();

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var detail = ScriptableObject.CreateInstance<CharacterDetail>();
            detail.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            ctx.AddObjectToAsset("detail", detail);
            ctx.SetMainObject(detail);
            if (!ctx.assetPath.EndsWith(Suffix, StringComparison.Ordinal))
            {
                ctx.LogImportError("BodyLods: " + ctx.assetPath + " must be named <a GLB's name>" + Suffix);
                return;
            }
            string glb = GlbOf(ctx.assetPath);
            ctx.DependsOnArtifact(glb);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
            if (model == null)
            {
                ctx.LogImportError("BodyLods: no " + glb + " for " + ctx.assetPath);
                return;
            }
            detail.Surfaces = Make(model).ToArray();
        }

        /// <summary>The levels of every surface of a model's skinned meshes.</summary>
        public static List<CharacterDetail.Surface> Make(GameObject model)
        {
            var surfaces = new List<CharacterDetail.Surface>();
            foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = r.sharedMesh;
                if (mesh == null || mesh.vertexCount > ushort.MaxValue)
                    continue;
                Vector3[] positions = mesh.vertices, normals = mesh.normals;
                Vector2[] uvs = mesh.uv;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles)
                        continue;
                    // each surface on its own vertices, as Godot has them: how far a level is off is measured by the
                    // surface's own size (Unity keeps a mesh's surfaces, the head's and the hair's, in one list)
                    int[] indices = mesh.GetIndices(s);
                    var used = new List<int>();
                    var number = new Dictionary<int, int>();
                    for (int i = 0; i < indices.Length; i++)
                    {
                        if (!number.TryGetValue(indices[i], out int n))
                        {
                            number[indices[i]] = n = used.Count;
                            used.Add(indices[i]);
                        }
                        indices[i] = n;
                    }
                    var levels = new List<CharacterDetail.Level>();
                    foreach (MeshDetail.Level l in MeshDetail.Levels(Numbers(positions, used), Numbers(normals, used),
                        uvs.Length > 0 ? Numbers(uvs, used) : null, indices))
                        if (l.EdgeLength <= REACH)
                            levels.Add(new CharacterDetail.Level { Edge = l.EdgeLength, Indices = Array.ConvertAll(l.Indices, i => (ushort)used[i]) });
                    surfaces.Add(new CharacterDetail.Surface { Mesh = r.name, Submesh = s, Levels = levels.ToArray() });
                }
            }
            return surfaces;
        }

        static float[] Numbers(Vector3[] list, List<int> used)
        {
            var n = new float[used.Count * 3];
            for (int i = 0; i < used.Count; i++)
            {
                n[i * 3] = list[used[i]].x;
                n[i * 3 + 1] = list[used[i]].y;
                n[i * 3 + 2] = list[used[i]].z;
            }
            return n;
        }

        static float[] Numbers(Vector2[] list, List<int> used)
        {
            var n = new float[used.Count * 2];
            for (int i = 0; i < used.Count; i++)
            {
                n[i * 2] = list[used[i]].x;
                n[i * 2 + 1] = list[used[i]].y;
            }
            return n;
        }
    }
}
