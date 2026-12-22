// Looks lane: a mesh's levels of detail, made as the Godot game's import makes them (meshes/generate_lods), so that a far
// fighter here has the triangles and the edge length (how far the level is off the mesh, in metres) it has in Godot:
// Levels is ImporterMesh.generate_lods for a skinned surface, Simplify the simplifier that calls (meshoptimizer's
// edge collapses with the normals as attributes; the borders locked, small loose parts pruned, regular triangles
// preferred). A level is a list of the mesh's own vertices: nothing moves, so skin weights, texture places and normals
// stay what they are. Only the Editor runs this (BodyLods); it needs no engine and gives the same levels every time.
//
// Levels. Ported from the Godot Engine 4.7.2 (scene/resources/3d/importer_mesh.cpp), MIT: Copyright (c) 2014-present
// Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships
// with the game (Assets/WolfArena/Licences.txt, "Godot Engine"). Altered from the original: C#.
// Simplify: ported from meshoptimizer (src/simplifier.cpp, as Godot 4.7.2 carries it); altered from the original: C#,
// only the parts and options Godot's import uses.
//
// MIT License. Copyright (c) 2016-2026 Arseny Kapoulkine
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
// documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
// rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
// persons to whom the Software is furnished to do so, subject to the following conditions:
// The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
// Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
// WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
// COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
using System;
using System.Collections.Generic;

namespace WolfArena.EditorTools
{
    public static class MeshDetail
    {
        /// <summary>One level: its triangles (the mesh's own vertices) and how far it is off the mesh, in metres.</summary>
        public sealed class Level
        {
            public int[] Indices;
            public float EdgeLength;
            public int Triangles => Indices.Length / 3;
        }

        /// <summary>lods/normal_merge_angle's default: vertices of one place this close in their normals are one.</summary>
        public const float NORMAL_MERGE_DEGREES = 20f;
        const float CMP_EPSILON2 = 1e-10f;
        const float MAX_MESH_ERROR = 1f;
        const int MIN_TARGET_INDICES = 12;

        /// <summary>
        /// generate_lods: the levels of a skinned surface, each about half the triangles of the one before, until no more
        /// can go. `positions` and `normals` hold three numbers a vertex, `uvs` two (null: none).
        /// </summary>
        public static List<Level> Levels(float[] positions, float[] normals, float[] uvs, int[] indices)
        {
            var levels = new List<Level>();
            int vertexCount = positions.Length / 3;
            float threshold = (float)Math.Cos(NORMAL_MERGE_DEGREES * (float)(Math.PI / 180.0));
            // vertices of one place, one texture place and nearly one normal are one vertex
            var places = new Dictionary<(float, float, float), List<(int merged, int vertex)>>();
            var remap = new int[vertexCount];
            var first = new List<int>();
            var sums = new List<Vec>();
            var counts = new List<int>();
            for (int j = 0; j < vertexCount; j++)
            {
                var n = new Vec(normals[j * 3], normals[j * 3 + 1], normals[j * 3 + 2]);
                var key = (positions[j * 3], positions[j * 3 + 1], positions[j * 3 + 2]);
                if (!places.TryGetValue(key, out List<(int merged, int vertex)> close))
                    places.Add(key, close = new List<(int, int)>());
                bool found = false;
                foreach ((int merged, int vertex) in close)
                {
                    if (uvs != null)
                    {
                        float du = uvs[j * 2] - uvs[vertex * 2], dv = uvs[j * 2 + 1] - uvs[vertex * 2 + 1];
                        if (!((float)(du * du + dv * dv) < CMP_EPSILON2))
                            continue;
                    }
                    var other = new Vec(normals[vertex * 3], normals[vertex * 3 + 1], normals[vertex * 3 + 2]);
                    if (!(Dot(other, n) > threshold))
                        continue;
                    remap[j] = merged;
                    sums[merged] = new Vec(sums[merged].X + other.X, sums[merged].Y + other.Y, sums[merged].Z + other.Z);
                    counts[merged]++;
                    found = true;
                    break;
                }
                if (found)
                    continue;
                remap[j] = first.Count;
                close.Add((first.Count, j));
                first.Add(j);
                sums.Add(n);
                counts.Add(1);
            }
            int merges = first.Count;
            var place = new Vec[merges];
            var attributes = new float[merges * 3];
            for (int j = 0; j < merges; j++)
            {
                int v = first[j];
                place[j] = new Vec(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]);
                attributes[j * 3] = sums[j].X / counts[j];
                attributes[j * 3 + 1] = sums[j].Y / counts[j];
                attributes[j * 3 + 2] = sums[j].Z / counts[j];
            }
            var current = new uint[indices.Length];
            for (int j = 0; j < indices.Length; j++)
                current[j] = (uint)remap[indices[j]];
            float scale = Extent(place, out _);
            float error = 0f;
            bool prune = true;
            while (current.Length > MIN_TARGET_INDICES * 2)
            {
                int count = current.Length;
                uint[] next = Simplify(current, place, attributes, 3, Math.Max(count / 3 / 2 * 3, MIN_TARGET_INDICES), MAX_MESH_ERROR, prune,
                    out float step);
                if (next.Length == 0 && prune)
                {
                    prune = false;          // (all of it went as loose parts: once more without that)
                    continue;
                }
                error = Math.Max(error * 1.5f, step);
                current = next;
                if (next.Length == 0 || next.Length >= count * 0.75f || error > MAX_MESH_ERROR)
                    break;
                var level = new Level { Indices = new int[next.Length], EdgeLength = Math.Max(error * scale, CMP_EPSILON2) };
                for (int j = 0; j < next.Length; j++)
                    level.Indices[j] = first[(int)next[j]];
                levels.Add(level);
            }
            return levels;
        }

