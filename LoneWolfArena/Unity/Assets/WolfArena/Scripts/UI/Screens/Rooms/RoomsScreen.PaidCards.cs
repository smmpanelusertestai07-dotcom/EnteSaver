// PAID CUSTOM's list, ported from scripts/room_list.gd (fill_paid, paid_closed, paid_empty, paid_row, paid_actions, draw_paid_row): a card
// for each paid room (its name, host, ID and mode, its rules in one line and the time left before it closes, ENTRY in coins, PRIZE POOL UP
// TO in diamonds, who paid of how many places, a padlock for a password), JOIN over VIEW DETAILS at its right end, a tap elsewhere on it
// opens VIEW DETAILS; why, while paid rooms are closed or none is open. The words are Server/RoomTexts.cs's.
// Not as Godot, which makes every card again when one of them changed, and draws each again every 0.4 s and through its glint: a card is
// made once for its room and kept while that is listed (a finger that comes down on it presses that room, whatever the others do), drawn
// again only when what it shows changed (its time left once a second), and its mark glints by itself (PaidMark).
// Node names: PaidRoom_<code> (PaidRoomOpen_<code>, PaidArt, PaidMark, PaidJoin_<code>, PaidDetails_<code>), PaidClosed (PaidClosedNote,
// PaidClosedSub), PaidEmpty (EmptyText, PaidEmptySub, PaidEmptyCreate).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        public const float PAID_ROW_H = 146f;
        /// <summary>room_list.gd PAID_JOIN_W: a card's action column at its right end; PAID_BTN_TOP, PAID_BTN_GAP: JOIN's top in it, the
        /// room between JOIN and VIEW DETAILS.</summary>
        public const float PAID_JOIN_W = 158f, PAID_BTN_TOP = 11f, PAID_BTN_GAP = 6f;
        public static readonly Color GOLD_DARK = new Color(0.16f, 0.11f, 0.03f, 0.97f), GOLD_MID = new Color(0.36f, 0.25f, 0.05f, 0.97f);
        const string PAID_CARDS = "paid cards";            // (the list's signature while cards stand: each knows itself what it shows)

        readonly List<PaidCard> paidCards = new List<PaidCard>();      // the cards as they stand

        /// <summary>room_list.gd fill_paid: the side tabs' counts, OPEN's number, then the cards, or why there is none.</summary>
        void FillPaid()
        {
            if (server.OpenMs < 0 || env.Ticks() - server.OpenMs > RoomTexts.PAID_POLL_MS)
                server.FetchOpen(false);
            string shut = server.ClosedWhy("paid");
            List<object> all = shut != "" ? new List<object>() : server.OpenList;     // (closed: no room counts either)
            List<object> rooms = ServerApi.PaidRooms(all, Flow.RoomsSize);
            if (Flow.RoomsOpenOnly)
                rooms = rooms.FindAll(c => !RoomTexts.PaidFull((GDict)c));
            foreach (KeyValuePair<long, UiButton> t in tabs)
            {
                string text = RoomTexts.TabText((string)UiLayout.GetMeta(t.Value, "word"), ServerApi.PaidRooms(all, t.Key).Count);
                if (t.Value.text != text)
                    t.Value.text = text;
            }
            Put(countLabel, RoomTexts.PaidCountText(all));
            string why = "", sub = "";
            bool create = false;
            if (shut == "" && rooms.Count == 0)
                why = RoomTexts.PaidEmptyText(server.Reachable(), all.Count > 0, server.Full, server.Full ? server.FullText() : "", Flow.RoomsSize != 0, out sub, out create);
            string says = shut != "" ? "paid shut|" + shut : why != "" ? "paid none|" + why + "|" + sub + "|" + create : PAID_CARDS;
            if (says != signature)
            {
                signature = says;
                UiLayout.SetVisible(createBtn, shut == "");    // (no CREATE PAID while paid rooms are closed, W03: the list says why)
                paidCards.Clear();
                shownRows = new List<string>();
                list.Clear();
                if (says != PAID_CARDS)
                    list.Add(shut != "" ? PaidClosed(shut) : PaidEmpty(why, sub, create));
            }
            if (says == PAID_CARDS)
                PlaceCards(rooms);
        }

        /// <summary>The cards of these rooms in their order, each made once and kept while its room is listed.</summary>
        void PlaceCards(List<object> rooms)
        {
            long now = env.UnixMs() + server.ServerOffset;
            bool moved = rooms.Count != paidCards.Count;
            var had = new List<PaidCard>(paidCards);
            paidCards.Clear();
            for (int i = 0; i < rooms.Count; i++)
            {
                var c = (GDict)rooms[i];
                string tid = GV.Str(c.Get("tid", ""));
                int was = had.FindIndex(k => k != null && k.Tid == tid);
                PaidCard card = was < 0 ? new PaidCard(this, tid) : had[was];
                if (was >= 0)
                    had[was] = null;                           // (each card once, whatever the list says)
                moved |= was != i;
                card.Show(c, i, now);
                paidCards.Add(card);
            }
            if (!moved)
                return;
            shownRows = paidCards.ConvertAll(k => k.Code);
            StandInOrder(list, paidCards);
            list.Sort();
            UiKit.DragScroll(listScroll, list);                // a finger drag on a card scrolls the list
        }

        /// <summary>room_list.gd paid_closed: while paid rooms are closed (switched off, or a maintenance): NOT AVAILABLE RIGHT NOW and `why`
        /// (the server's own words when it sent some), then that free rooms go on; nothing to tap.</summary>
        static VisualElement PaidClosed(string why)
        {
            UiBox box = VBox(14);
            box.name = "PaidClosed";
            box.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetCustomMinimumSize(box, new Vector2(0f, 300f));
            UiPanel strip = CoinsPage.ClosedStrip(why, "PaidClosedNote");
            UiLayout.SetSizeFlagsHorizontal(strip, UiLayout.SIZE_SHRINK_CENTER);
            strip.style.width = 620f;
            box.AddChild(strip);
            box.AddChild(PaidSub(RoomTexts.PaidClosedSub(why), "PaidClosedSub"));
            return box;
        }

        /// <summary>room_list.gd paid_empty: the empty list's mark over why no paid room is listed (`text`, RoomTexts.PaidEmptyText) and what to
        /// do about it (`sub`), with a big CREATE PAID ROOM where one can be made.</summary>
        VisualElement PaidEmpty(string text, string sub, bool canCreate)
        {
            UiBox box = SocialKit.EmptyState(text);
            box.name = "PaidEmpty";
            UiLayout.SetCustomMinimumSize(box, new Vector2(0f, 300f));
            box.AddChild(PaidSub(sub, "PaidEmptySub"));
            if (canCreate)
            {
                UiButton make = UiKit.HeroButton("CREATE PAID ROOM", 28, new Vector2(380f, 72f));
                make.name = "PaidEmptyCreate";
                UiLayout.SetSizeFlagsHorizontal(make, UiLayout.SIZE_SHRINK_CENTER);
                make.Pressed += () => Flow.CreatePage(true);
                box.AddChild(make);
            }
            return box;
        }

        /// <summary>The dim line under it, in the middle, wrapped.</summary>
        static Label PaidSub(string text, string nodeName)
        {
            Label l = UiKit.Label(text, 17, UiKit.TEXT_DIM, "semi");
            l.name = nodeName;
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        /// <summary>room_list.gd paid_row and paid_actions: one paid room's card, kept while the room is listed: what it draws and what its
        /// buttons do are of the room as listed now. JOIN asks the fee first (FULL and off when every place is taken); VIEW DETAILS, and a tap
        /// on the rest of the card, open the room's details.</summary>
        sealed class PaidCard : VisualElement
        {
            const float BADGE = PAID_ROW_H - 26f;                         // (draw_paid_row's badge: 10 px inside the plate, 6 px of air under it)
            readonly UiButton open, join, more;
            readonly Canvas2D art = new Canvas2D { name = "PaidArt" };
            readonly PaidMark mark = new PaidMark("PaidMark", BADGE * 0.74f);
            GDict card = new GDict();
            string shown, left = "";

            public PaidCard(RoomsScreen s, string tid)
            {
                Tid = tid;
                UiLayout.SetCustomMinimumSize(this, new Vector2(0f, PAID_ROW_H));
                UiLayout.SetSizeFlagsHorizontal(this, UiLayout.SIZE_EXPAND_FILL);
                open = new UiButton { focusable = false, Flat = true };
                UiKit.FullRect(open);
                open.Pressed += () => s.OpenDetails(card, true);
                Add(open);
                Texture2D people = UiKit.IconTexture("v_player");
                art.Draw += ci => DrawPaidRow(ci, ci.Size, card, people, left, open.IsPressed());
                RedrawOnPress(open, art);
                Add(art);
                Add(mark.At(10f + BADGE * 0.5f, -1f));
                join = UiKit.Button("JOIN", 22, "primary", new Vector2(0f, UiKit.TOUCH_MIN));
                join.AddThemeColorOverride("font_disabled_color", new Color(1f, 1f, 1f, 0.6f));
                join.Pressed += () => s.Flow.JoinPaid(card);
                AtRight(join, PAID_BTN_TOP);
                more = UiKit.Button("VIEW DETAILS", 17, "dark", new Vector2(0f, UiKit.TOUCH_MIN));
                foreach (string st in new[] { "normal", "hover", "pressed" })
                {
                    var box = (StyleBoxFlat)more.GetThemeStylebox(st).Duplicate();
                    box.SetBorderWidthAll(2);
                    box.BorderColor = UiColor.WithAlpha(PaidArt.GOLD_HI, 0.75f);
                    more.AddThemeStyleboxOverride(st, box);
                    if (st == "pressed")
                        more.AddThemeStyleboxOverride("hover_pressed", box);
                }
                foreach (string st in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                    more.AddThemeColorOverride(st, PaidArt.GOLD_HI);
                more.Pressed += () => s.OpenDetails(card, true);
                AtRight(more, PAID_BTN_TOP + UiKit.TOUCH_MIN + PAID_BTN_GAP);
            }

            public string Tid { get; }
            public string Code { get; private set; }

            /// <summary>_at_right: a button of the action column, inside the gold frame, its top at `top`.</summary>
            void AtRight(UiButton b, float top)
            {
                UiKit.Anchor(b, 1f, 0f, 1f, 0f, -PAID_JOIN_W + 6f, top, -22f, top + UiKit.TOUCH_MIN);
                Add(b);
            }

            /// <summary>The room as listed now, the list's `i`-th, at `now` of the server's clock: drawn again when what it shows changed.</summary>
            public void Show(GDict c, int i, long now)
            {
                card = c;
                mark.Phase = i * 0.9;
                string time = ServerApi.LeftText(ServerApi.TimeLeft(c, now));
                string says = PaidShown(c);
                if (time == left && says == shown)
                    return;
                left = time;
                art.QueueRedraw();
                if (says == shown)
                    return;
                shown = says;
                Code = GV.Str(c.Get("code", ""));
                name = "PaidRoom_" + Code;
                open.name = "PaidRoomOpen_" + Code;
                join.name = "PaidJoin_" + Code;
                more.name = "PaidDetails_" + Code;
                bool full = RoomTexts.PaidFull(c);
                join.Disabled = full;
                UiKit.SetCaption(join, full ? "FULL" : "JOIN");
            }

            /// <summary>All a card shows of its room but the time left.</summary>
            static string PaidShown(GDict c) => new System.Text.StringBuilder(GV.Str(c.Get("code", ""))).Append('|').Append(GV.Str(c.Get("name", ""))).Append('|')
                .Append(GV.Str(c.Get("host_name", ""))).Append('|').Append(GV.Int(c.Get("fee", 0L))).Append('|').Append(GV.Int(c.Get("size", 1L))).Append('|')
                .Append(GV.Int(c.Get("paid", 0L))).Append('/').Append(GV.Int(c.Get("total", 2L))).Append(GV.Truthy(c.Get("pw", false)) ? "|pw|" : "|")
                .Append(GV.Str(c.Get("rules", ""))).ToString();
        }

        static readonly Vector2[] paidPlate = new Vector2[5], paidEdge = new Vector2[6], paidSheen = new Vector2[4];
        static readonly Color[] PaidPlateCols = { GOLD_DARK, GOLD_MID, GOLD_MID, GOLD_MID, GOLD_DARK };

        /// <summary>room_list.gd draw_paid_row without its mark (PaidMark) and its buttons: the card of paid room `c` on a canvas of `sz`, the
        /// people picture, the time left as it says it ("" none) and whether a finger holds it.</summary>
        public static void DrawPaidRow(ICanvas2D ci, Vector2 sz, GDict c, Texture people, string left, bool pressed)
        {
            const float cut = 16f;
            float h = sz.y - 6f;
            bool full = RoomTexts.PaidFull(c);
            long fee = GV.Int(c.Get("fee", 0L)), size = GV.Int(c.Get("size", 1L));
            paidPlate[0] = new Vector2(0f, 0f);
            paidPlate[1] = new Vector2(sz.x, 0f);
            paidPlate[2] = new Vector2(sz.x, h - cut);
            paidPlate[3] = new Vector2(sz.x - cut, h);
            paidPlate[4] = new Vector2(0f, h);
            ci.DrawPolygon(paidPlate, PaidPlateCols);
            // a soft slanted sheen and the gold frame (a thin inner line under it)
            paidSheen[0] = V(sz.x * 0.42, 0.0);
            paidSheen[1] = V(sz.x * 0.5, 0.0);
            paidSheen[2] = V(sz.x * 0.46, h);
            paidSheen[3] = V(sz.x * 0.38, h);
            ci.DrawColoredPolygon(paidSheen, new Color(1f, 0.9f, 0.5f, 0.05f));
            paidPlate.CopyTo(paidEdge, 0);
            paidEdge[5] = paidPlate[0];
            ci.DrawPolyline(paidEdge, full ? UiColor.WithAlpha(PaidArt.GOLD_LO, 0.6f) : PaidArt.GOLD_HI, 2.5f);
            ci.DrawRect(new Rect(5f, 5f, sz.x - 10f - cut, h - 10f), UiColor.WithAlpha(PaidArt.GOLD_LO, 0.35f), false, 1f);
            // the badge: the mark's dark tile
            var badge = new Rect(10f, 10f, h - 20f, h - 20f);
            ci.DrawRect(badge, new Color(0f, 0f, 0f, 0.45f));
            ci.DrawRect(badge, UiColor.WithAlpha(PaidArt.GOLD_LO, 0.8f), false, 1.5f);
            // the name, host and ID
            double x0 = badge.xMax + 16.0, w = sz.x - x0 - PAID_JOIN_W;
            double c1 = x0, c2 = x0 + w * 0.42, c3 = x0 + w * 0.62, c4 = x0 + w * 0.84;
            HudDraw.Text(ci, Fit(ci, GStr.ToUpper(GV.Str(c.Get("name", "PAID ROOM"))), c2 - c1 - 14.0, 22, "heavy"), V(c1, 28.0), 22, UiKit.TEXT, 0, 0, "heavy");
            string host = GV.Str(c.Get("host_name", ""));
            HudDraw.Text(ci, Fit(ci, "HOST " + (host != "" ? host : "PLAYER"), c2 - c1 - 14.0, 16, "bold"), V(c1, 58.0), 16, new Color(1f, 1f, 1f, 0.8f), 0, 0, "bold");
            string word = RoomTexts.SizeWord(size);
            HudDraw.Text(ci, Fit(ci, GStr.Format("ID:%s  ·  LONE WOLF %s %d VS %d", GV.Str(c.Get("code", "")), word != "" ? word : "SOLO", size, size), c3 - c1 - 14.0, 15, "bold"),
                V(c1, 86.0), 15, new Color(1f, 1f, 1f, 0.7f), 0, 0, "bold");
            // the rules in one line (all of them on VIEW DETAILS) and the time left before it closes
            double lw = left != "" ? HudDraw.TextWidth(ci, left, 15, "heavy") : 0.0;
            string rules = RoomTexts.RulesLine(c);
            HudDraw.Text(ci, FitWords(ci, "RULES: " + (rules != "" ? rules : "CLASSIC"), sz.x - PAID_JOIN_W - c1 - lw - 30.0, 15, "bold"), V(c1, 116.0), 15, UiKit.ACCENT, 0, 0, "bold");
            if (left != "")
                HudDraw.Text(ci, left, V(sz.x - PAID_JOIN_W - 8.0, 116.0), 15, PaidArt.GOLD_HI, 2, 0, "heavy");
            // ENTRY and PRIZE POOL: big numbers (an open room: players who leave take their fees back)
            HudDraw.Text(ci, "ENTRY", V(c2, 28.0), 15, new Color(1f, 1f, 1f, 0.7f), 0, 0, "heavy");
            PaidArt.DrawCoin(ci, V(c2 + 13.0, 66.0), 13f);
            HudDraw.Text(ci, N(fee), V(c2 + 34.0, 66.0), 36, UiKit.TEXT, 0, 0, "number");
            HudDraw.Text(ci, "PRIZE POOL UP TO", V(c3, 28.0), 15, PaidArt.GEM_BLUE, 0, 0, "heavy");
            PaidArt.DrawGem(ci, V(c3 + 13.0, 66.0), 12.5f);
            HudDraw.Text(ci, N(ServerApi.Pool(fee, size)), V(c3 + 34.0, 66.0), 36, PaidArt.GEM_BLUE, 0, 0, "number");
            // the players: paid / places
            HudDraw.Text(ci, "PLAYERS", V(c4, 28.0), 15, new Color(1f, 1f, 1f, 0.7f), 1, 0, "heavy");
            string count = N(GV.Int(c.Get("paid", 0L))) + " / " + N(GV.Int(c.Get("total", 2L)));
            double nw = HudDraw.TextWidth(ci, count, 24, "number");
            HudDraw.Icon(ci, people, V(c4 - nw * 0.5 - 8.0, 66.0), new Vector2(22f, 22f), UiKit.TEXT);
            HudDraw.Text(ci, count, V(c4 + 10.0, 66.0), 24, full ? UiColor.Lightened(UiKit.BAD, 0.25f) : UiKit.TEXT, 1, 0, "number");
            if (GV.Truthy(c.Get("pw", false)))
                DrawLock(ci, V(c4 + 52.0, 28.0), new Color(1f, 1f, 1f, 0.75f));
            if (pressed)
                ci.DrawColoredPolygon(paidPlate, new Color(1f, 1f, 1f, 0.06f));
        }

        static readonly char[] CUT_ENDS = ServerApi.CUT_TRIM.ToCharArray();

        /// <summary>room_list.gd fit_words: `t` cut to `w` pixels after its last whole word that fits, with "…" (no "·" between rules, comma or
        /// colon left before it); Fit's cut inside the first word when even that is too long.</summary>
        public static string FitWords(ICanvas2D ci, string t, double w, int size, string kind)
        {
            if (HudDraw.TextWidth(ci, t, size, kind) <= w)
                return t;
            string cut = t.EndsWith("…", StringComparison.Ordinal) ? t.Substring(0, t.Length - 1) : t;
            for (int sp = cut.LastIndexOf(' '); sp > 0; sp = cut.LastIndexOf(' '))
            {
                cut = cut.Substring(0, sp).TrimEnd(CUT_ENDS);
                if (cut != "" && HudDraw.TextWidth(ci, cut + "…", size, kind) <= w)
                    return cut + "…";
            }
            return Fit(ci, t, w, size, kind);
        }
    }
}
