// What MONSOON BAY has of its own on the screen: under the top edge how many are left, the clock to the next water with its
// place, and how many you put out; and an arrow with its metres: to the nearest dry ground while you stand in the water, to the
// nearest gun while you have only your fists. Its layers are painted again only when something in them has changed.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class BayHud
    {
        static readonly Color Ink = new Color32(0x0E, 0x23, 0x29, 214), Cream = new Color32(0xF3, 0xEB, 0xD8, 255), Teal = new Color32(0x4F, 0xD8, 0xCC, 255);
        static readonly Color Marigold = new Color32(0xF0, 0xA2, 0x1C, 255), Vermilion = new Color32(0xE8, 0x45, 0x2C, 255), Quiet = new Color32(0xB9, 0xC4, 0xC2, 255);
        static readonly string[] Clocks = new string[601];

        readonly HUD hud;
        readonly BayMatch match;
        readonly VisualElement root;
        readonly Canvas2D top, dry;
        readonly Vector2[] arrow = new Vector2[4];
        int shownClock = -1, shownAlive = -1, shownKills = -1, shownPlace = -2;
        bool shownRiver;

        /// Where the HUD's plates begin on this map (of the height): under the place that floods next (DrawTop).
        public const double PLATES_TOP = 0.118;

        BayHud(HUD hud, BayMatch match)
        {
            this.hud = hud;
            this.match = match;
            root = hud.Minimap.Element.parent;
            top = Layer("BayTop", DrawTop);
            dry = Layer("BayDry", DrawDry);
            dry.style.display = DisplayStyle.None;
            MakeSign();
            top.schedule.Execute(Look).Every(50);
            if (match.Many)
                hud.Wears = match.Wears;
            hud.PlatesTop = PLATES_TOP;
        }

        public static BayHud Attach(HUD hud, BayMatch match) => hud == null || hud.Minimap == null ? null : new BayHud(hud, match);

        Canvas2D Layer(string name, System.Action<ICanvas2D> draw)
        {
            var c = new Canvas2D { name = name, pickingMode = PickingMode.Ignore };
            c.style.position = Position.Absolute;
            c.style.left = c.style.top = c.style.right = c.style.bottom = 0f;
            c.Draw += draw;
            root.Add(c);
            return c;
        }

        /// <summary>The HUD's own measure of a screen.</summary>
        internal static float Unit(Vector2 vs) => (float)HudLayout.Unit(new GVec2(vs.x, vs.y));

        static string Clock(int s)
        {
            s = Mathf.Clamp(s, 0, Clocks.Length - 1);
            return Clocks[s] ??= s / 60 + ":" + (s % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        static void Show(VisualElement e, bool on)
        {
            DisplayStyle want = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.resolvedStyle.display != want || e.style.display != want)
                e.style.display = want;
        }

        // twenty times a second: which layer has something new
        void Look()
        {
            if (match == null || match.You == null)
                return;
            int clock = Mathf.CeilToInt((float)match.NextIn);
            if (clock != shownClock || match.AliveCount != shownAlive || match.YourKills != shownKills || match.NextPlace != shownPlace || match.NextIsRiver != shownRiver)
            {
                shownClock = clock;
                shownAlive = match.AliveCount;
                shownKills = match.YourKills;
                shownPlace = match.NextPlace;
                shownRiver = match.NextIsRiver;
                top.QueueRedraw();
            }
            bool shows = match.You.IsAlive && !match.Over && (match.DryGround.HasValue || match.NearestGun.HasValue);
            Show(dry, shows);
            if (shows)
                dry.QueueRedraw();
            LookMore();
        }

        partial void LookMore();

        void DrawTop(ICanvas2D ci)
        {
            Vector2 vs = ci.Size;
            double u = Unit(vs);
            Rect r = HUD.ScoreStrip(vs, u);
            ci.DrawRect(r, Ink);
            int big = (int)(r.height * 0.74f), small = (int)(r.height * 0.42f);
            float y = r.center.y, cell = r.width * 0.5f;
            bool here = shownPlace >= 0 && shownPlace == match.YourField;
            HudDraw.Text(ci, Clock(shownClock), r.center, big, shownClock <= 10 ? Vermilion : Cream, 1, 0, "heavy");
            if (match.Many)
            {
                HudDraw.Text(ci, "ALIVE", new Vector2(r.x + cell * 0.10f, y), small, Quiet, 0, 0, "bold");
                HudDraw.Text(ci, HUD.Num(shownAlive), new Vector2(r.x + cell * 0.64f, y), big, Cream, 2, 0, "heavy");
                HudDraw.Text(ci, "KILLS", new Vector2(r.xMax - cell * 0.64f, y), small, Quiet, 0, 0, "bold");
                HudDraw.Text(ci, HUD.Num(shownKills), new Vector2(r.xMax - cell * 0.10f, y), big, Cream, 2, 0, "heavy");
            }
            string what = shownPlace >= 0 ? match.NameOf(shownPlace) + " FLOODS" : shownRiver ? "THE RIVER RISES" : match.Over ? "" : "NEXT FLOOD";
            if (what.Length == 0)
                return;
            float w = (float)HudDraw.TextWidth(ci, what, small, "bold") + small * 1.2f, h = small * 1.35f;
            ci.DrawRect(new Rect(r.center.x - w * 0.5f, r.yMax + 2f, w, h), here ? Marigold : Ink);
            HudDraw.Text(ci, what, new Vector2(r.center.x, r.yMax + 2f + h * 0.5f), small, here ? new Color32(0x0E, 0x23, 0x29, 255) : (Color32)Teal, 1, 0, "bold");
        }

        void DrawDry(ICanvas2D ci)
        {
            bool wet = match.DryGround.HasValue;                 // (the water first)
            if (!wet && !match.NearestGun.HasValue)
                return;
            Vector2 vs = ci.Size;
            float u = Unit(vs), s = 0.034f * u;
            Vector3 way = (wet ? match.DryGround.Value : match.NearestGun.Value) - match.You.transform.localPosition, look = match.You.Camera.transform.forward;
            float a = Vector2.SignedAngle(new Vector2(way.x, way.z), new Vector2(look.x, look.z)) * Mathf.Deg2Rad;
            var f = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            var side = new Vector2(-f.y, f.x);
            int size = (int)(0.030f * u);
            string text = wet ? "DRY GROUND" : "NEAREST GUN";
            string metres = HUD.Num(Mathf.Max(1, Mathf.RoundToInt(wet ? match.DryMetres : match.GunMetres)));
            float tw = (float)HudDraw.TextWidth(ci, text, size, "heavy"), mw = (float)HudDraw.TextWidth(ci, metres, size, "heavy"), gap = size * 0.5f, one = (float)HudDraw.TextWidth(ci, "M", size, "heavy");
            float whole = s * 2.6f + tw + gap + mw + gap * 0.5f + one, x = vs.x * 0.5f - whole * 0.5f;
            float y = Mathf.Max(vs.y * 0.215f, (float)hud.PlatesFoot + s * 1.25f + 0.008f * u);     // (under what the HUD's plates say)
            ci.DrawRect(new Rect(x - size * 0.6f, y - s * 1.25f, whole + size * 1.2f, s * 2.5f), Ink);
            Vector2 mid = new Vector2(x + s, y);
            arrow[0] = mid + f * s;
            arrow[1] = mid - f * s * 0.8f + side * s * 0.8f;
            arrow[2] = mid - f * s * 0.35f;
            arrow[3] = mid - f * s * 0.8f - side * s * 0.8f;
            ci.DrawColoredPolygon(arrow, Teal);
            x += s * 2.6f;
            HudDraw.Text(ci, text, new Vector2(x, y), size, Cream, 0, 0, "heavy");
            HudDraw.Text(ci, metres, new Vector2(x + tw + gap, y), size, Teal, 0, 0, "heavy");
            HudDraw.Text(ci, "M", new Vector2(x + tw + gap + mw + gap * 0.5f, y), size, Teal, 0, 0, "heavy");
        }
    }
}