        // ------------------------------------------------------------------ meshopt_simplifyWithAttributes

        const uint None = uint.MaxValue;

        // the kinds of vertices: free, on a border (locked here), on a seam of two texture places, locked
        const byte Manifold = 0, Border = 1, Seam = 2, Locked = 4;

        static readonly bool[,] CanCollapse =
        {
            { true, true, true, true, true },
            { false, true, false, false, true },
            { false, false, true, false, true },
            { false, false, false, true, true },
            { false, false, false, false, false },
        };

        static readonly bool[,] HasOpposite =
        {
            { true, true, true, true, true },
            { true, false, true, false, false },
            { true, true, true, false, true },
            { true, false, false, false, false },
            { true, false, true, false, false },
        };

        static readonly int[] Next = { 1, 2, 0, 1 };

        struct Vec
        {
            public float X, Y, Z;

            public Vec(float x, float y, float z)
            {
                X = x;
                Y = y;
                Z = z;
            }
        }

        struct Quadric
        {
            public float A00, A11, A22, A10, A20, A21, B0, B1, B2, C, W;
        }

        struct Grad
        {
            public float X, Y, Z, W;
        }

        struct Collapse
        {
            public uint V0, V1;
            public bool Bidi;
            public float Error;
        }

        // each vertex' triangles, as the edges after and before it
        sealed class Adjacency
        {
            public readonly int[] Offsets;
            public readonly uint[] After, Before;

            public Adjacency(int indexCount, int vertexCount)
            {
                Offsets = new int[vertexCount + 1];
                After = new uint[indexCount];
                Before = new uint[indexCount];
            }

            public void Update(uint[] indices, int indexCount, int vertexCount, uint[] remap)
            {
                Array.Clear(Offsets, 0, Offsets.Length);
                for (int i = 0; i < indexCount; i++)
                    Offsets[1 + (remap != null ? remap[indices[i]] : indices[i])]++;
                int offset = 0;
                for (int i = 1; i <= vertexCount; i++)
                {
                    int count = Offsets[i];
                    Offsets[i] = offset;
                    offset += count;
                }
                for (int i = 0; i < indexCount; i += 3)
                {
                    uint a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    if (remap != null)
                    {
                        a = remap[a];
                        b = remap[b];
                        c = remap[c];
                    }
                    Add(a, b, c);
                    Add(b, c, a);
                    Add(c, a, b);
                }
                Offsets[0] = 0;
            }

            void Add(uint v, uint after, uint before)
            {
                int at = Offsets[1 + v]++;
                After[at] = after;
                Before[at] = before;
            }

            public bool HasEdge(uint a, uint b)
            {
                for (int i = Offsets[a]; i < Offsets[a + 1]; i++)
                    if (After[i] == b)
                        return true;
                return false;
            }
        }

