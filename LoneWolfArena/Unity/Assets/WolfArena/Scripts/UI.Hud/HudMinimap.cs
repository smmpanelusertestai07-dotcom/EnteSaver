// HudMinimap (hud lane): scripts/hud_minimap.gd (main), the HUD's square minimap: the arena's top-down render
// (IArenaView.MinimapTexture over MapRect) shown whole (view_m), the walls outlined in white on a dark slate, the
// player's arrow with its view cone, the enemy as a red arrowhead at its place, pointing where it faces, only while
// in sight; out of sight its shots leave small red marks where they were fired that fade over HUD.SHOT_SHOW s (never
// its live position), its running steps red footprints; and the flood round the zone's circle, muddy brown with a thin cream
// edge (Godot: a white circle; Tools/ported_from/flood_ring.txt). By default (the setting
// minimap_turns) the map turns with the view: the player's arrow points up and everything on it turns with the map;
// a small N on the edge shows where north is. NORTH UP keeps north up and the arrow turns. Both are one transform
// (ViewXform: world X / Z, Godot's, to minimap units). It clips its drawing to its own rect (its element hides its
// overflow); until the render exists (first frames) a dark floor plan from the arena's obstacles stands in, and in the
// HUD editor a stand-in plan turned the way the setting says. The HUD places it from its layout. DUO / SQUAD: the
// teammates always, as dots in their list colour with their number (a knocked one in a red ring, one out of the round
// not at all: AllyMarks); every enemy as in the 1 vs 1, teammates never.
// Ported from the Godot Engine 4.7.2 (AdjustBcs: Image's adjust_bcs and its RGBA8 store, core/io/image.cpp), MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky,
// Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;

namespace WolfArena.UI.Hud
{
    /// What the match of a big map has to show on the small map (BayMapPage.cs; drawn by BayMiniPlaces.cs). World x, z.
    public interface IMapPlaces
    {
        /// The player's own pin, or null.
        Vector2? Mark { get; }
        /// How many places the water can take.
        int Count { get; }
        /// The four corners of place `i`, into `four`.
        void Corners(int i, Vector2[] four);
        /// s until the water comes into place `i`, told beforehand; negative: nothing is told.
        double Told(int i);
        /// The water is in place `i`.
        bool Broken(int i);
        /// The place the player is in, or -1.
        int Yours { get; }
    }

    public sealed class HudMinimap : IDisposable
    {
        public const double VIEW_M = MapWindow.NEAR;                       // metres shown on a map too big to show whole (view_m)
        public static readonly Color ARROW = UiKit.TEXT;     // player arrow (cyan, like the reference)
        public const double WHOLE_MAP_MAX = MapWindow.WHOLE_MAX;
        public const double PREVIEW_YAW = 0.6;
        const double TAU = Math.PI * 2.0;

        static readonly Rect[] Blocks =
        {
            new Rect(0.18f, 0.2f, 0.22f, 0.1f), new Rect(0.55f, 0.32f, 0.1f, 0.28f), new Rect(0.25f, 0.62f, 0.3f, 0.1f),
            new Rect(0.7f, 0.7f, 0.16f, 0.1f),
        };
        static readonly Color[] BlockCols =
        {
            UiColor.WithAlpha(UiKit.LINE, 0.34f), UiColor.WithAlpha(UiKit.LINE, 0.34f), UiColor.WithAlpha(UiKit.LINE, 0.34f), UiColor.WithAlpha(UiKit.LINE, 0.34f),
        };

        readonly VisualElement box;
        readonly Canvas2D canvas;
        readonly Vector2[] outline = new Vector2[5];
        readonly Vector2[] four = new Vector2[4];
        readonly Vector2[] five = new Vector2[5];
        readonly Color[] coneCols = new Color[4];
        HUD hud;
        IArenaView arena;
        double opacity = 1.0;
        Vector2 size;
        Rect placed = new Rect(float.NaN, float.NaN, 0f, 0f);
        Texture src;                    // the arena's render last looked at
        Texture2D tex;                  // the same, made ready (MapTexture)

        // ------------------------------------------------------------------ the flood

        /// The hall's plan on the small map: a veil over the floor, the covers in old cream (the low small things on it darker) with an
        /// edge of ink, on a ground of ink.
        static readonly Color32 VEIL = UiColor.WithAlpha(UiKit.LINE, 0.2f), COVER = UiColor.WithAlpha(UiKit.LINE, 0.62f), SMALL = UiColor.WithAlpha(UiKit.LINE, 0.34f);
        const float VEILED = 0.35f, COVERED = 0.9f, SMALL_M = 1.2f;
        const double PLAN_EDGE = 1.5, PLAN_SIDE = 200.0;          // minimap units: a cover's edge on a small map this wide
        const double GROUND = 0.92, WALLS = 2.5;

        /// The mud over the hall's floor outside the zone's circle, its little waves, and the line of foam that is its edge.
        public static readonly Color MUD = UiColor.WithAlpha(UiKit.MAP_WATER, 0.769f), WAVE = UiColor.WithAlpha(UiKit.LINE, 0.549f), EDGE = UiColor.WithAlpha(UiKit.LINE, 0.949f);

