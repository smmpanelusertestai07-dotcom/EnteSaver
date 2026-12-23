// The PAID CUSTOM match's prize banner, ported from scripts/prize_banner.gd (the HUD's child, only while this phone's match is a
// paid challenge: ServerApi.ResultDue): top centre under the score bar, small, never under a finger and clear of the crosshair,
// the minimap and the kill feed. A gold trophy that glints and pulses every GLINT_S, "PRIZE" with our gem and the prize in
// DIAMONDS counting up from 0 when the match starts (COUNT_S), "ENTRY n" with our coin (the fee is in COINS), and a soft shine
// across it every SHINE_S. A team game shows the share of each winner ("PRIZE 40 EACH"); a 1 vs 1 the whole pot. The numbers and
// texts are Server/RoomPrize.cs's (PrizeBannerRules).
using System.Collections.Generic;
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
        readonly DrawCache cache = new DrawCache();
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
            canvas.Draw += ci => Draw(ci, new Vector2(W, H), info, age, cache);
            Add(canvas);
            style.display = DisplayStyle.None;
        }

        /// <summary>Puts a banner on `hud` (it hides itself whenever the match is not a paid challenge's). A HUD that draws on a
        /// Canvas2D gives the banner its own fonts (Godot's text is the one theme's: the HUD's and the banner's are the same).</summary>
        public static PrizeBanner Attach(VisualElement hud)
        {
            var b = new PrizeBanner();
            if (hud is Canvas2D drawn && drawn.Fonts != null)
                b.canvas.Fonts = drawn.Fonts;
            hud.Add(b);
            return b;
        }

        /// <summary>The banner's place: centred under the score bar (0.078 of the HUD's unit plus TOP_GAP).</summary>
        public static Vector2 PositionFor(Vector2 viewSize, float unit) => new Vector2((float)GMath.Roundf((viewSize.x - W) * 0.5f), (float)GMath.Roundf(0.078f * unit + PrizeBannerRules.TOP_GAP));

        /// <summary>
        /// _process: the banner of `paid` (ServerApi.Paid) when the result is due (or forced: `paid` then still gives its numbers),
        /// hidden without a fee; `viewSize` and `unit` (HudLayout.unit) place it. `mates`: the players on this phone's side (0 not
        /// known: PrizeBannerRules.Numbers). Call it every frame.
        /// </summary>
        public void Tick(double delta, bool resultDue, GDict paid, Vector2 viewSize, float unit, long mates = 0)
        {
            if (resultDue && !Force)
                info = PrizeBannerRules.Numbers(paid, mates);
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

        /// <summary>
        /// prize_banner.gd _process as the HUD runs it (HUD.Process, every frame: the HUD's assembly does not see the server): Tick
        /// with the registered server's ServerApi.ResultDue() (G1: only the match bound to its paid challenge), ServerApi.Paid
        /// (Server.result_due(), Server.paid) and PaidMates; no server registered: none due. Allocates nothing.
        /// </summary>
        public void Follow(double delta, Vector2 viewSize, float unit)
        {
            ServerApi api = Services.TryGet(out ServerApi found) ? found : null;
            Tick(delta, api != null && api.ResultDue(), api?.Paid, viewSize, unit, api?.PaidMates ?? 0);
        }

        /// <summary>The banner's own numbers when forced (tours and tests).</summary>
        public void Show(PrizeInfo n)
        {
            info = n;
            Force = true;
        }

        /// <summary>What _draw reuses between frames (the match runs for minutes: nothing is allocated per frame): the
        /// chamfered outline per size, the shine's band and its clipped result, the texts per number, "PRIZE"'s width
        /// (Godot measures it once: _prize_w).</summary>
        public sealed class DrawCache
        {
            internal Vector2 size = new Vector2(-1f, -1f);
            internal Vector2[] pts;
            internal Vector2[] edge;
            internal readonly Vector2[] band = new Vector2[4];
            internal readonly List<Vector2> clip = new List<Vector2>(16);
            internal readonly List<Vector2> scratch = new List<Vector2>(16);
            internal object widthFor;
            internal float prizeW;
            internal long prizeShown = -1;
            internal bool prizeTeam;
            internal string prizeText = "";
            internal long entryFee = -1;
            internal string entryText = "";
        }

        static readonly string[] CORNERS = { "tl", "br" };
        static readonly DrawCache shared = new DrawCache();

        /// <summary>_draw: the banner on `ci` for `info` `age` seconds after the match started (`cache`: the banner's own).</summary>
        public static void Draw(ICanvas2D ci, Vector2 size, PrizeInfo info, double age) => Draw(ci, size, info, age, shared);

        public static void Draw(ICanvas2D ci, Vector2 size, PrizeInfo info, double age, DrawCache c)
        {
            if (c.pts == null || c.size != size)
            {
                c.size = size;
                c.pts = UiKit.ChamferPoints(new Rect(Vector2.zero, size), 10f, CORNERS);
                c.edge = new Vector2[c.pts.Length + 1];
                System.Array.Copy(c.pts, c.edge, c.pts.Length);
                c.edge[c.pts.Length] = c.pts[0];
            }
            Vector2[] pts = c.pts;
            ci.DrawColoredPolygon(pts, BG);
            ci.DrawPolyline(c.edge, EDGE, 1.5f, true);
            // the shine: a soft slanted band across, every SHINE_S
            double st = PrizeBannerRules.Fmod(age, PrizeBannerRules.SHINE_S);
            if (st < PrizeBannerRules.SHINE_LEN)
            {
                float x = Mathf.Lerp(-60f, size.x + 60f, (float)(st / PrizeBannerRules.SHINE_LEN));
                c.band[0] = new Vector2(x - 18f, 0f);
                c.band[1] = new Vector2(x + 6f, 0f);
                c.band[2] = new Vector2(x - 6f, size.y);
                c.band[3] = new Vector2(x - 30f, size.y);
                PaidArt.ClipConvex(c.band, pts, c.clip, c.scratch);
                if (c.clip.Count >= 3)
                    ci.DrawColoredPolygon(c.clip, SHINE);
            }
            float gt = (float)PrizeBannerRules.Fmod(age, PrizeBannerRules.GLINT_S);
            PaidArt.DrawTrophy(ci, new Vector2(28f, size.y * 0.5f + 1f), 32f, gt);
            long prize = PrizeBannerRules.Counted(info.Prize, age);
            if (c.prizeShown != prize || c.prizeTeam != info.Team)
            {
                c.prizeShown = prize;
                c.prizeTeam = info.Team;
                c.prizeText = PrizeBannerRules.PrizeAmount(info, prize);
            }
            if (c.entryFee != info.Fee)
            {
                c.entryFee = info.Fee;
                c.entryText = PrizeBannerRules.EntryText(info);
            }
            float y = size.y * 0.5f;
            if (!ReferenceEquals(c.widthFor, ci))
            {
                c.widthFor = ci;
                c.prizeW = (float)HudDraw.TextWidth(ci, "PRIZE", 22, "heavy");
            }
            HudDraw.Text(ci, "PRIZE", new Vector2(54f, y), 22, UiKit.ACCENT, 0, 2, "heavy");
            float gx = 54f + c.prizeW + 17f;
            PaidArt.DrawGem(ci, new Vector2(gx, y), 10.5f);
            HudDraw.Text(ci, c.prizeText, new Vector2(gx + 15f, y), 22, PaidArt.GEM_BLUE, 0, 2, "heavy");
            float ex = size.x - 12f;
            float ew = (float)HudDraw.TextWidth(ci, c.entryText, 15, "bold");
            HudDraw.Text(ci, c.entryText, new Vector2(ex, size.y * 0.5f), 15, UiKit.TEXT, 2, 2, "bold");
            PaidArt.DrawCoin(ci, new Vector2(ex - ew - 13f, size.y * 0.5f), 9f);
        }

        static readonly Color BG = new Color(0.05f, 0.035f, 0.015f, 0.78f);
        static readonly Color EDGE = UiColor.WithAlpha(UiKit.ACCENT, 0.75f);
        static readonly Color SHINE = new Color(1f, 0.95f, 0.75f, 0.16f);
    }
}
