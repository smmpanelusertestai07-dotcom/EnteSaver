// A gun's mesh in its parts, for the seconds a hand works at them: the gun without its magazine and its moving part, the
// magazine (or the clip, the shell he has in his hand), and the part (bolt, handle, slide, cylinder, lever). GunLoads names
// them by boxes; a part is every island of the mesh that lies in its box. Made once for a gun model, when it is first put in
// somebody's hands; a gun that is not being loaded is drawn as one mesh, as always.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    /// <summary>The parts of one gun model's mesh: the rest of it in the mesh's own space, the other two in the gun's frame
    /// (null: the gun has none).</summary>
    public sealed class GunParts
    {
        public Mesh Rest, Magazine, Part;
        /// <summary>Triangles of each, and of the whole gun (tests).</summary>
        public int RestCount, MagazineCount, PartCount, Count;

        static readonly Dictionary<Mesh, GunParts> made = new Dictionary<Mesh, GunParts>();

        /// <summary>The parts of `mesh`, whose vertices are at `toGun` in the gun's frame; null when it has none or cannot be read.</summary>
        public static GunParts Of(Mesh mesh, Matrix4x4 toGun, GunLoad load)
        {
            if (mesh == null || load == null)
                return null;
            if (made.TryGetValue(mesh, out GunParts parts))
                return parts;
            parts = mesh.isReadable && mesh.subMeshCount == 1 ? Split(mesh, toGun, load) : null;
            made[mesh] = parts;
            return parts;
        }

        static GunParts Split(Mesh mesh, Matrix4x4 toGun, GunLoad load)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector2[] uv = mesh.uv;
            int[] tri = mesh.triangles;
            // the islands: vertices at the same place are one
            var at = new Dictionary<Vector3, int>(v.Length);
            var one = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                if (!at.TryGetValue(v[i], out int first))
                    at[v[i]] = first = i;
                one[i] = first;
            }
            var up = new int[v.Length];
            for (int i = 0; i < up.Length; i++)
                up[i] = i;
            for (int i = 0; i < tri.Length; i += 3)
            {
                int a = Top(up, one[tri[i]]);
                up[Top(up, one[tri[i + 1]])] = a;
                up[Top(up, one[tri[i + 2]])] = a;
            }
            // which of them lie whole in a box
            var gun = new Vector3[v.Length];
            var inMag = new bool[v.Length];
            var inPart = new bool[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                gun[i] = toGun.MultiplyPoint3x4(v[i]);
                inMag[i] = load.HasMagazine;
                inPart[i] = load.HasPart;
            }
            for (int i = 0; i < v.Length; i++)
            {
                int top = Top(up, one[i]);
                inMag[top] &= Within(gun[i], load.MagMin, load.MagMax);
                inPart[top] &= Within(gun[i], load.PartMin, load.PartMax);
            }
            var rest = new List<int>(tri.Length);
            var mag = new List<int>();
            var part = new List<int>();
            for (int i = 0; i < tri.Length; i += 3)
            {
                int top = Top(up, one[tri[i]]);
                List<int> to = inMag[top] ? mag : inPart[top] ? part : rest;
                to.Add(tri[i]);
                to.Add(tri[i + 1]);
                to.Add(tri[i + 2]);
            }
            var parts = new GunParts { Count = tri.Length / 3, RestCount = rest.Count / 3, MagazineCount = mag.Count / 3, PartCount = part.Count / 3 };
            Vector2 paint = uv.Length > 0 ? uv[mag.Count > 0 ? mag[0] : tri[0]] : Vector2.zero;
            parts.Rest = mag.Count + part.Count > 0 ? Take(mesh.name + "_rest", v, n, uv, rest, Matrix4x4.identity, null, paint) : null;
            parts.Part = part.Count > 0 ? Take(mesh.name + "_part", v, n, uv, part, toGun, null, paint) : null;
            parts.Magazine = mag.Count > 0 || load.HeldSize.x > 0f ? Take(mesh.name + "_magazine", v, n, uv, mag, toGun, load, paint) : null;
            return parts;
        }

        static int Top(int[] up, int i)
        {
            while (up[i] != i)
                i = up[i] = up[up[i]];
            return i;
        }

        // (a tenth of a millimetre over the box: some boxes end exactly where the part ends, and the way into the gun's frame
        // is rounded another way from gun to gun)
        static bool Within(Vector3 p, GVec3 min, GVec3 max) =>
            p.x >= min.x - Edge && p.x <= max.x + Edge && p.y >= min.y - Edge && p.y <= max.y + Edge
            && p.z >= min.z - Edge && p.z <= max.z + Edge;

        const float Edge = 0.0001f;

        // a mesh of these triangles alone, moved by `to`, and with `load` the box he has in his hand besides, painted as the gun
        // is at `paint`
        static Mesh Take(string name, Vector3[] v, Vector3[] n, Vector2[] uv, List<int> tri, Matrix4x4 to, GunLoad load, Vector2 paint)
        {
            var index = new Dictionary<int, int>();
            var vs = new List<Vector3>();
            var ns = new List<Vector3>();
            var uvs = new List<Vector2>();
            var ts = new List<int>(tri.Count + 36);
            foreach (int i in tri)
            {
                if (!index.TryGetValue(i, out int k))
                {
                    index[i] = k = vs.Count;
                    vs.Add(to.MultiplyPoint3x4(v[i]));
                    ns.Add(to.MultiplyVector(i < n.Length ? n[i] : Vector3.up));
                    uvs.Add(i < uv.Length ? uv[i] : paint);
                }
                ts.Add(k);
            }
            if (load != null && load.HeldSize.x > 0f)
                Box(load, paint, vs, ns, uvs, ts);
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.SetVertices(vs);
            m.SetNormals(ns);
            m.SetUVs(0, uvs);
            m.SetTriangles(ts, 0);
            m.RecalculateBounds();
            m.UploadMeshData(!Application.isEditor);
            return m;
        }

        static void Box(GunLoad load, Vector2 paint, List<Vector3> vs, List<Vector3> ns, List<Vector2> uvs, List<int> ts)
        {
            var mid = new Vector3(load.HeldAt.x, load.HeldAt.y, load.HeldAt.z);
            var half = new Vector3(load.HeldSize.x, load.HeldSize.y, load.HeldSize.z) * 0.5f;
            for (int side = 0; side < 6; side++)
            {
                int axis = side >> 1;
                float way = (side & 1) == 0 ? 1f : -1f;
                Vector3 face = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                face[axis] = way;
                a[(axis + 1) % 3] = 1f;
                b[(axis + 2) % 3] = way;
                int first = vs.Count;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = face + a * ((c & 1) == 0 ? -1f : 1f) + b * ((c & 2) == 0 ? -1f : 1f);
                    vs.Add(mid + Vector3.Scale(p, half));
                    ns.Add(face);
                    uvs.Add(paint);
                }
                ts.Add(first);
                ts.Add(first + 1);
                ts.Add(first + 2);
                ts.Add(first + 2);
                ts.Add(first + 1);
                ts.Add(first + 3);
            }
        }
    }
}
