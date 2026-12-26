// shield_wall.gd wall_mesh() (unity/arena STEP 2a): the shield wall's mesh, its SurfaceTool's generate_normals()
// and index() as Godot Engine 4.7.2 runs them, and the normals as its RenderingServer keeps them (16-bit octahedral).
// Godot Engine: Copyright (c) 2014-present Godot Engine contributors; Copyright (c) 2007-2014 Juan Linietsky, Ariel
// Manzur. MIT licence (Licences.txt). Arrays is plain C# in Godot space (right-handed, -Z forward, metres); Shared is
// the Unity mesh made from it.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    /// <summary>
    /// The shield wall's mesh in its own space: its base on y = 0, the middle of the curve at the origin, the ends bending
    /// toward the thrower (Godot's +Z, Unity's -Z): a curved slab, lumpy on its faces, its top and its ends rounded, made
    /// once (shield_wall.gd's static _mesh). Shared lays the bags' picture on it, which Godot's mesh has no place for.
    /// </summary>
    public static class ShieldWallMesh
    {
        // wall_mesh(): columns along the wall, rows up each face, steps over the rounded top; its noise's set-up
        const int Columns = 40;
        const int Rows = 10;
        const int TopSteps = 7;
        const int NoiseSeed = 11;
        const float NoiseFrequency = 1.1f;
        const int NoiseOctaves = 3;

        /// <summary>m: what one tile of the bags' picture covers, along the wall (2 bags) and up it (4 rows of them).</summary>
        public const double BAGS_ALONG = 1.24;
        public const double BAGS_UP = 0.96;

        /// <summary>The ring of points round the slab at each column (up the front, over the top, down the back).</summary>
        public const int Ring = 2 * Rows + TopSteps + 1;

        /// <summary>The triangles' corners: a quad (two triangles) between each two columns at each step of the ring.</summary>
        public const int IndexCount = Columns * (Ring - 1) * 6;

        static Mesh shared;

        /// <summary>wall_mesh()'s FastNoiseLite as it sets it up (seed 11, frequency 1.1, 3 octaves; the rest Godot's defaults).</summary>
        public static FastNoiseLite NewNoise() =>
            new FastNoiseLite { Seed = NoiseSeed, Frequency = NoiseFrequency, FractalOctaves = NoiseOctaves };

        /// <summary>
        /// wall_mesh() as Godot commits it, in the wall's space (Godot's): its vertices, their normals and the triangles'
        /// corners (three indices a triangle, clockwise seen from outside: Godot's front faces, and Unity's once the
        /// points are in Unity space). The SurfaceTool takes the vertices and the triangles as wall_mesh() adds them;
        /// generate_normals() then lays the triangles out one vertex a corner, sums each triangle's unit normal into
        /// every corner at the same place (bit for bit), and index() merges the corners that are the same again, in the
        /// order they come: the ends of the wall, where every point of the ring meets, are one vertex each. The normals
        /// are as the mesh keeps them (OctahedralKept). New arrays each call.
        /// </summary>
        public static void Arrays(out GVec3[] vertices, out GVec3[] normals, out int[] index) =>
            Arrays(out vertices, out normals, out index, out _);

        // The same, and where on the slab each vertex lies: x metres along the curve from the wall's -X end, y metres up its
        // nearer face (over the top's middle the way goes down again, so that both faces stand upright).
        static void Arrays(out GVec3[] vertices, out GVec3[] normals, out int[] index, out Vector2[] onSlab)
        {
            FastNoiseLite noise = NewNoise();
            const int nu = Columns, nf = Rows, nc = TopSteps, ring = Ring;
            const int back = nf + (int)(nc * 0.5);        // the ring's points past the top's middle are on the back
            var verts = new GVec3[(nu + 1) * ring];
            var places = new Vector2[verts.Length];
            double sizeX = ShieldWall.SIZE.x, sizeY = ShieldWall.SIZE.y;
            for (int i = 0; i <= nu; i++)
            {
                double u = (double)i / nu;
                double s = (u - 0.5) * sizeX;                           // along the curve
                double e = Math.Min(u, 1.0 - u) * sizeX;                // from the nearer end
                double roundEnd = Clamp(e / 0.55, 0.0, 1.0);
                double open = 1.0 - roundEnd;                           // pow(1.0 - round_end, 2.0): exact as a product
                double top = sizeY * (0.95 + 0.05 * noise.GetNoise1D((float)(s * 2.3))) * Math.Sqrt(1.0 - open * open);
                double t = ShieldWall.THICK * Math.Sqrt(roundEnd) * (1.0 + 0.12 * noise.GetNoise1D((float)(s * 3.1 + 40.0)));
                double faceTop = Math.Max(top - t * 0.5, 0.0);
                for (int j = 0; j < ring; j++)
                {
                    double y, z;                                        // z: + toward the thrower
                    float outX, outY;                                   // outward (z, y) for the lumps (a Vector2)
                    if (j <= nf)
                    {
                        y = faceTop * j / nf;
                        z = t * 0.5;
                        outX = 1f;
                        outY = 0f;
                    }
                    else if (j < nf + nc)
                    {
                        double a = Math.PI * (j - nf) / nc;
                        y = faceTop + t * 0.5 * Math.Sin(a);
                        z = t * 0.5 * Math.Cos(a);
                        outX = (float)Math.Cos(a);
                        outY = (float)Math.Sin(a);
                    }
                    else
                    {
                        y = faceTop * (ring - 1 - j) / nf;
                        z = -t * 0.5;
                        outX = -1f;
                        outY = 0f;
                    }
                    // Lumps, none at the ground line or the very ends (they stay closed).
                    double keep = Clamp(y / 0.25, 0.0, 1.0) * roundEnd;
                    double bump = noise.GetNoise3D((float)(s * 1.6), (float)(y * 1.6), (float)(z * 4.0 + (j > back ? 7.0 : 0.0)));
                    z += outX * ShieldWall.LUMP * bump * keep;
                    y += outY * ShieldWall.LUMP * bump * keep;
                    double phi = s / ShieldWall.BEND;
                    verts[i * ring + j] = new GVec3((float)((ShieldWall.BEND - z) * Math.Sin(phi)), (float)y,
                        (float)(ShieldWall.BEND - (ShieldWall.BEND - z) * Math.Cos(phi)));
                    double up = j <= nf ? faceTop * j / nf
                        : j < nf + nc ? faceTop + t * 0.5 * Math.PI * Math.Min(j - nf, nf + nc - j) / nc
                        : faceTop * (ring - 1 - j) / nf;
                    places[i * ring + j] = new Vector2((float)(s + sizeX * 0.5), (float)up);
                }
            }
            // The triangles, clockwise seen from outside (Godot's front faces), laid out a vertex a corner (deindex).
            var corners = new GVec3[IndexCount];
            var from = new int[IndexCount];
            int n = 0;
            for (int i = 0; i < nu; i++)
            {
                for (int j = 0; j < ring - 1; j++)
                {
                    int a = i * ring + j;
                    int b = (i + 1) * ring + j;
                    from[n++] = a;
                    from[n++] = a + 1;
                    from[n++] = b;
                    from[n++] = a + 1;
                    from[n++] = b + 1;
                    from[n++] = b;
                }
            }
            for (int k = 0; k < corners.Length; k++)
                corners[k] = verts[from[k]];
            // generate_normals(): each triangle's Plane(v0, v1, v2).normal summed at its corners' places
            var sums = new Dictionary<(int, int, int), GVec3>();
            for (int k = 0; k < corners.Length; k += 3)
            {
                GVec3 p0 = corners[k], p1 = corners[k + 1], p2 = corners[k + 2];
                GVec3 normal = Normalized(Cross(Sub(p0, p2), Sub(p0, p1)));
                for (int c = 0; c < 3; c++)
                {
                    var key = Bits(corners[k + c]);
                    sums[key] = sums.TryGetValue(key, out GVec3 sum)
                        ? new GVec3(sum.x + normal.x, sum.y + normal.y, sum.z + normal.z)
                        : normal;
                }
            }
            // index(): the corners that are the same vertex (place and normal, bit for bit) become one, in order
            var slots = new Dictionary<(int, int, int, int, int, int), int>();
            var outVerts = new List<GVec3>();
            var outNormals = new List<GVec3>();
            var outPlaces = new List<Vector2>();
            index = new int[corners.Length];
            for (int k = 0; k < corners.Length; k++)
            {
                GVec3 p = corners[k];
                GVec3 normal = Normalized(sums[Bits(p)]);
                var (px, py, pz) = Bits(p);
                var (nx, ny, nz) = Bits(normal);
                var key = (px, py, pz, nx, ny, nz);
                if (!slots.TryGetValue(key, out int slot))
                {
                    slot = outVerts.Count;
                    slots.Add(key, slot);
                    outVerts.Add(p);
                    outNormals.Add(normal);
                    outPlaces.Add(places[from[k]]);
                }
                index[k] = slot;
            }
            vertices = outVerts.ToArray();
            normals = outNormals.ToArray();
            onSlab = outPlaces.ToArray();
            // commit(): the RenderingServer keeps each normal in 16-bit octahedral form, which the GPU draws with (and
            // surface_get_arrays gives back)
            for (int k = 0; k < normals.Length; k++)
                normals[k] = OctahedralKept(normals[k]);
        }

        /// <summary>
        /// A unit normal as Godot's mesh keeps it: Vector3.octahedron_encode() in two 16-bit numbers (RenderingServer
        /// _surface_set_data: each times 65535, clamped, cut to a whole number), read back as v / 65535.0 and
        /// Vector3.octahedron_decode() (normalized). Within 1e-4 of the normal.
        /// </summary>
        public static GVec3 OctahedralKept(GVec3 v)
        {
            float k = MathF.Abs(v.x) + MathF.Abs(v.y) + MathF.Abs(v.z);
            float nx = v.x / k, ny = v.y / k, nz = v.z / k;
            float ox, oy;
            if (nz >= 0f)
            {
                ox = nx;
                oy = ny;
            }
            else
            {
                ox = (1f - MathF.Abs(ny)) * (nx >= 0f ? 1f : -1f);
                oy = (1f - MathF.Abs(nx)) * (ny >= 0f ? 1f : -1f);
            }
            ox = ox * 0.5f + 0.5f;
            oy = oy * 0.5f + 0.5f;
            ushort qx = (ushort)Clamp16(ox * 65535f);
            ushort qy = (ushort)Clamp16(oy * 65535f);
            float fx = (float)(qx / 65535.0) * 2f - 1f;
            float fy = (float)(qy / 65535.0) * 2f - 1f;
            float x = fx, y = fy, z = 1f - MathF.Abs(fx) - MathF.Abs(fy);
            float t = -z < 0f ? 0f : -z > 1f ? 1f : -z;
            x += x >= 0f ? -t : t;
            y += y >= 0f ? -t : t;
            return Normalized(new GVec3(x, y, z));
        }

        /// <summary>
        /// The wall's mesh as Unity draws it, made once and shared by every wall (shield_wall.gd's static _mesh): Arrays
        /// in Unity space (each point and normal through GodotSpace; the corners in the same order, which the mirror
        /// keeps clockwise on the screen, Unity's front faces as Godot's), and the bags' picture laid on it: BAGS_ALONG and
        /// BAGS_UP metres a tile, its rows level, upright on both faces.
        /// </summary>
        public static Mesh Shared
        {
            get
            {
                if (shared != null)
                    return shared;
                Arrays(out GVec3[] vertices, out GVec3[] normals, out int[] index, out Vector2[] onSlab);
                var points = new Vector3[vertices.Length];
                var facing = new Vector3[normals.Length];
                var picture = new Vector2[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    points[i] = GodotSpace.ToUnity(vertices[i]);
                    facing[i] = GodotSpace.ToUnity(normals[i]);
                    picture[i] = new Vector2((float)(onSlab[i].x / BAGS_ALONG), (float)(onSlab[i].y / BAGS_UP));
                }
                shared = new Mesh { name = "ShieldWall" };
                shared.SetVertices(points);
                shared.SetNormals(facing);
                shared.SetUVs(0, picture);
                shared.SetTriangles(index, 0, true);
                return shared;
            }
        }

        /// <summary>m: how far the dark on the floor reaches out from the bags, and how far over the floor it lies.</summary>
        public const double FOOT_REACH = 0.4;
        public const double FOOT_UP = 0.012;

        /// <summary>How dark the floor is beside the bags, 0 .. 1 (a wooden box's: MapBuilder's Ao).</summary>
        public const float FOOT_DARK = 0.75f;

        static Mesh foot;

        /// <summary>
        /// The dark on the floor round the wall's foot (the game's own: Tools/ported_from/own_look.txt), in the wall's space
        /// (Unity's), made once and shared by every wall: a flat strip along both faces and round both ends, in which the soft dark
        /// cell of the map's decal picture lies as MapBuilder's Ao lays it round a box, its middle at the bags and its edge
        /// FOOT_REACH from them; nothing under the bags, where nobody sees it. Its corners hold what those of the map's
        /// decals hold (MapKit.BatchMesh), so that a phone draws it with the program the map has already made ready.
        /// </summary>
        public static Mesh Foot
        {
            get
            {
                if (foot != null)
                    return foot;
                // along the curve from its middle: the slab is full until 0.55 m from its end and rounds off to a point there (Arrays)
                double end = ShieldWall.SIZE.x * 0.5;
                double[] near = { 0.0, 0.6, end - 0.55, end - 0.16, end - 0.04, end, end + FOOT_REACH };
                int last = near.Length - 1, columns = 2 * last + 1;
                var points = new List<Vector3>(columns * 4);
                var facing = new List<Vector3>(columns * 4);
                var picture = new List<Vector2>(columns * 4);
                var dark = new List<Color>(columns * 4);
                var corners = new List<int>((columns - 1) * 12);
                for (int i = 0; i < columns; i++)
                {
                    int from = Math.Abs(i - last);
                    double s = near[from] * Math.Sign(i - last), phi = s / ShieldWall.BEND;
                    // (a little inside the bags, whose faces are lumpy: no light line between them and it)
                    double half = 0.45 * ShieldWall.THICK * Math.Sqrt(Clamp((end - near[from]) / 0.55, 0.0, 1.0));
                    for (int j = 0; j < 4; j++)
                    {
                        double z = (j < 2 ? -half : half) + (j == 0 ? -FOOT_REACH : j == 3 ? FOOT_REACH : 0.0);      // + toward the thrower
                        points.Add(GodotSpace.ToUnity(new GVec3((float)((ShieldWall.BEND - z) * Math.Sin(phi)), (float)FOOT_UP,
                            (float)(ShieldWall.BEND - (ShieldWall.BEND - z) * Math.Cos(phi)))));
                        facing.Add(Vector3.up);
                        // the cell is the picture's upper left quarter
                        picture.Add(new Vector2(j == 0 ? 0f : j == 3 ? 0.5f : 0.25f, i == 0 ? 1f : i == columns - 1 ? 0.5f : 0.75f));
                        dark.Add(new Color(1f, 1f, 1f, FOOT_DARK));
                    }
                    if (i == 0)
                        continue;
                    for (int j = 0; j < 4; j += 2)
                    {
                        int a = (i - 1) * 4 + j, b = i * 4 + j;
                        corners.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                    }
                }
                foot = new Mesh { name = "ShieldWallFoot" };
                foot.SetVertices(points);
                foot.SetNormals(facing);
                foot.SetUVs(0, picture);
                foot.SetColors(dark);
                foot.SetTriangles(corners, 0, true);
                foot.RecalculateTangents();
                return foot;
            }
        }

        static float Clamp16(float v) => v < 0f ? 0f : v > 65535f ? 65535f : v;

        static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;

        static (int, int, int) Bits(GVec3 v) =>
            (BitConverter.SingleToInt32Bits(v.x), BitConverter.SingleToInt32Bits(v.y), BitConverter.SingleToInt32Bits(v.z));

        static GVec3 Sub(GVec3 a, GVec3 b) => new GVec3(a.x - b.x, a.y - b.y, a.z - b.z);

        // Vector3::cross
        static GVec3 Cross(GVec3 a, GVec3 b) => new GVec3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

        // Vector3::normalize: (0, 0, 0) stays so; else each component over the length
        static GVec3 Normalized(GVec3 v)
        {
            float lengthSq = v.x * v.x + v.y * v.y + v.z * v.z;
            if (lengthSq == 0f)
                return new GVec3(0f, 0f, 0f);
            float length = MathF.Sqrt(lengthSq);
            return new GVec3(v.x / length, v.y / length, v.z / length);
        }
    }
}
