// MONSOON BAY's map as a page: a tap on the small map opens it, a tap anywhere closes it. North is up; the places have their
// names, the white arrow is you. A place whose flood is told has a frame and its seconds; a flooded one lies under water.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;

namespace WolfArena.UI.Hud
{
    public sealed class BayMapPage
    {
        static readonly Color Ink = new Color32(0x0E, 0x23, 0x29, 240), Cream = new Color32(0xF3, 0xEB, 0xD8, 255), Dark = new Color32(0x0E, 0x23, 0x29, 255);
        static readonly Color Plate = new Color(0.055f, 0.137f, 0.161f, 0.74f);
        readonly HUD hud;
        readonly BayMatch match;
        readonly Canvas2D page;
        readonly Vector2[] arrow = new Vector2[3], corner = new Vector2[4];
        const float ARROW = 25f, RIM = 5f;                      // from its middle to its point, and the dark edge round it
        static readonly Color Marigold = new Color32(0xF0, 0xA2, 0x1C, 255), Mud = new Color32(0x3C, 0x5A, 0x5E, 214);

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
            page.RegisterCallback<PointerDownEvent>(e => Show(false));
            page.schedule.Execute(() => { if (Open) page.QueueRedraw(); }).Every(100);
            small.parent.Add(page);
            var tap = new VisualElement { name = "BayMapTap", pickingMode = PickingMode.Position };
            tap.style.position = Position.Absolute;
            tap.style.left = tap.style.top = tap.style.right = tap.style.bottom = 0f;
            tap.RegisterCallback<PointerDownEvent>(e => Show(true));
            small.Add(tap);
            Show(false);
        }

        public static BayMapPage Attach(HUD hud, BayMatch match) => hud == null || hud.Minimap == null ? null : new BayMapPage(hud, match);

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

        void Draw(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, s), Ink);
            float side = s.y * 0.94f, k = side / (2f * BayMap.HALF);
            var at = new Vector2(s.x * 0.5f - side * 0.5f, s.y * 0.03f);
            Vector2 mid = at + new Vector2(side, side) * 0.5f;
            ci.DrawTextureRectRegion(match.World.MapPicture, new Rect(at, new Vector2(side, side)), new Rect(0f, 0f, match.World.MapPicture.width, match.World.MapPicture.height), Color.white);
            for (int i = 0; i < BayPlaces.FIELDS; i++)
                DrawPlace(ci, i, mid, k);
            foreach (BayPlace p in match.World.Map.Places)
            {
                bool big = p.Field >= 0;
                int size = big ? 21 : 14;
                Vector2 to = mid + new Vector2(p.X, p.Z) * k;
                float w = (float)HudDraw.TextWidth(ci, p.Name, size, "heavy") + (big ? 12f : 8f), h = size + 4f;
                ci.DrawRect(new Rect(to.x - w * 0.5f, to.y - h * 0.5f, w, h), Plate);      // (roofs and pale ramps lie under the names)
                HudDraw.Text(ci, p.Name, to, size, Cream, 1, 0, "heavy");
            }
            for (int i = 0; i < BayPlaces.FIELDS; i++)
                if (match.Water.Told(i))
                {
                    BayPlace p = BayPlaces.Of(match.World.Map, i);
                    HudDraw.Text(ci, HUD.Num(Mathf.CeilToInt((float)(match.Water.BreakAt(i) - match.Clock))), mid + new Vector2(p.X, p.Z) * k + new Vector2(0f, 34f), 34, Marigold, 1, 4, "heavy");
                }
            Vector2 here = Stands(match.You.transform.localPosition, new Rect(at, new Vector2(side, side)));
            float yaw = (float)match.You.AimYaw;
            var f = new Vector2(-Mathf.Sin(yaw), -Mathf.Cos(yaw));
            Arrow(ci, here, f, ARROW + RIM * 1.9f, ARROW * 0.62f + RIM, ARROW * 0.72f + RIM * 1.5f, Dark);
            Arrow(ci, here, f, ARROW, ARROW * 0.62f, ARROW * 0.72f, Color.white);
            HudDraw.Text(ci, "MONSOON BAY", new Vector2(at.x * 0.5f, s.y * 0.10f), 30, Cream, 1, 0, "heavy");
            HudDraw.Text(ci, "TAP TO CLOSE", new Vector2(at.x * 0.5f, s.y * 0.92f), 20, Cream, 1, 0, "semi");
        }
    }
}