        const int ROUND = 36;                    // pieces of the water round the circle: their straight sides are within a third of a pixel of it
        const float STEP = 0.1f;                 // m, two fifths of a pixel: a circle that closes in is worked out, and painted, that often
        const float FAR = 700f;                  // m: past every map's end
        const int WAVES_X = 4, WAVES_Y = 3, WAVE_POINTS = 5, EDGE_POINTS = 52;
        const float WAVE_LONG = 3.8f, WAVE_HIGH = 0.45f;     // m

        readonly List<Vector2>[] water = new List<Vector2>[ROUND];       // each a convex piece, cut to the hall (world X / Z); empty: none there
        readonly List<Vector2> cut = new List<Vector2>(10);
        readonly List<Vector2> waves = new List<Vector2>(WAVES_X * WAVES_Y);      // the middles of the hall's little waves
        readonly List<Vector2> wave = new List<Vector2>(WAVE_POINTS);
        Rect floodHall;
        Vector2 floodMiddle;
        float floodRadius = -1f;
        int floodBoxes = -1;

        /// The minimap's element (an absolute box over the HUD that clips its canvas) drawn with `fonts`.
        public HudMinimap(IUiFonts fonts = null)
        {
            box = new VisualElement { name = "Minimap", pickingMode = PickingMode.Ignore };
            box.style.position = Position.Absolute;
            box.style.overflow = Overflow.Hidden;          // clip_contents
            canvas = Canvas2D.ForMatch(fonts, "MinimapCanvas", DrawOn);
            box.Add(canvas);
        }

        public VisualElement Element => box;

        /// The minimap's size in canvas units (Control.size).
        public Vector2 Size => size;

        /// The HUD whose player, marks and settings it shows, in `a`.
        public void Bind(HUD h, IArenaView a)
        {
            hud = h;
            arena = a;
        }

        /// _place_minimap: its rect on the HUD and its opacity (the layout's "o").
        public void Place(Rect r, double o)
        {
            opacity = o;
            size = r.size;
            if (r == placed)
                return;
            placed = r;
            box.style.left = r.x;
            box.style.top = r.y;
            box.style.width = r.width;
            box.style.height = r.height;
            canvas.Size = r.size;
        }

        /// Off while this player's gun page has the screen (HUD.GunPage).
        public bool Shown
        {
            get => shown;
            set
            {
                if (value == shown)
                    return;
                shown = value;
                box.style.visibility = value ? StyleKeyword.Null : Visibility.Hidden;
            }
        }
        bool shown = true;

        public void QueueRedraw() => canvas.QueueRedraw();

        /// What a big map's match shows on the small map besides (null in the hall).
        public IMapPlaces Places { get; set; }
        readonly BayMiniPlaces places = new BayMiniPlaces();

        readonly MapWindow window = new MapWindow();

        /// `delta` seconds later: the window of a map that is not shown whole opens while the flood's edge is out of its sight.
        public void Step(double delta)
        {
            if (arena == null || hud?.Player == null)
                return;
            Rect mr = arena.MapRect;
            double gap = arena.ZoneRadius < NO_FLOOD ? Math.Abs(Vector2.Distance(XZ(hud.Player.Position), XZ(arena.ZoneCenter)) - arena.ZoneRadius) : -1.0;
            window.Step(Math.Max(mr.width, mr.height), gap, delta);
        }

        /// From this radius on there is no flood (against the target dummy: 999 m).
        const float NO_FLOOD = 900f;

        double Metres(Rect mr) => window.View > 0.0 && !MapWindow.Whole(Math.Max(mr.width, mr.height)) ? window.View : ViewM(mr);

        public void Dispose()
        {
            tex = null;                 // (the arena's)
            src = null;
        }

        // ------------------------------------------------------------------ the map's render

        /// The arena's render, made ready once: adjusted and veiled, with the hall's covers drawn on it as a plan (Adjust), with
        /// mipmaps (it is drawn ~2.5x smaller than rendered), sent to the GPU and then given up by the CPU. In the render's own texture: Godot makes a second picture of it, which a phone would hold beside
        /// the first. It stays the arena's, who frees it with the match; one the CPU has given up already was made ready
        /// before (by a HUD made anew in the same match) and is drawn as it is.
        Texture2D MapTexture()
        {
            Texture s = arena.MinimapTexture;
            if (!ReferenceEquals(s, src))
            {
                src = s;
                tex = s as Texture2D;
                if (tex != null && tex.isReadable)
                {
                    Adjust(tex, arena.MapRect, arena.Obstacles);
                    tex.filterMode = FilterMode.Trilinear;      // TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
                    tex.Apply(true, true);
                }
            }
            return tex;
        }

        /// The render's pixels as the small map shows them, in `t` itself, on the CPU: Godot's adjust_bcs, the veil, and over them the
        /// covers `boxes` of the hall `map` (world X / Z). The arena's RGBA8 where they lie (nothing is allocated), any other format
        /// through a copy. Drawn into the picture once, the plan costs no frame anything, and turns with it without a jagged edge.
        public static void Adjust(Texture2D t, Rect map = default, IReadOnlyList<Rect> boxes = null)
        {
            if (t.format == TextureFormat.RGBA32)
            {
                Plan(t.GetPixelData<Color32>(0).AsSpan(), t.width, t.height, map, boxes);
                return;
            }
            Color32[] px = t.GetPixels32();
            Plan(px, t.width, t.height, map, boxes);
            t.SetPixels32(px);
        }