        static uint[] Simplify(uint[] source, Vec[] positions, float[] attributes, int attributeCount, int target, float targetError,
            bool prune, out float resultError)
        {
            // only the vertices these triangles use, numbered as they come (meshopt_SimplifySparse)
            var result = new uint[source.Length];
            var sparse = new List<uint>();
            var number = new int[positions.Length];
            for (int i = 0; i < source.Length; i++)
            {
                uint v = source[i];
                if (number[v] == 0)
                {
                    sparse.Add(v);
                    number[v] = sparse.Count;
                }
                result[i] = (uint)(number[v] - 1);
            }
            int vertexCount = sparse.Count, count = source.Length;
            var place = new Vec[vertexCount];
            for (int i = 0; i < vertexCount; i++)
                place[i] = positions[sparse[i]];
            var adjacency = new Adjacency(count, vertexCount);
            adjacency.Update(result, count, vertexCount, null);

            // remap: the first vertex of the same place; wedge: a ring of the vertices of one place
            var remap = new uint[vertexCount];
            var wedge = new uint[vertexCount];
            var seen = new Dictionary<(float, float, float), uint>(vertexCount);
            for (int i = 0; i < vertexCount; i++)
            {
                var key = (place[i].X + 0f, place[i].Y + 0f, place[i].Z + 0f);      // (-0 is 0)
                if (!seen.TryGetValue(key, out uint r))
                    seen.Add(key, r = (uint)i);
                remap[i] = r;
                wedge[i] = (uint)i;
            }
            for (int i = 0; i < vertexCount; i++)
            {
                if (remap[i] == i)
                    continue;
                uint r = remap[i];
                wedge[i] = wedge[r];
                wedge[r] = (uint)i;
            }

            var kind = new byte[vertexCount];
            var loop = new uint[vertexCount];
            var loopback = new uint[vertexCount];
            Classify(kind, loop, loopback, vertexCount, adjacency, remap, wedge);

            float extent = Extent(place, out Vec min);
            float scale = extent == 0f ? 0f : 1f / extent;
            for (int i = 0; i < vertexCount; i++)
                place[i] = new Vec((place[i].X - min.X) * scale, (place[i].Y - min.Y) * scale, (place[i].Z - min.Z) * scale);
            var attribute = new float[vertexCount * attributeCount];
            for (int i = 0; i < vertexCount; i++)
                for (int k = 0; k < attributeCount; k++)
                    attribute[i * attributeCount + k] = attributes[sparse[i] * attributeCount + k];

            var quadrics = new Quadric[vertexCount];
            var attributeQuadrics = new Quadric[vertexCount];
            var gradients = new Grad[vertexCount * attributeCount];
            FillQuadrics(quadrics, result, count, place, remap, kind, loop, loopback);
            FillAttributes(attributeQuadrics, gradients, result, count, place, attribute, attributeCount);

            uint[] components = null;
            float[] componentErrors = null;
            float nextError = 0f;
            if (prune)
            {
                components = new uint[vertexCount];
                int parts = Components(components, vertexCount, result, count, remap);
                componentErrors = MeasureComponents(parts, components, place);
                nextError = float.MaxValue;
                for (int i = 0; i < parts; i++)
                    nextError = nextError > componentErrors[i] ? componentErrors[i] : nextError;
            }

            var collapses = new Collapse[count + 3];
            var order = new int[count + 3];
            var collapseRemap = new uint[vertexCount];
            var locked = new bool[vertexCount];
            float error = 0f, vertexError = 0f, errorLimit = targetError * targetError;
            while (count > target)
            {
                adjacency.Update(result, count, vertexCount, remap);
                int picked = Pick(collapses, result, count, remap, kind, loop, loopback);
                if (picked == 0)
                    break;
                Rank(collapses, picked, place, attribute, quadrics, attributeQuadrics, gradients, attributeCount, remap, wedge, kind, loop,
                    loopback);
                Sort(order, collapses, picked);
                int goal = (count - target) / 3;
                for (int i = 0; i < vertexCount; i++)
                    collapseRemap[i] = (uint)i;
                Array.Clear(locked, 0, vertexCount);
                if (Perform(collapseRemap, locked, collapses, picked, order, remap, wedge, kind, loop, loopback, place, adjacency, goal,
                    errorLimit, ref error) == 0)
                    break;
                UpdateQuadrics(collapseRemap, vertexCount, quadrics, attributeQuadrics, gradients, attributeCount, place, remap,
                    ref vertexError);
                RemapLoops(loop, vertexCount, collapseRemap);
                RemapLoops(loopback, vertexCount, collapseRemap);
                count = RemapIndices(result, count, collapseRemap, remap);
                if (prune && count > target && nextError <= vertexError)
                    count = Prune(result, count, components, componentErrors, vertexError, out nextError);
            }
            // still too many triangles: the loose parts smaller than the error allowed go too
            bool stale = true;
            while (prune && count > target && nextError <= errorLimit)
            {
                float cutoff = nextError * 1.5f < errorLimit ? nextError * 1.5f : errorLimit;
                float largest = 0f;
                foreach (float e in componentErrors)
                    if (e > largest && e <= cutoff)
                        largest = e;
                int left = Prune(result, count, components, componentErrors, cutoff, out nextError);
                if (left == count && !stale)
                    break;
                stale = false;
                count = left;
                error = error < largest ? largest : error;
                vertexError = vertexError < largest ? largest : vertexError;
            }
            var output = new uint[count];
            for (int i = 0; i < count; i++)
                output[i] = sparse[(int)result[i]];
            resultError = (float)Math.Sqrt(error);
            return output;
        }

