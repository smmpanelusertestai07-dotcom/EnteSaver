// MONSOON BAY's map as a page: a tap on the small map opens it, its X (or the phone's BACK) closes it. North is up; the places have
// their names, the white arrow is you. A place whose flood is told has a frame and its seconds; a flooded one lies under water. A tap
// on the map sets one's own mark there, a tap on the mark takes it away.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class BayMapPage : IMapPlaces
    {
        static readonly Color Ink = new Color32(0x0E, 0x23, 0x29, 240), Cream = new Color32(0xF3, 0xEB, 0xD8, 255), Dark = new Color32(0x0E, 0x23, 0x29, 255);
        static readonly Color Plate = new Color(0.055f, 0.137f, 0.161f, 0.74f);
        readonly HUD hud;
        readonly BayMatch match;
        readonly Canvas2D page;
        readonly Vector2[] arrow = new Vector2[3], corner = new Vector2[4];
        const float ARROW = 25f, RIM = 5f;                      // from its middle to its point, and the dark edge round it
        const float PIN = 36f, TOUCH = 40f, CLOSE = 88f;
        internal static readonly Color Marigold = new Color32(0xF0, 0xA2, 0x1C, 255);
        static readonly Color Mud = new Color32(0x3C, 0x5A, 0x5E, 214);

        public bool Open => page.style.display == DisplayStyle.Flex;

        BayMapPage(HUD hud, BayMatch match)
        {
            this.hud = hud;
            this.match = match;
            VisualElement small = hud.Minimap.Element;
            page = new Canvas2D { name = "BayMapPage", pickingMode = PickingMode.Position };
            page.style.position = Position.Absolute;
            page.style.left = page.style.top = page.style.right = page.style.bottom = 0f;
            page.Draw += Draw;
            page.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == page)
                    Tap(e.localPosition);
            });
            page.schedule.Execute(() => { if (Open) page.QueueRedraw(); }).Every(100);
            small.parent.Add(page);
            UiButton close = UiKit.CloseButton(CLOSE);
            close.name = "BayMapClose";
            close.style.position = Position.Absolute;
            close.style.top = CLOSE * 0.25f;
            close.style.right = CLOSE * 0.25f + (float)HudLayout.Inset.y;
            close.style.width = close.style.height = CLOSE;
            close.Pressed += () => Show(false);
            page.Add(close);
            hud.Minimap.Places = this;
            var tap = new VisualElement { name = "BayMapTap", pickingMode = PickingMode.Position };
            tap.style.position = Position.Absolute;
            tap.style.left = tap.style.top = tap.style.right = tap.style.bottom = 0f;
            tap.RegisterCallback<PointerDownEvent>(e => Show(true));
            small.Add(tap);
            Show(false);
        }

        public static BayMapPage Attach(HUD hud, BayMatch match) => hud == null || hud.Minimap == null ? null : new BayMapPage(hud, match);

        /// <summary>One's own mark for the small map (x east, z south).</summary>
        public Vector2? Mark => match.Mark is Vector3 m ? new Vector2(m.x, -m.z) : (Vector2?)null;

        // the places for the small map
        int IMapPlaces.Count => BayPlaces.FIELDS;
        bool IMapPlaces.Broken(int i) => match.Water.Broken(i);
        double IMapPlaces.Told(int i) => match.Water.Told(i) ? match.Water.BreakAt(i) - match.Clock : -1.0;
        int IMapPlaces.Yours => match.YourField;
        void IMapPlaces.Corners(int i, Vector2[] four)
        {
            GVec2[] at = match.WaterView.Corners(i);
            for (int c = 0; c < 4; c++)
                four[c] = new Vector2(at[c].x, at[c].y);
        }

        /// <summary>The map's square on a page of this size.</summary>
        public static Rect MapRect(Vector2 page)
        {
            float side = page.y * 0.94f;
            return new Rect((page.x - side) * 0.5f, page.y * 0.03f, side, side);
        }

        /// <summary>A tap on the page: the mark goes there; on the mark: it goes away. Beside the map: nothing.</summary>
        public void Tap(Vector2 at)
        {
            Rect map = MapRect(page.layout.size);
            if (!map.Contains(at))
                return;
            float k = map.width / (2f * BayMap.HALF);
            if (Mark is Vector2 m && Vector2.Distance(at, map.center + m * k - new Vector2(0f, PIN * 0.4f)) < TOUCH)
                match.TakeMark();
            else
                match.SetMark((at.x - map.center.x) / k, (at.y - map.center.y) / k);
            HUD.Play("ui_click", -6.0);
            hud.Minimap.QueueRedraw();
            page.QueueRedraw();
        }

        /// <summary>A pin `high` px high that stands on `foot`; `room`: four places for its shape.</summary>
        internal static void Pin(ICanvas2D ci, Vector2 foot, float high, Vector2[] room)
        {
            float r = high * 0.34f;
            Vector2 head = foot - new Vector2(0f, high - r);
            for (int pass = 0; pass < 2; pass++)
            {
                float more = pass == 0 ? high * 0.075f : 0f, w = (r + more) * 0.88f;
                Color color = pass == 0 ? Dark : Marigold;
                ci.DrawCircle(head, r + more, color);
                room[0] = foot + new Vector2(0f, more * 1.8f);
                room[1] = head + new Vector2(-w, (r + more) * 0.47f);
                room[2] = head + new Vector2(0f, -more);
                room[3] = head + new Vector2(w, (r + more) * 0.47f);
                ci.DrawColoredPolygon(room, color);
            }
            ci.DrawCircle(head, r * 0.4f, Dark);
        }

        public void Show(bool on)
        {
            bool was = Open;
            page.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on)
            {
                if (was)
                    page.schedule.Execute(() => hud.SetProcessInput(match.Ended == BayEnd.None)).StartingIn(60);   // (the tap that closes it is not the HUD's)
                return;
            }
            hud.ReleaseAll();
            hud.SetProcessInput(false);                         // (the buttons under it rest)
            page.BringToFront();
            page.QueueRedraw();
        }

        void DrawPlace(ICanvas2D ci, int f, Vector2 mid, float k)
        {
            bool told = match.Water.Told(f), wet = match.Water.Broken(f);
            if (!told && !wet)
                return;
            GVec2[] at = match.WaterView.Corners(f);
            for (int i = 0; i < 4; i++)
                corner[i] = mid + new Vector2(at[i].x, at[i].y) * k;
            if (wet)
                ci.DrawColoredPolygon(corner, Mud);
            else
                for (int i = 0; i < 4; i++)
                    ci.DrawLine(corner[i], corner[(i + 1) % 4], Marigold, 5f, true);
        }

        /// <summary>Where one's arrow stands on the page: never beyond the map's edge, whoever swims out of it.</summary>
        public static Vector2 Stands(Vector3 you, Rect map)
        {
            float k = map.width / (2f * BayMap.HALF), edge = ARROW + RIM;
            Vector2 at = map.center + new Vector2(you.x, -you.z) * k;
            return new Vector2(Mathf.Clamp(at.x, map.xMin + edge, map.xMax - edge), Mathf.Clamp(at.y, map.yMin + edge, map.yMax - edge));
        }

        void Arrow(ICanvas2D ci, Vector2 at, Vector2 f, float tip, float back, float wide, Color color)
        {
            var r = new Vector2(-f.y, f.x);
            arrow[0] = at + f * tip;
            arrow[1] = at - f * back + r * wide;
            arrow[2] = at - f * back - r * wide;
            ci.DrawColoredPolygon(arrow, color);
        }

        /// <summary>The places' names on a map whose middle is `mid` and that has `k` px for a metre.</summary>
        internal static void Names(ICanvas2D ci, BayMatch match, Vector2 mid, float k)
        {
            foreach (BayPlace p in match.World.Map.Places)
            {
                bool big = p.Field >= 0;
                int size = big ? 21 : 14;
                Vector2 to = mid + new Vector2(p.X, p.Z) * k;
                float w = (float)HudDraw.TextWidth(ci, p.Name, size, "heavy") + (big ? 12f : 8f), h = size + 4f;
                ci.DrawRect(new Rect(to.x - w * 0.5f, to.y - h * 0.5f, w, h), Plate);      // (roofs and pale ramps lie under the names)
                HudDraw.Text(ci, p.Name, to, size, Cream, 1, 0, "heavy");
            }
        }

        void Draw(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, s), Ink);
            Rect map = MapRect(s);
            Vector2 mid = map.center;
            float k = map.width / (2f * BayMap.HALF);
            ci.DrawTextureRectRegion(match.World.MapPicture, map, new Rect(0f, 0f, match.World.MapPicture.width, match.World.MapPicture.height), Color.white);
            for (int i = 0; i < BayPlaces.FIELDS; i++)
                DrawPlace(ci, i, mid, k);
            Names(ci, match, mid, k);
            for (int i = 0; i < BayPlaces.FIELDS; i++)
                if (match.Water.Told(i))
                {
                    BayPlace p = BayPlaces.Of(match.World.Map, i);
                    HudDraw.Text(ci, HUD.Num(Mathf.CeilToInt((float)(match.Water.BreakAt(i) - match.Clock))), mid + new Vector2(p.X, p.Z) * k + new Vector2(0f, 34f), 34, Marigold, 1, 4, "heavy");
                }
            Vector2 here = Stands(match.You.transform.localPosition, map);
            float yaw = (float)match.You.AimYaw;
            var f = new Vector2(-Mathf.Sin(yaw), -Mathf.Cos(yaw));
            Arrow(ci, here, f, ARROW + RIM * 1.9f, ARROW * 0.62f + RIM, ARROW * 0.72f + RIM * 1.5f, Dark);
            Arrow(ci, here, f, ARROW, ARROW * 0.62f, ARROW * 0.72f, Color.white);
            bool marked = match.Mark.HasValue;
            if (Mark is Vector2 pin)
                Pin(ci, mid + pin * k, PIN, corner);
            float x = map.x * 0.5f;
            HudDraw.Text(ci, "MONSOON BAY", new Vector2(x, s.y * 0.10f), 30, Cream, 1, 0, "heavy");
            HudDraw.Text(ci, marked ? "TAP THE MARK" : "TAP THE MAP", new Vector2(x, s.y * 0.90f), 20, Cream, 1, 0, "semi");
            HudDraw.Text(ci, marked ? "TO TAKE IT AWAY" : "TO SET A MARK", new Vector2(x, s.y * 0.94f), 20, Cream, 1, 0, "semi");
        }
    }
}
