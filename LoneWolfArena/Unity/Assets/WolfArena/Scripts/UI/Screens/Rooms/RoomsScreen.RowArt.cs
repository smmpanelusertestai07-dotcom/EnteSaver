// room_list.gd draw_row, fit and draw_lock (smallui lane): a free room's row as the Godot
// game draws it (RoomsScreen.List.cs RoomRow). Godot's row is one Button that draws all of it (a tap on its last JOIN_W px
// joins); the port's row has two buttons (PublicRoomOpen_<code>, PublicJoin_<code>) for the taps, flat (Godot's
// StyleBoxEmpty in every state), and one Canvas2D over the whole row (taking no touch) draws what draw_row draws:
//   the plate         a card's dark teal from the picture to the right end, its bottom-right corner cut, a wave line along
//                     its foot and an accent tick at its top right (ours: the Godot game's was a brown and gold ramp under
//                     three slanted white bands)
//   the picture       the map (mode_lonewolf.jpg, cut to the tile's shape around its middle; Godot's dark tile without
//                     it), a dark foot with the map's name, or a PAID room's band (our coin and ENTRY over the top, our
//                     gem and PRIZE UP TO on the foot), a thin dark frame
//   the columns       the name (cut with "..." to fit), ID and HOST, LONE WOLF and the rules, the team size, the people
//                     icon and filled / total (red-ish when full), a padlock for a password, a divider
//   the join mark     FULL or UPDATE (and the whole row dimmed), PLAYING in marigold (dimmed less), else JOIN on a teal plate
//                     (ours: it was a flag with a plus, and no word)
//   pressed           a joinable row a little lighter while a finger holds either button (is_pressed: redrawn on
//                     button_down and button_up)
// What GDScript computes in doubles is computed in doubles here, handed to the canvas as floats (Godot's Vector2).
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        /// <summary>room_list.gd PIC_W: the map's tile at the row's left.</summary>
        public const float PIC_W = 176f;
        /// <summary>The row's plate (cream words on it).</summary>
        public static readonly Color PLATE = UiColor.WithAlpha(UiKit.CARD, 0.88f);
        const double ROW_CUT = 14.0;
        /// <summary>JOIN's plate, in the middle of the row's last JOIN_W pixels: its size, its cut corner and its darker foot.</summary>
        const float JOIN_PLATE_W = 88f, JOIN_PLATE_H = 44f, JOIN_CUT = 8f, JOIN_FOOT = 3f;

        // draw_row's scratch (a row is drawn again on each press: nothing is allocated for its shapes)
        static readonly Vector2[] rowPlate = new Vector2[5], rowWhole = new Vector2[5];

        /// <summary>room_list.gd row()'s look: the two buttons flat and the canvas that draws draw_row over the row, last; returned. `card`,
        /// `paid`: the room and its PAID card ({} for a free one) as they are when the row is drawn.</summary>
        public static Canvas2D ArtOver(VisualElement row, UiButton main, UiButton joinMark, Func<GDict> card, Func<GDict> paid)
        {
            main.Flat = true;
            joinMark.Flat = true;
            Texture2D people = UiKit.IconTexture("v_player");
            var art = new Canvas2D { name = "RowArt" };
            art.Draw += ci =>
            {
                GDict e = card(), pc = paid();
                DrawRow(ci, ci.Size, e, Halls.Picture(HallOf(e, pc)), people, pc, main.IsPressed() || joinMark.IsPressed());
            };
            RedrawOnPress(main, art);
            RedrawOnPress(joinMark, art);
            row.Add(art);
            return art;
        }

        /// <summary>Godot's button_down and button_up connected to queue_redraw: what `art` draws of `b` pressed or not.</summary>
        static void RedrawOnPress(UiButton b, Canvas2D art)
        {
            b.RegisterCallback<PointerDownEvent>(_ => art.QueueRedraw());
            b.RegisterCallback<PointerUpEvent>(_ => art.QueueRedraw());
            b.RegisterCallback<PointerCancelEvent>(_ => art.QueueRedraw());
            b.RegisterCallback<PointerCaptureOutEvent>(_ => art.QueueRedraw());
        }

        /// <summary>LobbyProfile.draw_cover for the map's picture: filling `r`, cut evenly at the sides that are too long; the dark
        /// tile when there is none.</summary>
        internal static void DrawMap(ICanvas2D ci, Texture map, Rect r)
        {
            if (map == null)
            {
                ci.DrawRect(r, UiKit.INK);
                return;
            }
            float want = r.width / Mathf.Max(r.height, 1f), w = map.width, h = map.height;
            Rect src = w / h > want ? new Rect((w - h * want) * 0.5f, 0f, h * want, h) : new Rect(0f, (h - w / want) * 0.5f, w, w / want);
            ci.DrawTextureRectRegion(map, r, src, Color.white);
        }

        static Vector2 V(double x, double y) => new Vector2((float)x, (float)y);

        static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>The hall a listed room is played in, as its rules name it (a paid one: the first).</summary>
        static int HallOf(GDict e, GDict pc) => pc == null || pc.IsEmpty() ? Maps.OfRoom(RoomTexts.RulesOf(e, false)) : Maps.First;

        /// <summary>room_list.gd draw_row: the row of card `e` on a canvas of `sz` (the row's size), its map and people
        /// pictures (null: not drawn, the map's dark tile instead), `pc` its PAID card (empty for a free room) and
        /// whether a finger holds it.</summary>
        public static void DrawRow(ICanvas2D ci, Vector2 sz, GDict e, Texture map, Texture people, GDict pc, bool pressed)
        {
            bool full = RoomTexts.IsFull(e);
            bool old = GV.Int(e.Get("sv", 1L)) < RoomTexts.SIGNS;     // an older version's host: not joined from here
            double h = sz.y - 4.0;                                   // (4 px of air under each row)
            var pic = new Rect(0f, 0f, PIC_W, (float)h);
            double x0 = pic.xMax;
            double cut = ROW_CUT;
            // the plate, from the picture to the right end
            rowPlate[0] = V(x0, 0.0);
            rowPlate[1] = V(sz.x, 0.0);
            rowPlate[2] = V(sz.x, h - cut);
            rowPlate[3] = V(sz.x - cut, h);
            rowPlate[4] = V(x0, h);
            ci.DrawColoredPolygon(rowPlate, PLATE);
            double w = sz.x - x0;
            HudQuestion.DrawHazard(ci, new Rect((float)x0, (float)(h - 6.0), (float)(w - cut - 2.0), 4f), 5f, UiColor.WithAlpha(UiKit.LINE, 0.34f),
                UiColor.WithAlpha(UiKit.GLASS, 0.88f));
            ci.DrawRect(new Rect((float)(sz.x - 62.0), 0f, 22f, 3f), UiColor.WithAlpha(UiKit.LINE, 0.34f));
            // the map
            if (map != null)
            {
                double tw = map.width, th = map.height;
                double want = pic.width / (double)pic.height;
                Rect src = tw / th > want
                    ? new Rect((float)((tw - th * want) * 0.5), 0f, (float)(th * want), (float)th)
                    : new Rect(0f, (float)((th - tw / want) * 0.5), (float)tw, (float)(tw / want));
                ci.DrawTextureRectRegion(map, pic, src, Color.white);
            }
            else
                ci.DrawRect(pic, UiKit.INK);
            ci.DrawRect(new Rect(0f, (float)(pic.yMax - 24.0), pic.width, 24f), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            if (pc == null || pc.IsEmpty())
                HudDraw.Text(ci, Halls.Name(HallOf(e, pc)), V(pic.center.x, pic.yMax - 12.0), 17, UiKit.TEXT, 1, 0, "heavy");
            else
            {
                // a PAID room: our coin and ENTRY (coins) on a band over the picture's top, our gem and the PRIZE POOL
                // (diamonds) on its foot
                long fee = GV.Int(pc.Get("fee", 0L));
                ci.DrawRect(new Rect(0f, 0f, pic.width, 28f), UiColor.WithAlpha(UiKit.GLASS, 0.76f));
                ci.DrawRect(new Rect(0f, 27f, pic.width, 1f), UiColor.WithAlpha(UiKit.LINE, 0.34f));
                PaidArt.DrawCoin(ci, new Vector2(17f, 14f), 9.5f);
                HudDraw.Text(ci, "ENTRY " + N(fee), new Vector2(33f, 14f), 17, UiKit.TEXT, 0, 0, "heavy");
                string prize = "PRIZE UP TO " + N(ServerApi.Pool(fee, GV.Int(e.Get("size", 1L))));
                double px = pic.center.x - (HudDraw.TextWidth(ci, prize, 17, "heavy") + 20.0) * 0.5;
                PaidArt.DrawGem(ci, V(px + 7.0, pic.yMax - 12.0), 7f);
                HudDraw.Text(ci, prize, V(px + 20.0, pic.yMax - 12.0), 17, PaidArt.GEM_BLUE, 0, 0, "heavy");
            }
            ci.DrawRect(pic, UiColor.WithAlpha(UiKit.GLASS, 0.62f), false, 1f);
            // the columns: name and ID, mode and rules, team size and players, lock, join
            double c2 = x0 + w * 0.5;
            double c3 = x0 + w * 0.715;
            double jx = sz.x - 58.0;
            double tx = x0 + 14.0;
            double nameW = c2 - w * 0.13 - tx;
            HudDraw.Text(ci, Fit(ci, GV.Str(e.Get("name", "")), nameW, 21, "heavy"), V(tx, 26.0), 21, UiKit.TEXT, 0, 0, "heavy");
            double idw = HudDraw.Text(ci, "ID:" + GV.Str(e.Get("code", "")), V(tx, 56.0), 17, UiKit.TEXT, 0, 0, "bold");
            HudDraw.Text(ci, Fit(ci, "HOST " + GV.Str(e.Get("host", "")), nameW - idw - 16.0, 17, "bold"), V(tx + idw + 16.0, 56.0), 17,
                UiColor.WithAlpha(UiKit.LINE, 0.8f), 0, 0, "bold");
            HudDraw.Text(ci, RoomTexts.MODE_NAME, V(c2, 26.0), 18, UiKit.TEXT, 1, 0, "bold");
            HudDraw.Text(ci, Fit(ci, GV.Str(e.Get("rules", "")), w * 0.25, 17, "bold"), V(c2, 56.0), 17, new Color(1f, 1f, 1f, 0.88f), 1, 0, "bold");
            HudDraw.Text(ci, RoomTexts.SizeWord(GV.Int(e.Get("size", 1L))), V(c3, 26.0), 21, UiKit.TEXT, 1, 0, "heavy");
            string nText = N(GV.Int(e.Get("filled", 0L))) + " / " + N(GV.Int(e.Get("total", 2L)));
            double nw = HudDraw.TextWidth(ci, nText, 18, "number");
            HudDraw.Icon(ci, people, V(c3 - nw * 0.5 - 6.0, 56.0), new Vector2(20f, 20f), UiKit.TEXT);
            HudDraw.Text(ci, nText, V(c3 + 10.0, 56.0), 18, full ? UiColor.Lightened(UiKit.BAD, 0.25f) : UiKit.TEXT, 1, 0, "number");
            if (GV.Truthy(e.Get("pw", false)))
                DrawLock(ci, V(jx - 86.0, h * 0.5 - 2.0), UiKit.TEXT);
            ci.DrawLine(V(jx - 44.0, 20.0), V(jx - 44.0, h - 24.0), UiColor.WithAlpha(UiKit.LINE, 0.18f), 1f);
            bool playing = GV.Truthy(e.Get("playing", false));
            if (full || old)
            {
                HudDraw.Text(ci, full ? "FULL" : "UPDATE", V(jx, h * 0.5 - 2.0), 17, UiKit.TEXT, 1, 0, "heavy");
                ci.DrawColoredPolygon(Whole(sz, h, cut), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            }
            else if (playing)
            {
                // its match runs: PLAYING in marigold where the join mark is, the row a little dimmed
                ci.DrawColoredPolygon(Whole(sz, h, cut), UiColor.WithAlpha(UiKit.GLASS, 0.46f));
                HudDraw.Text(ci, "PLAYING", V(jx - 4.0, h * 0.5 - 2.0), 17, PLAYING_GOLD, 1, 2, "heavy");
            }
            else
            {
                // what a tap here does, on a button's plate
                var plate = new Rect((float)(sz.x - (JOIN_W + JOIN_PLATE_W) * 0.5f), (float)(h * 0.5 - 2.0 - JOIN_PLATE_H * 0.5), JOIN_PLATE_W, JOIN_PLATE_H);
                HudDraw.CutPlate(ci, plate, JOIN_CUT, UiKit.ACCENT_EDGE);
                HudDraw.CutPlate(ci, new Rect(plate.x, plate.y, plate.width, plate.height - JOIN_FOOT), JOIN_CUT, UiKit.ACCENT_FILL);
                HudDraw.Text(ci, "JOIN", new Vector2(plate.center.x, plate.y + (JOIN_PLATE_H - JOIN_FOOT) * 0.5f), 22, UiKit.ON_ACCENT, 1, 0, "heavy");
            }
            if (pressed && !full && !old && !playing)
                ci.DrawColoredPolygon(Whole(sz, h, cut), UiColor.WithAlpha(UiKit.LINE, 0.13f));
        }

        /// <summary>The whole row's shape (its bottom-right corner cut), for the dims and the pressed light.</summary>
        static Vector2[] Whole(Vector2 sz, double h, double cut)
        {
            rowWhole[0] = V(0.0, 0.0);
            rowWhole[1] = V(sz.x, 0.0);
            rowWhole[2] = V(sz.x, h - cut);
            rowWhole[3] = V(sz.x - cut, h);
            rowWhole[4] = V(0.0, h);
            return rowWhole;
        }

        /// <summary>room_list.gd fit: `t` cut with "..." to fit `w` pixels (Godot's characters: code points).</summary>
        public static string Fit(ICanvas2D ci, string t, double w, int size, string kind)
        {
            if (HudDraw.TextWidth(ci, t, size, kind) <= w)
                return t;
            while (GStr.Length(t) > 1 && HudDraw.TextWidth(ci, t + "...", size, kind) > w)
                t = GStr.Left(t, GStr.Length(t) - 1);
            return GStr.StripEdges(t) + "...";
        }

        /// <summary>room_list.gd draw_lock: a small padlock (a room with a password), ours.</summary>
        public static void DrawLock(ICanvas2D ci, Vector2 c, Color col)
        {
            ci.DrawArc(c + new Vector2(0f, -4f), 7f, (float)Math.PI, (float)(Math.PI * 2.0), 12, col, 3f, true);
            ci.DrawRect(new Rect(c + new Vector2(-10f, -4f), new Vector2(20f, 15f)), col);
            ci.DrawRect(new Rect(c + new Vector2(-1.5f, 1f), new Vector2(3f, 6f)), UiKit.INK);
        }
    }
}
