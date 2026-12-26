using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/net_ping.gd (main), its drawing half (the rules are Net.Protocol's NetPing): "Draws the wifi mark and the
    /// number from `pos` (left end, vertical centre), the mark `h` px tall; returns the width. bars_only: the mark
    /// alone" (draw), and the mark itself (wifi): "a dot at `base` (its bottom centre) and three arcs over it, `h` px
    /// tall; the first `lit` arcs in `col`, the others dim."
    /// </summary>
    public static class NetPingDraw
    {
        public static Color ToColor(GColor c) => new Color(c.r, c.g, c.b, c.a);

        /// <summary>draw: the mark and (unless `barsOnly`) the number after it; the width drawn.</summary>
        public static float Draw(ICanvas2D ci, Vector2 pos, float h, long ms, int fontSize, float alpha = 1f, bool barsOnly = false)
        {
            var col = ToColor(NetPing.Color(ms));
            float w = Wifi(ci, new Vector2(pos.x + h * 0.6f, pos.y + h * 0.42f), h, (int)NetPing.Bars(ms) - 1, col, alpha);
            float x = pos.x + w + h * 0.22f;
            if (barsOnly)
                return x - pos.x;
            float tw = (float)HudDraw.Text(ci, NetPing.Label(ms), new Vector2(x, pos.y + h * 0.04f), fontSize,
                new Color(col.r, col.g, col.b, alpha), 0, 3, "bold");
            return x - pos.x + tw;
        }

        /// <summary>wifi: the dot and the three arcs, each over its shade (Godot lays the dot's shade over the dot, which darkens it:
        /// Tools/ported_from/growth.txt); returns its width.</summary>
        public static float Wifi(ICanvas2D ci, Vector2 b, float h, int lit, Color col, float alpha = 1f)
        {
            var on = new Color(col.r, col.g, col.b, col.a * alpha);
            var unlit = ToColor(NetPing.UNLIT);
            var off = new Color(unlit.r, unlit.g, unlit.b, unlit.a * alpha);
            float dot = Mathf.Max(h * 0.09f, 1.5f);
            var c = b - new Vector2(0f, dot);
            float lw = Mathf.Max(h * 0.12f, 1.6f);
            var shade = new Color(0f, 0f, 0f, 0.45f * alpha);     // (readable on a bright sky)
            ci.DrawCircle(c, dot + 1f, shade);
            ci.DrawCircle(c, dot, lit >= 0 ? on : off);
            for (int i = 0; i < 3; i++)
                ci.DrawArc(c, h * (0.34f + 0.29f * i), -Mathf.PI * 0.75f, -Mathf.PI * 0.25f, 14, shade, lw + 2f, true);
            for (int i = 0; i < 3; i++)
                ci.DrawArc(c, h * (0.34f + 0.29f * i), -Mathf.PI * 0.75f, -Mathf.PI * 0.25f, 14, i < lit ? on : off, lw, true);
            return h * 1.2f;
        }
    }

    /// <summary>
    /// net_ping.gd lobby_chip / Chip: "The lobby's chip, the last item of the top bar's right group (right of FRIENDS
    /// and SETTINGS, as the reference puts its wifi mark): the relay round trip as the wifi mark alone, coloured and lit
    /// by quality; a tap shows the number [...] for a few seconds." (Godot: beside the mark; here in its place.) Node PingChip; it takes
    /// its touches.
    /// The lobby runs its frame (Process): refreshed twice a second.
    /// </summary>
    public sealed class PingChip : VisualElement
    {
        public const double SHOW_S = 4.0;
        public const double POLL_S = 0.5;
        public static readonly Vector2 SIZE = new Vector2(LobbyPlaces.SIGN_STEP, UiKit.TOUCH_MIN);

        const float MARK = 22f;         // the mark's height
        readonly Canvas2D canvas;
        double t;
        double numberT;          // > 0: the number is shown beside the mark
        long shown = -2;

        public PingChip()
        {
            name = "PingChip";
            pickingMode = PickingMode.Position;     // mouse_filter STOP
            UiLayout.SetCustomMinimumSize(this, SIZE);
            canvas = new Canvas2D { name = "PingChipDraw" };
            canvas.Draw += Paint;
            Add(canvas);
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0)
                    return;
                e.StopPropagation();
                ShowNumber();
            });
        }

        /// <summary>What the chip shows (-1 offline, -2 before its first look).</summary>
        public long Shown => shown;

        /// <summary>True while a tap's number is shown.</summary>
        public bool NumberShown => numberT > 0.0;

        static Cloud CloudService => Services.TryGet<Cloud>(out var c) ? c : null;

        /// <summary>value: "The relay round trip while connected, else -1 (asking keeps it fresh: Cloud.want_rtt)."</summary>
        public static long Value(Cloud cloud)
        {
            if (cloud == null || !string.Equals(cloud.Status, "online", StringComparison.Ordinal))
                return -1;
            cloud.WantRtt();
            return cloud.RelayRtt;
        }

        /// <summary>_process: the tap's number counts down; the value is looked at every POLL_S and the chip redrawn
        /// when it changed. Allocates nothing.</summary>
        public void Process(double delta)
        {
            if (numberT > 0.0)
            {
                numberT -= delta;
                if (numberT <= 0.0)
                    canvas.QueueRedraw();
            }
            t -= delta;
            if (t > 0.0)
                return;
            t = POLL_S;
            long ms = Value(CloudService);
            if (ms != shown)
            {
                shown = ms;
                canvas.QueueRedraw();
            }
        }

        /// <summary>show_number: "A tap: the number beside the mark for a few seconds (measured again now)."</summary>
        public void ShowNumber()
        {
            numberT = SHOW_S;
            CloudService?.WantRtt(true);
            canvas.QueueRedraw();
        }

        void Paint(ICanvas2D ci)
        {
            float x = ci.Size.x * 0.5f;
            if (numberT > 0.0)
                HudDraw.Text(ci, NetPing.Label(shown), new Vector2(x, LobbyPlaces.SIGN_Y), 17, NetPingDraw.ToColor(NetPing.Color(shown)), 1, 0, "bold");
            else
                NetPingDraw.Draw(ci, new Vector2(x - MARK * 0.6f, LobbyPlaces.SIGN_Y), MARK, shown, 17, 1f, true);
        }
    }
}
