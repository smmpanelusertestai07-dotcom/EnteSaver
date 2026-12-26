// lane growth: Assets/WolfArena/Scripts/UI.Hud/HUD.Feed.cs, assembly WolfArena.UI.Hud: what is read when somebody goes down (Unity only,
// Tools/ported_from/growth.txt): a kill in the feed is two names with the gun's picture between them (the Godot game wrote "Eliminated"
// and the gun's name in brackets); a headshot has a vermilion drop behind the gun. What has no gun's picture keeps its words (the flood,
// a fall, a knock, KILL MESSAGES: SHORT). Whoever is out sees WATCHING <NAME> on a strip over the health line.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        /// The gun's picture between the two names, the gap on both sides and the drop behind it (of u: 90, 10 and 46 px on 1080 lines).
        const double KILL_GUN_W = 90.0 / 1080.0, KILL_GUN_H = 40.0 / 1080.0, KILL_GAP = 10.0 / 1080.0, KILL_DROP = 46.0 / 1080.0;
        /// The line on top of the cards of somebody who is out (of u), the strip WATCHING (420 x 56 px) and its foot over the health line.
        const double TOP_LINE = 3.0 / 1080.0, WATCH_W = 420.0 / 1080.0, WATCH_H = 56.0 / 1080.0, WATCH_FOOT = 0.9;
        const string WATCHING = "WATCHING ";
        /// (A number written in place is a new object each time it is asked for.)
        static readonly object ZERO = 0L;

        readonly List<Vector2> dropTip = new List<Vector2>(3) { Vector2.zero, Vector2.zero, Vector2.zero };
        readonly TextPart[] hpLeftParts = new TextPart[2];

        /// A kill with a gun or a frag, its middle at `y`; never wider than `most` on each side. False: this line is said in words.
        bool DrawKill(ICanvas2D ci, FeedLine k, Vector2 vs, double y, double u, double most, double a)
        {
            if (k.Verb != "" || k.Parts.Length < 4 || string.IsNullOrEmpty(k.Icon))
                return false;
            int fs = (int)(0.03 * u);
            double gun = (KILL_GUN_W + 2.0 * KILL_GAP) * u, pad = 0.6 * fs;
            double box = FEED_BOX + FEED_BOX_GAP;                   // (a mate's number stands before his name)
            double left = HudDraw.TextWidth(ci, k.Killer, fs, FEED_FONT) + (k.KillerN > 0 ? box * fs : 0.0);
            double right = HudDraw.TextWidth(ci, k.Victim, fs, FEED_FONT) + (k.VictimN > 0 ? box * fs : 0.0);
            double names = 2.0 * (most - pad) - gun;
            if (left + right > names)
            {
                fs = Math.Max(9, (int)(fs * names / (left + right)));
                left = HudDraw.TextWidth(ci, k.Killer, fs, FEED_FONT) + (k.KillerN > 0 ? box * fs : 0.0);
                right = HudDraw.TextWidth(ci, k.Victim, fs, FEED_FONT) + (k.VictimN > 0 ? box * fs : 0.0);
            }
            double w = left + gun + right, x = vs.x * 0.5 - w * 0.5, h = 0.0435 * u;
            Rect plate = Rc(x - pad, y - h * 0.5, w + 2.0 * pad, h);
            ci.DrawRect(plate, A(PLATE_INK, PLATE * a));
            if (k.Mine)
                ci.DrawRect(Rc(plate.x - FEED_MINE * u, plate.y, FEED_MINE * u, h), A(UiKit.ACCENT, a));
            if (k.KillerN > 0)
                HudTeam.NumberBox(ci, k.KillerN, P(x + FEED_BOX * 0.5 * fs, y), FEED_BOX * fs, a);
            HudDraw.Text(ci, k.Killer, P(x + (k.KillerN > 0 ? box * fs : 0.0), y), fs, A(k.Parts[0].Color, a), 0, 3, FEED_FONT);
            Vector2 c = P(x + left + gun * 0.5, y);
            if (k.Head)
                Drop(ci, c, KILL_DROP * u, A(UiKit.DANGER, a));
            HudDraw.Icon(ci, HudDraw.Tex(k.Icon), c, P(KILL_GUN_W * u, KILL_GUN_H * u), new Color(1f, 1f, 1f, (float)a));
            if (k.VictimN > 0)
                HudTeam.NumberBox(ci, k.VictimN, P(x + left + gun + FEED_BOX * 0.5 * fs, y), FEED_BOX * fs, a);
            HudDraw.Text(ci, k.Victim, P(x + left + gun + (k.VictimN > 0 ? box * fs : 0.0), y), fs, A(k.Parts[2].Color, a), 0, 3, FEED_FONT);
            return true;
        }

        /// A drop, `h` high: a disk with a tip.
        void Drop(ICanvas2D ci, Vector2 c, double h, Color col)
        {
            double r = h * 0.34, cy = c.y + h * 0.5 - r;
            HudDraw.Disk(ci, P(c.x, cy), r, col);
            dropTip[0] = P(c.x, c.y - h * 0.5);
            dropTip[1] = P(c.x + r * 0.94, cy - r * 0.34);
            dropTip[2] = P(c.x - r * 0.94, cy - r * 0.34);
            ci.DrawColoredPolygon(dropTip, col);
        }

        /// The strip WATCHING on `vs`: in the middle, over the health line.
        public static Rect WatchStrip(Vector2 vs, double u) =>
            Rc(vs.x * 0.5 - WATCH_W * u * 0.5, vs.y * WATCH_FOOT - WATCH_H * u, WATCH_W * u, WATCH_H * u);

        void DrawWatching(ICanvas2D ci, Rect r, string who, double u)
        {
            ci.DrawRect(r, A(PLATE_INK, PLATE));
            ci.DrawRect(Rc(r.x, r.y, r.width, TOP_LINE * u), A(UiKit.TEXT, 0.92));
            int small = (int)(0.022 * u);
            double lead = HudDraw.TextWidth(ci, WATCHING, small), room = r.width - 0.03 * u - lead;
            int fs = FitFs(ci, who, (int)(0.028 * u), room);
            double x = r.center.x - (lead + HudDraw.TextWidth(ci, who, fs)) * 0.5;
            HudDraw.Text(ci, WATCHING, P(x, r.center.y), small, UiKit.TEXT, 0, 2, "bold");
            HudDraw.Text(ci, who, P(x + lead, r.center.y), fs, Color.white, 0, 2, "bold");
        }

        /// HIS HP LEFT, its right end at `at`: only where the arena says it. Returns the width it takes from the line.
        double DrawHpLeft(ICanvas2D ci, GDict by, Vector2 at, int fs)
        {
            if (!by.Has("hp"))
                return 0.0;
            hpLeftParts[0] = new TextPart("HIS HP LEFT ", new Color(0.78f, 0.8f, 0.84f));
            hpLeftParts[1] = new TextPart(Num((int)GV.Int(by.Get("hp", ZERO))), Color.white);
            return HudDraw.TextParts(ci, hpLeftParts, at, fs, 2, 2, "bold") + fs;
        }
    }
}
