using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>A relay side for the room screens' tests: the rooms the hub lists, this phone's group, and the calls made.</summary>
    sealed class FakeRoomsLink : IRoomsLink
    {
        public bool Online { get; set; } = true;
        public string OfflineLine { get; set; } = "CONNECTING...";
        public string Waiting = "";
        public string WaitingFor() => Waiting;
        public bool Accepted;
        public bool ChallengeAccepted() => Accepted;
        public string MyId { get; set; } = "me";
        public long RoomsListenMs { get; set; } = -100000;
        public List<GDict> Listed = new List<GDict>();
        public List<string> Calls = new List<string>();
        public bool Group, InRoomNow, Leader;
        public string StartAnswer = "";
        public string Reserved = "654321";
        public long MovedAgoMs = 100000;
        public void StartLobby() => Calls.Add("lobby");
        public void RefreshRooms() => Calls.Add("refresh");
        public List<GDict> Rooms(long ticks, long size, bool openOnly) => Listed.FindAll(e => (size == 0 || GV.Int(e.Get("size", 1L)) == size) && (!openOnly || RoomTexts.Joinable(e)));
        public long Hidden;
        public long HiddenForTime(long ticks) => Hidden;
        public GDict CardOf(string hostId) => Listed.Find(e => GV.Str(e.Get("id", "")) == hostId) ?? new GDict();
        public GDict ByCode(string code) => Listed.Find(e => GV.Str(e.Get("code", "")) == code) ?? new GDict();
        public long WithCode(string code) => Listed.FindAll(e => GV.Str(e.Get("code", "")) == code).Count;
        public long MovedMs { get; set; } = -1000000;
        public GDict QuickPick(long ticks, long size) => Listed.Find(e => RoomTexts.Joinable(e) && !GV.Truthy(e.Get("pw", false))) ?? new GDict();
        public bool ClockSkewed => false;
        public string RoomCode { get; set; } = "";
        public string RoomPin => "";
        public bool RoomPublic => true;
        public string RoomTid { get; set; } = "";
        public GDict RoomRules { get; set; } = new GDict();
        public GDict JoinedRules { get; set; } = new GDict();
        public string JoinState { get; set; } = "";
        public string Joining = "";
        public string JoiningCode() => Joining;
        public GDict JoinCard() => new GDict();
        public bool RoomWaitingHost() => false;
        public bool RoomHeld() => false;
        public bool Quiet;
        public bool JoinQuiet() => Quiet;
        public bool WasPaid;
        public bool RoomWasPaid() => WasPaid;
        public void RoomWasPaidSaid() => WasPaid = false;
        public string RoomNotice { get; set; } = "";
        public bool ClosedForMatchNow;
        public bool ClosedForMatch() => ClosedForMatchNow;
        public bool InGroup() => Group;
        public bool InRoom() => InRoomNow;
        public bool IsGroupLeader() => Leader;
        public long Size = 1;
        public long GroupSize() => Size;
        public string GroupLeader() => "";
        public string GroupRoom() => "";
        public List<GDict> MembersNow = new List<GDict> { new GDict { ["id"] = "me", ["team"] = 0L, ["slot"] = 0L }, new GDict { ["id"] = "you", ["team"] = 1L, ["slot"] = 2L } };
        public List<GDict> Members() => new List<GDict>(MembersNow);
        public long MemberCount() => MembersNow.Count;
        public bool StartingNow;
        public bool Starting() => StartingNow;
        public bool GuestThere() => true;
        public string Plan() => "match";
        public long RoomListed() => 1;
        public bool Locked;
        public bool RoomLocked() => Locked;
        public string ReserveRoomCode() => Reserved;
        public void OpenRoom(string pin, GDict rules, string code, long size, bool isPublic) => Calls.Add("open:" + pin + ":" + code + ":" + size + ":" + isPublic + ":" + GV.Str(rules.Get("name", "")));
        public void JoinRoom(string code, string pin, GDict card) => Calls.Add("join:" + code + ":" + pin + ":" + (card.IsEmpty() ? "-" : "card"));
        /// <summary>Cloud.LeaveJoin: the join let go (its state and room ID with it).</summary>
        public void LeaveJoin()
        {
            Calls.Add("leave");
            JoinState = "";
            Joining = "";
        }
        public void CloseRoom() => Calls.Add("close");
        /// <summary>What RoomTake answers: false for a place that cannot be taken.</summary>
        public bool TakeAnswer = true;
        public bool RoomTake(long team, long slot)
        {
            Calls.Add("take:" + team + ":" + slot);
            return TakeAnswer;
        }
        public void KickFromGroup(string id) => Calls.Add("kick:" + id);
        public string RoomStart()
        {
            Calls.Add("start");
            return StartAnswer;
        }
        /// <summary>What RoomStart would refuse before anything is done (asked before a paid room's fees move; not a call).</summary>
        public string StartWhy = "";
        public string RoomStartWhy() => StartWhy;

        public event Action RoomChanged;
        public event Action RoomsChanged;
        public void Fire()
        {
            RoomChanged?.Invoke();
            RoomsChanged?.Invoke();
        }
    }

    /// <summary>The game's server for the room screens' tests: scripted answers, the calls made.</summary>
    sealed class FakeRoomsServer : IRoomsServer
    {
        public List<string> Calls = new List<string>();
        public List<object> FeeList = new List<object> { 5L, 10L, 20L, 50L };
        public string Closed = "";
        public bool Reach = true;
        public List<object> Open = new List<object>();
        public long CoinsNow = 100, Total = 100;
        public ServerReply NextCreate = new ServerReply { Ok = true };
        public ServerReply NextJoin = new ServerReply { Ok = true };
        public ServerReply NextStart = new ServerReply { Ok = true };
        public List<Action<bool, List<object>>> CodeAsks = new List<Action<bool, List<object>>>();
        public List<Action<ServerReply>> Pending = new List<Action<ServerReply>>();
        public bool Defer, HoldCodes;
        public GDict PaidNow = new GDict();
        public GDict RoomPaidNow = new GDict();
        public List<object> Fees() => FeeList;
        public List<object> CreateFees(bool paidTab) => paidTab ? FeeList : new List<object>();
        public long PickFee(long fee)
        {
            foreach (object f in FeeList)
                if (GV.Int(f) == fee)
                    return fee;
            return 10;
        }

        public List<object> SizeList = new List<object> { 1L, 2L, 4L };
        public List<object> PaidSizes() => new List<object>(SizeList);
        public long PickSize(long size) => SizeList.Contains(size) ? size : GV.Int(SizeList[0]);
        /// <summary>The server's settings changed (Server.config_changed).</summary>
        public void TellConfig() => ConfigChanged?.Invoke();
        public string ClosedWhy(string what) => Closed;
        /// <summary>W03's switch (RoomsHooks.PaidShown): false hides the paid rooms.</summary>
        public bool PaidOn = true;
        public bool PaidShown() => PaidOn;
        /// <summary>The player has not said yet that he is 18 or older, and has to.</summary>
        public bool AdultAsked;
        public bool AsksAdult() => AdultAsked;
        public bool Update;
        public bool UpdateNeeded() => Update;
        public bool Reachable() => Reach;
        /// <summary>The server holds all the accounts it takes: its line ("" while it has room).</summary>
        public string FullNow = "";
        public bool Full => FullNow != "";
        public string FullText() => FullNow;
        public List<object> OpenList => Open;
        public long OpenMs => 1;
        public long ServerOffset => 0;
        public void FetchOpen(bool force) => Calls.Add("fetch_open:" + force);
        public void FetchCode(string code, Action<bool, List<object>> done)
        {
            Calls.Add("fetch_code:" + code);
            if (HoldCodes)
                CodeAsks.Add(done);
            else
                done(true, new List<object>());
        }

        /// <summary>The paid rooms whose page was asked for, and what comes back (null: no answer).</summary>
        public List<string> PageAsks = new List<string>();
        public GDict PageNow;
        public void FetchChallenge(string tid, Action<bool, GDict> done)
        {
            PageAsks.Add(tid);
            done(PageNow != null, PageNow ?? new GDict());
        }
        public GDict CardFor(string code, string hostId) => ServerApi.PaidCard(Open, code, hostId);
        void Answer(ServerReply r, Action<ServerReply> done)
        {
            if (Defer)
                Pending.Add(x => done(r));
            else
                done(r);
        }

        public void CreateChallenge(GDict info, Action<ServerReply> done)
        {
            Calls.Add("create:" + GV.Str(info.Get("code", "")) + ":" + GV.Int(info.Get("fee", 0L)));
            Answer(NextCreate, done);
        }

        public void JoinChallenge(GDict card, Action<ServerReply> done)
        {
            Calls.Add("pay:" + GV.Str(card.Get("tid", "")));
            Answer(NextJoin, done);
        }

        public void StartChallenge(List<object> roster, Action<ServerReply> done)
        {
            Calls.Add("start_challenge:" + roster.Count);
            Answer(NextStart, done);
        }

        /// <summary>INVITE ALL ONLINE's answer; HoldInvites: it waits in Invites.</summary>
        public ServerReply NextInvite = new ServerReply { Ok = true };
        public bool HoldInvites;
        public List<Action> Invites = new List<Action>();
        public void InviteAll(Action<ServerReply> done)
        {
            Calls.Add("invite_all");
            ServerReply r = NextInvite;
            void Say()
            {
                if (r.Ok)
                    RoomPaidNow["invited"] = true;               // (ServerApi.InviteAll)
                done(r);
            }
            if (HoldInvites)
                Invites.Add(Say);
            else
                Say();
        }

        public void KickPaid(string id) => Calls.Add("kick_paid:" + id);
        /// <summary>Who paid for the hosted room, as the server says it (null: no answer).</summary>
        public List<GDict> RollNow = new List<GDict>();
        public int RollAsks;
        public void FetchRoll(Action<bool, List<GDict>> done)
        {
            RollAsks++;
            done(RollNow != null, RollNow == null ? null : new List<GDict>(RollNow));
        }
        public event Action<string, string> PutOut;
        /// <summary>The server's word that this phone is out of its paid room (ServerApi.PutOut).</summary>
        public void TellPutOut(string code, string why) => PutOut?.Invoke(code, why);
        public GDict Paid => PaidNow;
        public GDict RoomPaid() => RoomPaidNow;
        public GDict RoomPaidAgainNow = new GDict();
        public GDict RoomPaidAgain() => RoomPaidAgainNow;
        public bool StartKnownNow;
        public bool PaidStartKnown() => StartKnownNow;
        public long Coins => CoinsNow;
        public long TotalCoins() => Total;
        public long DepositCoins => Total;
        public string DepositText() => Total.ToString();
        public string WinText() => "0";
        public string RefusedWhy(string err, string what) => "REFUSED";
        /// <summary>The whole answer the last ErrWhy was asked with.</summary>
        public GDict WhyData;
        public string ErrWhy(string err, string what, GDict data)
        {
            WhyData = data;
            return "WHY " + err;
        }

        public event Action ConfigChanged;
        public event Action OpenChanged;
        public event Action CoinsChanged;
        public void Fire()
        {
            ConfigChanged?.Invoke();
            OpenChanged?.Invoke();
            CoinsChanged?.Invoke();
        }
    }

    sealed class RecordingView : IRoomsView
    {
        public List<string> Log = new List<string>();
        public Action LastOk, LastCancel, LastThen, LastBack, LastYes, LastNo;
        public GDict LastPc;
        public void Note(string text) => Log.Add("note:" + text);
        public bool Asking { get; set; }
        public void OpenPage(string page) => Log.Add("page:" + page);
        public bool LastLeft;
        public void AskPin(string code, string roomName, bool maybe, GDict card, GDict pc, bool left = false)
        {
            Log.Add("pin:" + code + ":" + roomName + ":" + maybe);
            LastLeft = left;
        }

        public void ConfirmFee(GDict pc, Action ok, Action cancel)
        {
            Log.Add("fee:" + GV.Int(pc.Get("fee", 0L)));
            LastOk = ok;
            LastCancel = cancel;
        }

        public void AskAdult(Action yes, Action no)
        {
            Log.Add("adult");
            LastYes = yes;
            LastNo = no;
        }

        public void NotEnough(long need, Action back) => Log.Add("notenough:" + need);
        public void ClosedNotice(Action back) => Log.Add("closed");
        public void AskLeaveGroup(bool leads, Action then, Action back)
        {
            Log.Add("leavegroup:" + leads);
            LastThen = then;
            LastBack = back;
        }

        public void Notice(string title, string text) => Log.Add("notice:" + title + ":" + text);
        /// <summary>The flow this view belongs to: a popup is another page to it (RoomsScreen.OpenPopup, ClosePopup).</summary>
        public RoomsFlow Flow;
        public void WaitForHost()
        {
            Log.Add("wait");
            if (Flow != null)
                Flow.PageId++;
        }

        public void HostWaitOver()
        {
            Log.Add("waitover");
            if (Flow != null)
                Flow.PageId++;
        }
    }

    /// <summary>The routing and the money of the room screens (lobby_friends.gd's room functions), on fakes: nothing here talks to a live server.</summary>
    public sealed class RoomsFlowTests
    {
        FakeRoomsLink link;
        FakeRoomsServer server;
        RecordingView view;
        RoomsFlow flow;
        long now;

        static GDict Room(string code, string id = "h1", long filled = 1, long total = 2, bool pw = false, long sv = 3, bool playing = false) => new GDict
        {
            ["code"] = code, ["id"] = id, ["name"] = "ROOM " + code, ["host"] = "HOST", ["size"] = 1L, ["filled"] = filled, ["total"] = total, ["pw"] = pw, ["sv"] = sv, ["playing"] = playing, ["rules"] = "FIRST TO 5",
        };

        static GDict PaidCardOf(string code, long fee, string tid = "t1", string host = "h1", long paid = 1, long size = 1) => new GDict
        {
            ["tid"] = tid, ["code"] = code, ["host"] = host, ["fee"] = fee, ["size"] = size, ["paid"] = paid, ["total"] = 2L * size, ["name"] = "PAID " + code, ["pw"] = false, ["rules"] = "",
        };

        /// <summary>A paid room the phone sees whole: its card on the server's list, and its host's room card on the relay's.</summary>
        GDict PaidRoom(string code, long fee)
        {
            GDict pc = PaidCardOf(code, fee);
            server.Open.Add(pc);
            link.Listed.Add(Room(code));
            return pc;
        }

        [SetUp]
        public void Make()
        {
            now = 1000000;
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            view = new RecordingView();
            flow = new RoomsFlow(link, server, new RoomsEnv { Ticks = () => now, PlayerName = () => "ANNA" }, view);
            view.Flow = flow;
        }

        // ---------------------------------------------------------------- the 6-digit join and taps

        [Test]
        public void Join_By_Id_Wants_Six_Digits()
        {
            flow.JoinById("12345");
            Assert.That(view.Log, Is.EqualTo(new[] { "note:ENTER THE 6-DIGIT ROOM ID" }));
            Assert.That(link.Calls, Is.Empty);
        }

        [Test]
        public void Join_By_Id_Of_A_Listed_Room_Is_A_Tap_As_Typed()
        {
            link.Listed.Add(Room("123456"));
            flow.JoinById("123456");
            Assert.That(link.Calls, Does.Contain("join:123456::card"));
            link.Calls.Clear();
            link.Listed[0] = Room("123456", filled: 2);
            view.Log.Clear();
            flow.JoinById("123456");
            Assert.That(view.Log, Is.EqualTo(new[] { "note:ROOM 123456 IS FULL" }), "a typed ID of a full room is refused as a tap on its row would");
            link.Listed[0] = Room("123456", pw: true);
            view.Log.Clear();
            flow.JoinById("123456");
            Assert.That(view.Log, Is.EqualTo(new[] { "pin:123456:ROOM 123456:False" }));
            link.Listed[0] = Room("123456", sv: 2);
            view.Log.Clear();
            flow.JoinById("123456");
            Assert.That(view.Log[0], Does.Contain("MUST UPDATE THE GAME"), "an old host (sv 2) is not joined");
        }

        [Test]
        public void Join_By_Id_Not_Listed_Joins_Without_Asking_For_A_Password()
        {
            flow.JoinById("999999");
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:999999::-" }));
            Assert.That(view.Log, Does.Contain("page:room").And.None.StartsWith("pin:"));
        }

        /// <summary>The typed ID of a paid room: its ENTRY FEE is asked before anything is paid or joined, whether its host has a room
        /// card on the list or his comes a moment later; with a password that is asked for first, as its card's JOIN does.</summary>
        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public void Join_By_Id_Of_A_Paid_Room_Asks_Its_Fee_First(bool listed, bool pw)
        {
            GDict pc = PaidCardOf("444444", 20);
            pc["pw"] = pw;
            server.Open.Add(pc);
            if (listed)
                link.Listed.Add(Room("444444", pw: pw));
            flow.JoinById("444444");
            if (!listed)
            {
                Assert.That(view.Log, Has.Member(LOOKING).And.All.StartsWith("note:"), "its host is looked for first");
                NothingPaidOrJoined();
                link.Listed.Add(Room("444444", pw: pw));
                After(300);
            }
            if (pw)
            {
                Assert.That(view.Log, Has.Member("pin:444444:" + (listed ? "ROOM" : "PAID") + " 444444:False").And.None.StartsWith("fee:"));
                NothingPaidOrJoined();
                flow.JoinPublic("444444", "4321", link.Listed[0], listed ? new GDict() : pc);
            }
            Assert.That(view.Log, Has.Member("fee:20"));
            NothingPaidOrJoined();
            view.LastOk();
            Assert.That(server.Calls, Has.Member("pay:t1"));
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444:" + (pw ? "4321" : "") + ":card" }));
        }

        /// <summary>The same from a team: LEAVE YOUR GROUP? comes once, not again after the password.</summary>
        [Test]
        public void Join_By_Id_From_A_Team_Asks_Once_Whether_He_Leaves_It()
        {
            link.Group = true;
            GDict pc = PaidCardOf("444444", 20);
            pc["pw"] = true;
            server.Open.Add(pc);
            flow.JoinById("444444");
            Assert.That(view.Log, Is.EqualTo(new[] { "leavegroup:False" }));
            view.LastThen();
            link.Listed.Add(Room("444444", pw: true));
            After(300);
            Assert.That(view.Log, Has.Member("pin:444444:PAID 444444:False"));
            flow.JoinPublic("444444", "4321", link.Listed[0], pc, false, view.LastLeft);
            Assert.That(view.Log.FindAll(l => l.StartsWith("leavegroup:")), Has.Count.EqualTo(1));
            Assert.That(view.Log, Has.Member("fee:20"));
            NothingPaidOrJoined();
        }

        [Test]
        public void Join_By_Id_Two_Cards_With_The_Same_Id_Pick_Neither()
        {
            link.Listed.Add(Room("123456", "a"));
            link.Listed.Add(Room("123456", "b"));
            flow.JoinById("123456");
            Assert.That(view.Log, Is.EqualTo(new[] { "note:MORE THAN ONE ROOM SAYS ID 123456: TAP THE ONE YOU MEAN IN THE LIST" }));
        }

        [Test]
        public void A_Row_Tap_Right_After_The_Rows_Moved_Is_Not_Trusted()
        {
            link.Listed.Add(Room("111111"));
            link.MovedMs = 1000000 - 100;
            flow.RoomTapped(Room("111111"));
            Assert.That(view.Log, Is.EqualTo(new[] { "note:THE LIST JUST MOVED: TAP THE ROOM AGAIN" }));
            link.MovedMs = 1000000 - 1000;
            view.Log.Clear();
            flow.RoomTapped(Room("111111"));
            Assert.That(link.Calls, Does.Contain("join:111111::card"));
            Assert.That(view.Log, Does.Contain("page:room"));
        }

        [Test]
        public void A_Closed_Room_Says_So()
        {
            flow.RoomTapped(Room("111111"));
            Assert.That(view.Log, Is.EqualTo(new[] { "note:ROOM 111111 JUST CLOSED" }));
        }

        [Test]
        public void Quick_Join_Takes_A_Room_Without_Password_Or_Says_None()
        {
            flow.QuickJoin();
            Assert.That(view.Log, Is.EqualTo(new[] { "note:NO OPEN ROOM WITHOUT A PASSWORD RIGHT NOW: CREATE ONE" }));
            link.Listed.Add(Room("222222", pw: true));
            link.Listed.Add(Room("333333", "h3"));
            flow.QuickJoin();
            Assert.That(link.Calls, Does.Contain("join:333333::card"));
        }

        [Test]
        public void Quick_Join_On_A_Phone_That_Is_Offline_Says_What_It_Waits_For()
        {
            link.Online = false;
            link.OfflineLine = "NO INTERNET: RETRYING... TRAINING STILL WORKS";
            flow.QuickJoin();
            Assert.That(view.Log, Is.EqualTo(new[] { "note:NO INTERNET: RETRYING... TRAINING STILL WORKS" }), "a room could not be made either");
        }

        [Test]
        public void A_Player_In_A_Group_Is_Asked_Before_A_Join()
        {
            link.Group = true;
            link.Leader = true;
            link.Listed.Add(Room("111111"));
            flow.RoomTapped(Room("111111"));
            Assert.That(view.Log, Is.EqualTo(new[] { "leavegroup:True" }));
            Assert.That(link.Calls, Is.Empty);
            view.LastThen();
            Assert.That(link.Calls, Does.Contain("join:111111::card"));
        }

        // ---------------------------------------------------------------- PAID: joining

        [Test]
        public void Join_Paid_Asks_The_Fee_Pays_It_And_Joins()
        {
            GDict pc = PaidRoom("444444", 20);
            flow.JoinPaid(pc);
            Assert.That(view.Log, Is.EqualTo(new[] { "note:LOOKING AT ROOM 444444..." }).Or.Contain("fee:20"));
            Assert.That(view.Log, Does.Contain("fee:20"), "the fee is asked first");
            Assert.That(server.Calls, Does.Not.Contain("pay:t1"), "nothing is paid before the player says so");
            view.LastOk();
            Assert.That(server.Calls, Does.Contain("pay:t1"));
            Assert.That(link.Calls, Does.Contain("join:444444::card"));
            Assert.That(view.Log, Does.Contain("note:PAYING THE ENTRY FEE..."));
        }

        const string LOOKING = "note:LOOKING AT ROOM 444444...", WAIT = "wait", OVER = "waitover",
            NO_HOST = "note:THE HOST MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME, THEN TAP JOIN AGAIN.";

        void After(long ms)
        {
            now += ms;
            flow.Follow();
        }

        /// <summary>A long time, in which the page goes on asking (RoomsHost.REFRESH_S): a gap in it is a game that stood still.</summary>
        void Over(long ms)
        {
            for (; ms > 0; ms -= 400)
                After(System.Math.Min(ms, 400));
        }

        void NothingPaidOrJoined()
        {
            Assert.That(server.Calls, Has.None.StartsWith("pay:"), "nothing paid");
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined");
        }

        /// <summary>JOIN on a paid room whose host has no room card on the list (he is in another app, or gone): it is looked for
        /// HOST_WAIT_MS, then waited for until HOST_BACK_MS, then the page says what to do. No ENTRY FEE is asked, none is paid, no room is
        /// joined; the card that comes later joins nothing by itself, the next JOIN asks the fee.</summary>
        [Test]
        public void Join_Paid_Without_Its_Host_Asks_No_Fee_And_Says_So()
        {
            GDict pc = PaidCardOf("444444", 20);
            server.Open.Add(pc);
            flow.JoinPaid(pc);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING }));
            After(RoomsFlow.HOST_WAIT_MS - 1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING }), "still looking");
            After(1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT }), "WAITING FOR THE HOST TO COME BACK");
            Over(RoomsFlow.HOST_BACK_MS - RoomsFlow.HOST_WAIT_MS - 1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT }), "for three minutes in all");
            After(1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT, OVER, NO_HOST }));
            Over(10000);
            link.Listed.Add(Room("444444"));
            After(400);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT, OVER, NO_HOST }), "said once; nothing goes on by itself then");
            NothingPaidOrJoined();
            flow.JoinPaid(pc);
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo("fee:20"), "his card is there: the next JOIN asks the fee");
        }

        /// <summary>The host sent the ID in another app and opens the game again: JOIN goes on by itself, with the ENTRY FEE question, or, when
        /// the player said yes to it before the host went, with the payment, once. Nothing is paid before his card is there, whatever this
        /// phone does meanwhile: offline, or in another app itself (that time does not count).</summary>
        [Test]
        public void A_Host_Who_Comes_Back_Is_Joined_Without_Another_Tap()
        {
            GDict pc = PaidCardOf("444444", 20);
            server.Open.Add(pc);
            flow.JoinPaid(pc);
            Over(60000);
            link.Online = false;
            Over(30000);
            link.Online = true;
            Over(30000);
            After(600000);
            Over(50000);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT }), "170 s of the page's own time");
            NothingPaidOrJoined();
            link.Listed.Add(Room("444444"));
            After(400);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT, OVER, "fee:20" }));
            NothingPaidOrJoined();

            link.Listed.Clear();                               // (he goes again, while the question is open)
            view.LastOk();
            Over(60000);
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo(WAIT));
            NothingPaidOrJoined();
            link.Listed.Add(Room("444444"));
            Over(2000);
            Assert.That(server.Calls, Is.EqualTo(new[] { "pay:t1" }), "once");
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444::card" }));
        }

        /// <summary>A paid room's first START puts every player's fee into the match: it does not go while one of them is in another app (the
        /// server is not asked), and goes once he is back. The same START sent again takes no fee, so it asks for nobody.</summary>
        [Test]
        public void A_Paid_Room_Does_Not_Start_Without_A_Player_Who_Is_Away()
        {
            link.RoomCode = "444444";
            link.InRoomNow = link.Leader = true;
            server.PaidNow = server.RoomPaidNow = new GDict { ["tid"] = "t1", ["code"] = "444444", ["role"] = "host", ["fee"] = 20L, ["size"] = 1L };
            link.MembersNow[1]["name"] = "BEN";
            link.MembersNow[1]["away"] = true;
            var said = new List<bool>();
            flow.Start(said.Add);
            Assert.That(view.Log, Is.EqualTo(new[] { "notice:CANNOT START:BEN IS AWAY: WAIT, OR KICK THEM" }));
            Assert.That(server.Calls, Is.Empty, "no fee moved");
            Assert.That((link.Calls.Contains("start"), said[said.Count - 1]), Is.EqualTo((false, false)));
            link.MembersNow[1]["away"] = false;
            flow.Start(said.Add);
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2" }));
            Assert.That(link.Calls, Does.Contain("start"));

            link.MembersNow[1]["away"] = true;
            server.RoomPaidAgainNow = server.RoomPaidNow;
            server.RoomPaidNow = new GDict();
            flow.Start(said.Add);
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2", "start_challenge:2" }), "(his fee is in the match already)");
        }

        /// <summary>CANCEL of the popup that waits (X and back too: it closes): the wait is over without a word, and the host who comes back
        /// later gets nothing.</summary>
        [Test]
        public void Cancel_Ends_The_Wait_For_A_Host()
        {
            flow.JoinPaid(PaidCardOf("444444", 20));
            Over(20000);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT }));
            flow.PageId++;                                     // (RoomsScreen.ClosePopup)
            link.Listed.Add(Room("444444"));
            Over(RoomsFlow.HOST_BACK_MS);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT }));
            NothingPaidOrJoined();
        }

        /// <summary>The host's card comes while it is looked for: JOIN goes on by itself, with what the card says.</summary>
        [Test]
        public void Join_Paid_Goes_On_Once_Its_Hosts_Card_Is_There()
        {
            GDict pc = PaidCardOf("444444", 20);
            server.Open.Add(pc);
            flow.JoinPaid(pc);
            link.Listed.Add(Room("111111", "h9"));
            After(400);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING }), "(another host's card is not his)");
            link.Listed.Add(Room("444444"));
            After(400);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "fee:20" }));
            view.LastOk();
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444::card" }));

            link.Listed.Clear();
            view.Log.Clear();
            flow.JoinPaid(pc);
            link.Listed.Add(Room("444444", pw: true));
            After(400);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "pin:444444:PAID 444444:False" }), "a password: asked");
            link.Listed.Clear();
            view.Log.Clear();
            flow.JoinPaid(pc);
            link.Listed.Add(Room("444444", sv: 2));
            After(400);
            Assert.That(view.Log[1], Does.Contain("MUST UPDATE THE GAME"), "an old host: said, no fee asked");
        }

        /// <summary>A list that has only just begun to listen (an invite's JOIN over the lobby, REFRESH) has no card yet of anybody: the
        /// host is looked for until the list had its LOOK_MS.</summary>
        [Test]
        public void Join_Paid_Right_After_The_List_Began_To_Listen_Waits_For_It()
        {
            link.RoomsListenMs = now - 100;
            flow.JoinInvite(PaidCardOf("444444", 20));
            Assert.That(view.Log, Is.EqualTo(new[] { "page:rooms", LOOKING }));
            After(RoomTexts.LOOK_MS - 101);
            Assert.That(view.Log, Is.EqualTo(new[] { "page:rooms", LOOKING }));
            After(1);
            Assert.That(view.Log, Is.EqualTo(new[] { "page:rooms", LOOKING, WAIT }));
            NothingPaidOrJoined();
        }

        /// <summary>REFRESH, or the relay lost and back, while a host is looked for: the list begins again from nothing, so he is looked for
        /// until it had its LOOK_MS again.</summary>
        [Test]
        public void A_List_That_Begins_Anew_While_A_Host_Is_Looked_For_Gets_Its_Time_Again()
        {
            GDict pc = PaidCardOf("444444", 20);
            flow.JoinPaid(pc);
            After(1000);
            link.RoomsListenMs = now;                          // (every room card comes again from here on)
            After(RoomTexts.LOOK_MS - 1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING }), "still looking");
            link.Listed.Add(Room("444444"));
            After(1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "fee:20" }), "his card came with the others: JOIN goes on");

            link.Listed.Clear();
            view.Log.Clear();
            flow.JoinPaid(pc);
            After(500);
            link.RoomsListenMs = now;
            After(RoomTexts.LOOK_MS - 1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING }));
            After(1);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, WAIT }), "no card of his in the new list either");
            NothingPaidOrJoined();
        }

        /// <summary>This phone itself goes off the relay while it looks: it can not know whether the host is there, so its own line is said
        /// at the end; back in time, the look goes on.</summary>
        [Test]
        public void A_Phone_That_Goes_Offline_While_It_Looks_Says_That_Not_That_The_Host_Is_Gone()
        {
            GDict pc = PaidCardOf("444444", 20);
            flow.JoinPaid(pc);
            After(400);
            link.Online = false;
            After(RoomsFlow.HOST_WAIT_MS);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "note:CONNECTING..." }));
            NothingPaidOrJoined();

            link.Online = true;
            view.Log.Clear();
            flow.JoinPaid(pc);
            After(400);
            link.Online = false;
            After(400);
            link.Online = true;
            link.RoomsListenMs = now;
            link.Listed.Add(Room("444444"));
            After(400);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "fee:20" }));
        }

        /// <summary>JOIN tapped again meanwhile does not begin the look anew; another room asked for, another page or a popup ends it
        /// without a word.</summary>
        [Test]
        public void A_Look_For_A_Host_Is_One_At_A_Time_And_Ends_With_Its_Page()
        {
            GDict pc = PaidCardOf("444444", 20);
            flow.JoinPaid(pc);
            After(1000);
            flow.JoinPaid(pc);
            After(500);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, LOOKING, WAIT }), "from the first tap");

            flow.PageId++;                                     // (CANCEL)
            view.Log.Clear();
            flow.JoinPaid(pc);
            link.Listed.Add(Room("555555", "h5"));
            flow.RoomTapped(Room("555555", "h5"));              // (another room: the server is asked about it)
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:555555::card" }));
            link.Listed.Add(Room("444444"));
            After(5000);
            Assert.That(view.Log, Has.None.StartsWith("fee:"));
            Assert.That(view.Log, Has.None.EqualTo(NO_HOST));

            link.Listed.Clear();
            view.Log.Clear();
            flow.JoinPaid(pc);
            flow.PageId++;                                     // (the player opened another page, or a popup)
            link.Listed.Add(Room("444444"));
            After(400);
            After(5000);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING }));
        }

        /// <summary>A phone that is off the relay itself knows nothing of the host: the line that says so, at once.</summary>
        [Test]
        public void Join_Paid_While_This_Phone_Is_Offline_Says_That()
        {
            link.Online = false;
            flow.JoinPaid(PaidCardOf("444444", 20));
            After(5000);
            Assert.That(view.Log, Is.EqualTo(new[] { "note:CONNECTING..." }));
            NothingPaidOrJoined();
        }

        /// <summary>Rooms hidden because this phone's clock is wrong (the list says so too): that is why the host's card is not there.</summary>
        [Test]
        public void Join_Paid_With_A_Wrong_Clock_Names_The_Clock()
        {
            link.Hidden = 1;
            flow.JoinPaid(PaidCardOf("444444", 20));
            After(RoomsFlow.HOST_WAIT_MS);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "note:" + RoomTexts.ClockText(1) }));
            NothingPaidOrJoined();
        }

        /// <summary>The host went while the ENTRY FEE question was open: the player's yes pays nothing before the host is there again.</summary>
        [Test]
        public void A_Host_Who_Went_While_The_Fee_Was_Asked_Gets_No_Fee()
        {
            GDict pc = PaidRoom("444444", 20);
            flow.JoinPaid(pc);
            Assert.That(view.Log, Is.EqualTo(new[] { "fee:20" }));
            link.Listed.Clear();
            view.LastOk();
            Assert.That(view.Log, Is.EqualTo(new[] { "fee:20", "page:rooms", LOOKING }));
            After(RoomsFlow.HOST_WAIT_MS);
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo(WAIT));
            NothingPaidOrJoined();

            flow.PageId++;                                     // (CANCEL)
            view.LastOk();                                     // (the same yes, his card back a moment later)
            link.Listed.Add(Room("444444"));
            After(400);
            Assert.That(server.Calls, Is.EqualTo(new[] { "pay:t1" }));
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444::card" }));
        }

        /// <summary>A typed ID (and a row of the free list) whose look-up on the server finds a paid room: the same rule, after the
        /// password; the room is joined at its host's card.</summary>
        [Test]
        public void A_Typed_Id_Of_A_Paid_Room_Pays_Only_With_Its_Host_There()
        {
            server.HoldCodes = true;
            flow.JoinPublic("444444", "1234", new GDict(), new GDict());
            server.CodeAsks[0](true, new List<object> { PaidCardOf("444444", 20) });
            After(RoomsFlow.HOST_WAIT_MS);
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, LOOKING, WAIT }));
            NothingPaidOrJoined();

            flow.PageId++;                                     // (CANCEL)
            view.Log.Clear();
            flow.JoinPublic("444444", "1234", new GDict(), new GDict());
            link.Listed.Add(Room("444444", sv: 2));
            server.CodeAsks[1](true, new List<object> { PaidCardOf("444444", 20) });
            Assert.That(view.Log[1], Does.Contain("MUST UPDATE THE GAME"), "an old host: no fee");
            NothingPaidOrJoined();

            link.Listed[0] = Room("444444");
            view.Log.Clear();
            flow.JoinPublic("444444", "1234", new GDict(), new GDict());
            server.CodeAsks[2](true, new List<object> { PaidCardOf("444444", 20) });
            Assert.That(view.Log, Is.EqualTo(new[] { LOOKING, "fee:20" }));
            view.LastOk();
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444:1234:card" }));
        }

        /// <summary>No fee moves for a room whose fee this phone paid already, nor is a player who sits in the room asked for its host's
        /// card: both go on as before.</summary>
        [Test]
        public void A_Fee_Paid_Already_And_A_Room_Joined_Already_Need_No_Card()
        {
            GDict pc = PaidCardOf("444444", 20);
            server.PaidNow = new GDict { ["tid"] = "t1" };
            flow.JoinPaid(pc);
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444::-" }));
            Assert.That(server.Calls, Is.Empty);
            server.PaidNow = new GDict();
            view.Log.Clear();
            flow.PayInRoom(pc);
            Assert.That(view.Log, Is.EqualTo(new[] { "fee:20" }));
            view.LastOk();
            Assert.That(server.Calls, Is.EqualTo(new[] { "pay:t1" }));
        }

        [Test]
        public void Join_Paid_Not_Enough_Coins_Asks_For_Coins_First()
        {
            server.Total = 5;
            flow.JoinPaid(PaidRoom("444444", 20));
            Assert.That(view.Log, Is.EqualTo(new[] { "notenough:20" }));
            Assert.That(server.Calls, Is.Empty);
        }

        [Test]
        public void Join_Paid_Full_Closed_And_Old_Host()
        {
            flow.JoinPaid(PaidCardOf("444444", 20, paid: 2));
            Assert.That(view.Log[0], Is.EqualTo("note:ROOM 444444 IS FULL"));
            server.Closed = "MAINTENANCE";
            flow.JoinPaid(PaidCardOf("444444", 20));
            Assert.That(view.Log[1], Is.EqualTo("closed"));
            server.Closed = "";
            link.Listed.Add(Room("444444", sv: 2));
            flow.JoinPaid(PaidCardOf("444444", 20));
            Assert.That(view.Log[2], Does.Contain("MUST UPDATE THE GAME"), "no fee is taken for an old host's room");
        }

        [Test]
        public void Join_Paid_A_Password_Is_Asked_Before_The_Fee()
        {
            GDict pc = PaidRoom("444444", 20);
            pc["pw"] = true;
            flow.JoinPaid(pc);
            Assert.That(view.Log, Is.EqualTo(new[] { "pin:444444:PAID 444444:False" }));
        }

        [Test]
        public void A_Fee_The_Server_Refuses_Joins_No_Room()
        {
            GDict pc = PaidRoom("444444", 20);
            server.NextJoin = new ServerReply { Ok = false, Err = "coins" };
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(link.Calls, Is.Empty, "no room joined");
            Assert.That(view.Log, Does.Contain("notenough:0"));
        }

        /// <summary>[sp-coins] The paid rooms across apps (not in Godot: Tools/ported_from/unity_only.txt): the server's no to a paid
        /// room of the other version of the game (409 "other_app", ServerApi.OTHER_APP) is a PAID CHALLENGE popup with its own
        /// words, over the page that asked too (its status line says it under the popup); no room is joined. Another no on the open
        /// page stays on its status line alone.</summary>
        [Test]
        public void A_Paid_Room_Of_The_Other_App_Is_Said_In_A_Popup_Even_On_The_Page()
        {
            GDict pc = PaidRoom("444444", 20);
            server.NextJoin = new ServerReply { Ok = false, Err = ServerApi.OTHER_APP, Code = 409 };
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(server.Calls, Does.Contain("pay:t1"));
            Assert.That(flow.Page, Is.EqualTo("rooms"), "(the page that asked is open)");
            Assert.That(view.Log, Does.Contain("note:" + ServerApi.OTHER_APP_TEXT), "its status line");
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo("notice:PAID CHALLENGE:" + ServerApi.OTHER_APP_TEXT), "and a popup over it");
            Assert.That(ServerApi.ErrText(ServerApi.OTHER_APP), Is.EqualTo(ServerApi.OTHER_APP_TEXT));
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined");

            view.Log.Clear();
            server.NextJoin = new ServerReply { Ok = false, Err = "full", Code = 409 };
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(view.Log, Does.Contain("note:" + ServerApi.ErrText("full")));
            Assert.That(view.Log, Has.None.StartsWith("notice:"), "another no: the status line alone, as Godot's _paid_error");

            view.Log.Clear();
            flow.PaidError(ServerApi.OTHER_APP, "room");         // (asked from the other page: the notice alone)
            Assert.That(view.Log, Is.EqualTo(new[] { "notice:PAID CHALLENGE:" + ServerApi.OTHER_APP_TEXT }));
        }

        static ServerReply Refused(int code, string err, params object[] more)
        {
            var data = new GDict { ["ok"] = false, ["err"] = err };
            for (int i = 0; i + 1 < more.Length; i += 2)
                data[(string)more[i]] = more[i + 1];
            return new ServerReply { Ok = false, Err = err, Code = code, Data = data };
        }

        /// <summary>The server's answers Godot has no words for (Tools/ported_from/gap_money.txt): each says on the page what it is,
        /// with what the answer adds (until when a ban goes, which team size is off); none is SERVER NOT REACHABLE, none closes the
        /// paid rooms for it, and the call is not made again by itself. (403 "adult" asks a question instead: AdultRoomsTests.)</summary>
        [Test]
        public void Every_No_To_A_Paid_Room_Says_What_It_Is()
        {
            GDict pc = PaidRoom("444444", 20);
            void Pay(ServerReply no, string words)
            {
                view.Log.Clear();
                server.Calls.Clear();
                server.NextJoin = no;
                flow.JoinPaid(pc);
                view.LastOk();
                Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo("note:" + words), no.Err);
                Assert.That(server.Calls.FindAll(c => c == "pay:t1").Count, Is.EqualTo(1), "asked once: " + no.Err);
                Assert.That(link.Calls, Is.Empty, "no room joined");
            }

            Pay(Refused(403, "kicked"), "THE HOST REMOVED YOU FROM THIS ROOM");
            Pay(Refused(403, "banned", "until", 1766491200L, "level", 1L), "YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES UNTIL 23 DEC 2025  ·  17:30 IST.");
            Pay(Refused(409, "clock"), "THIS PHONE'S DATE AND TIME ARE WRONG: SET THEM TO AUTOMATIC, THEN TRY AGAIN");
            Pay(Refused(403, "integrity"), "INSTALL THE GAME FROM ITS OFFICIAL PAGE: THIS COPY CANNOT PLAY ONLINE");
            Pay(Refused(429, "slow", "what", "paid_rooms"), "TOO MANY PAID ROOMS TODAY: TRY AGAIN TOMORROW");
            Pay(Refused(418, "weird", "msg", "The kettle is on."), "THE KETTLE IS ON.");
            Pay(Refused(418, "weird"), ServerApi.NO_ANSWER);
        }

        [Test]
        public void Create_Paid_A_Size_Not_Offered_Or_Too_Many_Rooms_Stays_On_The_Form()
        {
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            foreach (KeyValuePair<ServerReply, string> no in new[]
                     {
                         new KeyValuePair<ServerReply, string>(Refused(403, "off", "what", "paid_size"), "THIS ROOM SIZE IS NOT OFFERED RIGHT NOW: PICK ANOTHER ONE"),
                         new KeyValuePair<ServerReply, string>(Refused(429, "slow", "what", "paid_rooms"), "TOO MANY PAID ROOMS TODAY: TRY AGAIN TOMORROW"),
                     })
            {
                view.Log.Clear();
                server.Calls.Clear();
                server.NextCreate = no.Key;
                flow.CreateRoom();
                Assert.That(server.Calls, Is.EqualTo(new[] { "create:654321:20" }), "asked once");
                Assert.That(view.Log, Is.EqualTo(new[] { "note:CREATING THE PAID ROOM...", "note:" + no.Value }), "the form stays, with why");
                Assert.That(flow.Draft.Creating, Is.False);
                Assert.That(link.Calls, Is.Empty, "no room opens");
            }
        }

        /// <summary>403 "integrity" (the server takes no paid room from this copy of the game, before any coin moves): each page says so on
        /// its status line, no room opens or is joined, and both can be used again at once.</summary>
        [Test]
        public void A_No_To_This_Copy_Of_The_Game_Is_Said_On_Both_Pages_And_They_Go_On()
        {
            const string WORDS = "note:INSTALL THE GAME FROM ITS OFFICIAL PAGE: THIS COPY CANNOT PLAY ONLINE";
            GDict pc = PaidRoom("444444", 20);
            server.NextJoin = Refused(403, "integrity");
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo(WORDS), "the list");
            Assert.That(flow.Page, Is.EqualTo("rooms"));
            Assert.That(link.Calls, Is.Empty, "no room joined");
            server.NextJoin = new ServerReply { Ok = true };
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444::card" }), "its JOIN again, taken now");

            link.Calls.Clear();
            view.Log.Clear();
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            server.NextCreate = Refused(403, "integrity");
            flow.CreateRoom();
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo(WORDS), "the form");
            Assert.That(flow.Page, Is.EqualTo("room"), "it stays open");
            Assert.That(flow.Draft.Creating, Is.False, "CREATE ROOM can be tapped again");
            Assert.That(link.Calls, Is.Empty, "no room opens");
            server.NextCreate = new ServerReply { Ok = true };
            flow.CreateRoom();
            Assert.That(link.Calls, Is.EqualTo(new[] { "open::654321:1:True:ANNA'S ROOM" }), "taken now: the room opens");
        }

        /// <summary>403 "update" (this build must update before it plays paid rooms): the lobby's UPDATE NEEDED, whose button leads to
        /// the update; the page under it says so too.</summary>
        [Test]
        public void A_Build_Too_Old_For_Paid_Rooms_Is_Shown_Update_Needed()
        {
            int updates = 0;
            flow = new RoomsFlow(link, server, new RoomsEnv { Ticks = () => 1000000, PlayerName = () => "ANNA", ShowUpdateNeeded = () => updates++ }, view);
            GDict pc = PaidRoom("444444", 20);
            server.NextJoin = Refused(403, "update", "what", "paid", "msg", "Update the game to play paid rooms.", "update_url", "");
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(updates, Is.EqualTo(1));
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo("note:UPDATE THE GAME TO PLAY PAID ROOMS"));
            Assert.That(view.Log, Has.None.StartsWith("notice:"));
            Assert.That(link.Calls, Is.Empty);
        }

        /// <summary>START while the match server is off (503 "match_off": nothing was taken): CANNOT START and why; the room stays as it
        /// is and START can be tapped again.</summary>
        [Test]
        public void Start_While_The_Match_Server_Is_Off_Keeps_The_Room()
        {
            server.RoomPaidNow = PaidCardOf("444444", 20);
            server.PaidNow = server.RoomPaidNow;
            server.NextStart = Refused(503, "match_off");
            var said = new List<bool>();
            flow.Start(said.Add);
            Assert.That(view.Log, Is.EqualTo(new[] { "notice:CANNOT START:WHY match_off" }), "(ServerApi.ErrWhy's words)");
            Assert.That(server.WhyData, Is.SameAs(server.NextStart.Data), "asked with the whole answer");
            Assert.That(said, Is.EqualTo(new[] { true, false }), "STARTING..., then START again");
            Assert.That(link.Calls, Has.None.EqualTo("start"), "no match begins");
            Assert.That(link.Calls, Has.None.EqualTo("close"), "the room stays open");
        }

        /// <summary>lobby_friends.gd _paid_error ("and not RoomPage.asking(self)"): while the page asks something (LEAVE THIS ROOM?, ROOM
        /// PASSWORD) its status line is under the popup and its words end with it: the server's no to a fee is a PAID CHALLENGE
        /// notice then.</summary>
        [Test]
        public void A_Fee_Refused_While_The_Page_Asks_Something_Is_A_Notice()
        {
            view.Asking = true;
            flow.PaidError("busy", flow.Page);
            Assert.That(view.Log, Is.EqualTo(new[] { "notice:PAID CHALLENGE:" + ServerApi.ErrText("busy") }));
            view.Log.Clear();
            view.Asking = false;
            flow.PaidError("busy", flow.Page);
            Assert.That(view.Log, Is.EqualTo(new[] { "note:" + ServerApi.ErrText("busy") }), "nothing asked: its status line");
        }

        /// <summary>Review round 3, R3 (lobby_friends.gd _create_paid and _pay_entry: "if not is_instance_valid(lobby) or not
        /// lobby.is_inside_tree(): return"): the server's answer to a paid room made or an entry fee paid that comes after the
        /// lobby went (RoomsEnv.Alive false) does nothing: no room opens or is joined, no page, note or notice; the create guard
        /// is let go.</summary>
        [Test]
        public void A_Paid_Answer_After_The_Lobby_Went_Does_Nothing()
        {
            bool alive = true;
            flow = new RoomsFlow(link, server, new RoomsEnv { Ticks = () => 1000000, PlayerName = () => "ANNA", Alive = () => alive }, view);
            server.Defer = true;
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            foreach (string err in new[] { "", "bad", "busy" })
            {
                // (each its own CREATE ROOM: answered ok, a fee no longer taken (_fee_gone), another no (_paid_error))
                server.NextCreate = err == "" ? new ServerReply { Ok = true } : new ServerReply { Ok = false, Err = err };
                flow.Draft.Creating = false;
                flow.CreateRoom();
            }
            Assert.That(server.Calls, Is.EqualTo(new[] { "create:654321:20", "create:654321:20", "create:654321:20" }));
            Assert.That(server.Pending.Count, Is.EqualTo(3), "(three answers on their way)");
            Assert.That(flow.Draft.Creating, Is.True);
            alive = false;                                     // (the lobby went: START of a quick match, the scene unloaded)
            view.Log.Clear();
            server.PaidNow = new GDict { ["tid"] = "tNEW" };
            foreach (Action<ServerReply> answer in server.Pending.ToArray())
                answer(null);
            Assert.That(link.Calls, Is.Empty, "no room opens");
            Assert.That(link.RoomTid, Is.EqualTo(""));
            Assert.That(view.Log, Is.Empty, "no page, note or notice (no _fee_gone, no _paid_error)");
            Assert.That(flow.Draft.Creating, Is.False, "the create guard let go");

            alive = true;
            server.Pending.Clear();
            GDict pc = PaidRoom("444444", 20);
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(server.Calls, Does.Contain("pay:t1"));
            server.NextJoin = new ServerReply { Ok = false, Err = "busy" };
            flow.JoinPaid(pc);
            view.LastOk();
            Assert.That(server.Pending.Count, Is.EqualTo(2));
            alive = false;
            view.Log.Clear();
            foreach (Action<ServerReply> answer in server.Pending.ToArray())
                answer(null);
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined (the fee comes back by itself)");
            Assert.That(view.Log, Is.Empty, "no page, note or notice");
        }

        [Test]
        public void A_Look_Up_That_Came_After_The_Player_Went_Elsewhere_Is_Dropped()
        {
            server.HoldCodes = true;
            link.Listed.Add(Room("555555"));
            flow.RoomTapped(Room("555555"));
            Assert.That(server.Calls, Does.Contain("fetch_code:555555"));
            flow.Page = "room";
            flow.PageId++;                                     // (the player opened another page)
            server.CodeAsks[0](true, new List<object>());
            Assert.That(link.Calls, Is.Empty, "nothing is joined");
        }

        // ---------------------------------------------------------------- creating

        [Test]
        public void Create_Free_Opens_The_Room_And_Lets_The_Password_Go()
        {
            flow.Draft.Pin = "1234";
            flow.Draft.Name = "";
            flow.CreateRoom();
            Assert.That(link.Calls, Is.EqualTo(new[] { "open:1234::1:True:ANNA'S ROOM" }));
            Assert.That(flow.Draft.Pin, Is.EqualTo(""));
            Assert.That(view.Log, Does.Contain("page:room"));
        }

        [Test]
        public void Create_Paid_Makes_The_Challenge_First_Then_Opens_With_Its_Id()
        {
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            server.Defer = true;
            flow.CreateRoom();
            Assert.That(link.Calls, Is.Empty, "the room is not open before the server made the challenge");
            Assert.That(server.Calls, Is.EqualTo(new[] { "create:654321:20" }));
            Assert.That(view.Log, Does.Contain("note:CREATING THE PAID ROOM..."));
            flow.CreateRoom();                                 // (a second tap: no second challenge)
            Assert.That(server.Calls.Count, Is.EqualTo(1));
            server.PaidNow = new GDict { ["tid"] = "tNEW" };
            server.Pending[0](null);
            Assert.That(link.Calls, Is.EqualTo(new[] { "open::654321:1:True:ANNA'S ROOM" }));
            Assert.That(link.RoomTid, Is.EqualTo("tNEW"));
            Assert.That(flow.Draft.Creating, Is.False);
        }

        [Test]
        public void Create_Paid_Short_Of_Coins_Is_Not_Enough_Coins_And_Nothing_Is_Made()
        {
            flow.CreatePage(true);
            flow.Draft.SetFee(50);
            server.Total = 10;
            flow.CreateRoom();
            Assert.That(view.Log, Does.Contain("notenough:50"));
            Assert.That(server.Calls, Is.Empty);
            Assert.That(link.Calls, Is.Empty);
        }

        [Test]
        public void Create_Paid_A_Fee_No_Longer_Offered_Takes_The_Servers_Pick()
        {
            flow.CreatePage(true);
            flow.Draft.Fee = 25;
            flow.CreateRoom();
            Assert.That(flow.Draft.Fee, Is.EqualTo(10L));
            Assert.That(view.Log, Does.Contain("note:THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN"));
            Assert.That(server.Calls, Is.Empty);
        }

        /// <summary>A PAID room's form opens on a team size the server offers (cfg.paid_sizes): the draft's own while it is one, else the
        /// smallest; a free room's form keeps every size.</summary>
        [Test]
        public void The_Paid_Form_Opens_On_A_Size_That_Is_Offered()
        {
            flow.Draft.SetSize(4);
            server.SizeList = new List<object> { 1L, 2L };
            flow.CreatePage(false);
            Assert.That(flow.Draft.Size, Is.EqualTo(4), "a free room: as it was");
            flow.CreatePage(true);
            Assert.That(flow.Draft.Size, Is.EqualTo(1));
            flow.Draft.SetSize(2);
            flow.CreatePage(true);
            Assert.That(flow.Draft.Size, Is.EqualTo(2), "offered: kept");
        }

        [Test]
        public void Create_Paid_The_Server_Says_Bad_And_Other_Answers()
        {
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            server.NextCreate = new ServerReply { Ok = false, Err = "bad" };
            flow.CreateRoom();
            Assert.That(view.Log, Does.Contain("note:THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN"));
            Assert.That(link.Calls, Is.Empty);
            Assert.That(flow.Draft.Creating, Is.False);
            server.NextCreate = new ServerReply { Ok = false, Err = "maintenance" };
            flow.CreateRoom();
            Assert.That(view.Log, Does.Contain("closed"));
            Assert.That(link.Calls, Is.Empty);
        }

        [Test]
        public void Create_Paid_Keeps_A_Room_The_Player_Went_Into_Meanwhile()
        {
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            server.Defer = true;
            flow.CreateRoom();
            link.JoinState = "in";
            server.Pending[0](null);
            Assert.That(link.Calls, Is.Empty, "the fee comes back by itself");
        }

        [Test]
        public void Create_Paid_Pages_Closed_Say_So()
        {
            server.Closed = "SWITCHED OFF";
            flow.CreatePage(true);
            Assert.That(view.Log, Is.EqualTo(new[] { "closed" }));
        }

        [Test]
        public void Create_A_Group_Is_Asked_First_Then_The_Fee_Checks()
        {
            link.Group = true;
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            flow.CreateRoom();
            Assert.That(view.Log, Is.EqualTo(new[] { "page:room", "leavegroup:False" }));
            Assert.That(server.Calls, Is.Empty);
            view.LastThen();
            Assert.That(server.Calls, Is.EqualTo(new[] { "create:654321:20" }));
        }

        // ---------------------------------------------------------------- W03: the paid rooms hidden

        /// <summary>W03 (hidden, not greyed): while the paid rooms are hidden (IRoomsServer.PaidShown false) no paid step runs: an
        /// invite's JOIN, a paid card's JOIN (short of coins too) and a paid room's TAP TO PAY ask no ENTRY FEE and no NOT ENOUGH
        /// COINS: the free list opens; CREATE PAID gives the free room's form; nothing is asked of the server or paid.</summary>
        [Test]
        public void While_The_Paid_Rooms_Are_Hidden_No_Paid_Step_Runs()
        {
            server.PaidOn = false;
            GDict pc = PaidCardOf("444444", 20);
            server.Open.Add(pc);
            flow.RoomsPaid = true;
            flow.JoinInvite(pc);
            Assert.That(flow.RoomsPaid, Is.False, "the free list, on its CUSTOM ROOM tab");
            Assert.That(view.Log, Is.EqualTo(new[] { "page:rooms" }));
            flow.JoinPaid(pc);
            flow.PayInRoom(pc);
            server.Total = 5;
            flow.JoinPaid(PaidCardOf("555555", 20));
            Assert.That(view.Log, Is.EqualTo(new[] { "page:rooms", "page:rooms", "page:rooms" }), "no fee, no NOT ENOUGH COINS, no notice");
            flow.CreatePage(true);
            Assert.That(flow.Draft.Paid, Is.False, "the free room's form");
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo("page:room"));
            Assert.That(server.Calls, Is.Empty, "nothing asked of the server, nothing paid");
            Assert.That(link.Calls, Is.Empty, "no room joined");
        }

        /// <summary>W03: while the paid rooms are hidden a room is joined as a free one: no look-up of its paid challenge (LOOKING AT
        /// ROOM...), no ENTRY FEE, even when the server listed a paid card for it; with the paid rooms shown the fee is asked.</summary>
        [Test]
        public void While_The_Paid_Rooms_Are_Hidden_A_Room_Is_Joined_As_A_Free_One()
        {
            server.PaidOn = false;
            server.Open.Add(PaidCardOf("444444", 20));
            link.Listed.Add(Room("444444"));
            flow.JoinById("444444");
            Assert.That(server.Calls, Is.Empty, "no paid look-up");
            Assert.That(view.Log, Has.None.StartsWith("fee:"), "no ENTRY FEE");
            Assert.That(view.Log, Has.None.StartsWith("note:LOOKING AT ROOM"), "no LOOKING AT ROOM...");
            Assert.That(link.Calls, Is.EqualTo(new[] { "join:444444::card" }));
            Assert.That(view.Log[view.Log.Count - 1], Is.EqualTo("page:room"));
            server.PaidOn = true;
            link.Calls.Clear();
            view.Log.Clear();
            flow.JoinPublic("444444", "", Room("444444"), new GDict(), true);
            Assert.That(view.Log, Is.EqualTo(new[] { "fee:20" }), "shown: the room's ENTRY FEE is asked first");
            Assert.That(link.Calls, Is.Empty);
        }

        /// <summary>W03: CREATE PAID pressed on a paid form after the paid rooms went hidden makes no challenge: the free list.</summary>
        [Test]
        public void A_Paid_Form_Left_Open_When_The_Paid_Rooms_Went_Hidden_Makes_No_Challenge()
        {
            flow.CreatePage(true);
            flow.Draft.SetFee(20);
            server.PaidOn = false;
            flow.CreateRoom();
            Assert.That(server.Calls, Is.Empty);
            Assert.That(link.Calls, Is.Empty);
            Assert.That(view.Log, Is.EqualTo(new[] { "page:room", "page:rooms" }));
            Assert.That(flow.RoomsPaid, Is.False);
        }

        // ---------------------------------------------------------------- START

        [Test]
        public void Start_A_Free_Room_Calls_The_Hook_Only()
        {
            var states = new List<bool>();
            flow.Start(states.Add);
            Assert.That(link.Calls, Is.EqualTo(new[] { "start" }));
            Assert.That(server.Calls, Is.Empty);
            Assert.That(states, Is.EqualTo(new[] { true }));
            link.StartAnswer = "A PLAYER IS JOINING";
            states.Clear();
            flow.Start(states.Add);
            Assert.That(view.Log, Does.Contain("notice:CANNOT START:A PLAYER IS JOINING"));
            Assert.That(states, Is.EqualTo(new[] { false }));
        }

        [Test]
        public void Start_A_Paid_Room_Sends_The_Roster_First_And_Starts_Only_When_Taken()
        {
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host" };
            server.PaidNow = new GDict { ["fee"] = 20L };
            server.NextStart = new ServerReply { Ok = false, Err = "unpaid", Data = new GDict { ["ids"] = new List<object> { "you" } } };
            flow.Start(_ => { });
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2" }));
            Assert.That(link.Calls, Is.Empty, "the match does not start");
            Assert.That(view.Log[0], Does.StartWith("notice:CANNOT START:WHY unpaid: "));
            Assert.That(view.Log[0], Does.Contain("THEY PAY THE ENTRY FEE"));
            view.Log.Clear();
            server.NextStart = new ServerReply { Ok = false, Err = "coins" };
            flow.Start(_ => { });
            Assert.That(view.Log[0], Is.EqualTo("notice:CANNOT START:YOU NEED 20 COINS TO START THIS MATCH: ADD COINS ON THE COINS PAGE, THEN START. THE ROOM STAYS OPEN."));
            server.NextStart = new ServerReply { Ok = true };
            flow.Start(_ => { });
            Assert.That(link.Calls, Is.EqualTo(new[] { "start" }));
        }

        [Test]
        public void Start_Refused_After_The_Paid_Start_Gives_START_Back_And_Sends_The_Start_Again()
        {
            // G1, the paid guard: /start took the roster but the room's start was refused: START comes back (the room page's
            // OnStart enables it on starting(false)); the challenge is started now (ServerApi.RoomPaid: none, RoomPaidAgain: this
            // one), so START again sends /start again as Godot's paid_start_first does: the same players, nothing taken twice
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host" };
            server.PaidNow = new GDict { ["fee"] = 20L };
            link.StartAnswer = "A PLAYER IS JOINING";
            var states = new List<bool>();
            flow.Start(states.Add);
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2" }));
            Assert.That(states, Is.EqualTo(new[] { true, false }), "STARTING, then START again");
            Assert.That(view.Log, Does.Contain("notice:CANNOT START:A PLAYER IS JOINING"));
            server.RoomPaidAgainNow = server.RoomPaidNow;
            server.RoomPaidNow = new GDict();
            server.PaidNow = new GDict { ["fee"] = 20L, ["started"] = true };
            link.StartAnswer = "";
            states.Clear();
            flow.Start(states.Add);
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2", "start_challenge:2" }), "/start again first");
            Assert.That(link.Calls, Is.EqualTo(new[] { "start", "start" }));
            Assert.That(states, Is.EqualTo(new[] { true, true }), "STARTING while the server answers, then the match's start");
        }

        [Test]
        public void Start_Again_With_Other_Players_Says_Why_They_Cannot_Play()
        {
            server.RoomPaidAgainNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host", ["started"] = true };
            server.PaidNow = server.RoomPaidAgainNow;
            server.NextStart = new ServerReply { Ok = false, Err = "state", Code = 409 };
            var states = new List<bool>();
            flow.Start(states.Add);
            Assert.That(link.Calls, Is.Empty, "no match with players who have no place in it");
            Assert.That(states, Is.EqualTo(new[] { true, false }), "START comes back");
            Assert.That(view.Log, Is.EqualTo(new[] { "notice:CANNOT START:ONLY THE PLAYERS OF THE FIRST START CAN PLAY THIS PAID MATCH, AND ITS TIME MAY BE OVER: "
                + "LEAVE THE ROOM. IF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF." }));
            // the first START's own refusal keeps its words
            view.Log.Clear();
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host" };
            server.PaidNow = server.RoomPaidNow;
            flow.Start(_ => { });
            Assert.That(view.Log, Is.EqualTo(new[] { "notice:CANNOT START:WHY state" }));
        }

        /// The host closes the room while /start is on its way: its answer, whatever it is, starts nothing and says nothing (he sees the
        /// rooms' list; a match that has begun brings its seat: ServerApi.TakeBack).
        [TestCase(true)]
        [TestCase(false)]
        public void Start_Answered_After_The_Room_Was_Closed_Says_Nothing(bool taken)
        {
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host" };
            server.PaidNow = server.RoomPaidNow;
            server.NextStart = new ServerReply { Ok = taken, Err = taken ? "" : "unpaid" };
            server.Defer = true;
            link.StartAnswer = "ONLY THE HOST CAN START";       // (the room's own word, once it is closed)
            var states = new List<bool>();
            flow.Start(states.Add);
            Assert.That(states, Is.EqualTo(new[] { true }), "STARTING while the server answers");
            server.RoomPaidNow = new GDict();
            server.PaidNow = new GDict();
            server.Pending[0](null);
            Assert.That(view.Log, Is.Empty);
            Assert.That(link.Calls, Is.Empty, "no match is started");
            Assert.That(states, Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void Start_A_Paid_Room_Refused_Before_The_Fees_Move()
        {
            // [sp-e2e] R2-2: a START that cannot go (here a player of the Godot game) sends no /start: no fee moves
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host" };
            server.PaidNow = new GDict { ["fee"] = 20L };
            link.StartWhy = "LEADA PLAYS ANOTHER VERSION";
            var states = new List<bool>();
            flow.Start(states.Add);
            Assert.That(server.Calls, Is.Empty, "no /start: no fee moves");
            Assert.That(link.Calls, Is.Empty, "the match does not start");
            Assert.That(states, Is.EqualTo(new[] { false }));
            Assert.That(view.Log, Does.Contain("notice:CANNOT START:LEADA PLAYS ANOTHER VERSION"));
            link.StartWhy = "";
            states.Clear();
            flow.Start(states.Add);
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2" }), "nothing refused: the roster goes first, as ever");
            Assert.That(link.Calls, Is.EqualTo(new[] { "start" }));
            Assert.That(states, Is.EqualTo(new[] { true, true }), "STARTING while the server answers, then the match's start");
        }
    }
}
