// The CUSTOM ROOM screens' decisions and money steps, ported from scripts/lobby_friends.gd (room_tapped, join_by_id, quick_join,
// join_public, _join_now, _pay_entry, _paid_error, create_page, create_room, _create_paid, join_paid, pay_in_room, _fee_gone,
// _ask_leave_group) and room_page.gd (start_paid). No elements here: what a step needs to show goes to an IRoomsView (the
// RoomsScreen is the real one; the tests' is a recorder), so the routing and the money run without a screen and a fake server.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>What a step of RoomsFlow shows (the lobby's popups and the page's status line).</summary>
    public interface IRoomsView
    {
        /// <summary>LobbyFriends.note: a line on the page's status line.</summary>
        void Note(string text);
        /// <summary>RoomPage.asking: a popup is over the page (in its place in Godot, over the list), so the status line's words would end
        /// with it; false under VIEW DETAILS, a sheet of the page.</summary>
        bool Asking { get; }
        /// <summary>LobbyFriends.open: "rooms" (the list) or "room" (the create form, or the room this phone is in).</summary>
        void OpenPage(string page);
        /// <summary>ROOM PASSWORD: JOIN calls flow.JoinPublic(code, pin, card, pc).</summary>
        void AskPin(string code, string roomName, bool maybe, GDict card, GDict pc, bool left = false);
        /// <summary>LobbyCoins.confirm_fee: the ENTRY FEE question of the paid card `pc` (PAY AND JOIN: ok; CANCEL and back: cancel).</summary>
        void ConfirmFee(GDict pc, Action ok, Action cancel);
        /// <summary>ARE YOU 18 OR OLDER? before a paid step (RoomsEnv.AskAdult; not in Godot): YES: yes; NO, X and back: no.</summary>
        void AskAdult(Action yes, Action no);
        /// <summary>LobbyCoins.not_enough: NOT ENOUGH COINS with ADD COINS (`need` 0: no fee named).</summary>
        void NotEnough(long need, Action back);
        /// <summary>LobbyCoins.closed_notice: NOT AVAILABLE RIGHT NOW and why.</summary>
        void ClosedNotice(Action back);
        /// <summary>_ask_leave_group: LEAVE YOUR GROUP? (LEAVE GROUP: then; CANCEL and back: back).</summary>
        void AskLeaveGroup(bool leads, Action then, Action back);
        /// <summary>A notice with one OK (lobby.dialogs.notice, RoomPage.tell).</summary>
        void Notice(string title, string text);
        /// <summary>WAITING FOR THE HOST TO COME BACK over the page (not in Godot): CANCEL, X and back close it, which ends the wait.</summary>
        void WaitForHost();
        /// <summary>.. closed again: the host is there, or the time is over.</summary>
        void HostWaitOver();
    }

    public sealed class RoomsFlow
    {
        readonly IRoomsLink link;
        readonly IRoomsServer server;
        readonly RoomsEnv env;
        readonly IRoomsView view;
        long lookN;                       // _look_n: the room asked about last

        /// <summary>How long a paid room's host is looked for before its JOIN says that he is not there (AwaitHost): this many ms after
        /// the tap, and never before RoomTexts.LOOK_MS after the list last began to listen (its cards are still coming then).</summary>
        public const long HOST_WAIT_MS = 1500;
        /// <summary>.. and for how long he is waited for then, in all (3 minutes, as a typed ID's join waits: GroupAway.WAIT_MS): he sends the
        /// room's ID in another app, and while he is there his card is off the list.</summary>
        public const long HOST_BACK_MS = 180000;
        const long SLEPT_MS = 2000;       // not asked for longer than this (RoomsHost.REFRESH_S): the game itself stood still
        GDict awaited;                    // the paid card whose host's room card is looked for (null: none)
        Action awaitedThen;               // ... and what goes on once it is there
        long awaitedFrom, awaitedSeen, awaitedPage, awaitedN;
        bool awaitedLong;                 // WAITING FOR THE HOST TO COME BACK is open over the page

        public readonly RoomDraft Draft = new RoomDraft();
        /// <summary>The page the player is on now (a join's answer for another page is dropped: _look_holds).</summary>
        public string Page = "rooms";
        public bool RoomsPaid;
        public long RoomsSize;
        public bool RoomsOpenOnly;
        /// <summary>The page or popup open now (an id that changes with each: _page_id).</summary>
        public long PageId = 1;

        public RoomsFlow(IRoomsLink link, IRoomsServer server, RoomsEnv env, IRoomsView view)
        {
            this.link = link;
            this.server = server;
            this.env = env;
            this.view = view;
        }

        // ---------------------------------------------------------------- tapping a room

        /// <summary>room_tapped: the newest card of the row's host decides (typed: the ID was typed; sheet: VIEW DETAILS' JOIN).</summary>
        public void RoomTapped(GDict row, bool typed = false, bool sheet = false)
        {
            string code = GV.Str(row.Get("code", ""));
            GDict e = typed ? link.ByCode(code) : link.CardOf(GV.Str(row.Get("id", "")));
            long moved = env.Ticks() - link.MovedMs;
            RoomTap t = RoomTexts.Tap(code, e, typed, typed ? link.WithCode(code) : 1, moved, sheet);
            switch (t.Kind)
            {
                case RoomTapKind.Note:
                    view.Note(t.Note);
                    break;
                case RoomTapKind.AskPin:
                    view.AskPin(code, GV.Str(e.Get("name", "")), false, e, new GDict());
                    break;
                default:
                    JoinPublic(code, "", e, new GDict());
                    break;
            }
        }

        /// <summary>join_by_id: the bottom bar's search square.</summary>
        public void JoinById(string code)
        {
            GDict e = (code ?? "").Length == 6 ? link.ByCode(code) : new GDict();
            RoomTap t = RoomTexts.JoinById(code, e, (code ?? "").Length == 6 ? link.WithCode(code) : 0);
            switch (t.Kind)
            {
                case RoomTapKind.Note:
                    view.Note(t.Note);
                    break;
                case RoomTapKind.AskPin:
                    view.AskPin(code, GV.Str(e.Get("name", "")), false, e, new GDict());
                    break;
                default:
                    JoinPublic(code, "", e, new GDict());
                    break;
            }
        }

        /// <summary>Not in Godot: a copied invitation: its room as its ID typed goes, and the password that came with it is not asked
        /// for.</summary>
        public void JoinInvited(string code, string pin)
        {
            GDict e = link.ByCode(code);
            if (string.IsNullOrEmpty(pin) || RoomTexts.JoinById(code, e, link.WithCode(code)).Kind == RoomTapKind.Note)
                JoinById(code);
            else
                JoinPublic(code, pin, e, new GDict());
        }

        /// <summary>quick_join: a room with a free place and no password, one by chance among the best known hosts'. Not as Godot: a
        /// phone that is offline knows no room, and the note says what it waits for.</summary>
        public void QuickJoin()
        {
            GDict e = link.QuickPick(env.Ticks(), RoomsSize);
            if (e == null || e.IsEmpty())
            {
                view.Note(link.Online ? RoomTexts.NO_QUICK_ROOM : link.OfflineLine);
                return;
            }
            JoinPublic(GV.Str(e.Get("code", "")), "", e, new GDict());
        }

        // ---------------------------------------------------------------- joining

        /// <summary>
        /// join_public: a player in a group is asked first; the room's paid challenge (the server's look-up of its ID while it
        /// answers: LOOKING AT ROOM...) asks the ENTRY FEE and pays it before the room is joined. Not as Godot (W03: hidden, not
        /// greyed): while the paid rooms are hidden (IRoomsServer.PaidShown) no paid challenge is looked up or asked for: the room
        /// is joined as a free one (the server still decides who plays a paid match).
        /// </summary>
        public void JoinPublic(string code, string pin, GDict card, GDict pc, bool checkedBefore = false, bool left = false)
        {
            card ??= new GDict();
            pc ??= new GDict();
            UiKit.Play("ui_click", -4.0);
            if (link.InGroup() && !link.InRoom() && !left)
            {
                view.AskLeaveGroup(link.IsGroupLeader(), () => JoinPublic(code, pin, card, pc, checkedBefore, true), () => view.OpenPage("rooms"));
                return;
            }
            bool paidOn = server.PaidShown();
            if (!paidOn)
                pc = new GDict();
            if (paidOn && pc.IsEmpty() && !checkedBefore && server.Reachable())
            {
                view.Note(RoomTexts.LookingAt(code));
                long n = ++lookN;
                long page = PageId;
                server.FetchCode(code, (ok, list) =>
                {
                    if (!LookHolds(page, n))
                        return;               // (the player went somewhere else meanwhile)
                    GDict found = ok ? ServerApi.PaidCard(list, code, GV.Str(card.Get("id", ""))) : new GDict();
                    JoinPublic(code, pin, card, found, true, left);
                });
                return;
            }
            if (paidOn && pc.IsEmpty())
                pc = server.CardFor(code, GV.Str(card.Get("id", "")));
            if (!pc.IsEmpty() && GV.Str(server.Paid.Get("tid", "")) != GV.Str(pc.Get("tid", "")))
            {
                PayAndJoin(code, pin, pc, left);
                return;
            }
            JoinNow(code, pin, card, false);
        }

        /// <summary>A paid room's JOIN, its password typed (or none): the ENTRY FEE asked, paid, and the room joined at its host's card.
        /// Without that card nothing is asked or paid (AwaitHost): neither now nor when the host went while the question was open. A room
        /// with a password that nobody was asked for yet (its ID was typed) asks for it before the fee, as its card's JOIN does
        /// (RoomTexts.JoinPaid). `left`: the player said already that he leaves his team for it.</summary>
        void PayAndJoin(string code, string pin, GDict pc, bool left)
        {
            GDict host = HostCard(pc);
            if (host.IsEmpty())
            {
                AwaitHost(pc, () => PayAndJoin(code, pin, pc, left));
                return;
            }
            if (GV.Int(host.Get("sv", 1L)) < RoomTexts.SIGNS)
            {
                view.Note(RoomTexts.OldHost(code));
                return;
            }
            if (string.IsNullOrEmpty(pin) && (GV.Truthy(pc.Get("pw", false)) || GV.Truthy(host.Get("pw", false))))
            {
                view.AskPin(code, GV.Str(pc.Get("name", "")), false, host, pc, left);
                return;
            }
            PayEntry(pc, () => JoinNow(code, pin, HostCard(pc), true), "rooms", true);
        }

        /// <summary>The room card of a paid room's host, empty while the list has none of that room.</summary>
        GDict HostCard(GDict pc)
        {
            GDict card = link.CardOf(GV.Str(pc.Get("host", "")));
            return GV.Str(card.Get("code", "")) == GV.Str(pc.Get("code", "")) ? card : new GDict();
        }

        /// <summary>
        /// Not in Godot (Tools/ported_from/gap_money.txt): `then` once the host of the paid room `pc` has its room card on the list
        /// (Follow); while there is none LOOKING AT ROOM..., after HOST_WAIT_MS the popup that waits for him, and after HOST_BACK_MS
        /// what the player can do. Nothing is paid before. A phone that is not on the relay itself (when JOIN is tapped, or after
        /// HOST_WAIT_MS) has no list: its own line instead.
        /// </summary>
        void AwaitHost(GDict pc, Action then)
        {
            if (!link.Online)
            {
                view.Note(link.OfflineLine);
                return;
            }
            string code = GV.Str(pc.Get("code", ""));
            bool again = awaited != null && LookHolds(awaitedPage, awaitedN) && GV.Str(awaited.Get("tid", "")) == GV.Str(pc.Get("tid", ""));
            if (!again)                                 // (JOIN tapped again: the look that is on goes on)
            {
                awaitedFrom = awaitedSeen = env.Ticks();
                awaitedLong = false;
            }
            awaited = pc;
            awaitedThen = then;
            awaitedPage = PageId;
            awaitedN = ++lookN;
            view.Note(RoomTexts.LookingAt(code));
        }

        /// <summary>The look for a paid room's host goes on (AwaitHost): the page asks with every change of the list and every
        /// RoomsHost.REFRESH_S. Another page, a popup of the lobby or another room asked for ends it without a word, and so does the
        /// CANCEL of the popup that waits. The time this phone's own game stood still (it was in another app too) does not count.</summary>
        public void Follow()
        {
            if (awaited == null)
                return;
            GDict pc = awaited;
            Action then = awaitedThen;
            long now = env.Ticks();
            if (now - awaitedSeen > SLEPT_MS)
                awaitedFrom += now - awaitedSeen;
            awaitedSeen = now;
            bool here = LookHolds(awaitedPage, awaitedN);
            bool there = here && !HostCard(pc).IsEmpty();
            // (asked each time: REFRESH, or the relay lost and back, begins the list anew from nothing)
            long until = Math.Max(awaitedFrom + (awaitedLong ? HOST_BACK_MS : HOST_WAIT_MS), link.RoomsListenMs + RoomTexts.LOOK_MS);
            if (here && !there && now < until)
                return;
            long hidden = here && !there ? link.HiddenForTime(now) : 0;    // (his card may be hidden for this phone's clock: the list's words)
            if (here && !there && !awaitedLong && link.Online && hidden == 0)
            {
                awaitedLong = true;
                view.WaitForHost();
                awaitedPage = PageId;             // (the popup is what is open now: closed, the look is over)
                return;
            }
            bool waited = awaitedLong;
            awaited = null;
            awaitedThen = null;
            awaitedLong = false;
            if (waited && here)
                view.HostWaitOver();
            if (there)
                then();
            else if (here)
                view.Note(!link.Online ? link.OfflineLine : hidden > 0 ? RoomTexts.ClockText(hidden) : RoomTexts.NO_HOST);
        }

        /// <summary>The names of the room's players who are in another app now, or may be (Cloud.GroupMembers' "away").</summary>
        public static List<string> AwayOf(List<GDict> members)
        {
            var away = new List<string>();
            foreach (GDict m in members)
                if (GV.Truthy(m.Get("away", false)))
                    away.Add(GV.Str(m.Get("name", "PLAYER")));
            return away;
        }

        /// <summary>_look_holds: the server's answer goes on only while the page that asked is the one open (not closed with X or
        /// back, not replaced by another page or popup: PageId, RoomsEnv.Shown) and no other room was asked since.</summary>
        bool LookHolds(long page, long n) => n == lookN && page != 0 && page == PageId && env.Shown();

        /// <summary>_join_now: the room joined (a room this phone went into meanwhile keeps it; the fee comes back by itself).</summary>
        public void JoinNow(string code, string pin, GDict card, bool paid)
        {
            if (paid && (link.RoomCode != "" || link.JoinState == "asking" || link.JoinState == "in"))
                return;
            bool signs = GV.Int(card.Get("sv", 1L)) >= RoomTexts.SIGNS && GV.Str(card.Get("code", "")) == code;
            link.JoinRoom(code, pin, signs ? card : new GDict());
            Open("room");
        }

        /// <summary>_pay_entry: the ENTRY FEE asked, then paid (/v1/t/&lt;tid&gt;/join), then `then`; an answer that comes after the
        /// lobby went does nothing (RoomsEnv.Alive). `joins`: the room is not joined yet, so its host has to be there still when
        /// the player says yes (AwaitHost). Not in Godot: ARE YOU 18 OR OLDER? before the fee, when it is due (AsksAdult).</summary>
        void PayEntry(GDict pc, Action then, string backTo, bool joins)
        {
            if (server.AsksAdult())
            {
                view.AskAdult(() => PayEntry(pc, then, backTo, joins), () => Open(backTo));
                return;
            }
            view.ConfirmFee(pc, () => PayAgreed(pc, then, backTo, joins), () => Open(backTo));
        }

        /// <summary>The player said yes to the ENTRY FEE.</summary>
        void PayAgreed(GDict pc, Action then, string backTo, bool joins)
        {
            Open(backTo);
            if (joins && HostCard(pc).IsEmpty())
                AwaitHost(pc, () => Pay(pc, then, backTo, joins));
            else
                Pay(pc, then, backTo, joins);
        }

        /// <summary>
        /// Not in Godot (gap_doors.txt ARE YOU 18 OR OLDER): the server refused a paid step because this account has not said that its
        /// player is 18 or older (403 ServerApi.ADULT_ERR, whatever this phone keeps): asked over the page `kind`, and with YES
        /// `again` goes on. False, nothing asked: another refusal, or that page is not the one open any more or has a popup over it
        /// (the refusal's own words are said then, and the question comes with the next step).
        /// </summary>
        public bool AskedAdult(ServerReply r, string kind, Action again)
        {
            if (r.Err != ServerApi.ADULT_ERR || Page != kind || !env.Shown() || view.Asking)
                return false;
            view.AskAdult(again, () => Open(kind));
            return true;
        }

        void Pay(GDict pc, Action then, string backTo, bool joins)
        {
            view.Note(RoomTexts.PAYING);
            server.JoinChallenge(pc, r =>
            {
                if (!env.Alive())
                    return;               // (the lobby went: a fee paid comes back by itself, ServerApi.follow_paid)
                if (!r.Ok)
                {
                    if (!AskedAdult(r, backTo, () => PayAgreed(pc, then, backTo, joins)))
                        PaidError(r.Err, backTo, r.Data);
                    return;
                }
                then();
            });
        }

        /// <summary>_paid_error: what the game's server said no with: NOT ENOUGH COINS, NOT AVAILABLE RIGHT NOW and why, or its words:
        /// on the page `kind` when it is the one open and no popup is over it (its status line), else in a notice (over the lobby
        /// once the page closed: RoomsEnv.Shown; over the page in its popup's place: IRoomsView.Asking). Not in Godot ([sp-coins],
        /// the paid rooms across apps: Tools/ported_from/unity_only.txt): a paid room of the other version of the game
        /// (ServerApi.OTHER_APP) is always said in a PAID CHALLENGE popup, over the page that asked too (whose status line says it
        /// under the popup). Nor in Godot (gap_money.txt): the answer's own fields are read too (data: until when, which part), and
        /// "update" opens UPDATE NEEDED.</summary>
        public void PaidError(string err, string kind, GDict data = null)
        {
            if (err == "coins")
            {
                view.NotEnough(0, () => Open(kind));
                return;
            }
            if (ServerApi.SaysClosed(err, data))
            {
                view.ClosedNotice(() => Open(kind));
                return;
            }
            string text = ServerApi.ErrText(!string.IsNullOrEmpty(err) ? err : "net", data);
            bool onPage = Page == kind && env.Shown() && !view.Asking;
            if (onPage)
                view.Note(text);
            if (err == "update")
            {
                env.ShowUpdateNeeded();
                return;
            }
            if (!onPage || err == ServerApi.OTHER_APP)  // [sp-coins] the other app's room: a popup over the page too
                view.Notice("PAID CHALLENGE", text);
        }

        /// <summary>join_paid: JOIN on a PAID CUSTOM card (W03: while the paid rooms are hidden, the free list instead).</summary>
        public void JoinPaid(GDict pc)
        {
            if (FreeListWhenPaidHidden())
                return;
            string code = GV.Str(pc.Get("code", ""));
            GDict host = HostCard(pc);
            bool alreadyPaid = GV.Str(server.Paid.Get("tid", "")) == GV.Str(pc.Get("tid", ""));
            RoomTap t = RoomTexts.JoinPaid(pc, server.ClosedWhy("paid"), Short(GV.Int(pc.Get("fee", 0L))), alreadyPaid, host);
            switch (t.Kind)
            {
                case RoomTapKind.Closed:
                    view.ClosedNotice(() => Open("rooms"));
                    break;
                case RoomTapKind.Note:
                    view.Note(t.Note);
                    break;
                case RoomTapKind.NotEnough:
                    view.NotEnough(t.Need, () => Open("rooms"));
                    break;
                case RoomTapKind.NoHost:
                    AwaitHost(pc, () => JoinPaid(pc));
                    break;
                case RoomTapKind.AskPin:
                    view.AskPin(code, GV.Str(pc.Get("name", "")), host.IsEmpty(), host, pc);
                    break;
                default:
                    JoinPublic(code, "", host, pc);
                    break;
            }
        }

        /// <summary>join_invite: an invite's JOIN: the PAID list, then that room's JOIN (W03: while the paid rooms are hidden, the
        /// free list instead).</summary>
        public void JoinInvite(GDict pc)
        {
            if (FreeListWhenPaidHidden())
                return;
            RoomsPaid = true;
            Open("rooms");
            JoinPaid(pc);
        }

        /// <summary>pay_in_room: a paid room this phone sits in without its fee paid: asked and paid, then the room page again
        /// (W03: nothing while the paid rooms are hidden: the page shows no chip to tap).</summary>
        public void PayInRoom(GDict pc)
        {
            if (server.PaidShown())
                PayEntry(pc, () => Open("room"), "room", false);
        }

        /// <summary>
        /// Not as Godot (W03: a money part switched off is hidden, not greyed): a paid step asked for while the paid rooms are
        /// hidden (IRoomsServer.PaidShown false: an invite or a card from before the switch turned) opens the free list, on its
        /// CUSTOM ROOM tab, and says true; false when the paid rooms show.
        /// </summary>
        bool FreeListWhenPaidHidden()
        {
            if (server.PaidShown())
                return false;
            RoomsPaid = false;
            Open("rooms");
            return true;
        }

        /// <summary>LobbyCoins.short_of: this player is known to have fewer coins than `fee` (both wallets).</summary>
        public bool Short(long fee) => RoomTexts.ShortOf(fee, server.Coins, server.TotalCoins());

        // ---------------------------------------------------------------- creating

        /// <summary>create_page: the form of a free room or, from PAID CUSTOM, of a paid one (NOT AVAILABLE RIGHT NOW and why when paid
        /// rooms are closed). W03: while the paid rooms are hidden there is no paid form: a free room's.</summary>
        public void CreatePage(bool paid)
        {
            if (paid && !server.PaidShown())
                paid = false;
            if (paid && !string.IsNullOrEmpty(server.ClosedWhy("paid")))
            {
                view.ClosedNotice(() => Open("rooms"));
                return;
            }
            Draft.ForForm(paid, paid ? server.PickFee(Draft.Fee) : 0);
            if (paid)
                FollowOffers();
            Open("room");
        }

        /// <summary>lobby_friends.gd _on_config_changed, its draft: the ENTRY FEE picked kept while the server still takes it, else the
        /// one it offers in its place; the team size too (not in Godot: gap_money.txt). What the page says of it ("": nothing was
        /// taken away).</summary>
        public string FollowOffers()
        {
            long fee = Draft.Fee, size = Draft.Size;
            Draft.Fee = server.PickFee(fee);
            long offered = server.PickSize(size);
            if (offered != size)
                Draft.SetSize(offered);                 // (CLASSIC follows the mode's rounds)
            return Draft.Fee != fee ? ServerApi.FEE_GONE_TEXT : offered != size ? ServerApi.SIZE_OFF_TEXT : "";
        }

        /// <summary>create_room: CREATE ROOM. A free room opens at once; a paid one is made on the server first.</summary>
        public void CreateRoom(bool left = false)
        {
            if (Draft.Paid && FreeListWhenPaidHidden())
                return;                                 // (W03: the paid rooms went hidden while the paid form was open)
            string name = env.PlayerName();
            RoomCreateStep step = Draft.Check(server.Fees(), server.PickFee(Draft.Fee), link.InGroup() && !link.InRoom() && !left, Short(Draft.FeeShown));
            switch (step.Kind)
            {
                case RoomCreateKind.Busy:
                    return;
                case RoomCreateKind.Note:
                    view.Note(step.Note);
                    return;
                case RoomCreateKind.LeaveGroup:
                    view.AskLeaveGroup(link.IsGroupLeader(), () => CreateRoom(true), () => Open("room"));
                    return;
                case RoomCreateKind.FeeGone:
                    Draft.Fee = step.Fee;               // (the owner changed the fees: the page shows the new ones)
                    Open("room");
                    view.Note(step.Note);
                    return;
                case RoomCreateKind.NotEnough:
                    view.NotEnough(step.Fee, () => Open("room"));
                    return;
                case RoomCreateKind.CreatePaid:
                    if (server.AsksAdult())
                    {
                        view.AskAdult(() => CreateAgain(left), () => Open("room"));
                        return;
                    }
                    CreatePaid(Draft.Pin, Draft.RulesFor(name), step.Fee);
                    return;
                default:
                    // (PUBLIC: its card on the relay while it is open and the lobby is up)
                    link.OpenRoom(Draft.Pin, Draft.RulesFor(name), "", Draft.Size, Draft.Public);
                    Draft.Opened();
                    Open("room");
                    return;
            }
        }

        /// <summary>CREATE ROOM once more after ARE YOU 18 OR OLDER? (not in Godot): the form as it was, checked again.</summary>
        void CreateAgain(bool left)
        {
            Open("room");
            CreateRoom(left);
        }

        /// <summary>
        /// _create_paid: the room's ID drawn first, the challenge made on the server with the host's own fee, and only then the
        /// room opens with that ID carrying the challenge's tid. An answer that is not ok says why and no room opens; an answer
        /// that comes after the lobby went does nothing (RoomsEnv.Alive).
        /// </summary>
        void CreatePaid(string pin, GDict rules, long fee)
        {
            long size = Draft.Size;
            string code = link.ReserveRoomCode();
            Draft.Creating = true;
            view.Note(RoomTexts.CREATING_PAID);
            server.CreateChallenge(Draft.ChallengeInfo(code, rules, fee), r =>
            {
                Draft.Creating = false;
                if (!env.Alive())
                    return;                     // (the lobby went: no room opens, the fee comes back by itself)
                if (!r.Ok && r.Err == "bad")
                {
                    FeeGone();                  // (a fee the server no longer takes: the settings come again soon)
                    return;
                }
                if (!r.Ok)
                {
                    if (!AskedAdult(r, "room", () => CreateAgain(true)))        // (from a group: he said already that he leaves it)
                        PaidError(r.Err, "room", r.Data);
                    return;
                }
                if (link.RoomCode != "" || link.JoinState == "asking" || link.JoinState == "in")
                    return;
                link.OpenRoom(pin, rules, code, size, true);
                link.RoomTid = GV.Str(server.Paid.Get("tid", ""));
                Draft.Opened();
                Open("room");
            });
        }

        /// <summary>_fee_gone: the fee picked is not offered any more.</summary>
        public void FeeGone()
        {
            Draft.Fee = server.PickFee(Draft.Fee);
            Open("room");
            view.Note(ServerApi.FEE_GONE_TEXT);
        }

        // ---------------------------------------------------------------- starting

        /// <summary>
        /// START of the host: a PAID room first sends the seated players and their sides to the game's server (start_challenge);
        /// the match starts (IRoomsLink.RoomStart: the online lane's ticket hook) only when the server took them. Anything else says
        /// why over the page. `starting` is called with true while the server answers, then false when START is possible again.
        /// A PAID room whose START went while its match did not begin sends it again first (ServerApi.RoomPaidAgain): the server
        /// takes nothing twice, and players who came after the first START cannot play (PAID_AGAIN_TEXT).
        /// [sp-e2e] R2-2: a PAID room asks IRoomsLink.RoomStartWhy first (a player of the Godot game too), so a START that cannot
        /// go moves no fee (Godot's START is dimmed by room_page.gd status, which has no other app).
        /// </summary>
        public void Start(Action<bool> starting)
        {
            GDict paid = server.RoomPaid();
            if (paid == null || paid.IsEmpty())
                paid = server.RoomPaidAgain();          // (room_page.gd paid_start_first: its START went, its match did not)
            if (paid == null || paid.IsEmpty())
            {
                Go(starting);
                return;
            }
            string refused = link.RoomStartWhy();       // (before /start moves the fees)
            if (refused == "" && !server.RoomPaid().IsEmpty() && AwayOf(link.Members()) is List<string> away && away.Count > 0)
                refused = RoomTexts.AwayFeeLine(away);  // (.. of a player who may miss the match: the page's START is dimmed for it)
            if (refused != "")
            {
                starting(false);
                view.Notice("CANNOT START", refused);
                return;
            }
            starting(true);
            List<GDict> members = link.Members();
            var list = new List<object>();
            foreach (GDict m in members)
                list.Add(m);
            server.StartChallenge(ServerApi.RosterFrom(list, link.GroupSize()), r =>
            {
                if (server.Paid.IsEmpty())
                {
                    starting(false);                    // (its host closed the room while the server answered: nothing to say of a START)
                    return;
                }
                if (r.Ok)
                {
                    Go(starting);
                    return;
                }
                starting(false);
                if (AskedAdult(r, "room", () =>
                    {
                        Open("room");
                        Start(starting);
                    }))
                    return;
                string why = server.ErrWhy(r.Err, "paid", r.Data);     // (a maintenance, paid rooms switched off: and why)
                if (r.Err == "coins")
                    why = RoomTexts.StartCoinsText(GV.Int(server.Paid.Get("fee", 0L)));
                if (r.Err == "unpaid")
                    why = RoomTexts.UnpaidText(why, ServerApi.UnpaidNames(r.Data.Get("ids", new List<object>()), list));
                if (r.Err == "state" && GV.Truthy(server.Paid.Get("started", false)))
                    why = ServerApi.PAID_AGAIN_TEXT;    // (G1: START again, and the players changed or its time is over)
                view.Notice("CANNOT START", why);
            });
        }

        void Go(Action<bool> starting)
        {
            string why = link.RoomStart();
            if (why != "")
            {
                starting(false);
                view.Notice("CANNOT START", why);
                return;
            }
            starting(true);
        }

        void Open(string page)
        {
            Page = page;
            PageId++;
            view.OpenPage(page);
        }
    }
}