        static void Plan(Span<Color32> px, int w, int h, Rect map, IReadOnlyList<Rect> boxes)
        {
            const float BRIGHTNESS = 0.85f, CONTRAST = 1.15f, SATURATION = 1.25f;
            for (int i = 0; i < px.Length; i++)
                px[i] = Over(Adjusted(px[i], BRIGHTNESS, CONTRAST, SATURATION), VEIL, VEILED);
            if (boxes == null || map.width <= 0f || map.height <= 0f)
                return;
            float edge = (float)(PLAN_EDGE * ViewM(map) / PLAN_SIDE);
            for (int i = 0; i < boxes.Count; i++)                       // (all the edges first: covers side by side are one shape)
                Fill(px, w, h, map, boxes[i], edge, UiKit.INK, 1f);
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < boxes.Count; i++)
                {
                    bool small = Math.Min(boxes[i].width, boxes[i].height) < SMALL_M - 0.01f;
                    if (small == (pass == 1))
                        Fill(px, w, h, map, boxes[i], 0f, small ? SMALL : COVER, COVERED);
                }
        }

        /// `box` grown by `more` m on every side, `part` of `c` over the picture's pixels: its top row is the hall's north, the least z.
        static void Fill(Span<Color32> px, int w, int h, Rect map, Rect box, float more, Color32 c, float part)
        {
            float kx = w / map.width, ky = h / map.height;
            int x0 = Math.Max(Mathf.RoundToInt((box.xMin - more - map.xMin) * kx), 0), x1 = Math.Min(Mathf.RoundToInt((box.xMax + more - map.xMin) * kx), w);
            int y0 = Math.Max(Mathf.RoundToInt((map.yMax - box.yMax - more) * ky), 0), y1 = Math.Min(Mathf.RoundToInt((map.yMax - box.yMin + more) * ky), h);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    px[y * w + x] = Over(px[y * w + x], c, part);
        }

        /// `part` of the colour `c` over `under`.
        public static Color32 Over(Color32 under, Color32 c, float part)
        {
            byte Mix(byte a, byte b) => (byte)(a + (b - a) * part + 0.5f);
            return new Color32(Mix(under.r, c.r), Mix(under.g, c.g), Mix(under.b, c.b), under.a);
        }

        /// Godot's Image.adjust_bcs on RGBA8 pixels.
        public static void AdjustBcs(Color32[] px, float brightness, float contrast, float saturation)
        {
            for (int i = 0; i < px.Length; i++)
                px[i] = Adjusted(px[i], brightness, contrast, saturation);
        }

        /// Image.adjust_bcs on one pixel: brightness scales, contrast from mid grey, saturation from the pixel's grey;
        /// stored back as Godot stores a channel (clamped, truncated).
        static Color32 Adjusted(Color32 c, float brightness, float contrast, float saturation)
        {
            float r = c.r / 255f * brightness, g = c.g / 255f * brightness, b = c.b / 255f * brightness;
            r = 0.5f + (r - 0.5f) * contrast;
            g = 0.5f + (g - 0.5f) * contrast;
            b = 0.5f + (b - 0.5f) * contrast;
            float center = (r + g + b) / 3f;
            r = center + (r - center) * saturation;
            g = center + (g - center) * saturation;
            b = center + (b - center) * saturation;
            return new Color32(Byte(r), Byte(g), Byte(b), c.a);
        }

        static byte Byte(float v) => (byte)GMath.Clampf(v * 255.0, 0.0, 255.0);

        // ------------------------------------------------------------------ the view (hud_minimap.gd's statics)

        /// Whether the minimap turns with the view (the setting minimap_turns; true unless set to NORTH UP).
        bool Turns() => hud == null || hud.MinimapTurns;

        /// Metres the minimap shows edge to edge on a map: the whole map (its longer side + 5 %), like the reference's
        /// whole-cage minimap; VIEW_M (a window round the player) only on maps too big for that.
        public static double ViewM(Rect mr)
        {
            return MapWindow.Rest(Math.Max(mr.width, mr.height));
        }

        /// The world point (X / Z) in the minimap's middle: the player, moved in so that at most ~10 % of the view lies
        /// outside the map (a view wider than the map: the map's centre on that axis).
        public static Vector2 ViewCenter(Vector2 pp, Rect mr, double vm)
        {
            Vector2 c = pp;
            double slack = vm * 0.1;
            for (int ax = 0; ax < 2; ax++)
            {
                if (vm >= mr.size[ax])
                    c[ax] = mr.center[ax];
                else
                    c[ax] = (float)GMath.Clampf(pp[ax], mr.position[ax] + vm * 0.5 - slack, mr.max[ax] - vm * 0.5 + slack);
            }
            return c;
        }

        /// World X / Z (metres) to minimap units for a minimap `side` units square on the map `mr` for the player at
        /// `pp` looking along `yaw` (Fighter.aim_yaw: forward is (-sin, -cos) in X / Z, north is -Z). `turn`: the map
        /// turned by yaw so the player's forward is up; else north up.
        public static Transform2D ViewXform(Vector2 pp, double yaw, double side, Rect mr, bool turn, double metres = 0.0)
        {
            double vm = metres > 0.0 ? metres : ViewM(mr);
            float k = (float)(side / vm);
            Vector2 c = ViewCenter(pp, mr, vm);
            if (turn)
                return new Transform2D((float)yaw, new Vector2(k, k), 0f, new Vector2((float)side, (float)side) * 0.5f)
                    * new Transform2D(0f, Vector2.one, 0f, -c);
            Vector2 origin = c - new Vector2((float)vm, (float)vm) * 0.5f;
            return new Transform2D(0f, new Vector2(k, k), 0f, -origin * k);
        }

