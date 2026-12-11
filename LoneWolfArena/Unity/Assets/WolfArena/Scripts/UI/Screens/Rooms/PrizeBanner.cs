// The PAID CUSTOM match's prize banner, ported from scripts/prize_banner.gd (the HUD's child, only while this phone's match is a
// paid challenge: ServerApi.ResultDue): top centre under the score bar, small, never under a finger and clear of the crosshair,
// the minimap and the kill feed. A gold trophy that glints and pulses every GLINT_S, "PRIZE" with our gem and the prize in
// DIAMONDS counting up from 0 when the match starts (COUNT_S), "ENTRY n" with our coin (the fee is in COINS), and a soft shine
// across it every SHINE_S. A team game shows the share of each winner ("PRIZE 40 EACH"); a 1 vs 1 the whole pot. The numbers and
// texts are Server/RoomPrize.cs's (PrizeBannerRules).
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class PrizeBanner : VisualElement
    {
        public const float W = PrizeBannerRules.W;
        public const float H = PrizeBannerRules.H;

        readonly Canvas2D canvas;
        PrizeInfo info;
        double age;

        /// <summary>(tours and tests: shown without a paid challenge.)</summary>
        public bool Force;
        public double Age => age;
        public PrizeInfo Info => info;

        public PrizeBanner()
        {
            name = "PrizeBanner";
            pickingMode = PickingMode.Ignore;                // never under a finger
            style.position = Position.Absolute;
            style.width = W;
            style.height = H;
            canvas = new Canvas2D { name = "PrizeBannerArt" };
            canvas.pickingMode = PickingMode.Ignore;
            canvas.Size = new Vector2(W, H);
            canvas.Draw += ci => Draw(ci, new Vector2(W, H), info, age);
            Add(canvas);
            style.display = DisplayStyle.None;
        }

        /// <summary>Puts a banner on `hud` (it hides itself whenever the match is not a paid challenge's).</summary>
        public static PrizeBanner Attach(VisualElement hud)
        {
            var b = new PrizeBanner();
            hud.Add(b);
            return b;
        }

        /// <summary>The banner's place: centred under the score bar (0.078 of the HUD's unit plus TOP_GAP).</summary>
        public static Vector2 PositionFor(Vector2 viewSize, float unit) => new Vector2(Mathf.Round((viewSize.x - W) * 0.5f), Mathf.Round(0.078f * unit + PrizeBannerRules.TOP_GAP));

        /// <summary>
        /// _process: the banner of `paid` (ServerApi.Paid) when the result is due (or forced: `paid` then still gives its numbers),
        /// hidden without a fee; `viewSize` and `unit` (HudLayout.unit) place it. Call it every frame.
        /// </summary>
        public void Tick(double delta, bool resultDue, GDict paid, Vector2 viewSize, float unit)
        {
            if (resultDue && !Force)
                info = PrizeBannerRules.Numbers(paid);
            bool show = PrizeBannerRules.Shows(resultDue, Force, info);
            style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                age = 0.0;
                return;
            }
            age += delta;
            Vector2 p = PositionFor(viewSize, unit);
            style.left = p.x;
            style.top = p.y;
            canvas.QueueRedraw();
        }

        /// <summary>The banner's own numbers when forced (tours and tests).</summary>
        public void Show(PrizeInfo n)
        {
            info = n;
            Force = true;
        }

        /// <summary>_draw: the banner on `ci` for `info` `age` seconds after the match started.</summary>
        public static void Draw(ICanvas2D ci, Vector2 size, PrizeInfo info, double age)
        {
            var r = new Rect(Vector2.zero, size);
            var pts = UiKit.ChamferPoints(r, 10f, new[] { "tl", "br" });
            ci.DrawColoredPolygon(pts, new Color(0.05f, 0.035f, 0.015f, 0.78f));
            var edge = new System.Collections.Generic.List<Vector2>(pts) { pts[0] };
            ci.DrawPolyline(edge, UiColor.WithAlpha(UiKit.ACCENT, 0.75f), 1.5f, true);
            // the shine: a soft slanted band across, every SHINE_S
            double st = PrizeBannerRules.Fmod(age, PrizeBannerRules.SHINE_S);
            if (st < PrizeBannerRules.SHINE_LEN)
            {
                float x = Mathf.Lerp(-60f, size.x + 60f, (float)(st / PrizeBannerRules.SHINE_LEN));
                var band = new[] { new Vector2(x - 18f, 0f), new Vector2(x + 6f, 0f), new Vector2(x - 6f, size.y), new Vector2(x - 30f, size.y) };
                var clip = PaidArt.ClipConvex(band, pts);
                if (clip.Count >= 3)
                    ci.DrawColoredPolygon(clip, new Color(1f, 0.95f, 0.75f, 0.16f));
            }
            float gt = (float)PrizeBannerRules.Fmod(age, PrizeBannerRules.GLINT_S);
            PaidArt.DrawTrophy(ci, new Vector2(28f, size.y * 0.5f + 1f), 32f, gt);
            long prize = PrizeBannerRules.Counted(info.Prize, age);
            float y = size.y * 0.5f;
            float prizeW = (float)HudDraw.TextWidth(ci, "PRIZE", 22, "heavy");
            HudDraw.Text(ci, "PRIZE", new Vector2(54f, y), 22, UiKit.ACCENT, 0, 2, "heavy");
            float gx = 54f + prizeW + 17f;
            PaidArt.DrawGem(ci, new Vector2(gx, y), 10.5f);
            HudDraw.Text(ci, PrizeBannerRules.PrizeAmount(info, prize), new Vector2(gx + 15f, y), 22, PaidArt.GEM_BLUE, 0, 2, "heavy");
            float ex = size.x - 12f;
            string entry = PrizeBannerRules.EntryText(info);
            float ew = (float)HudDraw.TextWidth(ci, entry, 15, "bold");
            HudDraw.Text(ci, entry, new Vector2(ex, size.y * 0.5f), 15, UiKit.TEXT, 2, 2, "bold");
            PaidArt.DrawCoin(ci, new Vector2(ex - ew - 13f, size.y * 0.5f), 9f);
        }
    }
}
