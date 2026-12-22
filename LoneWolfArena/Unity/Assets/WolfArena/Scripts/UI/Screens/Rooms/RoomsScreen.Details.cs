// VIEW DETAILS, ported from scripts/room_details.gd: everything about a CUSTOM ROOM seen from outside, without joining it. A PAID card
// shows its ENTRY FEE (coins), its PRIZE POOL (diamonds: UP TO the fees of every place before START, the server's pot after), how
// the winners share it, that every fee comes back when the match does not start or no result is agreed, the places with their
// players, the time left, every rule the host set and this player's coins and diamonds, and JOIN with the fee on it. LIVE: every
// second it looks at the room again (the open list for a paid room, its card in the hub for a free one) and a paid room's page is
// asked every POLL_S (and at once when its players changed). The states, words and notes are RoomTexts's.
// Node names: RoomDetails, DetailsName, DetailsIdHost, DetailsStateChip, DetailsClose, DetailsMode, DetailsSize, DetailsPassword,
// DetailsEntry, DetailsPoolHead, DetailsPool, DetailsShare, DetailsRefund (DetailsFree), DetailsPlayers, DetailsSlot_<i>,
// DetailsRules (RuleKey_<key> / RuleValue_<key>) or DetailsRulesText, DetailsRulesHint, DetailsWallet, DetailsNote, DetailsJoin.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        GDict dRoom;
        GDict dPage = new GDict();
        bool dPaid;
        bool dListed = true;
        bool dGone;
        bool dAsking;
        long dPollAt;
        string dState = "";
        Label dChip, dCount, dPoolHead, dPool, dShare, dCoins, dGems, dNote;
        UiButton dJoin;
        readonly List<Label> dSlots = new List<Label>();
        IVisualElementScheduledItem dTimer;

        /// <summary>The sheet's state now (the tests read it): open, full, started, playing, closed, update, mine, shut.</summary>
        public string DetailsState => dState;

        void OpenDetails(GDict room, bool paid)
        {
            dRoom = (GDict)GV.Deep(room);
            dPaid = paid;
            dPage = new GDict();
            dListed = true;
            dGone = false;
            dAsking = false;
            dPollAt = 0;
            UiBox v = OpenPopup(RoomTexts.RoomTitle(dRoom, paid), 1000f, null, true);
            popup.name = "RoomDetails";
            Label idHost = UiKit.Label("ID " + GV.Str(dRoom.Get("code", "")) + "  ·  HOST " + RoomTexts.HostOf(dRoom, paid), 17, UiKit.TEXT_DIM, "bold");
            idHost.name = "DetailsIdHost";
            v.AddChild(idHost);
            dChip = UiKit.Label("", 18, PaidArt.GOLD_HI, "heavy");
            dChip.name = "DetailsStateChip";
            v.AddChild(dChip);
            long per = GV.Int(dRoom.Get("size", 1L));
            var info = HBox(40);
            info.AddChild(UiKit.Label(RoomTexts.MAP_NAME + "  ·  " + RoomTexts.MODE_NAME, 18, UiKit.TEXT, "heavy"));
            Label size = UiKit.Label(RoomTexts.SizeLine(per), 18, UiKit.TEXT, "heavy");
            size.name = "DetailsSize";
            info.AddChild(size);
            bool pw = GV.Truthy(dRoom.Get("pw", false));
            Label pwl = UiKit.Label(pw ? "PASSWORD: YES" : "PASSWORD: NO", 18, UiKit.TEXT, "heavy");
            pwl.name = "DetailsPassword";
            info.AddChild(pwl);
            v.AddChild(info);
            if (paid)
            {
                long fee = GV.Int(dRoom.Get("fee", 0L));
                var money = HBox(40);
                Label entry = UiKit.Label(GStr.Format("ENTRY FEE %d COINS", fee), 24, UiKit.ACCENT, "heavy");
                entry.name = "DetailsEntry";
                money.AddChild(entry);
                var pcol = VBox(2);
                dPoolHead = UiKit.Label("", 15, PaidArt.GEM_BLUE, "heavy");
                dPoolHead.name = "DetailsPoolHead";
                dPool = UiKit.Label("", 24, PaidArt.GEM_BLUE, "heavy");
                dPool.name = "DetailsPool";
                pcol.AddChild(dPoolHead);
                pcol.AddChild(dPool);
                money.AddChild(pcol);
                v.AddChild(money);
                dShare = Wrapped("", 16, UiKit.TEXT, "semi", 900f, "DetailsShare");
                v.AddChild(dShare);
                v.AddChild(Wrapped(RoomTexts.REFUND_NOTE, 16, UiKit.TEXT_DIM, "semi", 900f, "DetailsRefund"));
            }
            else
                v.AddChild(Wrapped(RoomTexts.FREE_NOTE, 16, UiKit.TEXT_DIM, "semi", 900f, "DetailsFree"));
            // the places
            dCount = UiKit.Label("", 18, UiKit.TEXT, "heavy");
            dCount.name = "DetailsPlayers";
            v.AddChild(dCount);
            var slots = new UiGrid { Columns = per > 1 ? 2 : 1 };
            dSlots.Clear();
            long total = GV.Int(dRoom.Get("total", 2L));
            for (int i = 0; i < total; i++)
            {
                Label l = UiKit.Label("", 17, UiKit.TEXT, "bold");
                l.name = "DetailsSlot_" + i;
                UiLayout.SetCustomMinimumSize(l, new Vector2(300f, 34f));
                slots.Add(l);
                dSlots.Add(l);
            }
            v.AddChild(slots);
            // the rules
            GDict rules = RoomTexts.RulesOf(dRoom, paid);
            bool team = per > 1;
            v.AddChild(UiKit.Label("RULES   " + RoomTexts.RulesHint(!rules.IsEmpty(), !rules.IsEmpty() && RoomRules.IsClassic(rules, team)), 16, UiKit.TEXT_DIM, "heavy"));
            if (!rules.IsEmpty())
            {
                var grid = new UiGrid { name = "DetailsRules", Columns = 4 };
                foreach (RoomRules.TableRow row in RoomRules.Table(rules, team))
                {
                    Label k = UiKit.Label(row.Label, 14, UiKit.TEXT_DIM, "heavy");
                    k.name = "RuleKey_" + row.Key;
                    UiLayout.SetCustomMinimumSize(k, new Vector2(150f, 30f));
                    Label val = UiKit.Label(row.Value, 15, row.Differs ? UiKit.ACCENT : UiKit.TEXT, "heavy");
                    val.name = "RuleValue_" + row.Key;
                    UiLayout.SetCustomMinimumSize(val, new Vector2(110f, 30f));
                    grid.Add(k);
                    grid.Add(val);
                }
                v.AddChild(grid);
            }
            else
                v.AddChild(Wrapped(RoomTexts.RulesText(dRoom), 16, UiKit.TEXT, "semi", 900f, "DetailsRulesText"));
            if (paid)
            {
                var wallet = HBox(26);
                wallet.name = "DetailsWallet";
                wallet.AddChild(UiKit.Label("YOU HAVE", 16, UiKit.TEXT_DIM, "heavy"));
                dCoins = UiKit.Label("", 18, UiKit.TEXT, "heavy");
                dGems = UiKit.Label("", 18, PaidArt.GEM_BLUE, "heavy");
                wallet.AddChild(dCoins);
                wallet.AddChild(dGems);
                v.AddChild(wallet);
            }
            dNote = Wrapped("", 16, UiKit.TEXT_DIM, "semi", 900f, "DetailsNote");
            v.AddChild(dNote);
            var foot = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            foot.Separation = 12;
            var close = UiKit.Button("CLOSE", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            close.name = "DetailsClose";
            close.Pressed += Back;
            foot.AddChild(close);
            dJoin = UiKit.Button("JOIN", 24, "primary", new Vector2(300f, 60f));
            dJoin.name = "DetailsJoin";
            dJoin.Pressed += DetailsJoinPressed;
            foot.AddChild(dJoin);
            v.AddChild(foot);
            dTimer?.Pause();
            dTimer = popup.schedule.Execute(DetailsTick).Every(1000);
            DetailsTick();
        }

        /// <summary>_tick: look at the room again; a paid room's page every POLL_S (at once when its players changed).</summary>
        public void DetailsTick()
        {
            if (popup == null || dRoom == null)
                return;
            if (dPaid)
            {
                GDict c = ServerApi.PaidCard(server.OpenList, GV.Str(dRoom.Get("code", "")), GV.Str(dRoom.Get("host", "")));
                dListed = !c.IsEmpty();
                if (dListed)
                {
                    if (GV.Int(c.Get("paid", 0L)) != PlacesTaken())
                        dPollAt = 0;                 // (its players changed: the server's page says who, at once)
                    dRoom = (GDict)GV.Deep(c);
                }
                else
                    dPollAt = 0;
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

        /// <summary>_show: every part that changes, from the room, its page and the state now.</summary>
        void ShowDetails()
        {
            if (popup == null || dRoom == null)
                return;
            string me = link.MyId;
            long nowMs = env.UnixMs() + server.ServerOffset;
            string shut = server.ClosedWhy("paid");
            bool paidIn = dPaid && GV.Str(dRoom.Get("tid", "")) != "" && GV.Str(server.Paid.Get("tid", "")) == GV.Str(dRoom.Get("tid", ""));
            dState = dPaid ? RoomTexts.PaidState(dRoom, dPage, dListed, nowMs, shut, me) : RoomTexts.FreeState(dGone ? new GDict() : dRoom);
            string chip = RoomTexts.STATE_WORDS.TryGetValue(dState, out string w) ? w : "";
            if (dState == "open")
            {
                chip = dPaid ? ServerApi.LeftText(RoomTexts.LeftMs(dRoom, dPage, nowMs)) : "OPEN";
                if (chip == "")
                    chip = "OPEN";
            }
            Put(dChip, chip);
            long total = GV.Int(dRoom.Get("total", 2L));
            long n = Math.Max(0, Math.Min(PlacesTaken(), total));
            Put(dCount, GStr.Format("%d / %d", n, total));
            IList<object> names = dPaid ? dPage.Get("names") as List<object> ?? new List<object>() : new List<object>();
            List<RoomTexts.Place> places = RoomTexts.Places(total, n, RoomTexts.HostOf(dRoom, dPaid), names, dPaid ? GV.Truthy(dPage.Get("host_in", false)) : true);
            string freeWord = dState == "open" || dState == "full" || dState == "mine" ? "OPEN" : "-";    // (a place no one can take now: no OPEN)
            for (int i = 0; i < places.Count && i < dSlots.Count; i++)
            {
                string who = places[i].Name;
                Put(dSlots[i], who != "" ? (places[i].Host ? who + "  (HOST)" : who) : freeWord);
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
            dJoin.Disabled = !can;
            string word = can ? (paidIn || !dPaid ? "JOIN" : GStr.Format("JOIN FOR %d", fee)) : (RoomTexts.STATE_WORDS.TryGetValue(dState, out string sw) ? sw : "JOIN");
            if (dJoin.text != word)
                UiKit.SetCaption(dJoin, word);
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
