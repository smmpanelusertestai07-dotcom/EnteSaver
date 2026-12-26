// results_screen.gd's _fit_cutout, _layout_table and _desaturate (smallui lane), on the flow lane's ResultsScreen:
// Build calls FitCutout(shade, side, low), FollowTable() and, for a DEFEAT, Desaturate(medal).
//   _fit_cutout     the screen keeps its content clear of a camera cutout (UI.safe_margins), its shades still reach
//                   the screen's edges: at once (call_deferred) and every second (a 1 s Timer, autostart), and when
//                   the screen is first shown (UI Toolkit builds it before)
//   _layout_table   page 2's table (Stats, or TeamTables) is min(screen width - 80, 1120) wide around the middle (up to twice
//                   REPORT_W more where its rows have REPORT: ReportRoom, new in Unity): when
//                   the screen's size changes (resized) and at once (call_deferred); the screen's width is its own
//                   (inside the cutout margins) once it has one over 10 px, else the canvas's
//   _desaturate     the DEFEAT medal in grey (the emblem art is orange): Godot's canvas_item shader on the medal,
//                   c = texture(TEXTURE, UV) * COLOR; l = dot(c.rgb, (0.299, 0.587, 0.114)); COLOR = (l * (0.95, 0.97,
//                   1.0), c.a), in the 2D's sRGB numbers. Grey(c) is linear in c's colour, so a polygon's vertex colours
//                   greyed are its pixels greyed (the colours between vertices are blends of theirs); a texture's
//                   texels are greyed into a copy with the tint's colour in it, drawn with a white tint of the tint's
//                   alpha. The copy is made once, outside a repaint, by a dry run of the drawing (the medal's emblem):
//                   from the texels when the texture is readable, else read back from the GPU (the UI's textures are
//                   not readable); without a graphics device (a -nographics run) the texture keeps its colours and
//                   only its tint is greyed.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    public sealed partial class ResultsScreen
    {
        /// <summary>_desaturate's weights (Rec. 601 luma) and the cool tint it gives the grey.</summary>
        public static readonly Vector3 LUMA = new Vector3(0.299f, 0.587f, 0.114f);
        public static readonly Vector3 GREY_TINT = new Vector3(0.95f, 0.97f, 1.0f);

        readonly List<VisualElement> shades = new List<VisualElement>(12);
        VisualElement corner;                   // (the dark of the hall's upper left corner: it begins at the screen's own edge)

        /// <summary>_build: the shades behind the content reach under the cutout (_shades), the content stays clear of
        /// it (_fit_cutout at once, then every second).</summary>
        void FitCutout(params VisualElement[] shadeLayers)
        {
            shades.AddRange(shadeLayers);
            schedule.Execute(ApplyCutout).Every(1000);           // the Timer: wait_time 1.0, autostart
            RegisterCallback<AttachToPanelEvent>(_ => ApplyCutout());
            ApplyCutout();                                       // at once when already shown
            schedule.Execute(ApplyCutout);                       // _fit_cutout.call_deferred()
        }

        /// <summary>_fit_cutout: the screen's offsets off the cutout's sides (left, right), its shades' the other way
        /// (nothing while it is not shown: Godot's is_inside_tree()).</summary>
        public void ApplyCutout()
        {
            if (panel == null)
                return;
            Vector2 m = UiKit.SafeMargins(this);
            style.left = m.x;                // offset_left = m.x
            style.right = m.y;               // offset_right = -m.y
            for (int i = 0; i < shades.Count; i++)
            {
                shades[i].style.left = -m.x;     // s.offset_left = -m.x
                shades[i].style.right = -m.y;    // s.offset_right = m.y
            }
            if (corner != null)
                corner.style.left = -m.x;
        }

        /// <summary>The hall behind the hero and behind page 2's table reaches the screen's edges as the shades do: nothing of the match
        /// stands in a strip beside a camera cutout.</summary>
        void ToTheEdges(params VisualElement[] halls)
        {
            foreach (VisualElement e in halls)
                if (e != null)
                    shades.Add(e);
        }

        /// <summary>_build_table / _build_team_tables: resized.connect(_layout_table); _layout_table.call_deferred().</summary>
        void FollowTable()
        {
            RegisterCallback<GeometryChangedEvent>(_ => LayoutTable());
            schedule.Execute(LayoutTable);
        }

        /// <summary>_layout_table: page 2's table, TableWidthFor(the screen's width) wide around the middle.</summary>
        public void LayoutTable()
        {
            if (tableBox == null)
                return;
            float w = TableWidthFor(layout.width, viewport.x, ReportRoom);
            tableBox.style.marginLeft = -w * 0.5f;      // _table.offset_left = -w * 0.5
            tableBox.style.width = w;                   // _table.offset_right = w * 0.5
        }

        /// <summary>_layout_table's width: min(vw - 80, 1120), vw the screen's width once over 10 px (none yet: NaN), else
        /// the canvas's (get_viewport_rect().size.x); `more`: what its rows have over Godot's (ReportRoom). With two signs at a row's
        /// end a narrow screen gives it all but 12 at each side.</summary>
        public static float TableWidthFor(float screenWidth, float canvasWidth, float more = 0f)
        {
            float vw = screenWidth > 10f ? screenWidth : canvasWidth;
            return Mathf.Min(vw - (more > 2f * REPORT_W ? 24f : 80f), 1120f + more);
        }

        // ---------------------------------------------------------------------------------------- _desaturate

        /// <summary>_medal.material = _desaturate(): everything `e` draws, greyed (its textures' grey copies made now).</summary>
        void Desaturate(DrawnElement e)
        {
            var draw = e.OnDraw;
            if (draw == null)
                return;
            var dry = new PolyCanvas();
            draw(dry, new Vector2(380f, 170f));
            foreach (var op in dry.Ops)
                if (op.Kind == PolyCanvas.OpKind.Texture)
                    GreyArt(op.Texture, op.Color, true);
            e.OnDraw = (ci, s) =>
            {
                draw(ci, s);
                GreyOut(ci);
            };
        }

        /// <summary>The shader's grey of a colour: l = dot(rgb, LUMA); (l * GREY_TINT, a).</summary>
        public static Color Grey(Color c)
        {
            float l = LUMA.x * c.r + LUMA.y * c.g + LUMA.z * c.b;
            return new Color(l * GREY_TINT.x, l * GREY_TINT.y, l * GREY_TINT.z, c.a);
        }

        /// <summary>The shader over a recorded drawing: each colour greyed, each texture drawn from its grey copy with
        /// the tint's colour in it (made beforehand: GreyArt; none, the texture as it is under a grey tint).</summary>
        public static void GreyOut(PolyCanvas ci)
        {
            for (int i = 0; i < ci.Ops.Count; i++)
            {
                var op = ci.Ops[i];
                switch (op.Kind)
                {
                    case PolyCanvas.OpKind.Polygon:
                        for (int k = op.Start; k < op.Start + op.Count; k++)
                            ci.PointColors[k] = Grey(ci.PointColors[k]);
                        break;
                    case PolyCanvas.OpKind.Texture:
                        var copy = GreyArt(op.Texture, op.Color, false);
                        if (copy != null)
                        {
                            op.Texture = copy;
                            op.Color = new Color(1f, 1f, 1f, op.Color.a);
                        }
                        else
                            op.Color = Grey(op.Color);
                        break;
                    default:
                        op.Color = Grey(op.Color);
                        break;
                }
                ci.Ops[i] = op;
            }
        }

        struct GreyCopy
        {
            public Texture Source;
            public Color Tint;
            public Texture2D Copy;
        }

        // the grey copies made (the emblem under DEFEAT's tint): kept while their texture lives
        static readonly List<GreyCopy> greyCopies = new List<GreyCopy>();

        /// <summary>The grey copy of `source` drawn under `tint` (its colour; the alpha stays the tint's): found, or made
        /// when `make` (null when it cannot be: no texels and no graphics device).</summary>
        public static Texture2D GreyArt(Texture source, Color tint, bool make)
        {
            if (source == null)
                return null;
            for (int i = greyCopies.Count - 1; i >= 0; i--)
            {
                var g = greyCopies[i];
                if (g.Source == null)
                {
                    if (g.Copy != null)
                        Free(g.Copy);
                    greyCopies.RemoveAt(i);
                    continue;
                }
                if (g.Source == source && g.Tint.r == tint.r && g.Tint.g == tint.g && g.Tint.b == tint.b)
                    return g.Copy;
            }
            if (!make)
                return null;
            var made = MakeGreyCopy(source, tint);
            greyCopies.Add(new GreyCopy { Source = source, Tint = tint, Copy = made });
            return made;
        }

        /// <summary>A texel greyed under `tint`: c = texel * tint (colour), l = dot(c, LUMA), (l * GREY_TINT, texel's alpha).</summary>
        public static Color32 GreyTexel(Color32 p, Color tint)
        {
            float l = LUMA.x * (p.r / 255f * tint.r) + LUMA.y * (p.g / 255f * tint.g) + LUMA.z * (p.b / 255f * tint.b);
            return new Color32(ToByte(l * GREY_TINT.x), ToByte(l * GREY_TINT.y), ToByte(l * GREY_TINT.z), p.a);
        }

        static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        static Texture2D MakeGreyCopy(Texture source, Color tint)
        {
            Texture2D copy = GreyCopyBeforeUpload(source, tint);
            // uploaded with its mips, then no longer readable: no CPU copy of its texels is kept (a third of a MB for the
            // 256 px emblem)
            if (copy != null)
                copy.Apply(source.mipmapCount > 1, true);
            return copy;
        }

        /// <summary>MakeGreyCopy's copy before its upload: mip 0's texels greyed (GreyTexel) and still readable, as the
        /// tests read them (the uploaded copy keeps none on the CPU); null as GreyArt's. The caller frees it.</summary>
        public static Texture2D GreyCopyBeforeUpload(Texture source, Color tint)
        {
            int w = source.width, h = source.height;
            if (w <= 0 || h <= 0)
                return null;
            Color32[] texels = ReadTexels(source, w, h);
            if (texels == null)
                return null;
            for (int i = 0; i < texels.Length; i++)
                texels[i] = GreyTexel(texels[i], tint);
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, source.mipmapCount > 1, false)
            {
                name = source.name + " (grey)",
                filterMode = source.filterMode,
                anisoLevel = source.anisoLevel,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            copy.SetPixels32(texels);
            return copy;
        }

        /// <summary>The texels of mip 0 as sRGB bytes: read when readable, else drawn into an sRGB render texture and read
        /// back (its bytes are the texture's); null without a graphics device.</summary>
        static Color32[] ReadTexels(Texture source, int w, int h)
        {
            if (source is Texture2D t2 && t2.isReadable)
                return t2.GetPixels32();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return null;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            Texture2D read = null;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                read = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                read.ReadPixels(new Rect(0f, 0f, w, h), 0, 0, false);
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
                if (read != null)
                    Free(read);
            }
        }

        static void Free(Object o)
        {
            if (Application.isPlaying)
                Object.Destroy(o);
            else
                Object.DestroyImmediate(o);
        }
    }
}
