// VIEW DETAILS, ported from scripts/room_details.gd: everything about a CUSTOM ROOM seen from outside, without joining it: a sheet over
// the CUSTOM ROOM page (the live list goes on under it), closed with a tap outside it, its X and Android back. Its head (the room's
// name, its ID and host, the state chip, X), three columns (the map with MODE, TEAM SIZE and PASSWORD; FREE, or a PAID card's money: its
// ENTRY FEE in coins, its PRIZE POOL in diamonds, UP TO the fees of every place before START, the server's pot after, how the winners
// share it and that every fee comes back when the match does not start or has no winner; the places with their players), every
// rule the host set (what is off CLASSIC in yellow) and its foot (a PAID card: this player's coins and diamonds; the note; JOIN).
// LIVE: every second it looks at the room again (the open list for a paid room, its card in the hub for a free one) and a paid room's
// page is asked every POLL_S (and at once when its players changed). The states, words and notes are RoomTexts's.
// Node names: RoomDetails (DetailsOutside: the dimmed page round the sheet), DetailsPanel, DetailsName, DetailsIdHost, DetailsStateChip
// (DetailsState), DetailsClose, DetailsMap, DetailsMapName, DetailsMode, DetailsSize, DetailsPassword, DetailsEntry, DetailsPoolHead,
// DetailsPool, DetailsShare, DetailsRefund (a free room: DetailsFree, DetailsFreeNote), DetailsPlayers, DetailsCount, DetailsSlot_<i>
// (its Name and Host), DetailsRules (RuleKey_<key> / RuleValue_<key>) or DetailsRulesText, DetailsRulesHint, DetailsWallet (DetailsCoins,
// DetailsGems), DetailsNote, DetailsJoin (its JoinFace: JoinWord, JoinFee); a PAID card also has DetailsMark.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        /// <summary>room_details.gd's numbers: the sheet's most width and the page left at its sides, its columns, a place's height.</summary>
        public const float SHEET_W = 1180f, SHEET_SIDE = 32f, MAP_W = 260f, MAP_H = 128f, MONEY_W = 320f, KEY_W = 104f, SLOT_H = 38f;
        public static readonly Color OPEN_GREEN = UiKit.TEXT;

        GDict dRoom;
        GDict dPage = new GDict();
        bool dPaid;
        bool dListed = true;
        bool dGone;
        bool dAsking;
        long dPollAt;
        List<object> dSeen;                              // (a paid room: the list last read here: IRoomsServer.OpenList is a new one at each answer)
        string dState = "";
        UiPanel dChipBox;
        Label dChip, dCount, dPoolHead, dPool, dShare, dCoins, dGems, dNote, dJoinWord;
        UiButton dJoin;
        UiBox dJoinFace;
        VisualElement[] dJoinMoney = new VisualElement[0];           // (the coin and the fee on JOIN)
        VisualElement dMoney;                            // (MoneyColumn's: ShowDetails says when a free room has it)
        readonly List<PlaceRow> dSlots = new List<PlaceRow>();
        IVisualElementScheduledItem dTimer;

        /// <summary>A place on the sheet: its player's name (HOST on the host's) or OPEN.</summary>
        struct PlaceRow
        {
            public Label Name, Host;
            public UiTextureRect Icon;
        }

        /// <summary>The sheet's state now (the tests read it): open, full, started, playing, closed, update, mine, shut.</summary>
        public string DetailsState => dState;

        void OpenDetails(GDict room, bool paid)
        {
            ClosePopup();                                    // (an older sheet)
            popupOfPage = true;                              // (in the page's own modal: the page stays the one open, so its line and a room's look-up go on)
            UiKit.Play("ui_click", -4.0);
            dRoom = (GDict)GV.Deep(room);
            dPaid = paid;
            dPage = new GDict();
            dListed = true;
            dGone = false;
            dAsking = false;
            dPollAt = 0;
            dSeen = server.OpenList;
            dState = "";
            popup = new VisualElement { name = "RoomDetails", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(popup);
            Add(popup);
            popupBack = () => UiKit.Play("ui_click", -6.0);
            var outside = new UiButton { name = "DetailsOutside", focusable = false };
            StyleBox dim = UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.62f), 0, 0, null, 0f);
            foreach (string s in UiButton.STYLE_NAMES)
                outside.AddThemeStyleboxOverride(s, dim);
            UiKit.FullRect(outside);
            outside.Pressed += Back;
            popup.Add(outside);
            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            UiKit.FullRect(middle);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            middle.style.paddingLeft = SHEET_SIDE;
            middle.style.paddingRight = SHEET_SIDE;
            popup.Add(middle);
            var sheet = new UiPanel { name = "DetailsPanel", pickingMode = PickingMode.Position };    // (a tap on the sheet itself does not close it)
            sheet.Panel = UiKit.Chamfer(paid ? GOLD_DARK : UiColor.WithAlpha(UiKit.GLASS, 0.88f), 14, paid ? 2 : 1,
                paid ? PaidArt.GOLD_HI : UiColor.WithAlpha(UiKit.LINE, 0.16f), 22f, new[] { "br" });
            sheet.Draw += mgc =>
            {
                pageCanvas.DrawRect(new Rect(0f, 0f, 84f, 3f), UiColor.WithAlpha(UiKit.LINE, 0.34f));
                pageCanvas.Paint(mgc);
            };
            sheet.style.width = Length.Percent(100f);
            sheet.style.maxWidth = SHEET_W;
            middle.Add(sheet);
            var v = VBox(12);
            sheet.AddChild(v);
            v.AddChild(SheetHead());
            var columns = HBox(26);
            columns.AddChild(MapColumn());
            columns.AddChild(dMoney = MoneyColumn());
            columns.AddChild(PlacesColumn());
            v.AddChild(columns);
            SheetRules(v);
            v.AddChild(SheetFoot());
            dTimer?.Pause();
            dTimer = popup.schedule.Execute(DetailsTick).Every(1000);
            DetailsTick();
        }

        /// <summary>room_details.gd _build_head: a PAID card's mark, the name, ROOM ID and HOST, the state chip and X.</summary>
        UiBox SheetHead()
        {
            var head = HBox(14);
            if (dPaid)
            {
                var mark = new PaidMark("DetailsMark", 52f);
                UiLayout.SetCustomMinimumSize(mark, new Vector2(60f, 60f));
                UiLayout.SetSizeFlagsVertical(mark, UiLayout.SIZE_SHRINK_CENTER);
                head.AddChild(mark);
            }
            var names = VBox(0);
            names.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetSizeFlagsHorizontal(names, UiLayout.SIZE_EXPAND_FILL);
            Label nm = UiKit.Ellipsis(UiKit.Label(RoomTexts.RoomTitle(dRoom, dPaid), 28, UiKit.TEXT, "heavy"));
            nm.name = "DetailsName";
            names.AddChild(nm);
            Label who = UiKit.Ellipsis(UiKit.Label("ROOM ID " + GV.Str(dRoom.Get("code", "")) + "   ·   HOST " + RoomTexts.HostOf(dRoom, dPaid), 17, UiColor.WithAlpha(UiKit.LINE, 0.8f), "bold"));
            who.name = "DetailsIdHost";
            names.AddChild(who);
            head.AddChild(names);
            dChipBox = new UiPanel { name = "DetailsStateChip", pickingMode = PickingMode.Ignore };
            UiLayout.SetSizeFlagsVertical(dChipBox, UiLayout.SIZE_SHRINK_CENTER);
            dChip = UiKit.Label("", 19, PaidArt.GOLD_HI, "heavy");
            dChip.name = "DetailsState";
            dChipBox.AddChild(dChip);
            head.AddChild(dChipBox);
            UiButton x = UiKit.CloseButton(UiKit.TOUCH_MIN);
            x.name = "DetailsClose";
            UiLayout.SetSizeFlagsVertical(x, UiLayout.SIZE_SHRINK_CENTER);
            x.Pressed += ClosePopup;                         // (X has its own sound)
            head.AddChild(x);
            return head;
        }

        /// <summary>_map_column: the map's picture with its name, then MODE, TEAM SIZE and PASSWORD.</summary>
        UiBox MapColumn()
        {
            var col = VBox(4);
            UiLayout.SetCustomMinimumSize(col, new Vector2(MAP_W, 0f));
            col.style.width = MAP_W;
            var pic = new VisualElement { name = "DetailsMap", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(pic, new Vector2(MAP_W, MAP_H));
            int hall = Maps.OfRoom(RoomTexts.RulesOf(dRoom, dPaid));
            Texture2D map = Halls.Picture(hall);
            var art = new Canvas2D { name = "MapArt" };
            art.Draw += ci =>
            {
                DrawMap(ci, map, new Rect(Vector2.zero, ci.Size));
                ci.DrawRect(new Rect(0f, ci.Size.y - 28f, ci.Size.x, 28f), UiColor.WithAlpha(UiKit.GLASS, 0.76f));
            };
            pic.Add(art);
            Label mapName = UiKit.Label(Halls.Name(hall), 17, UiKit.TEXT, "heavy");
            mapName.name = "DetailsMapName";
            mapName.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(mapName, 0f, 1f, 1f, 1f, 0f, -28f, 0f, 0f);
            pic.Add(mapName);
            col.AddChild(pic);
            col.AddChild(InfoRow("MODE", RoomTexts.MODE_NAME, "DetailsMode"));
            col.AddChild(InfoRow("TEAM SIZE", RoomTexts.SizeLine(GV.Int(dRoom.Get("size", 1L))), "DetailsSize"));
            bool pw = GV.Truthy(dRoom.Get("pw", false));
            UiBox password = InfoRow("PASSWORD", pw ? "YES" : "NO", "DetailsPassword");
            if (pw)
            {
                var lockBox = new VisualElement { name = "DetailsLock", pickingMode = PickingMode.Ignore };
                UiLayout.SetCustomMinimumSize(lockBox, new Vector2(24f, 24f));
                UiLayout.SetSizeFlagsVertical(lockBox, UiLayout.SIZE_SHRINK_CENTER);
                var lockArt = new Canvas2D();
                lockArt.Draw += ci => DrawLock(ci, ci.Size * 0.5f + new Vector2(0f, 1f), UiKit.TEXT);
                lockBox.Add(lockArt);
                password.Insert(1, lockBox);
                password.Sort();
            }
            col.AddChild(password);
            return col;
        }

        /// <summary>_info_row: a row of the map's column: its key, dim, and its value.</summary>
        static UiBox InfoRow(string key, string value, string nodeName)
        {
            var row = HBox(8);
            row.pickingMode = PickingMode.Ignore;
            Label k = UiKit.Label(key, 17, UiKit.TEXT_DIM, "heavy");
            UiLayout.SetCustomMinimumSize(k, new Vector2(KEY_W, 0f));
            k.style.unityTextAlign = TextAnchor.MiddleLeft;
            row.AddChild(k);
            Label val = UiKit.Ellipsis(UiKit.Label(value, 18, UiKit.TEXT, "heavy"));
            val.name = nodeName;
            val.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(val, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(val);
            return row;
        }

        /// <summary>_money_column: a free room's FREE; a PAID card's ENTRY FEE, PRIZE POOL, how the winners share it and the refund. Not
        /// as Godot (W03: what is hidden is not named): a free room has it only while the paid rooms show (ShowDetails).</summary>
        UiBox MoneyColumn()
        {
            var col = VBox(2);
            UiLayout.SetCustomMinimumSize(col, new Vector2(MONEY_W, 0f));
            col.style.width = MONEY_W;
            col.AddChild(UiKit.Label("ENTRY FEE", 17, UiKit.TEXT_DIM, "heavy"));
            if (!dPaid)
            {
                Label free = UiKit.Label("FREE", 30, UiKit.TEXT, "heavy");
                free.name = "DetailsFree";
                col.AddChild(free);
                col.AddChild(Wrapped(RoomTexts.FREE_NOTE, 17, UiKit.TEXT_DIM, "semi", MONEY_W, "DetailsFreeNote"));
                return col;
            }
            col.AddChild(CoinsDraw.CoinLine(N(GV.Int(dRoom.Get("fee", 0L))) + " COINS", 30, UiKit.TEXT, "DetailsEntry"));
            col.AddChild(UiKit.Spacer(6f));
            dPoolHead = UiKit.Label("", 17, PaidArt.GEM_BLUE, "heavy");
            dPoolHead.name = "DetailsPoolHead";
            col.AddChild(dPoolHead);
            UiBox pool = CoinsDraw.GemLine("", 30, PaidArt.GEM_BLUE, "DetailsPool");
            dPool = pool.Q<Label>("Text");
            col.AddChild(pool);
            col.AddChild(UiKit.Spacer(6f));
            dShare = Wrapped("", 17, UiKit.TEXT, "semi", MONEY_W, "DetailsShare");
            col.AddChild(dShare);
            col.AddChild(Wrapped(RoomTexts.REFUND_NOTE, 17, UiKit.TEXT_DIM, "semi", MONEY_W, "DetailsRefund"));
            return col;
        }

        /// <summary>_players_column: PLAYERS n / all and a place for each: its player's name (HOST on the host's) or OPEN.</summary>
        UiBox PlacesColumn()
        {
            var col = VBox(8);
            col.name = "DetailsPlayers";
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            var top = HBox(12);
            Label k = UiKit.Label("PLAYERS", 17, UiKit.TEXT_DIM, "heavy");
            k.style.unityTextAlign = TextAnchor.MiddleLeft;
            top.AddChild(k);
            dCount = UiKit.Label("", 24, UiKit.TEXT, "number");
            dCount.name = "DetailsCount";
            top.AddChild(dCount);
            col.AddChild(top);
            var grid = new UiGrid { Columns = 2, HSeparation = 10, VSeparation = 6 };
            col.AddChild(grid);
            dSlots.Clear();
            long total = GV.Int(dRoom.Get("total", 2L));
            for (int i = 0; i < total; i++)
            {
                var slot = new UiPanel { name = "DetailsSlot_" + N(i), pickingMode = PickingMode.Ignore };
                UiLayout.SetCustomMinimumSize(slot, new Vector2(0f, SLOT_H));
                UiLayout.SetSizeFlagsHorizontal(slot, UiLayout.SIZE_EXPAND_FILL);
                slot.Panel = UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 6, 1, UiColor.WithAlpha(UiKit.LINE, 0.09f), 10f, new[] { "br" });
                var row = HBox(8);
                row.pickingMode = PickingMode.Ignore;
                slot.AddChild(row);
                var p = new PlaceRow { Icon = UiKit.Icon("v_player", 18f, UiKit.TEXT), Name = UiKit.Ellipsis(UiKit.Label("", 17, UiKit.TEXT, "heavy")), Host = UiKit.Label("HOST", 17, PaidArt.GOLD_HI, "heavy") };
                UiLayout.SetSizeFlagsVertical(p.Icon, UiLayout.SIZE_SHRINK_CENTER);
                row.AddChild(p.Icon);
                p.Name.name = "Name";
                p.Name.style.unityTextAlign = TextAnchor.MiddleLeft;
                p.Name.style.flexBasis = 0f;             // (an ellipsis label's minimum width is 0 in Godot: a wide name leaves HOST its room)
                UiLayout.SetSizeFlagsHorizontal(p.Name, UiLayout.SIZE_EXPAND_FILL);
                row.AddChild(p.Name);
                p.Host.name = "Host";
                p.Host.style.unityTextAlign = TextAnchor.MiddleLeft;
                UiLayout.SetVisible(p.Host, false);
                row.AddChild(p.Host);
                grid.AddChild(slot);
                dSlots.Add(p);
            }
            return col;
        }

        /// <summary>_build_rules: RULES: the whole rule table (off CLASSIC in yellow), or the rules as text when there is no table.</summary>
        void SheetRules(UiBox v)
        {
            GDict rules = RoomTexts.RulesOf(dRoom, dPaid);
            bool team = GV.Int(dRoom.Get("size", 1L)) > 1, table = !rules.IsEmpty();
            var top = HBox(12);
            UiBox head = UiKit.Section("RULES", 18);
            UiLayout.SetSizeFlagsHorizontal(head, UiLayout.SIZE_EXPAND_FILL);
            top.AddChild(head);
            Label hint = UiKit.Label(RoomTexts.RulesHint(table, table && RoomRules.IsClassic(rules, team)), 17, UiKit.TEXT_DIM, "semi");
            hint.name = "DetailsRulesHint";
            hint.style.unityTextAlign = TextAnchor.MiddleLeft;
            top.AddChild(hint);
            v.AddChild(top);
            if (!table)
            {
                v.AddChild(Wrapped(RoomTexts.RulesText(dRoom), 18, UiKit.TEXT, "bold", 600f, "DetailsRulesText"));
                return;
            }
            UiGrid grid = RuleGrid(rules, team, 0, int.MaxValue);
            grid.name = "DetailsRules";
            grid.HSeparation = 18;
            v.AddChild(grid);
        }

        /// <summary>_build_foot: a PAID card's wallet, the note, JOIN.</summary>
        UiBox SheetFoot()
        {
            var foot = HBox(18);
            var left = VBox(2);
            left.Alignment = UiBox.AlignmentMode.Center;
            left.style.flexBasis = 0f;                   // (the room JOIN leaves, not a long note's own width: it breaks to the next line)
            UiLayout.SetSizeFlagsHorizontal(left, UiLayout.SIZE_EXPAND_FILL);
            if (dPaid)
            {
                var wallet = HBox(18);
                wallet.name = "DetailsWallet";
                Label have = UiKit.Label("YOU HAVE", 17, UiKit.TEXT_DIM, "heavy");
                have.style.unityTextAlign = TextAnchor.MiddleLeft;
                wallet.AddChild(have);
                UiBox coins = CoinsDraw.CoinLine("", 22, UiKit.TEXT, "DetailsCoins"), gems = CoinsDraw.GemLine("", 22, PaidArt.GEM_BLUE, "DetailsGems");
                dCoins = coins.Q<Label>("Text");
                dGems = gems.Q<Label>("Text");
                wallet.AddChild(coins);
                wallet.AddChild(gems);
                left.AddChild(wallet);
            }
            dNote = Wrapped("", 17, UiKit.TEXT_DIM, "semi", 420f, "DetailsNote");
            left.AddChild(dNote);
            foot.AddChild(left);
            dJoin = UiKit.Button("", 24, "primary", new Vector2(330f, 64f));
            dJoin.name = "DetailsJoin";
            UiLayout.SetSizeFlagsVertical(dJoin, UiLayout.SIZE_SHRINK_CENTER);
            dJoin.AddThemeColorOverride("font_disabled_color", UiKit.TEXT_DIM);       // (ROOM FULL ... readable on the greyed button)
            dJoin.Pressed += DetailsJoinPressed;
            foot.AddChild(dJoin);
            // what it says while it can be pressed: JOIN, or JOIN FOR, our coin and the fee
            dJoinFace = HBox(10);
            dJoinFace.name = "JoinFace";
            dJoinFace.Alignment = UiBox.AlignmentMode.Center;
            dJoinFace.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(dJoinFace);
            dJoin.Add(dJoinFace);
            dJoinWord = FaceWord("JoinWord", "", 28);
            dJoinFace.AddChild(dJoinWord);
            dJoinMoney = new VisualElement[0];
            if (dPaid)
            {
                dJoinMoney = new[] { CoinsDraw.CoinIcon(30f), FaceWord("JoinFee", N(GV.Int(dRoom.Get("fee", 0L))), 30) };
                foreach (VisualElement m in dJoinMoney)
                    dJoinFace.AddChild(m);
            }
            return foot;
        }

        static Label FaceWord(string nodeName, string text, int size)
        {
            Label l = UiKit.Label(text, size, UiKit.INK, "heavy");
            l.name = nodeName;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            return l;
        }

        /// <summary>_tick: look at the room again; a paid room's page every POLL_S, and at once when a new list says that it is gone or that
        /// its players changed.</summary>
        public void DetailsTick()
        {
            if (popup == null || dRoom == null)
                return;
            if (dPaid)
            {
                if (server.OpenList != dSeen)
                {
                    dSeen = server.OpenList;
                    GDict c = ServerApi.CardByTid(dSeen, GV.Str(dRoom.Get("tid", "")));
                    dListed = !c.IsEmpty();
                    if (!dListed || GV.Int(c.Get("paid", 0L)) != PlacesTaken())
                        dPollAt = 0;                 // (the server's page says why, or who)
                    if (dListed)
                        dRoom = (GDict)GV.Deep(c);
                }
                if (env.Ticks() >= dPollAt && !dAsking && dState != "closed" && dState != "started" && dState != "shut")
                    AskPage();
            }
            else
            {
                GDict e = link.CardOf(GV.Str(dRoom.Get("id", "")));
                dGone = e == null || e.IsEmpty() || GV.Str(e.Get("code", "")) != GV.Str(dRoom.Get("code", ""));
                if (!dGone)
                    dRoom = (GDict)GV.Deep(e);
            }
            ShowDetails();
        }

        void AskPage()
        {
            string tid = GV.Str(dRoom.Get("tid", ""));
            if (tid == "")
                return;
            dAsking = true;
            dPollAt = env.Ticks() + RoomTexts.POLL_S * 1000;
            GDict room = dRoom;
            server.FetchChallenge(tid, (ok, got) =>
            {
                if (popup == null || dRoom != room && GV.Str(dRoom.Get("tid", "")) != tid)
                    return;
                dAsking = false;
                if (!ok)
                    return;
                string st = GV.Str(got.Get("state", ""));
                if ((st == "refunded" || st == "gone") && !dPage.IsEmpty())
                {
                    got = (GDict)GV.Deep(got);       // (called off: its fees went back; the places keep the players they had)
                    foreach (string k in new[] { "paid", "names", "host_in" })
                        got[k] = dPage.Get(k, got.Get(k));
                }
                dPage = got;
                if (GV.Int(got.Get("paid", -1L)) >= 0)
                    dRoom["paid"] = GV.Int(got.Get("paid", 0L));
                if (st == "open")
                    dListed = true;
                ShowDetails();
            });
        }

        long PlacesTaken() => dPaid ? GV.Int(dRoom.Get("paid", 0L)) : GV.Int(dRoom.Get("filled", 0L));

        static void Put(Label l, string t)
        {
            if (l != null && l.text != t)
                l.text = t;
        }

        static void Put(Label l, Color c)
        {
            if (l.style.color.keyword != StyleKeyword.Undefined || l.style.color.value != c)
                l.style.color = c;
        }

        /// <summary>_show: every part that changes, from the room, its page and the state now.</summary>
        void ShowDetails()
        {
            if (popup == null || dRoom == null)
                return;
            string me = link.MyId;
            long nowMs = env.UnixMs() + server.ServerOffset;
            string shut = server.ClosedWhy("paid");
            bool paidIn = dPaid && GV.Str(dRoom.Get("tid", "")) != "" && GV.Str(server.Paid.Get("tid", "")) == GV.Str(dRoom.Get("tid", ""));
            UiLayout.SetVisible(dMoney, dPaid || server.PaidShown());    // (hidden: the players' column has its room too)
            string was = dState;
            dState = dPaid ? RoomTexts.PaidState(dRoom, dPage, dListed, nowMs, shut, me) : RoomTexts.FreeState(dGone ? new GDict() : dRoom);
            string chip = RoomTexts.STATE_WORDS.TryGetValue(dState, out string w) ? w : "";
            if (dState == "open")
            {
                chip = dPaid ? ServerApi.LeftText(RoomTexts.LeftMs(dRoom, dPage, nowMs)) : "OPEN";
                if (chip == "")
                    chip = "OPEN";
            }
            Put(dChip, chip);
            if (was != dState)
            {
                Color col = ChipColor(dState, dPaid);
                Put(dChip, col);
                dChipBox.Panel = UiKit.Chamfer(new Color(0f, 0f, 0f, 0.55f), 6, 1, UiColor.WithAlpha(col, 0.7f), 14f, new[] { "br" });
            }
            long total = GV.Int(dRoom.Get("total", 2L));
            long n = Math.Max(0, Math.Min(PlacesTaken(), total));
            Put(dCount, GStr.Format("%d / %d", n, total));
            IList<object> names = dPaid ? dPage.Get("names") as List<object> ?? new List<object>() : new List<object>();
            List<RoomTexts.Place> places = RoomTexts.Places(total, n, RoomTexts.HostOf(dRoom, dPaid), names, dPaid ? GV.Truthy(dPage.Get("host_in", false)) : true);
            string freeWord = dState == "open" || dState == "full" || dState == "mine" ? "OPEN" : "-";    // (a place no one can take now: no OPEN)
            for (int i = 0; i < places.Count && i < dSlots.Count; i++)
            {
                string who = places[i].Name;
                PlaceRow row = dSlots[i];
                Put(row.Name, who != "" ? who : freeWord);
                Put(row.Name, who != "" ? UiKit.TEXT : UiColor.WithAlpha(UiKit.LINE, 0.42f));
                UiLayout.SetVisible(row.Host, places[i].Host);
                row.Icon.style.opacity = who != "" ? 1f : 0.3f;
            }
            long fee = GV.Int(dRoom.Get("fee", 0L));
            if (dPaid)
            {
                Put(dCoins, server.DepositText() + " COINS");
                Put(dGems, server.WinText() + " DIAMONDS");
                string[] words = RoomTexts.PoolWords(fee, GV.Int(dRoom.Get("size", 1L)), GV.Int(dPage.Get("pot", -1L)));
                Put(dPoolHead, words[0]);
                Put(dPool, words[1]);
                Put(dShare, words[2]);
            }
            bool isShort = Flow.Short(fee);
            string split = dPaid ? RoomTexts.FeeSplitText(fee, server.Coins, server.DepositCoins) : "";
            string note = RoomTexts.SheetNote(dState, dPaid, shut, fee, paidIn, isShort, server.TotalCoins(), split, GV.Truthy(dRoom.Get("pw", false)));
            Put(dNote, note);
            bool can = dState == "open";
            Put(dNote, can && dPaid && !paidIn && isShort ? UiColor.Lightened(UiKit.BAD, 0.3f) : UiKit.TEXT_DIM);
            dJoin.Disabled = !can;
            UiLayout.SetVisible(dJoinFace, can);
            foreach (VisualElement m in dJoinMoney)
                UiLayout.SetVisible(m, !paidIn);             // (the fee is paid already: JOIN alone)
            Put(dJoinWord, paidIn || !dPaid ? "JOIN" : "JOIN FOR");
            string word = !can && RoomTexts.STATE_WORDS.TryGetValue(dState, out string sw) ? sw : "";
            if (dJoin.text != word)
                UiKit.SetCaption(dJoin, word);
        }

        /// <summary>The state chip's colour: green while a free room is open (gold: a PAID card), red once it is full or closed, gold while it
        /// plays, dim for a room that is not joined from here.</summary>
        static Color ChipColor(string state, bool paid)
        {
            switch (state)
            {
                case "full":
                case "closed":
                case "shut": return UiColor.Lightened(UiKit.BAD, 0.3f);
                case "started":
                case "playing": return PLAYING_GOLD;
                case "update":
                case "mine": return UiKit.TEXT_DIM;
                default: return paid ? PaidArt.GOLD_HI : OPEN_GREEN;
            }
        }

        /// <summary>JOIN: the sheet closes, then the room is joined as its card's JOIN does (a paid room: the fee asked first; a free room: room_tapped from the sheet).</summary>
        void DetailsJoinPressed()
        {
            ShowDetails();                       // (the newest state: a room that just filled is not joined)
            if (dState != "open")
                return;
            GDict r = (GDict)GV.Deep(dRoom);
            bool paid = dPaid;
            ClosePopup();
            if (paid)
                Flow.JoinPaid(r);
            else
                Flow.RoomTapped(r, false, true);
        }
    }
}
