// CanvasMesh (hud lane): a mesh command of the geometry layer (CanvasGeometry) as UI Toolkit takes it: every point as a Vertex
// (flat, its colour as the tint), every triangle clockwise. They are written into arrays that are kept and handed over in one go
// (MeshWriteData.SetAllVertices, SetAllIndices): a call for each point and each corner, as SetNextVertex and SetNextIndex are,
// costs a phone more than working them out. The same values either way (Canvas2D.ToVertex, Canvas2D.PaintTriangle).
// One pair of arrays for all canvases: they are painted one after the other, on the main thread. Nothing is allocated once they
// have grown to the largest command.
using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    public static class CanvasMesh
    {
        static NativeArray<Vertex> vertices;        // (what a Vertex has besides place, tint and UV stays zero, as in a new one)
        static NativeArray<ushort> indices;

        /// Hands command `c` of `g` to UI Toolkit; false when it had no room for it.
        public static bool Draw(MeshGenerationContext context, CanvasGeometry g, in CanvasCommand c)
        {
            MeshWriteData mesh = context.Allocate(c.VertexCount, c.IndexCount, c.Texture);
            if (mesh.vertexCount == 0)
                return false;
            Grow(c.VertexCount, c.IndexCount);
            Fill(g, c, vertices.AsSpan(), indices.AsSpan());
            mesh.SetAllVertices(vertices.Slice(0, c.VertexCount));
            mesh.SetAllIndices(indices.Slice(0, c.IndexCount));
            return true;
        }

        /// Command `c` of `g` from the start of `vertices` and `indices` on.
        public static void Fill(CanvasGeometry g, in CanvasCommand c, Span<Vertex> vertices, Span<ushort> indices)
        {
            Vector2[] positions = g.Positions, uvs = g.Uvs;
            Color[] colors = g.Colors;
            int start = c.VertexStart, count = c.VertexCount;
            float z = Vertex.nearZ;
            // (a shape has one colour, and its soft edge the same one clear: the last two are kept instead of worked out for each point)
            Color one = default, other = default;
            Color32 oneTint = one, otherTint = other;
            for (int i = 0; i < count; i++)
            {
                Color color = colors[start + i];
                if (color.a != one.a || color.r != one.r || color.g != one.g || color.b != one.b)
                {
                    (one, other) = (other, one);
                    (oneTint, otherTint) = (otherTint, oneTint);
                    if (color.a != one.a || color.r != one.r || color.g != one.g || color.b != one.b)
                    {
                        one = color;
                        oneTint = color;
                    }
                }
                Vector2 p = positions[start + i];
                ref Vertex v = ref vertices[i];
                v.position = new Vector3(p.x, p.y, z);
                v.tint = oneTint;
                v.uv = uvs[start + i];
            }
            ushort[] from = g.Indices;
            for (int i = 0, k = c.IndexStart; i + 2 < c.IndexCount; i += 3, k += 3)
            {
                ushort a = from[k], b = from[k + 1], d = from[k + 2];
                Vector2 p = positions[start + a], q = positions[start + b], r = positions[start + d];
                bool turned = (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x) < 0f;
                indices[i] = a;
                indices[i + 1] = turned ? d : b;
                indices[i + 2] = turned ? b : d;
            }
        }

        static void Grow(int vertexCount, int indexCount)
        {
#if UNITY_EDITOR
            // (the Editor gives them back before it loads the scripts again; an app keeps them for its whole life)
            if (!vertices.IsCreated)
                AppDomain.CurrentDomain.DomainUnload += (_, _) => Free();
#endif
            if (vertices.IsCreated && vertices.Length >= vertexCount && indices.Length >= indexCount)
                return;
            int v = vertices.IsCreated ? vertices.Length : 0, i = indices.IsCreated ? indices.Length : 0;
            Free();
            vertices = new NativeArray<Vertex>(Math.Max(vertexCount, Math.Max(2 * v, 1024)), Allocator.Persistent);
            indices = new NativeArray<ushort>(Math.Max(indexCount, Math.Max(2 * i, 4096)), Allocator.Persistent);
        }

        static void Free()
        {
            if (vertices.IsCreated)
                vertices.Dispose();
            if (indices.IsCreated)
                indices.Dispose();
        }
    }
}
