// The CUSTOM ROOM list page, ported from scripts/room_list.gd: the kind tabs (CUSTOM ROOM / PAID CUSTOM), the team-size side tabs with
// their live counts, the head's count and OPEN ONLY, the free rooms' rows (PublicRoom_<code>) and the PAID cards (PaidRoom_<code>),
// the empty states and the bottom bar (REFRESH, the room ID field, PASTE, SEARCH, QUICK JOIN, CREATE). The words are
// Server/RoomTexts.cs's; a tap on a row's join mark joins (RoomsFlow.RoomTapped), on the rest of the row opens VIEW DETAILS; a PAID
// card's JOIN asks the fee first (RoomsFlow.JoinPaid).
// Node names: RoomsKind_free|paid, RoomsTab_<0|1|2|4>, RoomsOpenOnly, RoomsCount, RoomsList, PublicRoom_<code> (PublicJoin_<code>),
// PaidRoom_<code> (PaidJoin_<code>, PaidDetails_<code>), RoomsMore, RoomsClock, RoomsEmpty (RoomsEmptyCreate), PaidEmpty
// (PaidEmptyCreate), PaidClosed, RoomsBar, RoomsRefresh, RoomsIdField, RoomsPaste, RoomsJoin, RoomsQuick, RoomsCreate.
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
        public const float ROW_H = 88f;
        public const float PAID_ROW_H = 146f;
        public const float JOIN_W = 104f;
        public static readonly Color PLAYING_GOLD = new Color(1f, 0.8f, 0.28f);
        public static readonly Color GOLD_DARK = new Color(0.16f, 0.11f, 0.03f, 0.97f), GOLD_MID = new Color(0.36f, 0.25f, 0.05f, 0.97f);

        static long refreshUntil;                  // (the countdown outlives the page being built again)
        long refreshLeft;                          // the seconds REFRESH shows (0: its mark)

        readonly Dictionary<long, UiButton> tabs = new Dictionary<long, UiButton>();
        Label countLabel;
        UiBox list;
        UiScroll listScroll;
        UiButton refreshBtn;
        UiButton createBtn;
        UiLineEdit idField;
        bool listPaidShown;                        // W03: the paid rooms showed when the page was built (FillList builds it again when not)
        List<string> shownRows = new List<string>();
        readonly List<RoomRow> freeRows = new List<RoomRow>();       // the free rooms' rows as they stand (each kept while its room is listed)

        public IReadOnlyList<string> ShownRows => shownRows;

        void BuildList()
        {
            server.FetchOpen(false);
            UiBox col = PageColumn(true, out UiBox side);
            // Not as Godot (W03: a money part switched off is hidden, not greyed; room_list.gd shows both tabs always): no PAID
            // CUSTOM tab while the paid rooms are hidden (IRoomsServer.PaidShown), and the free list's guide does not name it
            listPaidShown = server.PaidShown();
            if (!listPaidShown)
                Flow.RoomsPaid = false;
            var head = HBox(10);
            head.AddChild(KindTab(false));
            if (listPaidShown)
                head.AddChild(KindTab(true));
            head.AddChild(UiKit.HelpButton(Flow.RoomsPaid ? RoomTexts.PAID_HELP : RoomTexts.FreeHelp(listPaidShown)));
            countLabel = UiKit.Label("", 18, UiKit.ACCENT, "heavy");
            countLabel.name = "RoomsCount";
            head.AddChild(countLabel);
            head.AddChild(Gap());
            UiButton only = Field(Flow.RoomsOpenOnly ? "OPEN ONLY" : "ALL ROOMS", true, "RoomsOpenOnly", 230f, UiKit.TOUCH_MIN);
            only.Pressed += () =>
            {
                Flow.RoomsOpenOnly = !Flow.RoomsOpenOnly;
                Open("rooms");
            };
            head.AddChild(only);
            col.AddChild(head);
            PlaceNote(col, 20);
            tabs.Clear();
            foreach (KeyValuePair<long, string> t in RoomTexts.SIZE_TABS)
            {
                long n = t.Key;
                UiButton b = UiKit.SideTab(t.Value, Flow.RoomsSize == n, 19, new Vector2(0f, 64f));
                b.name = "RoomsTab_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                UiLayout.SetMeta(b, "word", t.Value);
                b.Pressed += () =>
                {
                    if (Flow.RoomsSize != n)
                    {
                        Flow.RoomsSize = n;
                        Open("rooms");
                    }
                };
                side.AddChild(b);
                tabs[n] = b;
            }
            listScroll = new UiScroll { name = "RoomsScroll" };
            UiKit.StyleScroll(listScroll);
            UiLayout.SetSizeFlagsHorizontal(listScroll, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(listScroll, UiLayout.SIZE_EXPAND_FILL);
            list = VBox(6);
            list.name = "RoomsList";
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            freeRows.Clear();
            listScroll.Add(list);
            col.AddChild(listScroll);
            BuildBar(col);
            FillList();
        }

        /// <summary>room_list.gd kind_tab: CUSTOM ROOM (the free rooms) or PAID CUSTOM over the list.</summary>
        UiButton KindTab(bool paid)
        {
            bool on = Flow.RoomsPaid == paid;
            UiButton b = DrawnButton(paid ? "RoomsKind_paid" : "RoomsKind_free", new Vector2(paid ? 250f : 220f, UiKit.TOUCH_MIN), (ci, _) => DrawKindTab(ci, paid, on), null);
            UiLayout.SetMeta(b, "on", on);
            b.Pressed += () =>
            {
                if (Flow.RoomsPaid != paid)
                {
                    UiKit.Play("ui_select", -6.0);
                    Flow.RoomsPaid = paid;
                    Open("rooms");
                }
            };
            return b;
        }

        /// <summary>kind_tab's drawing: a plate with its lower right corner cut, yellow with a darker foot while its list is shown, else
        /// dark with a fine edge; PAID CUSTOM in gold, its mark before its word (it does not glint).</summary>
        public static void DrawKindTab(ICanvas2D ci, bool paid, bool on)
        {
            Vector2 s = ci.Size;
            Vector2[] plate = UiKit.ChamferPoints(new Rect(Vector2.zero, s), 10f, new[] { "br" });
            ci.DrawColoredPolygon(plate, on ? (paid ? PaidArt.GOLD_HI : UiKit.ACCENT) : paid ? GOLD_DARK : UiKit.TAB_DARK);
            if (on)
                ci.DrawRect(new Rect(0f, s.y - 3f, s.x - 10f, 3f), UiKit.ACCENT_EDGE);
            else
            {
                var edge = new Vector2[plate.Length + 1];
                plate.CopyTo(edge, 0);
                edge[plate.Length] = plate[0];
                ci.DrawPolyline(edge, paid ? UiColor.WithAlpha(UiKit.ACCENT, 0.7f) : new Color(1f, 1f, 1f, 0.2f), 1.5f);
            }
            if (paid)
                PaidArt.DrawPaidIcon(ci, new Vector2(32f, s.y * 0.5f), 34f);
            HudDraw.Text(ci, paid ? "PAID CUSTOM" : "CUSTOM ROOM", new Vector2(paid ? 56f : 16f, s.y * 0.5f), 21,
                on ? UiKit.INK : paid ? PaidArt.GOLD_HI : UiKit.TEXT, 0, 0, "heavy");
        }

        void BuildBar(UiBox col)
        {
            var bar = HBox(8);
            bar.name = "RoomsBar";
            refreshBtn = IconButton("RoomsRefresh", DrawRefresh);
            refreshBtn.Pressed += OnRefresh;
            bar.AddChild(refreshBtn);
            refreshLeft = 0;
            CountDown();
            refreshBtn.schedule.Execute(CountDown).Every(250);      // (as long as it stands: a page built again meanwhile counts on)
            idField = SocialKit.TextField("TAP TO ENTER A ROOM ID", 6, 20, digitsOnly: true);
            idField.name = "RoomsIdField";
            UiLayout.SetSizeFlagsHorizontal(idField, UiLayout.SIZE_FILL);
            UiLayout.SetCustomMinimumSize(idField, new Vector2(330f, UiKit.TOUCH_MIN));
            idField.TextSubmitted += t => Flow.JoinById(t);
            bar.AddChild(idField);
            UiButton paste = IconButton("RoomsPaste", DrawPaste);
            paste.Pressed += () =>
            {
                string d = GStr.Left(RoomTexts.Digits(env.ClipboardGet()), 6);
                if (d == "")
                {
                    Note(RoomTexts.NOTHING_TO_PASTE);
                    return;
                }
                idField.Text = d;
                idField.CaretColumn = d.Length;
            };
            bar.AddChild(paste);
            UiButton go = SocialKit.SearchButton(UiKit.TOUCH_MIN);
            go.name = "RoomsJoin";
            go.Pressed += () => Flow.JoinById(idField.Text);
            bar.AddChild(go);
            bar.AddChild(Gap());
            if (!Flow.RoomsPaid)
            {
                var quick = UiKit.Button("QUICK JOIN", 19, "light", new Vector2(200f, UiKit.TOUCH_MIN));
                quick.name = "RoomsQuick";
                quick.Pressed += Flow.QuickJoin;
                bar.AddChild(quick);
            }
            createBtn = UiKit.Button(Flow.RoomsPaid ? "CREATE PAID" : "CREATE", 22, "primary", new Vector2(Flow.RoomsPaid ? 250f : 210f, UiKit.TOUCH_MIN));
            createBtn.name = "RoomsCreate";
            createBtn.Pressed += () => Flow.CreatePage(Flow.RoomsPaid);
            bar.AddChild(createBtn);
            // Not as Godot (W03: hidden, not greyed; room_list.gd greys it): no CREATE PAID while paid rooms are closed (the list says why)
            UiLayout.SetVisible(createBtn, !(Flow.RoomsPaid && server.ClosedWhy("paid") != ""));
            col.AddChild(bar);
        }

        /// <summary>REFRESH: the list again at once (back to its top), then REFRESH_S seconds counted down where its mark is.</summary>
        void OnRefresh()
        {
            if (env.Ticks() < refreshUntil)
                return;
            link.RefreshRooms();
            server.FetchOpen(true);                      // (the PAID rooms again too)
            if (listScroll != null)
                listScroll.ScrollVertical = 0f;
            refreshUntil = env.Ticks() + RoomTexts.REFRESH_S * 1000;
            CountDown();
        }

        /// <summary>room_list.gd count_down: REFRESH after a tap: dimmed, the seconds left where its mark is, itself again at the end.</summary>
        void CountDown()
        {
            if (refreshBtn == null)
                return;
            long left = (Math.Max(refreshUntil - env.Ticks(), 0) + 999) / 1000;
            if (left == refreshLeft)
                return;
            refreshLeft = left;
            refreshBtn.Disabled = left > 0;
            refreshBtn.Q<Canvas2D>("Glyph").QueueRedraw();
        }

        /// <summary>room_list.gd icon_button: a square of the bottom bar with our own drawn mark; `draw` gets the canvas and the mark's ink
        /// (yellow while a finger holds the button).</summary>
        static UiButton IconButton(string nodeName, Action<ICanvas2D, Color> draw)
        {
            UiButton b = DrawnButton(nodeName, new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN),
                (ci, held) => draw(ci, held ? UiKit.ACCENT : UiKit.TEXT), -4.0);
            b.Flat = false;
            var br = new[] { "br" };
            b.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0.2f, 0.19f, 0.21f, 0.95f), 6, 1, new Color(1f, 1f, 1f, 0.22f), 0f, br));
            b.AddThemeStyleboxOverride("hover", UiKit.Chamfer(new Color(0.27f, 0.26f, 0.28f, 0.95f), 6, 1, new Color(1f, 1f, 1f, 0.35f), 0f, br));
            b.AddThemeStyleboxOverride("pressed", UiKit.Chamfer(UiColor.WithAlpha(UiKit.ACCENT, 0.35f), 6, 1, UiKit.ACCENT, 0f, br));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.AddThemeStyleboxOverride("disabled", UiKit.Chamfer(new Color(0.14f, 0.13f, 0.15f, 0.95f), 6, 1, new Color(1f, 1f, 1f, 0.12f), 0f, br));
            return b;
        }

        static readonly Vector2[] arrowHead = new Vector2[3];

        /// <summary>icon_button's "refresh": two turning arrows, or the seconds left in their place.</summary>
        void DrawRefresh(ICanvas2D ci, Color ink)
        {
            Vector2 c = ci.Size * 0.5f;
            if (refreshLeft > 0)
            {
                HudDraw.Text(ci, N(refreshLeft), c + new Vector2(0f, 1f), 22, UiKit.TEXT_DIM, 1, 0, "number");
                return;
            }
            float r = ci.Size.y * 0.21f;
            for (int k = 0; k < 2; k++)
            {
                double from = Math.PI * k + 0.5, to = from + Math.PI * 0.72;
                ci.DrawArc(c, r, (float)from, (float)to, 16, ink, 3f, true);
                Vector2 tip = c + V(Math.Cos(to), Math.Sin(to)) * r;
                Vector2 dir = V(Math.Cos(to + Math.PI * 0.5), Math.Sin(to + Math.PI * 0.5)), side = new Vector2(dir.y, -dir.x);
                arrowHead[0] = tip + dir * 7f;
                arrowHead[1] = tip + side * 6f;
                arrowHead[2] = tip - side * 6f;
                ci.DrawColoredPolygon(arrowHead, ink);
            }
        }

        /// <summary>icon_button's "paste": a clipboard.</summary>
        static void DrawPaste(ICanvas2D ci, Color ink)
        {
            Vector2 c = ci.Size * 0.5f;
            var body = new Rect(c.x - 10f, c.y - 11f, 20f, 25f);
            ci.DrawRect(body, ink, false, 2.5f);
            ci.DrawRect(new Rect(c.x - 5f, c.y - 15f, 10f, 7f), ink);
            for (int i = 0; i < 3; i++)
                ci.DrawRect(new Rect(body.x + 5f, body.y + 9f + i * 5f, 10f, 1.5f), ink);
        }

        /// <summary>The rows of the page, from the live list; made again only when what they show changed.</summary>
        public void FillList()
        {
            if (list == null || page != "rooms")
                return;
            if (popup == null && server.PaidShown() != listPaidShown)
            {
                Show("rooms");                   // (W03: the paid switch turned: the page again, its PAID CUSTOM tab shown or hidden)
                return;
            }
            if (Flow.RoomsPaid)
            {
                FillPaid();
                return;
            }
            bool online = link.Online;
            string offline = online ? "" : link.OfflineLine;
            long ticks = env.Ticks();
            var all = new List<GDict>();
            var rooms = new List<GDict>();
            long hidden = 0;
            if (online)
            {
                foreach (GDict e in link.Rooms(ticks, 0, false))
                    if (IsFree(e))
                        all.Add(e);
                foreach (GDict e in link.Rooms(ticks, Flow.RoomsSize, Flow.RoomsOpenOnly))
                    if (IsFree(e))
                        rooms.Add(e);
                hidden = link.HiddenForTime(ticks);
            }
            long more = Math.Max(rooms.Count - RoomTexts.LIST_MAX, 0);
            if (rooms.Count > RoomTexts.LIST_MAX)
                rooms.RemoveRange((int)RoomTexts.LIST_MAX, rooms.Count - (int)RoomTexts.LIST_MAX);
            foreach (KeyValuePair<long, UiButton> t in tabs)
            {
                long k = 0;
                foreach (GDict e in all)
                    if (t.Key == 0 || GV.Int(e.Get("size", 1L)) == t.Key)
                        k++;
                UiButton b = t.Value;
                string word = (string)UiLayout.GetMeta(b, "word");
                string text = RoomTexts.TabText(word, k);
                if (b.text != text)
                    b.text = text;
            }
            countLabel.text = RoomTexts.CountText(all);
            bool look = online && ticks - link.RoomsListenMs < RoomTexts.LOOK_MS;
            var sig = new System.Text.StringBuilder("rooms|" + online + "|" + offline + "|" + look + "|" + more + "|" + hidden);
            foreach (GDict e in rooms)
                sig.Append('|').Append(RoomShown(e));
            if (sig.ToString() == signature)
                return;
            signature = sig.ToString();
            PlaceRows(rooms, ticks);
            if (rooms.Count == 0)
                list.Add(EmptyState(online, offline, all.Count > 0, look));
            if (more > 0)
                list.Add(UnderRows(RoomTexts.MoreText(more), 16, UiKit.TEXT_DIM, "RoomsMore"));
            if (hidden > 0)
                list.Add(UnderRows(RoomTexts.ClockText(hidden), 15, UiKit.ACCENT, "RoomsClock"));
            list.Sort();
            UiKit.DragScroll(listScroll, list);          // a finger drag on a row scrolls the list
        }

        /// <summary>room_list.gd fill's rows. A row is made once per room (its host) and kept while the room is listed: it is drawn again
        /// when what it shows changed, taken out when the room went, and never made again for another room's sake, so a finger that
        /// comes down on a row presses the room that row shows, whatever the others do meanwhile. All that is no row (the empty state,
        /// the lines under the rows) goes: it is made anew. A row that stands elsewhere now, or shows its host's next room, says so in
        /// MovedMs: a tap right after it is not trusted (RoomsFlow.RoomTapped).</summary>
        void PlaceRows(List<GDict> rooms, long ticks)
        {
            var had = new List<RoomRow>(freeRows);       // the rows as they stood (null: its room is still there)
            freeRows.Clear();
            shownRows = new List<string>();
            bool moved = false;
            for (int i = 0; i < rooms.Count; i++)
            {
                GDict e = rooms[i];
                string id = GV.Str(e.Get("id", ""));
                int was = had.FindIndex(r => r != null && r.HostId == id);
                RoomRow row = was < 0 ? new RoomRow(this, id) : had[was];
                if (was >= 0)
                    had[was] = null;
                bool next = row.Show(e, RoomShown(e), server.CardFor(GV.Str(e.Get("code", "")), id));
                moved |= was >= 0 && (was != i || next);
                freeRows.Add(row);
                shownRows.Add(row.Code);
            }
            for (int i = list.childCount - 1; i >= 0; i--)
                if (!(list[i] is RoomRow r) || had.Contains(r))
                    list.RemoveAt(i);
            for (int i = 0; i < freeRows.Count; i++)
            {
                RoomRow row = freeRows[i];
                if (row.parent != list)
                    list.Insert(i, row);
                else if (list[i] != row)
                    row.PlaceBehind(list[i]);            // (moved without leaving the page: a finger on a row keeps its press)
            }
            if (moved)
                link.MovedMs = ticks;
        }

        /// <summary>A line under the rows (RoomsMore, RoomsClock): in the middle, wrapped.</summary>
        static Label UnderRows(string text, int size, Color col, string nodeName)
        {
            Label l = UiKit.Label(text, size, col, "bold");
            l.name = nodeName;
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        bool IsFree(GDict e) => server.CardFor(GV.Str(e.Get("code", "")), GV.Str(e.Get("id", ""))).IsEmpty();

        string RoomShown(GDict e)
        {
            // what a row shows of its room (its card, and its ENTRY when it is a PAID room)
            return GV.Str(e.Get("code", "")) + ":" + GV.Str(e.Get("name", "")) + ":" + GV.Str(e.Get("host", "")) + ":" + GV.Str(e.Get("rules", "")) + ":"
                + GV.Int(e.Get("filled", 0L)) + "/" + GV.Int(e.Get("total", 2L)) + ":" + GV.Truthy(e.Get("pw", false)) + ":" + GV.Truthy(e.Get("playing", false))
                + ":" + GV.Int(e.Get("sv", 1L)) + ":" + GV.Int(e.Get("size", 1L));
        }

        /// <summary>RoomList.empty (RoomsEmpty): ui.gd empty_state, 300 high: its mark over the line that says why no room is listed
        /// (RoomTexts.EmptyText; centred and wrapped: `offline` can be long), and once the list was heard CREATE ROOM under it. Not
        /// as Godot: while the phone is offline that line is the page's offline line (cloud.gd offline_line), which Godot shows
        /// above a list that says CONNECTING... all the time.</summary>
        VisualElement EmptyState(bool online, string offline, bool filtered, bool look)
        {
            string text = RoomTexts.EmptyText(online, look, filtered, Flow.RoomsSize, Flow.RoomsOpenOnly, out string sub, offline);
            UiBox box = SocialKit.EmptyState(text);
            box.name = "RoomsEmpty";
            UiLayout.SetCustomMinimumSize(box, new Vector2(0f, 300f));
            if (sub != "")
            {
                Label more = UiKit.Label(sub, 17, UiKit.TEXT_DIM, "semi");
                more.style.unityTextAlign = TextAnchor.UpperCenter;
                box.AddChild(more);
                var make = UiKit.HeroButton("CREATE ROOM", 30, new Vector2(340f, 72f));
                make.name = "RoomsEmptyCreate";
                UiLayout.SetSizeFlagsHorizontal(make, UiLayout.SIZE_SHRINK_CENTER);
                make.Pressed += () => Flow.CreatePage(false);
                box.AddChild(make);
            }
            return box;
        }

        /// <summary>room_list.gd row: one free room's row, kept for as long as the room is listed. What it draws (RoomsScreen.RowArt.cs) and what
        /// a tap on it does are of its card as listed now. Godot's one button (a tap on its last JOIN_W px joins, elsewhere the room's
        /// details) is two here, under the drawing.</summary>
        sealed class RoomRow : UiBox
        {
            readonly UiButton open, join;
            readonly Canvas2D art;
            GDict card = new GDict(), paid = new GDict();
            string shown;

            public RoomRow(RoomsScreen s, string hostId) : base(false)
            {
                HostId = hostId;
                Separation = 0;
                UiLayout.SetCustomMinimumSize(this, new Vector2(0f, ROW_H));
                UiLayout.SetSizeFlagsHorizontal(this, UiLayout.SIZE_EXPAND_FILL);
                open = new UiButton { focusable = false, CustomMinimumSize = new Vector2(0f, ROW_H) };
                UiLayout.SetSizeFlagsHorizontal(open, UiLayout.SIZE_EXPAND_FILL);
                open.Pressed += () => s.OpenDetails(card, false);
                AddChild(open);
                join = new UiButton { focusable = false, CustomMinimumSize = new Vector2(JOIN_W, ROW_H) };
                join.Pressed += () => s.Flow.RoomTapped(card);
                AddChild(join);
                art = ArtOver(this, open, join, () => card, () => paid);
            }

            public string HostId { get; }

            /// <summary>The ID of the room it shows.</summary>
            public string Code { get; private set; }

            /// <summary>The room as listed now (`says`: all the row shows of it; `pc`: its PAID card), drawn again when that changed. True:
            /// the host's next room, in the row of the one before.</summary>
            public bool Show(GDict e, string says, GDict pc)
            {
                card = e;
                paid = pc;
                if (says == shown)
                    return false;
                shown = says;
                art.QueueRedraw();
                string code = GV.Str(e.Get("code", ""));
                bool next = Code != null && Code != code;
                Code = code;
                name = "PublicRoom_" + code;
                open.name = "PublicRoomOpen_" + code;
                join.name = "PublicJoin_" + code;
                return next;
            }
        }

        static Label Ellipsis(Label l) => UiKit.Ellipsis(l);

        // ---------------------------------------------------------------- PAID CUSTOM

        void FillPaid()
        {
            if (server.OpenMs < 0 || env.Ticks() - server.OpenMs > RoomTexts.PAID_POLL_MS)
                server.FetchOpen(false);
            string shut = server.ClosedWhy("paid");
            List<object> all = shut != "" ? new List<object>() : server.OpenList;
            List<object> rooms = ServerApi.PaidRooms(all, Flow.RoomsSize);
            if (Flow.RoomsOpenOnly)
                rooms = rooms.FindAll(c => !RoomTexts.PaidFull((GDict)c));
            foreach (KeyValuePair<long, UiButton> t in tabs)
            {
                long k = ServerApi.PaidRooms(all, t.Key).Count;
                string text = RoomTexts.TabText((string)UiLayout.GetMeta(t.Value, "word"), k);
                if (t.Value.text != text)
                    t.Value.text = text;
            }
            countLabel.text = RoomTexts.PaidCountText(all);
            bool reach = server.Reachable();
            var sig = new System.Text.StringBuilder("paid|" + Flow.RoomsSize + "|" + Flow.RoomsOpenOnly + "|" + reach + "|" + (server.OpenMs >= 0) + "|" + shut);
            foreach (object o in rooms)
            {
                var c = (GDict)o;
                sig.Append('|').Append(GV.Str(c.Get("tid", ""))).Append(':').Append(GV.Str(c.Get("code", ""))).Append(':').Append(GV.Int(c.Get("fee", 0L)))
                    .Append(':').Append(GV.Int(c.Get("paid", 0L))).Append(':').Append(GV.Int(c.Get("size", 1L))).Append(':').Append(GV.Str(c.Get("rules", "")));
            }
            if (sig.ToString() == signature)
                return;
            signature = sig.ToString();
            if (createBtn != null)
                UiLayout.SetVisible(createBtn, shut == "");    // (no CREATE PAID while paid rooms are closed, W03: the list says why)
            list.Clear();
            shownRows = new List<string>();
            if (shut != "")
            {
                list.Add(PaidClosed(shut));
                return;
            }
            if (rooms.Count == 0)
            {
                list.Add(PaidEmpty(reach, all.Count > 0));
                return;
            }
            foreach (object o in rooms)
            {
                var c = (GDict)o;
                list.Add(PaidRow(c));
                shownRows.Add(GV.Str(c.Get("code", "")));
            }
        }

        VisualElement PaidClosed(string why)
        {
            var box = VBox(14);
            box.name = "PaidClosed";
            box.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetCustomMinimumSize(box, new Vector2(620f, 300f));
            box.AddChild(Wrapped(why, 24, UiKit.ACCENT, "heavy", 620f, "PaidClosedNote"));
            box.AddChild(Wrapped(RoomTexts.PaidClosedSub(why), 17, UiKit.TEXT_DIM, "semi", 620f, "PaidClosedSub"));
            return box;
        }

        VisualElement PaidEmpty(bool reach, bool listNotEmpty)
        {
            string text = RoomTexts.PaidEmptyText(reach, listNotEmpty, server.Full, server.Full ? server.FullText() : "", Flow.RoomsSize != 0, out string sub, out bool canCreate);
            var box = VBox(12);
            box.name = "PaidEmpty";
            box.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetCustomMinimumSize(box, new Vector2(0f, 300f));
            box.AddChild(UiKit.Label(text, 28, UiKit.TEXT, "heavy"));
            box.AddChild(Wrapped(sub, 17, UiKit.TEXT_DIM, "semi", 700f, "PaidEmptySub"));
            if (canCreate)
            {
                var make = UiKit.HeroButton("CREATE PAID ROOM", 28, new Vector2(380f, 72f));
                make.name = "PaidEmptyCreate";
                make.Pressed += () => Flow.CreatePage(true);
                box.AddChild(make);
            }
            return box;
        }

        /// <summary>One PAID CUSTOM card: its name, host and ID, ENTRY (coins), PRIZE POOL (diamonds), players paid / places, a padlock, its rules in one line and the time left; JOIN over VIEW DETAILS.</summary>
        VisualElement PaidRow(GDict c)
        {
            string code = GV.Str(c.Get("code", ""));
            long fee = GV.Int(c.Get("fee", 0L));
            long size = GV.Int(c.Get("size", 1L));
            bool full = RoomTexts.PaidFull(c);
            var row = new UiButton { name = "PaidRoom_" + code };
            row.focusable = false;
            UiLayout.SetSizeFlagsHorizontal(row, UiLayout.SIZE_EXPAND_FILL);
            row.CustomMinimumSize = new Vector2(0f, PAID_ROW_H);
            StyleBox box = UiKit.Chamfer(GOLD_MID, 14, 2, full ? UiColor.WithAlpha(PaidArt.GOLD_LO, 0.6f) : PaidArt.GOLD_HI, 0f, new[] { "bl" });
            foreach (string s in UiButton.STYLE_NAMES)
                if (s != "focus")
                    row.AddThemeStyleboxOverride(s, box);
            var inner = HBox(14);
            inner.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(inner);
            inner.style.paddingLeft = 14f;
            inner.style.paddingRight = 14f;
            inner.style.paddingTop = 8f;
            var c1 = VBox(4);
            c1.pickingMode = PickingMode.Ignore;
            UiLayout.SetSizeFlagsHorizontal(c1, UiLayout.SIZE_EXPAND_FILL);
            string host = GV.Str(c.Get("host_name", ""));
            c1.AddChild(Ellipsis(UiKit.Label(GStr.ToUpper(GV.Str(c.Get("name", "PAID ROOM"))), 22, UiKit.TEXT, "heavy")));
            c1.AddChild(Ellipsis(UiKit.Label("HOST " + (host != "" ? host : "PLAYER"), 16, new Color(1f, 1f, 1f, 0.8f), "bold")));
            string w = RoomTexts.SizeWord(size);
            c1.AddChild(Ellipsis(UiKit.Label(GStr.Format("ID:%s  ·  LONE WOLF %s %d VS %d", code, w != "" ? w : "SOLO", size, size), 15, new Color(1f, 1f, 1f, 0.7f), "bold")));
            string rl = RoomTexts.RulesLine(c);
            string left = ServerApi.LeftText(ServerApi.TimeLeft(c, env.UnixMs() + server.ServerOffset));
            c1.AddChild(Ellipsis(UiKit.Label("RULES: " + (rl != "" ? rl : "CLASSIC") + (left != "" ? "   " + left : ""), 15, UiKit.ACCENT, "bold")));
            inner.AddChild(c1);
            var c2 = VBox(2);
            c2.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(c2, new Vector2(150f, 0f));
            c2.AddChild(UiKit.Label("ENTRY", 15, new Color(1f, 1f, 1f, 0.7f), "heavy"));
            c2.AddChild(UiKit.Label(fee.ToString(System.Globalization.CultureInfo.InvariantCulture), 36, UiKit.TEXT, "number"));
            inner.AddChild(c2);
            var c3 = VBox(2);
            c3.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(c3, new Vector2(170f, 0f));
            c3.AddChild(UiKit.Label("PRIZE POOL UP TO", 15, PaidArt.GEM_BLUE, "heavy"));
            Label pool = UiKit.Label(ServerApi.Pool(fee, size).ToString(System.Globalization.CultureInfo.InvariantCulture), 36, PaidArt.GEM_BLUE, "number");
            pool.name = "PaidPool_" + code;
            c3.AddChild(pool);
            inner.AddChild(c3);
            var c4 = VBox(2);
            c4.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(c4, new Vector2(110f, 0f));
            c4.AddChild(UiKit.Label("PLAYERS" + (GV.Truthy(c.Get("pw", false)) ? "  PW" : ""), 15, new Color(1f, 1f, 1f, 0.7f), "heavy"));
            c4.AddChild(UiKit.Label(GStr.Format("%d / %d", GV.Int(c.Get("paid", 0L)), GV.Int(c.Get("total", 2L))), 24, full ? UiColor.Lightened(UiKit.BAD, 0.25f) : UiKit.TEXT, "number"));
            inner.AddChild(c4);
            var actions = VBox(6);
            UiLayout.SetCustomMinimumSize(actions, new Vector2(140f, 0f));
            var join = UiKit.Button(full ? "FULL" : "JOIN", 22, "primary", new Vector2(130f, UiKit.TOUCH_MIN));
            join.name = "PaidJoin_" + code;
            join.Disabled = full;
            join.Pressed += () => Flow.JoinPaid(c);
            actions.AddChild(join);
            var more = UiKit.Button("VIEW DETAILS", 17, "dark", new Vector2(130f, UiKit.TOUCH_MIN));
            more.name = "PaidDetails_" + code;
            more.Pressed += () => OpenDetails(c, true);
            actions.AddChild(more);
            inner.AddChild(actions);
            row.Add(inner);
            row.Pressed += () => OpenDetails(c, true);
            return row;
        }
    }
}