        /// A world direction (X / Z) as drawn on the minimap, unit length.
        public static Vector2 ViewDir(Transform2D xf, Vector2 d) => Normalized(xf.BasisXform(d));

        /// The part of the world the minimap shows (X / Z), as a rect that covers it: a turned map's corners reach out
        /// to half the diagonal.
        public static Rect ViewWorldRect(Transform2D xf, double side)
        {
            Transform2D inv = xf.AffineInverse();
            Vector2 p = inv.Xform(Vector2.zero);
            float x0 = p.x, x1 = p.x, y0 = p.y, y1 = p.y;
            for (int i = 0; i < 3; i++)
            {
                Vector2 q = inv.Xform(i == 0 ? new Vector2((float)side, 0f) : i == 1 ? new Vector2(0f, (float)side) : new Vector2((float)side, (float)side));
                x0 = Math.Min(x0, q.x);
                x1 = Math.Max(x1, q.x);
                y0 = Math.Min(y0, q.y);
                y1 = Math.Max(y1, q.y);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        /// Godot's Rect2.intersection: the overlap, or an empty rect when they do not overlap.
        public static Rect Intersection(Rect a, Rect b)
        {
            if (a.x >= b.xMax || a.xMax <= b.x || a.y >= b.yMax || a.yMax <= b.y)
                return new Rect();
            float x0 = Math.Max(a.x, b.x), y0 = Math.Max(a.y, b.y);
            return new Rect(x0, y0, Math.Min(a.xMax, b.xMax) - x0, Math.Min(a.yMax, b.yMax) - y0);
        }

        /// Godot's Vector2.normalized(): (0, 0) stays (0, 0).
        static Vector2 Normalized(Vector2 v)
        {
            double l = Math.Sqrt((double)v.x * v.x + (double)v.y * v.y);
            return l == 0.0 ? Vector2.zero : new Vector2((float)(v.x / l), (float)(v.y / l));
        }

        /// Godot's Vector2.rotated(angle).
        static Vector2 Rotated(Vector2 v, double a)
        {
            double c = Math.Cos(a), s = Math.Sin(a);
            return new Vector2((float)(v.x * c - v.y * s), (float)(v.x * s + v.y * c));
        }

        static Vector2 XZ(Vector3 p) => new Vector2(p.x, -p.z);

        /// A teammate's mark (ally_marks' dictionary): where on the minimap, its number (badge), knocked or not.
        public struct AllyMark
        {
            public Vector2 Pos;
            public int N;
            public bool Knocked;
            public Vector2 Look;          // where he looks (minimap units, length 1)
        }

        readonly List<AllyMark> allies = new List<AllyMark>(4);

        /// hud_minimap.gd ally_marks(team, xf): the teammates' marks (the player's own arrow aside) for every teammate
        /// still in the round, through the view's transform `xf` (ViewXform), into `into` (cleared first); none
        /// without a team layer.
        public static void AllyMarks(HudTeam team, Transform2D xf, List<AllyMark> into)
        {
            into.Clear();
            if (team == null)
                return;
            IFighterView me = team.Player();
            IReadOnlyList<IFighterView> list = team.Members(team.MyTeam());
            for (int i = 0; i < list.Count; i++)
            {
                IFighterView f = list[i];
                if (f == null)
                    continue;
                string st = team.Status(f);
                if (f == me || st == "out" || st == "left")
                    continue;
                into.Add(new AllyMark { Pos = xf.Xform(XZ(f.Position)), N = i + 1, Knocked = st == "knocked", Look = LookOf(xf, HudFighters.AimYaw(f)) });
            }
        }

        static Vector2 LookOf(Transform2D xf, double yaw) => ViewDir(xf, new Vector2((float)-Math.Sin(yaw), (float)-Math.Cos(yaw)));

        static Color A(Color c, double a) => new Color(c.r, c.g, c.b, (float)a);

        /// A mate's disc and his number, the player's own arrow, an enemy's; how far inside the frame who is outside the window stands,
        /// and how large (minimap units).
        const float MATE_R = 9f, OWN_ARROW = 10.5f, FOE_ARROW = 8f, EDGE_IN = 14f, OUTSIDE = 0.8f;
        const int MATE_FS = 13;

        /// A mate: his number on his colour with a tick toward where he looks; knocked down a white cross on marigold. Outside the
        /// window he stands on its edge in his direction, a little smaller.
        void Mate(ICanvas2D ci, in AllyMark m, Vector2 s, bool window, double o)
        {
            double x = m.Pos.x, y = m.Pos.y;
            float k = window && MapWindow.Clamp(ref x, ref y, s.x, EDGE_IN) ? OUTSIDE : 1f, r = MATE_R * k;
            var p = new Vector2((float)x, (float)y);
            Color col = m.Knocked ? UiKit.TEXT : HudTeam.SlotColor(m.N);
            if (!m.Knocked)
            {
                var across = new Vector2(m.Look.y, -m.Look.x);
                tick[0] = p + m.Look * (r + 5f);
                tick[1] = p + m.Look * (r - 1f) + across * 4f;
                tick[2] = p + m.Look * (r - 1f) - across * 4f;
                ci.DrawColoredPolygon(tick, A(col, o));
            }
            ci.DrawCircle(p, r + 1.4f, new Color(0f, 0f, 0f, (float)(0.6 * o)), true, -1f, true);
            ci.DrawCircle(p, r, A(col, o), true, -1f, true);
            if (m.Knocked)
            {
                float a = r * 0.62f, w = r * 0.42f;
                ci.DrawRect(new Rect(p.x - a, p.y - w * 0.5f, a * 2f, w), new Color(1f, 1f, 1f, (float)o));
                ci.DrawRect(new Rect(p.x - w * 0.5f, p.y - a, w, a * 2f), new Color(1f, 1f, 1f, (float)o));
                return;
            }
            HudDraw.Text(ci, HUD.Num(m.N), p + new Vector2(0f, 0.5f), (int)(MATE_FS * k), A(HudTeam.SLOT_INK, o), 1, 0, "number");
        }

        readonly Vector2[] tick = new Vector2[3];

        /// The team's marks (HudNet): a drop of 12 of 960 where each stands, an enemy's in vermilion; outside the window on its edge.
        void DrawMarks(ICanvas2D ci, Transform2D xf, Vector2 s, bool window, double o)
        {
            HudNet net = hud.Net;
            for (int i = 0; net != null && i < net.Marks; i++)
            {
                double solid = net.Mark(i, out Vector3 at, out Color col) * o;
                if (solid <= 0.0)
                    continue;
                Vector2 p = xf.Xform(XZ(at));
                double x = p.x, y = p.y;
                if (window)
                    MapWindow.Clamp(ref x, ref y, s.x, EDGE_IN);
                HudNet.Drop(ci, new Vector2((float)x, (float)y), 5.6f, A(col, solid), new Color(0f, 0f, 0f, (float)(0.75 * solid)));
            }
        }

        /// The player's own pin on a big map; beyond the window its head alone, held at the frame.
        void DrawPin(ICanvas2D ci, Transform2D xf, Vector2 s, bool window, double o)
        {
            if (!(Places?.Mark is Vector2 at) || o < 0.05)
                return;
            Vector2 p = xf.Xform(at);
            double x = p.x, y = p.y;
            if (window)
                MapWindow.Clamp(ref x, ref y, s.x, EDGE_IN);
            var to = new Vector2((float)x, (float)y);
            if ((to - p).sqrMagnitude < 1f)
            {
                BayMapPage.Pin(ci, p, 36f, four);
                return;
            }
            ci.DrawCircle(to, 11f, A(UiKit.INK, o));
            ci.DrawCircle(to, 9f, A(BayMapPage.Marigold, o));
            ci.DrawCircle(to, 3.6f, A(UiKit.INK, o));
        }

        /// The place that stays dry to the end: a dashed teal ring, from ten seconds before the flood moves until it is closed.
        void DrawGoal(ICanvas2D ci, Transform2D xf, double k, Vector2 s, bool window, double o)
        {
            if (arena.Practice || !MapWindow.GoalShown(arena.Phase, arena.Stage(), arena.ZoneState, arena.ZoneNext()) || !(arena.ZoneGoal is Vector3 goal))
                return;
            Vector2 at = xf.Xform(XZ(goal));
            double x = at.x, y = at.y;
            if (window)
                MapWindow.Clamp(ref x, ref y, s.x, EDGE_IN);
            var p = new Vector2((float)x, (float)y);
            float r = (float)Math.Max(GOAL_M * k, GOAL_R), dash = (float)(TAU / GOAL_DASHES);
            ci.DrawArc(p, r, 0f, (float)TAU, 33, A(UiKit.GLASS, 0.7 * o), 4.2f, true);
            for (int i = 0; i < GOAL_DASHES; i++)
                ci.DrawArc(p, r, dash * i, dash * (i + 0.62f), 4, A(UiKit.TEXT, o), 2.4f, true);
        }

        const double GOAL_M = 4.0, GOAL_R = 10.5;
        const int GOAL_DASHES = 12;

        // ------------------------------------------------------------------ the flood

        /// The water in the hall `mr` outside the circle `middle`, `radius` (world X / Z), through the view's transform `xf`, `k`
        /// minimap units a metre: under the walls' outline and the marks. Its shape is worked out only when the circle has moved by STEP.
        void DrawFlood(ICanvas2D ci, Rect mr, Vector2 middle, float radius, Transform2D xf, double k, double o)
        {
            middle = new Vector2(Mathf.Round(middle.x / STEP) * STEP, Mathf.Round(middle.y / STEP) * STEP);
            radius = Mathf.Round(radius / STEP) * STEP;
            if (mr != floodHall || middle != floodMiddle || radius != floodRadius)
                Pour(mr, middle, radius);
            bool any = false;
            Color mud = A(MUD, MUD.a * o);
            for (int i = 0; i < ROUND; i++)
            {
                if (water[i].Count < 3)
                    continue;
                if (!any)
                    ci.DrawSetTransformMatrix(xf);
                any = true;
                ci.DrawColoredPolygon(water[i], mud);
            }
            if (any)
            {
                ci.DrawSetTransformMatrix(Transform2D.Identity);
                int boxes = arena.Obstacles?.Count ?? 0;
                if (boxes != floodBoxes)
                    Ripple(mr, boxes);
                Color line = A(WAVE, WAVE.a * o);
                float clear = radius + WAVE_LONG * 0.5f + 0.4f;
                float step = (float)(WAVE_LONG * k / (WAVE_POINTS - 1)), high = (float)(WAVE_HIGH * k);
                for (int w = 0; w < waves.Count; w++)
                {
                    if ((waves[w] - middle).sqrMagnitude < clear * clear)
                        continue;
                    Vector2 c = xf.Xform(waves[w]);
                    wave.Clear();
                    for (int i = 0; i < WAVE_POINTS; i++)       // level, up, level, down, level
                        wave.Add(new Vector2(c.x + step * (i - WAVE_POINTS / 2), c.y + (i % 2 == 0 ? 0f : i == 1 ? -high : high)));
                    ci.DrawPolyline(wave, line, 1.1f, true);
                }
            }
            var far = new Vector2(Mathf.Max(middle.x - mr.xMin, mr.xMax - middle.x), Mathf.Max(middle.y - mr.yMin, mr.yMax - middle.y));
            if (radius < far.magnitude)                                 // (a circle round the whole hall is no edge of anything)
                ci.DrawArc(xf.Xform(middle), (float)(radius * k), 0f, (float)TAU, EDGE_POINTS, A(EDGE, EDGE.a * o), 1.6f, true);
        }

        /// The hall outside the circle in convex pieces, each cut off at the hall's four walls.
        void Pour(Rect mr, Vector2 middle, float radius)
        {
            if (mr != floodHall)
                floodBoxes = -1;
            floodHall = mr;
            floodMiddle = middle;
            floodRadius = radius;
            for (int i = 0; i < ROUND; i++)
            {
                List<Vector2> piece = water[i] ??= new List<Vector2>(10);
                piece.Clear();
                Vector2 a = Way(i), b = Way(i + 1);
                piece.Add(middle + a * radius);
                piece.Add(middle + a * FAR);
                piece.Add(middle + b * FAR);
                piece.Add(middle + b * radius);
                Cut(piece, 0, mr.xMin, 1f);
                Cut(piece, 0, mr.xMax, -1f);
                Cut(piece, 1, mr.yMin, 1f);
                Cut(piece, 1, mr.yMax, -1f);
            }
        }

        static Vector2 Way(int i)
        {
            double turn = i % ROUND * TAU / ROUND;
            return new Vector2((float)Math.Cos(turn), (float)Math.Sin(turn));
        }

        /// What of the convex `piece` lies on one side of a wall: where its `axis` is over `at` (`side` 1) or under it (-1).
        void Cut(List<Vector2> piece, int axis, float at, float side)
        {
            cut.Clear();
            for (int i = 0; i < piece.Count; i++)
            {
                Vector2 p = piece[i], q = piece[(i + 1) % piece.Count];
                float dp = (p[axis] - at) * side, dq = (q[axis] - at) * side;
                if (dp >= 0f)
                    cut.Add(p);
                if (dp > 0f && dq < 0f || dp < 0f && dq > 0f)
                    cut.Add(p + (q - p) * (dp / (dp - dq)));
            }
            piece.Clear();
            for (int i = 0; i < cut.Count; i++)
                piece.Add(cut[i]);
        }

        /// Where the little waves of the whole hall lie: in rows, none on a box. They lie level on the glass however the map turns.
        void Ripple(Rect mr, int boxes)
        {
            floodBoxes = boxes;
            waves.Clear();
            for (int y = 0; y < WAVES_Y; y++)
                for (int x = 0; x < WAVES_X; x++)
                {
                    var c = new Vector2(mr.x + mr.width * (x + (y % 2 == 0 ? 0.36f : 0.7f)) / WAVES_X, mr.y + mr.height * (y + 0.5f) / WAVES_Y);
                    bool dry = false;
                    for (int b = 0; b < boxes && !dry; b++)
                        dry = arena.Obstacles[b].Contains(c);
                    if (!dry)
                        waves.Add(c);
                }
        }

        // ------------------------------------------------------------------ drawing

        /// hud_minimap.gd _draw on `ci` (the minimap's canvas; a test's RecordingCanvas).
        public void DrawOn(ICanvas2D ci)
        {
            Vector2 s = size;
            double o = opacity;
            HudPlayer player = hud?.Player;
            bool none = hud == null || hud.EditorMode || arena == null || player == null;
            bool plan = !none && MapWindow.Whole(Math.Max(arena.MapRect.width, arena.MapRect.height));     // (a hall, not a window on a big map)
            ci.DrawRect(new Rect(Vector2.zero, s), plan ? A(UiKit.INK, GROUND * o) : A(HudDraw.SLOT_BG, 0.76 * o));    // else the weapon panel's dark ground
            if (none)
            {
                Placeholder(ci, s, o, Turns());
                Frame(ci, s, o);
                return;
            }
            Rect mr = arena.MapRect;
            Vector2 pp = XZ(player.Position);
            bool turn = Turns();
            double yaw = player.AimYaw;
            double metres = Metres(mr);
            bool part = !plan;
            Transform2D xf = ViewXform(pp, yaw, s.x, mr, turn, metres);
            double k = s.x / metres;
            // The floor plan: drawn in world units through the view's transform, only the part on screen.
            Rect shown = Intersection(ViewWorldRect(xf, s.x), mr);
            Texture2D t = MapTexture();
            if (t != null)
            {
                if (shown.width > 0f && shown.height > 0f)
                {
                    var ts = new Vector2(t.width, t.height);
                    ci.DrawSetTransformMatrix(xf);
                    Vector2 at = Vector2.Scale(new Vector2((shown.x - mr.x) / mr.width, (shown.y - mr.y) / mr.height), ts);
                    Vector2 sz = Vector2.Scale(new Vector2(shown.width / mr.width, shown.height / mr.height), ts);
                    ci.DrawTextureRectRegion(t, shown, new Rect(at, sz), new Color(1f, 1f, 1f, (float)o));
                    ci.DrawSetTransformMatrix(Transform2D.Identity);
                }
            }
            else
            {
                ci.DrawSetTransformMatrix(xf);
                IReadOnlyList<Rect> obstacles = arena.Obstacles;
                for (int i = 0; obstacles != null && i < obstacles.Count; i++)
                    ci.DrawRect(obstacles[i], A(Math.Min(obstacles[i].width, obstacles[i].height) < SMALL_M - 0.01f ? SMALL : COVER, COVERED * o));
                ci.DrawSetTransformMatrix(Transform2D.Identity);
            }
            // The flood round the safe zone (once the fight started).
            if (arena.ZoneRadius < NO_FLOOD)
                DrawFlood(ci, mr, XZ(arena.ZoneCenter), arena.ZoneRadius, xf, k, o);
            DrawGoal(ci, xf, k, s, part, o);
            if (part)
                places.Draw(ci, Places, xf, pp, s.x, o);
            // The arena's walls: a line, always (the reference's cage outline).
            outline[0] = xf.Xform(mr.position);
            outline[1] = xf.Xform(new Vector2(mr.xMax, mr.y));
            outline[2] = xf.Xform(mr.max);
            outline[3] = xf.Xform(new Vector2(mr.x, mr.yMax));
            outline[4] = outline[0];
            ci.DrawPolyline(outline, plan ? A(UiKit.TEXT, o) : UiColor.WithAlpha(UiKit.LINE, (float)(0.85 * o)), plan ? (float)WALLS : 1.6f, true);
            // Enemy footsteps: red footprints that fade out.
            IReadOnlyList<HUD.MapMark> steps = hud.Steps;
            for (int i = 0; i < steps.Count; i++)
            {
                HUD.MapMark st = steps[i];
                Vector2 d = ViewDir(xf, new Vector2(st.Dir.x, st.Dir.y));
                Vector2 fp = xf.Xform(new Vector2(st.P.x, st.P.y)) + new Vector2(-d.y, d.x) * st.Side * 2.6f;
                ci.DrawSetTransform(fp, (float)Math.Atan2(-d.x, d.y), new Vector2(0.6f, 1.0f));
                ci.DrawCircle(Vector2.zero, 4.4f, UiColor.WithAlpha(UiKit.THEIRS, (float)(0.85 * o * GMath.Clampf(st.T / 0.8, 0.0, 1.0))), true, -1f, true);
            }
            ci.DrawSetTransform(Vector2.zero);
            // Teammates (DUO / SQUAD): dots numbered and coloured as the team list's boxes, always.
            HudTeam team = hud.Team;
            DrawMarks(ci, xf, s, part, o);
            DrawPin(ci, xf, s, part, o);
            AllyMarks(team, xf, allies);
            for (int i = 0; i < allies.Count; i++)
                Mate(ci, allies[i], s, part, o);
            // Enemy shots fired out of sight: small red marks where they were, fading.
            IReadOnlyList<HUD.MapMark> shots = hud.ShotsHeard;
            for (int i = 0; i < shots.Count; i++)
            {
                HUD.MapMark sh = shots[i];
                Vector2 sp = xf.Xform(new Vector2(sh.P.x, sh.P.y));
                double fade = GMath.Clampf(sh.T / HUD.SHOT_SHOW, 0.0, 1.0);
                ci.DrawCircle(sp, 4.2f, new Color(0f, 0f, 0f, (float)(0.45 * o * fade)), true, -1f, true);
                ci.DrawCircle(sp, 3.0f, UiColor.WithAlpha(UiKit.THEIRS, (float)(0.95 * o * fade)), true, -1f, true);
            }
            // Enemies in sight: a red arrowhead pointing where each one faces.
            IReadOnlyList<IFighterView> fighters = arena.Fighters;
            IFighterView me = player.Fighter;
            for (int i = 0; fighters != null && i < fighters.Count; i++)
            {
                IFighterView f = fighters[i];
                if (f == null || f == me || !f.Alive || !hud.Seen(f))
                    continue;
                if (team != null && f.Team == team.MyTeam())
                    continue;
                Vector2 ep = xf.Xform(XZ(f.Position));
                double fy = HudFighters.AimYaw(f);
                Vector2 ed = ViewDir(xf, new Vector2((float)-Math.Sin(fy), (float)-Math.Cos(fy)));
                var es = new Vector2(ed.y, -ed.x);
                const float e = FOE_ARROW;
                four[0] = ep + ed * e * 1.35f;
                four[1] = ep - ed * e * 0.8f + es * e * 0.95f;
                four[2] = ep - ed * e * 0.3f;
                four[3] = ep - ed * e * 0.8f - es * e * 0.95f;
                ci.DrawColoredPolygon(four, UiColor.WithAlpha(UiKit.THEIRS, (float)o));
                Close(four);
                ci.DrawPolyline(five, new Color(0f, 0f, 0f, (float)(0.7 * o)), 1.4f, true);
            }
            // Player: view cone + arrow (straight up on a turned map).
            PlayerArrow(ci, xf.Xform(pp), ViewDir(xf, new Vector2((float)-Math.Sin(yaw), (float)-Math.Cos(yaw))), s, o);
            if (turn)
                NorthMark(ci, ViewDir(xf, new Vector2(0f, -1f)), s, o);
            Frame(ci, s, o);
        }

        void Close(Vector2[] pts)
        {
            for (int i = 0; i < 4; i++)
                five[i] = pts[i];
            five[4] = pts[0];
        }

        /// The player's view cone and arrow at `p`, pointing along `dir` (minimap units).
        void PlayerArrow(ICanvas2D ci, Vector2 p, Vector2 dir, Vector2 s, double o)
        {
            float cone = s.x * 0.42f;
            double halfFov = GMath.DegToRad(34.0);
            four[0] = p;
            four[1] = p + Rotated(dir, -halfFov) * cone;
            four[2] = p + dir * cone * 1.04f;
            four[3] = p + Rotated(dir, halfFov) * cone;
            coneCols[0] = UiColor.WithAlpha(UiKit.LINE, (float)(0.34 * o));
            coneCols[1] = new Color(1f, 1f, 1f, 0f);
            coneCols[2] = coneCols[1];
            coneCols[3] = coneCols[1];
            ci.DrawPolygon(four, coneCols);
            var side = new Vector2(dir.y, -dir.x);
            const float a = OWN_ARROW;
            four[0] = p + dir * a * 1.3f;
            four[1] = p - dir * a * 0.8f + side * a;
            four[2] = p - dir * a * 0.25f;
            four[3] = p - dir * a * 0.8f - side * a;
            ci.DrawColoredPolygon(four, A(ARROW, o));
            Close(four);
            ci.DrawPolyline(five, new Color(0f, 0f, 0f, (float)(0.7 * o)), 1.8f, true);
        }

        /// Where north is on a turned map: a small N on a dark disc at the frame's edge, in north's direction from the
        /// middle (`n`, unit length, minimap units).
        static void NorthMark(ICanvas2D ci, Vector2 n, Vector2 s, double o)
        {
            double r = Math.Max(7.0, s.x * 0.045);
            Vector2 c = s * 0.5f + n / Math.Max(Math.Abs(n.x), Math.Abs(n.y)) * (float)(s.x * 0.5 - r - 3.0);
            ci.DrawCircle(c, (float)r, UiColor.WithAlpha(UiKit.GLASS, (float)(0.62 * o)), true, -1f, true);
            ci.DrawCircle(c, (float)r, UiColor.WithAlpha(UiKit.LINE, (float)(0.35 * o)), false, 1f, true);
            HudDraw.Text(ci, "N", c + new Vector2(0f, 0.5f), (int)(r * 1.25), new Color(1f, 1f, 1f, (float)(0.95 * o)), 1, 0, "bold");
        }

        /// A plain dark square like the reference's map: one dark hairline round it, no light inner line.
        static void Frame(ICanvas2D ci, Vector2 s, double o)
        {
            ci.DrawRect(new Rect(Vector2.zero, s), new Color(0f, 0f, 0f, (float)(0.5 * o)), false, 1f);
        }

        /// Editor / loading stand-in: dark plan with a few blocks and the arrow. `turn` (the setting): the plan turned
        /// by PREVIEW_YAW with the arrow up and the N mark; north up, the plan straight and the arrow turned instead.
        void Placeholder(ICanvas2D ci, Vector2 s, double o, bool turn)
        {
            Vector2 c = s * 0.5f;
            ci.DrawSetTransform(c, turn ? (float)PREVIEW_YAW : 0f);
            var g = UiColor.WithAlpha(UiKit.LINE, (float)(0.05 * o));
            for (int i = -3; i < 10; i++)
            {
                float f = (float)(s.x * i / 6.0 - c.x);
                ci.DrawLine(new Vector2(f, -s.y), new Vector2(f, s.y), g, 1f);
                ci.DrawLine(new Vector2(-s.x, f), new Vector2(s.x, f), g, 1f);
            }
            for (int i = 0; i < Blocks.Length; i++)
            {
                Rect b = Blocks[i];
                ci.DrawRect(new Rect(Vector2.Scale(b.position, s) - c, Vector2.Scale(b.size, s)), A(BlockCols[i], 0.55 * o));
            }
            ci.DrawRect(new Rect(s * 0.06f - c, s * 0.88f), UiColor.WithAlpha(UiKit.LINE, (float)(0.45 * o)), false, 1.5f);
            ci.DrawSetTransform(Vector2.zero);
            Vector2 d = turn ? new Vector2(0f, -1f) : Rotated(new Vector2(0f, -1f), -PREVIEW_YAW);
            Vector2 p = c;
            var orth = new Vector2(d.y, -d.x);
            four[0] = p + d * 10f;
            four[1] = p + (orth - d) * 7f;
            four[2] = p + d * -2f;
            four[3] = p - (orth + d) * 7f;
            ci.DrawColoredPolygon(four, A(ARROW, o));
            if (turn)
                NorthMark(ci, Rotated(new Vector2(0f, -1f), PREVIEW_YAW), s, o);
        }
    }
}