        static float Extent(Vec[] place, out Vec min)
        {
            min = new Vec(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vec(-float.MaxValue, -float.MaxValue, -float.MaxValue);
            foreach (Vec v in place)
            {
                min = new Vec(min.X > v.X ? v.X : min.X, min.Y > v.Y ? v.Y : min.Y, min.Z > v.Z ? v.Z : min.Z);
                max = new Vec(max.X < v.X ? v.X : max.X, max.Y < v.Y ? v.Y : max.Y, max.Z < v.Z ? v.Z : max.Z);
            }
            float extent = 0f, x = max.X - min.X, y = max.Y - min.Y, z = max.Z - min.Z;
            extent = x < extent ? extent : x;
            extent = y < extent ? extent : y;
            return z < extent ? extent : z;
        }

        static void Classify(byte[] kind, uint[] loop, uint[] loopback, int vertexCount, Adjacency adjacency, uint[] remap, uint[] wedge)
        {
            for (int i = 0; i < vertexCount; i++)
                loop[i] = loopback[i] = None;
            uint[] openIn = loopback, openOut = loop;
            for (uint v = 0; v < vertexCount; v++)
            {
                for (int j = adjacency.Offsets[v]; j < adjacency.Offsets[v + 1]; j++)
                {
                    uint to = adjacency.After[j];
                    if (to == v)
                    {
                        openIn[v] = openOut[v] = v;
                    }
                    else if (!adjacency.HasEdge(to, v))
                    {
                        openIn[to] = openIn[to] == None ? v : to;
                        openOut[v] = openOut[v] == None ? to : v;
                    }
                }
            }
            for (uint i = 0; i < vertexCount; i++)
            {
                if (remap[i] != i)
                {
                    kind[i] = kind[remap[i]];
                    continue;
                }
                kind[i] = Locked;
                uint w = wedge[i], ii = openIn[i], io = openOut[i];
                if (w == i)
                {
                    if (ii == None && io == None)
                        kind[i] = Manifold;
                    else if (ii != None && io != None && remap[ii] == remap[io] && ii != i)
                        kind[i] = Seam;
                    // (a border's vertex: locked, meshopt_SimplifyLockBorder)
                }
                else if (wedge[w] == i)
                {
                    uint wi = openIn[w], wo = openOut[w];
                    if (ii != None && ii != i && io != None && io != i && wi != None && wi != w && wo != None && wo != w
                        && remap[ii] == remap[wo] && remap[io] == remap[wi] && remap[ii] != remap[io])
                        kind[i] = Seam;
                }
            }
        }

        // ------------------------------------------------------------------ the quadrics

        static float Dot(in Vec a, in Vec b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        static Vec Minus(in Vec a, in Vec b) => new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        static Vec Cross(in Vec a, in Vec b) => new Vec(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        static float Sqrt(float x) => (float)Math.Sqrt(x);

        static float Normalize(ref Vec v)
        {
            float length = Sqrt(Dot(v, v));
            if (length > 0f)
                v = new Vec(v.X / length, v.Y / length, v.Z / length);
            return length;
        }

        static void Add(ref Quadric q, in Quadric r)
        {
            q.A00 += r.A00;
            q.A11 += r.A11;
            q.A22 += r.A22;
            q.A10 += r.A10;
            q.A20 += r.A20;
            q.A21 += r.A21;
            q.B0 += r.B0;
            q.B1 += r.B1;
            q.B2 += r.B2;
            q.C += r.C;
            q.W += r.W;
        }

        static void Add(Grad[] g, int at, Grad[] r, int from, int count)
        {
            for (int k = 0; k < count; k++)
            {
                g[at + k].X += r[from + k].X;
                g[at + k].Y += r[from + k].Y;
                g[at + k].Z += r[from + k].Z;
                g[at + k].W += r[from + k].W;
            }
        }

        static float Eval(in Quadric q, in Vec v)
        {
            float rx = q.B0, ry = q.B1, rz = q.B2;
            rx += q.A10 * v.Y;
            ry += q.A21 * v.Z;
            rz += q.A20 * v.X;
            rx *= 2;
            ry *= 2;
            rz *= 2;
            rx += q.A00 * v.X;
            ry += q.A11 * v.Y;
            rz += q.A22 * v.Z;
            float r = q.C;
            r += rx * v.X;
            r += ry * v.Y;
            r += rz * v.Z;
            return r;
        }

        static float Error(in Quadric q, in Vec v)
        {
            float r = Eval(q, v);
            float s = q.W == 0f ? 0f : 1f / q.W;
            return Math.Abs(r) * s;
        }

        static float Error(in Quadric q, Grad[] g, uint from, int count, in Vec v, float[] attribute, uint to)
        {
            float r = Eval(q, v);
            for (int k = 0; k < count; k++)
            {
                float a = attribute[to * count + k];
                Grad d = g[from * count + k];
                float gv = v.X * d.X + v.Y * d.Y + v.Z * d.Z + d.W;
                r += a * (a * q.W - 2 * gv);
            }
            return Math.Abs(r);
        }

        static Quadric FromPlane(float a, float b, float c, float d, float w)
        {
            float aw = a * w, bw = b * w, cw = c * w, dw = d * w;
            return new Quadric
            {
                A00 = a * aw, A11 = b * bw, A22 = c * cw, A10 = a * bw, A20 = a * cw, A21 = b * cw,
                B0 = a * dw, B1 = b * dw, B2 = c * dw, C = d * dw, W = w,
            };
        }

        static Quadric FromTriangle(in Vec p0, in Vec p1, in Vec p2, float weight)
        {
            Vec normal = Cross(Minus(p1, p0), Minus(p2, p0));
            float area = Normalize(ref normal);
            float distance = Dot(normal, p0);
            return FromPlane(normal.X, normal.Y, normal.Z, -distance, Sqrt(area) * weight);
        }

        static Quadric FromTriangleEdge(in Vec p0, in Vec p1, in Vec p2, float weight)
        {
            Vec p10 = Minus(p1, p0);
            float squared = Dot(p10, p10);
            float length = Sqrt(squared);
            Vec p20 = Minus(p2, p0);
            float along = Dot(p20, p10);
            var perp = new Vec(p20.X * squared - p10.X * along, p20.Y * squared - p10.Y * along, p20.Z * squared - p10.Z * along);
            Normalize(ref perp);
            float distance = Dot(perp, p0);
            return FromPlane(perp.X, perp.Y, perp.Z, -distance, length * weight);
        }

        // fillFaceQuadrics, fillVertexQuadrics (meshopt_SimplifyRegularize: a tenth of the face's weight pulls to the
        // vertex' own place) and fillEdgeQuadrics (the seams keep their line)
        static void FillQuadrics(Quadric[] quadrics, uint[] indices, int count, Vec[] place, uint[] remap, byte[] kind, uint[] loop, uint[] loopback)
        {
            for (int i = 0; i < count; i += 3)
            {
                uint i0 = indices[i], i1 = indices[i + 1], i2 = indices[i + 2];
                Quadric q = FromTriangle(place[i0], place[i1], place[i2], 1f);
                Add(ref quadrics[remap[i0]], q);
                Add(ref quadrics[remap[i1]], q);
                Add(ref quadrics[remap[i2]], q);
            }
            for (int i = 0; i < quadrics.Length; i++)
            {
                if (remap[i] != i)
                    continue;
                Vec p = place[i];
                float w = quadrics[i].W * 1e-1f;
                Add(ref quadrics[i], new Quadric
                {
                    A00 = w, A11 = w, A22 = w, B0 = -p.X * w, B1 = -p.Y * w, B2 = -p.Z * w, C = Dot(p, p) * w, W = w,
                });
            }
            const float edgeWeight = 0.5f;          // (kEdgeWeightSeam; a border is locked)
            for (int i = 0; i < count; i += 3)
            {
                for (int e = 0; e < 3; e++)
                {
                    uint i0 = indices[i + e], i1 = indices[i + Next[e]];
                    byte k0 = kind[i0], k1 = kind[i1];
                    if (k0 != Seam && k1 != Seam)
                        continue;
                    if ((k0 == Seam && loop[i0] != i1) || (k1 == Seam && loopback[i1] != i0))
                        continue;
                    uint i2 = indices[i + Next[e + 1]];
                    Quadric q = FromTriangleEdge(place[i0], place[i1], place[i2], edgeWeight);
                    Quadric t = FromTriangle(place[i0], place[i1], place[i2], edgeWeight);
                    t.W = 0f;
                    Add(ref q, t);
                    Add(ref quadrics[remap[i0]], q);
                    Add(ref quadrics[remap[i1]], q);
                }
            }
        }

        static void FillAttributes(Quadric[] quadrics, Grad[] gradients, uint[] indices, int count, Vec[] place, float[] attribute,
            int attributeCount)
        {
            var g = new Grad[attributeCount];
            for (int i = 0; i < count; i += 3)
            {
                uint i0 = indices[i], i1 = indices[i + 1], i2 = indices[i + 2];
                Vec p0 = place[i0], v0 = Minus(place[i1], p0), v1 = Minus(place[i2], p0), normal = Cross(v0, v1);
                float w = Sqrt(Dot(normal, normal)) * 0.5f;
                float d00 = Dot(v0, v0), d01 = Dot(v0, v1), d11 = Dot(v1, v1);
                float denom = d00 * d11 - d01 * d01;
                float r = denom == 0f ? 0f : 1f / denom;
                float gx1 = (d11 * v0.X - d01 * v1.X) * r, gx2 = (d00 * v1.X - d01 * v0.X) * r;
                float gy1 = (d11 * v0.Y - d01 * v1.Y) * r, gy2 = (d00 * v1.Y - d01 * v0.Y) * r;
                float gz1 = (d11 * v0.Z - d01 * v1.Z) * r, gz2 = (d00 * v1.Z - d01 * v0.Z) * r;
                var q = new Quadric { W = w };
                for (int k = 0; k < attributeCount; k++)
                {
                    float a0 = attribute[i0 * attributeCount + k];
                    float a1 = attribute[i1 * attributeCount + k];
                    float a2 = attribute[i2 * attributeCount + k];
                    float gx = gx1 * (a1 - a0) + gx2 * (a2 - a0);
                    float gy = gy1 * (a1 - a0) + gy2 * (a2 - a0);
                    float gz = gz1 * (a1 - a0) + gz2 * (a2 - a0);
                    float gw = a0 - p0.X * gx - p0.Y * gy - p0.Z * gz;
                    q.A00 += w * (gx * gx);
                    q.A11 += w * (gy * gy);
                    q.A22 += w * (gz * gz);
                    q.A10 += w * (gy * gx);
                    q.A20 += w * (gz * gx);
                    q.A21 += w * (gz * gy);
                    q.B0 += w * (gx * gw);
                    q.B1 += w * (gy * gw);
                    q.B2 += w * (gz * gw);
                    q.C += w * (gw * gw);
                    g[k] = new Grad { X = w * gx, Y = w * gy, Z = w * gz, W = w * gw };
                }
                Add(ref quadrics[i0], q);
                Add(ref quadrics[i1], q);
                Add(ref quadrics[i2], q);
                Add(gradients, (int)i0 * attributeCount, g, 0, attributeCount);
                Add(gradients, (int)i1 * attributeCount, g, 0, attributeCount);
                Add(gradients, (int)i2 * attributeCount, g, 0, attributeCount);
            }
        }

        // ------------------------------------------------------------------ the collapses of one pass

        static int Pick(Collapse[] collapses, uint[] indices, int count, uint[] remap, byte[] kind, uint[] loop, uint[] loopback)
        {
            int picked = 0;
            for (int i = 0; i < count; i += 3)
            {
                for (int e = 0; e < 3; e++)
                {
                    uint i0 = indices[i + e], i1 = indices[i + Next[e]];
                    if (remap[i0] == remap[i1])
                        continue;
                    byte k0 = kind[i0], k1 = kind[i1];
                    bool there = CanCollapse[k0, k1], back = CanCollapse[k1, k0];
                    if (!there && !back)
                        continue;
                    // an edge both of whose triangles come by here is taken once
                    if (HasOpposite[k0, k1] && remap[i1] > remap[i0])
                        continue;
                    // two vertices on seams that are not neighbours on one: no
                    if (k0 == Seam && k1 != Manifold && loop[i0] != i1)
                        continue;
                    if (k1 == Seam && k0 != Manifold && loopback[i1] != i0)
                        continue;
                    collapses[picked++] = there
                        ? new Collapse { V0 = i0, V1 = i1, Bidi = back }
                        : new Collapse { V0 = i1, V1 = i0 };
                }
            }
            return picked;
        }

        static void Rank(Collapse[] collapses, int count, Vec[] place, float[] attribute, Quadric[] quadrics, Quadric[] attributeQuadrics,
            Grad[] gradients, int attributeCount, uint[] remap, uint[] wedge, byte[] kind, uint[] loop, uint[] loopback)
        {
            for (int i = 0; i < count; i++)
            {
                ref Collapse c = ref collapses[i];
                uint i0 = c.V0, i1 = c.V1;
                bool bidi = c.Bidi;
                float ei = Error(quadrics[remap[i0]], place[i1]);
                float ej = bidi ? Error(quadrics[remap[i1]], place[i0]) : float.MaxValue;
                ei += Error(attributeQuadrics[i0], gradients, i0, attributeCount, place[i1], attribute, i1);
                ej += bidi ? Error(attributeQuadrics[i1], gradients, i1, attributeCount, place[i0], attribute, i0) : 0f;
                if (kind[i0] == Seam)
                {
                    // the seam's other side goes the same way
                    Across(i0, i1, wedge, loop, loopback, out uint s0, out uint s1);
                    ei += Error(attributeQuadrics[s0], gradients, s0, attributeCount, place[s1], attribute, s1);
                    ej += bidi ? Error(attributeQuadrics[s1], gradients, s1, attributeCount, place[s0], attribute, s0) : 0f;
                }
                bool turned = bidi && ej < ei;
                c.V0 = turned ? i1 : i0;
                c.V1 = turned ? i0 : i1;
                c.Error = ej < ei ? ej : ei;
            }
        }

        static void Across(uint i0, uint i1, uint[] wedge, uint[] loop, uint[] loopback, out uint s0, out uint s1)
        {
            s0 = wedge[i0];
            s1 = loop[i0] == i1 ? loopback[s0] : loop[s0];
            s1 = s1 != None ? s1 : wedge[i1];
        }

        // by the error's exponent and the first four bits after it, the order of one bin as they came
        static void Sort(int[] order, Collapse[] collapses, int count)
        {
            const int bins = 2048 + 512;
            var histogram = new int[bins];
            for (int i = 0; i < count; i++)
                histogram[Bin(collapses[i].Error, bins)]++;
            int sum = 0;
            for (int i = 0; i < bins; i++)
            {
                int n = histogram[i];
                histogram[i] = sum;
                sum += n;
            }
            for (int i = 0; i < count; i++)
                order[histogram[Bin(collapses[i].Error, bins)]++] = i;
        }

        static int Bin(float error, int bins)
        {
            uint key = ((uint)BitConverter.SingleToInt32Bits(error) << 1) >> 20;
            return key < bins ? (int)key : bins - 1;
        }

        static int Perform(uint[] collapseRemap, bool[] locked, Collapse[] collapses, int count, int[] order, uint[] remap, uint[] wedge,
            byte[] kind, uint[] loop, uint[] loopback, Vec[] place, Adjacency adjacency, int triangleGoal, float errorLimit, ref float resultError)
        {
            int done = 0, triangles = 0, edgeGoal = triangleGoal / 2;
            for (int i = 0; i < count; i++)
            {
                Collapse c = collapses[order[i]];
                if (c.Error > errorLimit || triangles >= triangleGoal)
                    break;
                float errorGoal = edgeGoal < count ? 1.5f * collapses[order[edgeGoal]].Error : float.MaxValue;
                if (c.Error > errorGoal && c.Error > resultError && triangles > triangleGoal / 6)
                    break;
                uint i0 = c.V0, i1 = c.V1, r0 = remap[i0], r1 = remap[i1];
                if (locked[r0] || locked[r1])
                    continue;
                if (Flips(adjacency, place, collapseRemap, r0, r1))
                {
                    edgeGoal++;
                    continue;
                }
                collapseRemap[i0] = i1;
                if (kind[i0] == Seam)
                {
                    Across(i0, i1, wedge, loop, loopback, out uint s0, out uint s1);
                    collapseRemap[s0] = s1;
                }
                locked[r0] = locked[r1] = true;
                triangles += 2;
                done++;
                resultError = resultError < c.Error ? c.Error : resultError;
            }
            return done;
        }

        // would a triangle round r0 turn over with r0 at r1?
        static bool Flips(Adjacency adjacency, Vec[] place, uint[] collapseRemap, uint r0, uint r1)
        {
            for (int i = adjacency.Offsets[r0]; i < adjacency.Offsets[r0 + 1]; i++)
            {
                uint a = collapseRemap[adjacency.After[i]], b = collapseRemap[adjacency.Before[i]];
                if (a == r1 || b == r1 || a == b)
                    continue;
                Vec p = place[a], eb = Minus(place[b], p);
                Vec before = Cross(eb, Minus(place[r0], p)), after = Cross(eb, Minus(place[r1], p));
                if (Dot(before, after) <= 0.25f * Sqrt(Dot(before, before) * Dot(after, after)))
                    return true;
            }
            return false;
        }

        static void UpdateQuadrics(uint[] collapseRemap, int vertexCount, Quadric[] quadrics, Quadric[] attributeQuadrics, Grad[] gradients,
            int attributeCount, Vec[] place, uint[] remap, ref float vertexError)
        {
            for (int i = 0; i < vertexCount; i++)
            {
                uint i1 = collapseRemap[i];
                if (i1 == i)
                    continue;
                uint r0 = remap[i], r1 = remap[i1];
                if (i == r0)
                    Add(ref quadrics[r1], quadrics[r0]);
                Add(ref attributeQuadrics[i1], attributeQuadrics[i]);
                Add(gradients, (int)i1 * attributeCount, gradients, i * attributeCount, attributeCount);
                if (i == r0)
                {
                    float e = Error(quadrics[r0], place[r1]);
                    vertexError = vertexError < e ? e : vertexError;
                }
            }
        }

        static int RemapIndices(uint[] indices, int count, uint[] collapseRemap, uint[] remap)
        {
            int write = 0;
            for (int i = 0; i < count; i += 3)
            {
                uint v0 = collapseRemap[indices[i]], v1 = collapseRemap[indices[i + 1]], v2 = collapseRemap[indices[i + 2]];
                uint r0 = remap[v0], r1 = remap[v1], r2 = remap[v2];
                if (r0 == r1 || r0 == r2 || r1 == r2)
                    continue;
                indices[write++] = v0;
                indices[write++] = v1;
                indices[write++] = v2;
            }
            return write;
        }

        static void RemapLoops(uint[] loop, int vertexCount, uint[] collapseRemap)
        {
            for (int i = 0; i < vertexCount; i++)
            {
                uint l = loop[i];
                if (l == None)
                    continue;
                uint r = collapseRemap[l];
                loop[i] = i != r ? r : loop[l] != None ? collapseRemap[loop[l]] : None;
            }
        }

        // ------------------------------------------------------------------ the loose parts

        static uint Follow(uint[] parents, uint i)
        {
            while (i != parents[i])
            {
                uint parent = parents[i];
                parents[i] = parents[parent];
                i = parent;
            }
            return i;
        }

        static int Components(uint[] components, int vertexCount, uint[] indices, int count, uint[] remap)
        {
            for (int i = 0; i < vertexCount; i++)
                components[i] = (uint)i;
            for (int i = 0; i < count; i += 3)
            {
                for (int e = 0; e < 3; e++)
                {
                    uint r0 = Follow(components, remap[indices[i + e]]), r1 = Follow(components, remap[indices[i + Next[e]]]);
                    if (r0 != r1)
                        components[Math.Max(r0, r1)] = Math.Min(r0, r1);
                }
            }
            for (uint i = 0; i < vertexCount; i++)
                if (remap[i] == i)
                    components[i] = Follow(components, i);
            int parts = 0;
            for (int i = 0; i < vertexCount; i++)
            {
                if (remap[i] == i)
                {
                    uint root = components[i];
                    components[i] = root == i ? (uint)parts++ : components[root];
                }
                else
                {
                    components[i] = components[remap[i]];
                }
            }
            return parts;
        }

        // each part's radius round its middle, squared
        static float[] MeasureComponents(int parts, uint[] components, Vec[] place)
        {
            var middle = new Vec[parts];
            var weight = new float[parts];
            for (int i = 0; i < place.Length; i++)
            {
                uint c = components[i];
                middle[c] = new Vec(middle[c].X + place[i].X, middle[c].Y + place[i].Y, middle[c].Z + place[i].Z);
                weight[c] += 1f;
            }
            for (int c = 0; c < parts; c++)
            {
                float iw = weight[c] == 0f ? 0f : 1f / weight[c];
                middle[c] = new Vec(middle[c].X * iw, middle[c].Y * iw, middle[c].Z * iw);
            }
            var errors = new float[parts];
            for (int i = 0; i < place.Length; i++)
            {
                uint c = components[i];
                Vec d = Minus(place[i], middle[c]);
                float r = Dot(d, d);
                errors[c] = errors[c] < r ? r : errors[c];
            }
            return errors;
        }

        static int Prune(uint[] indices, int count, uint[] components, float[] componentErrors, float cutoff, out float nextError)
        {
            int write = 0;
            nextError = float.MaxValue;
            for (int i = 0; i < count; i += 3)
            {
                uint v0 = indices[i], v1 = indices[i + 1], v2 = indices[i + 2];
                float e = componentErrors[components[v0]];
                if (!(e > cutoff))
                    continue;
                nextError = nextError > e ? e : nextError;
                indices[write++] = v0;
                indices[write++] = v1;
                indices[write++] = v2;
            }
            return write;
        }
    }
}
