// Guns lane: the window on the page GUNS that the gun turns in, and the finger on it.
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// The gun's picture (GunView.Film), its edges fading into the page (a gun looked at closer ends there softly). A finger turns the gun 1 : 1
    /// (across the gun's own length: half round), a short tap looks closer at the tapped place, another one steps back.
    /// </summary>
    public sealed class GunWindow : VisualElement
    {
        /// <summary>How much of the width and the height fades at each side.</summary>
        public const float FADE_X = 0.10f, FADE_Y = 0.13f;
        /// <summary>A tap: no longer than this (s), no further than this (canvas units).</summary>
        public const double TAP_S = 0.25;
        public const float TAP_REACH = 12f;

        static readonly ushort[] GRID = Grid();

        readonly GunView view;
        readonly Vertex[] corners = new Vertex[16];
        int finger = PointerId.invalidPointerId;
        Vector2 last, from;
        double held;
        bool strayed;

        public GunWindow(GunView view)
        {
            this.view = view;
            name = "GunWindow";
            pickingMode = PickingMode.Position;
            generateVisualContent += Paint;
            RegisterCallback<PointerDownEvent>(e => Down(e.pointerId, e.localPosition));
            RegisterCallback<PointerMoveEvent>(e => Move(e.pointerId, e.localPosition));
            RegisterCallback<PointerUpEvent>(e => Up(e.pointerId, e.localPosition));
            RegisterCallback<PointerCancelEvent>(e => Lost(e.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(e => Lost(e.pointerId));
        }

        /// <summary>The finger on the gun, or PointerId.invalidPointerId.</summary>
        public int Finger => finger;

        public void Down(int id, Vector2 at)
        {
            if (finger != PointerId.invalidPointerId)
                return;
            finger = id;
            last = from = at;
            held = 0.0;
            strayed = false;
            if (panel != null)
                this.CapturePointer(id);
            view.Turn.Press();
        }

        public void Move(int id, Vector2 at)
        {
            if (finger == PointerId.invalidPointerId || id != finger)
                return;
            strayed |= (at - from).sqrMagnitude > TAP_REACH * TAP_REACH;
            float w = layout.width;
            if (strayed && w > 0f)
            {
                double degrees = view.DegreesAWindow / view.Turn.Zoom / w;
                view.Turn.Drag((last.x - at.x) * degrees, (last.y - at.y) * degrees * 0.6);
            }
            last = at;
        }

        public void Up(int id, Vector2 at)
        {
            if (finger == PointerId.invalidPointerId || id != finger)
                return;
            bool tap = !strayed && held <= TAP_S;
            Lost(id);
            if (tap && layout.width > 0f && layout.height > 0f)
                view.Turn.Tap(new Vector2(at.x / layout.width - 0.5f, 0.5f - at.y / layout.height));
        }

        void Lost(int id)
        {
            if (finger == PointerId.invalidPointerId || id != finger)
                return;
            finger = PointerId.invalidPointerId;
            if (panel != null && this.HasPointerCapture(id))
                this.ReleasePointer(id);
            view.Turn.Release();
        }

        /// <summary>`delta` s later: how long the finger has been down.</summary>
        public void Process(double delta) => held += delta;

        static ushort[] Grid()
        {
            var g = new ushort[54];
            int n = 0;
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                {
                    int a = y * 4 + x;
                    // (each corner patch is cut from the window's inside outward, so its fade has no crease)
                    bool turned = (x == 0) == (y == 0);
                    int[] q = turned ? new[] { a, a + 1, a + 5, a, a + 5, a + 4 } : new[] { a, a + 1, a + 4, a + 1, a + 5, a + 4 };
                    foreach (int k in q)
                        g[n++] = (ushort)k;
                }
            return g;
        }

        void Paint(MeshGenerationContext mgc)
        {
            Rect r = contentRect;
            if (view.Film == null || r.width <= 0f || r.height <= 0f)
                return;
            var mesh = mgc.Allocate(corners.Length, GRID.Length, view.Film);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    float u = x == 0 ? 0f : x == 1 ? FADE_X : x == 2 ? 1f - FADE_X : 1f;
                    float v = y == 0 ? 0f : y == 1 ? FADE_Y : y == 2 ? 1f - FADE_Y : 1f;
                    bool inside = x > 0 && x < 3 && y > 0 && y < 3;
                    corners[y * 4 + x] = new Vertex
                    {
                        position = new Vector3(r.x + u * r.width, r.y + v * r.height, Vertex.nearZ),
                        uv = new Vector2(u, 1f - v),
                        tint = new Color32(255, 255, 255, (byte)(inside ? 255 : 0)),
                    };
                }
            mesh.SetAllVertices(corners);
            mesh.SetAllIndices(GRID);
        }
    }
}
