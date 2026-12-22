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
        public static readonly Color PLATE = new Color(0.56f, 0.37f, 0.05f, 0.96f);
        public static readonly Color PLAYING_GOLD = new Color(1f, 0.8f, 0.28f);
        public static readonly Color GOLD_MID = new Color(0.36f, 0.25f, 0.05f, 0.97f);

        static long refreshUntil;                  // (the countdown outlives the page being built again)

        readonly Dictionary<long, UiButton> tabs = new Dictionary<long, UiButton>();
        Label countLabel;
        UiBox list;
        UiScroll listScroll;
        UiButton refreshBtn;
        UiButton createBtn;
        UiLineEdit idField;
        bool listPaidShown;                        // W03: the paid rooms showed when the page was built (FillList builds it again when not)
        List<string> shownRows = new List<string>();

        public IReadOnlyList<string> ShownRows => shownRows;

        void BuildList()
        {
            link.StartLobby();
            server.FetchOpen(false);
            var col = VBox(8);
            UiKit.FullRect(col);
            body.Add(col);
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
            var only = UiKit.Button(Flow.RoomsOpenOnly ? "OPEN ONLY" : "ALL ROOMS", 18, "dark", new Vector2(230f, UiKit.TOUCH_MIN));
            only.name = "RoomsOpenOnly";
            only.Pressed += () =>
            {
                Flow.RoomsOpenOnly = !Flow.RoomsOpenOnly;
                Open("rooms");
            };
            head.AddChild(only);
            col.AddChild(head);
            var mid = HBox(12);
            UiLayout.SetSizeFlagsVertical(mid, UiLayout.SIZE_EXPAND_FILL);
            var side = VBox(6);
            UiLayout.SetCustomMinimumSize(side, new Vector2(200f, 0f));
            tabs.Clear();
            foreach (KeyValuePair<long, string> t in RoomTexts.SIZE_TABS)
            {
                long n = t.Key;
                UiButton b = UiKit.SideTab(t.Value, Flow.RoomsSize == n, 19, new Vector2(200f, 64f));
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
            mid.AddChild(side);
            listScroll = new UiScroll { name = "RoomsScroll" };
            UiKit.StyleScroll(listScroll);
            UiLayout.SetSizeFlagsHorizontal(listScroll, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(listScroll, UiLayout.SIZE_EXPAND_FILL);
            list = VBox(6);
            list.name = "RoomsList";
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            listScroll.Add(list);
            mid.AddChild(listScroll);
            col.AddChild(mid);
            BuildBar(col);
            FillList();
        }

        UiButton KindTab(bool paid)
        {
            bool on = Flow.RoomsPaid == paid;
            var b = UiKit.Button(paid ? "PAID CUSTOM" : "CUSTOM ROOM", 21, "dark", new Vector2(paid ? 250f : 220f, UiKit.TOUCH_MIN));
            b.name = paid ? "RoomsKind_paid" : "RoomsKind_free";
            UiLayout.SetMeta(b, "on", on);
            Color bg = on ? (paid ? PaidArt.GOLD_HI : UiKit.ACCENT) : (paid ? new Color(0.16f, 0.11f, 0.03f, 0.97f) : UiKit.TAB_DARK);
            StyleBox box = UiKit.Chamfer(bg, 10, on ? 0 : 1, paid ? UiColor.WithAlpha(UiKit.ACCENT, 0.7f) : new Color(1f, 1f, 1f, 0.2f), 14f, new[] { "br" });
            foreach (string s in UiButton.STYLE_NAMES)
                if (s != "focus")
                    b.AddThemeStyleboxOverride(s, box);
            Color ink = on ? UiKit.INK : (paid ? PaidArt.GOLD_HI : UiKit.TEXT);
            foreach (string c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, ink);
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

        void BuildBar(UiBox col)
        {
            var bar = HBox(8);
            bar.name = "RoomsBar";
            refreshBtn = UiKit.Button("REFRESH", 16, "dark", new Vector2(UiKit.TOUCH_MIN * 2f, UiKit.TOUCH_MIN));
            refreshBtn.name = "RoomsRefresh";
            refreshBtn.Pressed += OnRefresh;
            bar.AddChild(refreshBtn);
            UpdateRefreshCaption();
            idField = new UiLineEdit { name = "RoomsIdField" };
            idField.PlaceholderText = "TAP TO ENTER A ROOM ID";
            idField.MaxLength = 6;
            UiLayout.SetCustomMinimumSize(idField, new Vector2(330f, UiKit.TOUCH_MIN));
            StyleField(idField, 20);
            idField.TextSubmitted += t => Flow.JoinById(t);
            bar.AddChild(idField);
            var paste = UiKit.Button("PASTE", 16, "dark", new Vector2(UiKit.TOUCH_MIN * 1.6f, UiKit.TOUCH_MIN));
            paste.name = "RoomsPaste";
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
            var go = UiKit.Button("JOIN BY ID", 16, "dark", new Vector2(UiKit.TOUCH_MIN * 2f, UiKit.TOUCH_MIN));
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
            UpdateRefreshCaption();
            refreshBtn.schedule.Execute(UpdateRefreshCaption).Every(250).Until(() => env.Ticks() >= refreshUntil);
        }

        void UpdateRefreshCaption()
        {
            if (refreshBtn == null)
                return;
            long left = refreshUntil - env.Ticks();
            bool counting = left > 0;
            refreshBtn.Disabled = counting;
            UiKit.SetCaption(refreshBtn, counting ? ((left + 999) / 1000).ToString(System.Globalization.CultureInfo.InvariantCulture) : "REFRESH");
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
            var ids = new List<string>();
            foreach (GDict e in rooms)
            {
                string s = RoomShown(e);
                sig.Append('|').Append(s);
                ids.Add(GV.Str(e.Get("id", "")));
            }
            if (sig.ToString() == signature)
                return;
            signature = sig.ToString();
            // (a row above went or came: the rows moved, and a tap right after it is not trusted: NetRooms.moved_ms)
            for (int i = 0; i < ids.Count; i++)
            {
                int was = lastIds.IndexOf(ids[i]);
                if (was >= 0 && was != i)
                {
                    link.MovedMs = ticks;
                    break;
                }
            }
            lastIds = ids;
            list.Clear();
            shownRows = new List<string>();
            foreach (GDict e in rooms)
            {
                list.Add(FreeRow(e));
                shownRows.Add(GV.Str(e.Get("code", "")));
            }
            if (rooms.Count == 0)
                list.Add(EmptyState(online, offline, all.Count > 0, look));
            if (more > 0)
            {
                Label l = UiKit.Label(RoomTexts.MoreText(more), 16, UiKit.TEXT_DIM, "bold");
                l.name = "RoomsMore";
                list.Add(l);
            }
            if (hidden > 0)
                list.Add(Wrapped(RoomTexts.ClockText(hidden), 15, UiKit.ACCENT, "bold", 700f, "RoomsClock"));
        }

        List<string> lastIds = new List<string>();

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

        /// <summary>One free room's row: its map and name, the room's name over its ID and host, the mode over the rules, the team size over n / max, a padlock, the join mark.</summary>
        VisualElement FreeRow(GDict e)
        {
            string code = GV.Str(e.Get("code", ""));
            bool full = RoomTexts.IsFull(e);
            bool old = GV.Int(e.Get("sv", 1L)) < RoomTexts.SIGNS;
            bool playing = GV.Truthy(e.Get("playing", false)) && !full;
            var row = HBox(0);
            row.name = "PublicRoom_" + code;
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, ROW_H));
            UiLayout.SetSizeFlagsHorizontal(row, UiLayout.SIZE_EXPAND_FILL);
            var main = new UiButton { name = "PublicRoomOpen_" + code };
            main.focusable = false;
            UiLayout.SetSizeFlagsHorizontal(main, UiLayout.SIZE_EXPAND_FILL);
            main.CustomMinimumSize = new Vector2(0f, ROW_H);
            Color plate = full || old ? new Color(PLATE.r * 0.55f, PLATE.g * 0.55f, PLATE.b * 0.55f, 0.96f) : PLATE;
            StyleBox box = UiKit.Chamfer(plate, 12, 0, Color.clear, 0f, new[] { "bl" });
            foreach (string s in UiButton.STYLE_NAMES)
                if (s != "focus")
                    main.AddThemeStyleboxOverride(s, box);
            main.AddThemeStyleboxOverride("pressed", UiKit.Chamfer(new Color(plate.r + 0.12f, plate.g + 0.12f, plate.b + 0.12f, 0.96f), 12, 0, Color.clear, 0f, new[] { "bl" }));
            var inner = HBox(14);
            inner.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(inner);
            // the map's tile with its name
            var pic = VBox(0);
            pic.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(pic, new Vector2(176f, ROW_H - 4f));
            pic.style.backgroundColor = new Color(0.1f, 0.1f, 0.12f);
            pic.Alignment = UiBox.AlignmentMode.End;
            pic.AddChild(UiKit.Label(RoomTexts.MAP_NAME, 14, UiKit.TEXT, "heavy"));
            inner.AddChild(pic);
            var c1 = VBox(2);
            c1.pickingMode = PickingMode.Ignore;
            UiLayout.SetSizeFlagsHorizontal(c1, UiLayout.SIZE_EXPAND_FILL);
            c1.AddChild(Ellipsis(UiKit.Label(GV.Str(e.Get("name", "")), 21, UiKit.TEXT, "heavy")));
            c1.AddChild(Ellipsis(UiKit.Label("ID:" + code + "   HOST " + GV.Str(e.Get("host", "")), 15, new Color(1f, 1f, 1f, 0.8f), "bold")));
            inner.AddChild(c1);
            var c2 = VBox(2);
            c2.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(c2, new Vector2(220f, 0f));
            c2.AddChild(UiKit.Label(RoomTexts.MODE_NAME, 18, UiKit.TEXT, "bold"));
            c2.AddChild(Ellipsis(UiKit.Label(GV.Str(e.Get("rules", "")), 16, new Color(1f, 1f, 1f, 0.88f), "bold")));
            inner.AddChild(c2);
            var c3 = VBox(2);
            c3.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(c3, new Vector2(120f, 0f));
            c3.AddChild(UiKit.Label(RoomTexts.SizeWord(GV.Int(e.Get("size", 1L))), 21, UiKit.TEXT, "heavy"));
            c3.AddChild(UiKit.Label(GStr.Format("%d / %d", GV.Int(e.Get("filled", 0L)), GV.Int(e.Get("total", 2L))), 18, full ? UiColor.Lightened(UiKit.BAD, 0.25f) : UiKit.TEXT, "number"));
            inner.AddChild(c3);
            if (GV.Truthy(e.Get("pw", false)))
            {
                Label lk = UiKit.Label("PASSWORD", 12, UiKit.TEXT, "heavy");
                lk.name = "RoomLock";
                inner.AddChild(lk);
            }
            main.Add(inner);
            main.Pressed += () => OpenDetails(e, false);
            row.AddChild(main);
            var joinMark = new UiButton { name = "PublicJoin_" + code };
            joinMark.focusable = false;
            joinMark.CustomMinimumSize = new Vector2(JOIN_W, ROW_H);
            joinMark.AddThemeStyleboxOverride("normal", box);
            joinMark.AddThemeStyleboxOverride("hover", box);
            joinMark.AddThemeStyleboxOverride("disabled", box);
            joinMark.AddThemeStyleboxOverride("pressed", UiKit.Chamfer(new Color(1f, 1f, 1f, 0.3f), 12, 0, Color.clear, 0f, new[] { "bl" }));
            joinMark.AddThemeFontOverride("heavy");
            joinMark.AddThemeFontSizeOverride(full || old ? (full ? 17 : 13) : (playing ? 15 : 24));
            joinMark.AddThemeColorOverride("font_color", playing ? PLAYING_GOLD : UiKit.TEXT);
            joinMark.text = full ? "FULL" : (old ? "UPDATE" : (playing ? "PLAYING" : "JOIN"));   // (the flag-and-plus mark of Godot is a word here)
            GDict card = e;
            joinMark.Pressed += () => Flow.RoomTapped(card);
            row.AddChild(joinMark);
            RowArt(row, main, inner, joinMark, e);      // draw_row's art over the row: RoomsScreen.RowArt.cs
            return row;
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
