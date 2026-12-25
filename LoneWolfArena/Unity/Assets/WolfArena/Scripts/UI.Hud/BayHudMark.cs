// The sign of one's own mark on MONSOON BAY: over the marked spot while that is in the picture, else held at the picture's side with an
// arrow towards it, the metres under it. It moves with the view in every frame and is painted again only when its words change.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Bay;

namespace WolfArena.UI.Hud
{
    public sealed partial class BayHud
    {
        Canvas2D sign;
        int shownMetres = -1, shownWay = -2;
        float shownUnit;

        void MakeSign()
        {
            sign = Layer("BayMark", DrawSign);
            sign.style.right = sign.style.bottom = StyleKeyword.Auto;
            sign.style.display = DisplayStyle.None;
            sign.schedule.Execute(PlaceSign).Every(15);
        }

        /// <summary>Where the sign stands on a screen `vs` for a spot at `view` (the camera's viewport point); `way`: the arrow's angle at
        /// the picture's side (radians, clockwise from the right), or NaN while the spot itself is in the picture.</summary>
        public static Vector2 SignAt(Vector3 view, Vector2 vs, out float way)
        {
            float wide = vs.x * 0.5f - vs.y * 0.17f, high = vs.y * 0.26f;
            var d = new Vector2((view.x - 0.5f) * vs.x, (0.5f - view.y) * vs.y);
            if (view.z > 0f && Mathf.Abs(d.x) <= wide && Mathf.Abs(d.y) <= high)
            {
                way = float.NaN;
                return vs * 0.5f + d;
            }
            if (view.z <= 0f)
                d = new Vector2(d.x > 0f ? -wide : wide, 0f);    // (behind him: the side he turns to)
            else
                d *= Mathf.Min(wide / Mathf.Max(Mathf.Abs(d.x), 0.001f), high / Mathf.Max(Mathf.Abs(d.y), 0.001f));
            way = Mathf.Atan2(d.y, d.x);
            return vs * 0.5f + d;
        }

        void PlaceSign()
        {
            Camera eye = match != null && match.You != null ? match.You.Camera : null;
            bool shows = eye != null && match.Mark.HasValue && match.You.IsAlive && !match.Over && !match.Choosing;
            Show(sign, shows);
            if (!shows)
                return;
            Vector2 vs = root.layout.size;
            float u = Unit(vs), w = u * 0.24f, h = u * 0.15f;
            Vector2 at = SignAt(eye.WorldToViewportPoint(match.transform.TransformPoint(match.Mark.Value)), vs, out float way);
            sign.style.translate = new Translate(at.x - w * 0.5f, at.y - h * 0.5f);
            int metres = Mathf.RoundToInt(match.MarkMetres), turn = float.IsNaN(way) ? -1 : Mathf.RoundToInt(way * Mathf.Rad2Deg / 5f) + 100;
            if (metres == shownMetres && turn == shownWay && u == shownUnit)
                return;
            shownMetres = metres;
            shownWay = turn;
            shownUnit = u;
            sign.style.width = w;
            sign.style.height = h;
            sign.QueueRedraw();
        }

        void DrawSign(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            float u = s.x / 0.24f, pin = u * 0.05f;
            var foot = new Vector2(s.x * 0.5f, s.y * 0.5f);
            BayMapPage.Pin(ci, foot, pin, arrow);
            int size = (int)(0.030f * u);
            string metres = HUD.Num(Mathf.Max(1, shownMetres));
            float gap = size * 0.25f, mw = (float)HudDraw.TextWidth(ci, metres, size, "heavy"), one = (float)HudDraw.TextWidth(ci, "M", size, "heavy");
            float x = foot.x - (mw + gap + one) * 0.5f, y = foot.y + size * 0.85f;
            HudDraw.Text(ci, metres, new Vector2(x, y), size, Cream, 0, 4, "heavy");
            HudDraw.Text(ci, "M", new Vector2(x + mw + gap, y), size, Cream, 0, 4, "heavy");
            if (shownWay < 0)
                return;
            float a = (shownWay - 100) * 5f * Mathf.Deg2Rad;
            Vector2 f = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), side = new Vector2(-f.y, f.x), mid = foot - new Vector2(0f, pin * 0.45f) + f * pin * 1.05f;
            float r = pin * 0.42f;
            for (int pass = 0; pass < 2; pass++)
            {
                float k = pass == 0 ? r * 1.5f : r;
                arrow[0] = mid + f * k;
                arrow[1] = mid - f * k * 0.8f + side * k * 0.9f;
                arrow[2] = mid - f * k * 0.35f;
                arrow[3] = mid - f * k * 0.8f - side * k * 0.9f;
                ci.DrawColoredPolygon(arrow, pass == 0 ? Ink : Marigold);
            }
        }
    }
}
