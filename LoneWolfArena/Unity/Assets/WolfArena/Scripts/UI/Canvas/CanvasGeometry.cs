// The geometry layer's output (hud lane): one frame of ICanvas2D drawing as triangles, vertices, colours and
// text runs, in Godot's drawing order, for a backend to hand to the GPU (the UI Toolkit one: one
// MeshGenerationContext.Allocate per mesh command, one DrawText per text run). No rendering here, so tests read
// it without a graphics device. The buffers grow and are kept: a frame drawn again allocates nothing.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    public enum CanvasCommandKind { Mesh = 0, Text = 1 }

    /// One drawing command, in the order they were drawn.
    public struct CanvasCommand
    {
        public CanvasCommandKind Kind;
        /// Mesh: the texture its UVs sample (null: plain vertex colours).
        public Texture Texture;
        /// Mesh: its vertices are VertexStart .. VertexStart + VertexCount - 1 of the geometry's buffers.
        public int VertexStart, VertexCount;
        /// Mesh: its triangles are IndexCount indices from IndexStart, counted from VertexStart (so each fits a
        /// ushort: a mesh command never holds more than CanvasGeometry.MaxMeshVertices vertices).
        public int IndexStart, IndexCount;
        /// Text: its run in CanvasGeometry.Texts.
        public int Text;
    }

    /// A string to draw (draw_string / draw_string_outline): the font layer shapes and places its glyphs.
    public struct TextRun
    {
        public string Text;
        public string FontKind;
        public int FontSize;
        /// 0: the text itself; above 0: its outline of that size (draw_string_outline).
        public int OutlineSize;
        public Color Color;
        /// The left end of the baseline (before Transform), moved inside Width by Align when the text fits there.
        public Vector2 Position;
        public Transform2D Transform;
        /// Godot's width: above 0, a text wider than it is trimmed to it and ends in an ellipsis, and the trimmed
        /// text is placed inside it by Align (both the font layer's work: it knows the trimmed width); -1: no limit.
        public float Width;
        public HAlign Align;
    }

    public sealed class CanvasGeometry
    {
        /// UI Toolkit indexes a mesh with ushort.
        public const int MaxMeshVertices = 65535;

        public Vector2[] Positions = new Vector2[256];
        public Color[] Colors = new Color[256];
        /// Unity's UV convention (v = 0 at the texture's bottom row); (0, 0) for plain colours.
        public Vector2[] Uvs = new Vector2[256];
        public int VertexCount;
        public ushort[] Indices = new ushort[512];
        public int IndexCount;
        public readonly List<CanvasCommand> Commands = new List<CanvasCommand>(64);
        public readonly List<TextRun> Texts = new List<TextRun>(32);

        public void Clear()
        {
            VertexCount = 0;
            IndexCount = 0;
            Commands.Clear();
            Texts.Clear();
        }

        /// Room for `vertices` more vertices and `indices` more indices in a mesh command of `texture` (the last
        /// command when it is one with room, else a new one); returns the number its first new vertex has
        /// inside that command (what AddTriangle counts from).
        public int BeginMesh(Texture texture, int vertices, int indices)
        {
            if (vertices > MaxMeshVertices)
                throw new ArgumentOutOfRangeException(nameof(vertices), "one shape of more than " + MaxMeshVertices.ToString(System.Globalization.CultureInfo.InvariantCulture) + " vertices");
            int last = Commands.Count - 1;
            if (last < 0 || Commands[last].Kind != CanvasCommandKind.Mesh || !ReferenceEquals(Commands[last].Texture, texture)
                || Commands[last].VertexCount + vertices > MaxMeshVertices)
            {
                Commands.Add(new CanvasCommand
                {
                    Kind = CanvasCommandKind.Mesh, Texture = texture, VertexStart = VertexCount, IndexStart = IndexCount, Text = -1,
                });
                last++;
            }
            Grow(VertexCount + vertices, IndexCount + indices);
            return Commands[last].VertexCount;
        }

        /// Adds a vertex to the open mesh command (after BeginMesh made room for it).
        public void AddVertex(Vector2 position, Color color, Vector2 uv)
        {
            Positions[VertexCount] = position;
            Colors[VertexCount] = color;
            Uvs[VertexCount] = uv;
            VertexCount++;
            var c = Commands[Commands.Count - 1];
            c.VertexCount++;
            Commands[Commands.Count - 1] = c;
        }

        /// Adds a triangle of the open mesh command's vertices (numbers inside the command).
        public void AddTriangle(int a, int b, int c)
        {
            Indices[IndexCount] = (ushort)a;
            Indices[IndexCount + 1] = (ushort)b;
            Indices[IndexCount + 2] = (ushort)c;
            IndexCount += 3;
            var cmd = Commands[Commands.Count - 1];
            cmd.IndexCount += 3;
            Commands[Commands.Count - 1] = cmd;
        }

        public void AddText(in TextRun run)
        {
            Texts.Add(run);
            Commands.Add(new CanvasCommand { Kind = CanvasCommandKind.Text, Text = Texts.Count - 1 });
        }

        /// The box of every vertex of the mesh commands from command `from` on (zero size when there are none).
        public Rect MeshBounds(int from = 0)
        {
            bool any = false;
            Vector2 lo = Vector2.zero, hi = Vector2.zero;
            for (int i = from; i < Commands.Count; i++)
            {
                var c = Commands[i];
                if (c.Kind != CanvasCommandKind.Mesh)
                    continue;
                for (int v = c.VertexStart; v < c.VertexStart + c.VertexCount; v++)
                {
                    var p = Positions[v];
                    if (!any)
                    {
                        lo = hi = p;
                        any = true;
                    }
                    else
                    {
                        lo = Vector2.Min(lo, p);
                        hi = Vector2.Max(hi, p);
                    }
                }
            }
            return new Rect(lo, hi - lo);
        }

        void Grow(int vertices, int indices)
        {
            if (vertices > Positions.Length)
            {
                int n = Math.Max(vertices, Positions.Length * 2);
                Array.Resize(ref Positions, n);
                Array.Resize(ref Colors, n);
                Array.Resize(ref Uvs, n);
            }
            if (indices > Indices.Length)
                Array.Resize(ref Indices, Math.Max(indices, Indices.Length * 2));
        }
    }
}
