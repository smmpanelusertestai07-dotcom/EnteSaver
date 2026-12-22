// rooms-search lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyRoomStartTests.cs (EditMode, WolfArena.UI.Tests).
// A free CUSTOM ROOM's START on two online phones: each a whole Cloud on the relay in memory (Net.Protocol's MemRelay
// through ChallengePhones) with its own lobby search side (LobbyOnline on a fake lobby), whose tickets ask one stand-in
// for the match server (RoomDesk: its custom rooms as server/src/match.js and the matchmaker keep them: "new", a code's
// asks with their sides, the owner's START, {leave}, "code" once the room is gone, the seat at a player's next ask, 2 s
// apart). LEADA (A) hosts, JOINB (B) joins by the room's ID; A's START as the room screens send it (Cloud.RoomStartWith
// with LobbyOnline.TicketStart):
//   seated       SOLO and DUO: both lobbies load the one match, no notice on either, not when A's seat comes first and its
//                room closes under B
//   not seated   a second START after one nobody answered, B's phone away in the background, B gone or KICKed after the
//                START, A closing its room or its phone gone right after the START: each ends in a clear state, with the
//                Godot game's words where it has any, and nobody is taken into a match of a room it left
// Nothing here talks to a network (the same rooms on the real servers: LobbyTwoPhonesStackTests).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyRoomStartTests
    {
        /// The match server's custom rooms for the phones' tickets (the file's head).
        sealed class RoomDesk
        {
            const long RETRY_MS = 2000;
            const double SILENT_S = 10.0;           // a member that asked no more this long is out (an owner's room goes)

            sealed class Ask
            {
                public string Who;
                public GDict Body;
                public Action<ServerReply> Done;
            }

            readonly List<Ask> asks = new List<Ask>();
            readonly Dictionary<string, long> members = new Dictionary<string, long>(StringComparer.Ordinal);
            readonly Dictionary<string, double> heard = new Dictionary<string, double>(StringComparer.Ordinal);
            readonly HashSet<string> seats = new HashSet<string>(StringComparer.Ordinal);
            string owner = "";
            double now;
            int made, qs;

            public string Code = "";
            /// The phone whose asks wait for their answers ("" none): a slow line.
            public string Held = "";
            /// The owner's START is taken, but its answer waits (a slow line): the players have their seats first.
            public bool StartHeld;
            Ask started;
            /// The paid challenge whose roster has its seats ("" none).
            public string Paid = "";
            /// Every ask as "<who> <what>": "A new", "B 100001", "A start", "B leave".
            public readonly List<string> Said = new List<string>();

            public MatchSearch NewSearch(string who) => new MatchSearch(
                (body, done) => asks.Add(new Ask { Who = who, Body = body, Done = done }),
                () => "q" + (++qs).ToString(CultureInfo.InvariantCulture));

            public void Step(double dt)
            {
                now += dt;
                foreach (string who in new List<string>(members.Keys))
                    if (now - heard[who] > SILENT_S)
                        Out(who);
                if (started != null && !StartHeld)
                {
                    Ask s = started;
                    started = null;
                    Seat(s);
                }
                Ask[] mine = asks.ToArray();
                asks.Clear();
                foreach (Ask a in mine)
                {
                    if (a.Who == Held)
                        asks.Add(a);
                    else
                        Answer(a);
                }
            }

            void Out(string who)
            {
                members.Remove(who);
                if (who != owner)
                    return;
                members.Clear();
                owner = "";
                Code = "";
            }

            void Answer(Ask a)
            {
                string code = a.Body.Get("code") as string ?? "";
                if (GV.Truthy(a.Body.Get("leave", false)))
                {
                    Said.Add(a.Who + " leave");
                    Out(a.Who);
                    a.Done(new ServerReply { Ok = true, Data = new GDict() });
                    return;
                }
                bool start = GV.Truthy(a.Body.Get("start", false));
                Said.Add(a.Who + " " + (start ? "start" : code.Length != 0 ? code : a.Body.Get("tid") as string));
                heard[a.Who] = now;
                if (seats.Remove(a.Who) || (Paid.Length != 0 && a.Body.Get("tid") as string == Paid))
                {
                    Seat(a);
                    return;
                }
                if (code == "new")
                {
                    members.Clear();
                    owner = a.Who;
                    Code = (100000 + ++made).ToString(CultureInfo.InvariantCulture);
                    members[a.Who] = 0;
                }
                else if (Code == "" || code != Code)
                {
                    a.Done(new ServerReply { Ok = false, Err = "code", Data = new GDict() });
                    return;
                }
                else
                    members[a.Who] = GV.Int(a.Body.Get("team", 0L));
                if (start && a.Who == owner)
                {
                    if (!(members.ContainsValue(0) && members.ContainsValue(1)))
                    {
                        a.Done(new ServerReply { Ok = false, Err = "sides", Data = new GDict() });
                        return;
                    }
                    foreach (string who in members.Keys)
                        seats.Add(who);
                    members.Clear();
                    owner = "";
                    Code = "";
                    seats.Remove(a.Who);
                    if (StartHeld)
                        started = a;
                    else
                        Seat(a);
                    return;
                }
                var list = new List<object>();
                foreach (KeyValuePair<string, long> m in members)
                    list.Add(new GDict { { "name", m.Key }, { "team", m.Value }, { "owner", m.Key == owner } });
                a.Done(new ServerReply
                {
                    Ok = true,
                    Data = new GDict { { "wait", true }, { "retry_ms", RETRY_MS }, { "code", Code }, { "owner", a.Who == owner }, { "members", list } },
                });
            }

            static void Seat(Ask a) => a.Done(new ServerReply
            {
                Ok = true,
                Data = new GDict
                {
                    { "room", "room_1" }, { "slot", 0L }, { "team", 0L }, { "mode", (long)MatchMode.Solo }, { "url", TicketDesk.SEAT_URL },
                    { "ticket", "payload.mac" },
                },
            });
        }

        MemRelay relay;
        MemRelay.Phone a, b, c;                              // (c: Third's, else null)
        RoomDesk desk;
        FakeLobby lobbyA, lobbyB, lobbyC;
        LobbyOnline onlineA, onlineB, onlineC;
        UiFonts fonts;
        string id = "";                                      // the custom room's ID
        readonly List<string> ended = new List<string>();    // RoomTickets.Ended

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            ChallengePhones.Fresh();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register(SearchGame.Make());
            (relay, a, b) = ChallengePhones.TwoPhones();
            desk = new RoomDesk();
            lobbyA = new FakeLobby();
            lobbyB = new FakeLobby();
            onlineA = new LobbyOnline(() => desk.NewSearch("A"), () => a.C);
            onlineB = new LobbyOnline(() => desk.NewSearch("B"), () => b.C);
            onlineA.Attach(lobbyA);
            onlineB.Attach(lobbyB);
            c = null;
            onlineC = null;
            CodeRelay.ResetForTests();
            CodeRelay.ChallengeTaken += (cloud, who, name) => Assert.Fail("a room's START is no challenge");
            CodeRelay.CodeHeard += (cloud, kind, code, from) =>
            {
                if (!a.Stopped)
                    onlineA.CodeHeard(cloud, kind, code, from);
                if (!b.Stopped)
                    onlineB.CodeHeard(cloud, kind, code, from);
                if (c != null && !c.Stopped)
                    onlineC.CodeHeard(cloud, kind, code, from);
            };
            ended.Clear();
            RoomTickets.Ended += (kind, why) => ended.Add(kind + ": " + why);
        }

        [TearDown]
        public void TearDown()
        {
            ChallengePhones.Forget();
            RoomTickets.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        // one frame as the app runs it: the Clouds (and the relay between them), each lobby's search side, the server
        void Frame(double dt = 0.02)
        {
            relay.Frame(dt);
            if (!a.Stopped)
                onlineA.Process(dt);
            if (!b.Stopped)
                onlineB.Process(dt);
            if (c != null && !c.Stopped)
                onlineC.Process(dt);
            desk.Step(dt);
        }

        void Run(double seconds)
        {
            for (double t = 0; t < seconds; t += 0.02)
                Frame();
        }

        void Until(Func<bool> done, string what, double seconds = 8.0)
        {
            for (double t = 0; t < seconds; t += 0.02)
            {
                Frame();
                if (done())
                    return;
            }
            Assert.Fail(what + " (the asks: " + string.Join(", ", desk.Said) + "; A '" + Notice(lobbyA) + "', B '" + Notice(lobbyB) + "')");
        }

        /// A opens a room of `size` with a password, B joins it by its ID: the host may START.
        void Room(long size, GDict rules = null)
        {
            id = a.C.OpenRoom("4321", rules ?? new GDict(), "", size, false);
            Run(0.2);
            b.C.JoinRoom(id, "4321");
            Until(() => b.C.JoinState == "in" && b.C.InRoom() && a.C.RoomStartWhy() == "" && b.C.Group.Get("members") is List<object> m && m.Count == 2,
                "B in A's room", 12.0);
        }

        /// THIRDC (C) comes into A's room too, on A's side (BLUE: B sits on the other one).
        void Third()
        {
            MemRelay.Phone p = ChallengePhones.Third(relay, a, b);
            lobbyC = new FakeLobby();
            onlineC = new LobbyOnline(() => desk.NewSearch("C"), () => p.C);
            onlineC.Attach(lobbyC);
            c = p;
            c.C.JoinRoom(id, "4321");
            Until(() => c.C.JoinState == "in" && c.C.InRoom() && Members(a) == 3 && Members(c) == 3, "C in A's room", 12.0);
        }

        static int Members(MemRelay.Phone p) => p.C.Group.Get("members") is List<object> m ? m.Count : 0;

        void Start() => Assert.That(a.C.RoomStartWith(onlineA.TicketStart), Is.EqualTo(""), "the host's START");

        /// B's lobby has asked for its place with the room's code.
        void BIn()
        {
            Until(() => onlineB.RoomBusy(), "the room's code reaches B, whose lobby asks with it");
            Run(0.1);
            Assert.That(desk.Said, Does.Contain("B " + onlineB.Room.Code));
        }

        // what a phone reads now: its lobby's notice, else its room's (RoomsHost shows it: CUSTOM ROOM)
        static string Notice(FakeLobby l) => l.Dialogs.Modal == null ? "" : l.Dialogs.Modal.Q<Label>("Title")?.text + ": " + l.Find("NoticeText")?.text;

        void NobodyReadsAnything()
        {
            Assert.That(Notice(lobbyA) + a.C.RoomNotice, Is.EqualTo(""), "nothing on the host's phone");
            Assert.That(Notice(lobbyB) + b.C.RoomNotice, Is.EqualTo(""), "nothing on the player's phone");
        }

        // ------------------------------------------------------------------------------------- seated

        [TestCase(1)]
        [TestCase(2)]
        public void AFreeRoomsStartSeatsBothAndNobodyReadsANotice(long size)
        {
            Room(size);
            Start();
            BIn();
            NobodyReadsAnything();
            Assert.That(onlineB.Room.Kind, Is.EqualTo("room"));
            Assert.That(onlineB.Room.Owner, Is.False);
            Assert.That(onlineB.Room.Team, Is.EqualTo(1), "B on its side of the room");
            Assert.That(onlineB.Room.Size, Is.EqualTo((int)size));
            Until(() => lobbyA.Loads.Count > 0, "A's lobby loads the match");
            Until(() => lobbyB.Loads.Count > 0, "B's lobby loads the match");
            NobodyReadsAnything();
            Run(6.0);
            NobodyReadsAnything();
            Assert.That(lobbyA.Loads, Is.EqualTo(new[] { true }));
            Assert.That(lobbyB.Loads, Is.EqualTo(new[] { true }));
            Assert.That(ended, Is.Empty);
            Assert.That(b.C.HeldRoomNotice(), Is.EqualTo(""));
        }

        [Test]
        public void TheHostsSeatComesFirstAndItsRoomCloses_ThePlayerWaitsForItsOwnSeatInSilence()
        {
            Room(2);
            Start();
            BIn();
            desk.Held = "B";
            Until(() => lobbyA.Loads.Count > 0, "A's lobby loads the match");
            Until(() => !b.C.InRoom(), "A closed its room for the match");
            Assert.That(lobbyB.Loads, Is.Empty, "B's own seat is still to come");
            Assert.That(b.C.HeldRoomNotice(), Is.EqualTo("THE HOST CLOSED ROOM " + id));
            NobodyReadsAnything();
            Run(3.0);
            NobodyReadsAnything();                              // (however long its seat takes: the ticket runs)
            desk.Held = "";
            Until(() => lobbyB.Loads.Count > 0, "B's seat");
            Run(2.0);
            NobodyReadsAnything();
        }

        [TestCase(1)]
        [TestCase(2)]
        public void ThePlayersMatchIsItsRoomsAlsoOnceTheHostClosedIt(long size)
        {
            // The usual order: the host has its seat first and closes its room; the player's seat comes after that. Its match
            // card says the room's rounds and the host's name, its results name the sides as the room's page did, and its phone
            // asks at once instead of at its next ask.
            Room(size, new GDict { { "rounds", 3L } });
            var game = Services.Get<GameState>();
            Assert.That(GV.Int(b.C.JoinedRules.Get("rounds", 0L)), Is.EqualTo(3), "the host's roster brought the rules");
            b.Stopped = true;                                   // (B's phone a moment behind: its asks a second after A's)
            Start();
            Run(1.0);
            b.Stopped = false;
            BIn();
            Until(() => lobbyA.Loads.Count > 0, "A's lobby loads the match");
            Assert.That(GV.Int(game.RoomRules.Get("rounds", 0L)), Is.EqualTo(3));
            Assert.That(GV.Str(game.TeamMatch.Get("vs", "")), Is.EqualTo("JOINB"), "one player a side: the card's VS JOINB");
            Assert.That(GV.Int(a.C.RoomAgain.Get("team", -1L)), Is.EqualTo(0));
            game.RoomRules = new GDict();                       // (this test's two phones share one GameState)
            game.TeamMatch = new GDict();
            string closed = null;
            b.C.RoomChanged += () => closed ??= b.C.HeldRoomNotice() + ", " + lobbyB.Loads.Count;
            Until(() => lobbyB.Loads.Count > 0, "B's phone asks for its seat at once (its next ask was a second away)", 0.3);
            Assert.That(closed, Is.EqualTo("THE HOST CLOSED ROOM " + id + ", 0"), "A closed its room for the match before B's own seat came");
            Assert.That(GV.Int(game.RoomRules.Get("rounds", 0L)), Is.EqualTo(3), "FIRST TO 3 on B's card too");
            Assert.That(GV.Str(game.TeamMatch.Get("vs", "")), Is.EqualTo("LEADA"));
            Assert.That(GV.Int(b.C.RoomAgain.Get("team", -1L)), Is.EqualTo(1), "ORANGE, as the room's page said");
            Assert.That(GV.Str(b.C.RoomAgain.Get("code", "")), Is.EqualTo(id), "and BACK TO ROOM");
        }

        [TestCase(1)]
        [TestCase(2)]
        public void ThePlayersSeatComesFirst_TheHostsMatchStillNamesIt(long size)
        {
            // One player a side: the match card's VS is the other player's name, also on a host whose line is slow (its player
            // has left the room for the match by then), which goes into the match as well.
            Room(size);
            Start();
            BIn();
            desk.StartHeld = true;
            Until(() => lobbyB.Loads.Count > 0, "B's lobby loads the match");
            Run(1.0);
            Assert.That(a.C.Group.Get("members") is List<object> m ? m.Count : 0, Is.EqualTo(1), "B left A's room for it");
            NobodyReadsAnything();
            var game = Services.Get<GameState>();
            game.TeamMatch = new GDict();                       // (this test's two phones share one GameState)
            desk.StartHeld = false;
            Until(() => lobbyA.Loads.Count > 0, "A's lobby loads the match");
            Assert.That(GV.Str(game.TeamMatch.Get("vs", "")), Is.EqualTo("JOINB"));
            NobodyReadsAnything();
        }

        [Test]
        public void ASecondStartAfterOneNobodyAnsweredSeatsBoth()
        {
            Room(1);
            onlineB.LobbyGone();                                // (B looks at another screen: no lobby takes the code)
            Start();
            Assert.That(a.C.RoomStartWith(onlineA.TicketStart), Is.EqualTo("A MATCH IS ALREADY STARTING"), "START twice");
            Until(() => lobbyA.Dialogs.Modal != null, "the host waits for its player, then says so", RoomTicket.JOIN_S + 3.0);
            Assert.That(Notice(lobbyA), Is.EqualTo("DUEL CANCELLED: JOINB could not be reached: the duel did not start."));
            Assert.That(ended, Is.EqualTo(new[] { "room: JOINB could not be reached: the duel did not start." }), "START is given back");
            Run(0.5);
            Assert.That(a.C.RoomStarting() || b.C.RoomStarting(), Is.False, "no phone says STARTING...");
            lobbyA.Dialogs.CloseModal();
            onlineB.Attach(lobbyB);
            Start();
            BIn();
            Until(() => lobbyA.Loads.Count > 0 && lobbyB.Loads.Count > 0, "both load the second START's match");
            Assert.That(desk.Said, Does.Contain("B 100002").And.Not.Contain("B 100001"));
            Run(1.0);
            NobodyReadsAnything();
        }

        [Test]
        public void APhoneAwayWhileStartCameIsSeatedOnceItIsBack()
        {
            Room(2);
            b.Stopped = true;                                   // (the app in the background: none of its frames run)
            Start();
            Run(9.0);
            Assert.That(lobbyA.Loads, Is.Empty, "the host waits for its players (JOIN_S)");
            b.Stopped = false;
            Until(() => lobbyA.Loads.Count > 0 && lobbyB.Loads.Count > 0, "both load the match");
            Run(1.0);
            NobodyReadsAnything();
        }

        // ------------------------------------------------------------------------------------- not seated

        [Test]
        public void APlayerWhoLeftAfterTheStartIsNotTakenIntoTheMatch()
        {
            Room(2);
            Start();
            BIn();
            b.C.LeaveJoin();
            Frame();
            Assert.That(onlineB.RoomBusy(), Is.False);
            Run(0.1);
            Assert.That(desk.Said.FindAll(s => s.EndsWith("leave", StringComparison.Ordinal)), Is.EqualTo(new[] { "B leave", "A leave" }),
                "its place on the match server is given up, then the host's room: nobody else is there");
            Until(() => lobbyA.Dialogs.Modal != null || lobbyA.Loads.Count > 0, "the host hears that nobody is there", RoomTicket.JOIN_S + 5.0);
            Assert.That(Notice(lobbyA), Is.EqualTo("CANNOT START: BOTH TEAMS NEED A PLAYER"));
            Run(4.0);
            Assert.That(lobbyB.Loads, Is.Empty);
            Assert.That(Notice(lobbyB) + b.C.RoomNotice, Is.EqualTo(""), "it left by itself: nothing to say");
            Assert.That(a.C.RoomStarting(), Is.False);
            Assert.That(a.C.InRoom(), Is.True, "the room is still open");
        }

        [TestCase(1, false)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        [TestCase(2, true)]
        public void TheOnlyOtherPlayerIsGoneAfterTheStart_TheHostHearsItAtOnce(long size, bool kicked)
        {
            // (_multi_member_left with everyone gone: the match is over then, not JOIN_TIMEOUT_MS later)
            Room(size);
            Start();
            BIn();
            if (kicked)
                a.C.KickFromGroup(b.Id);
            else
                b.C.LeaveJoin();
            Until(() => lobbyA.Dialogs.Modal != null, "the host hears that nobody is there", 1.0);
            string why = size == 1 ? "JOINB could not be reached: the duel did not start." : "BOTH TEAMS NEED A PLAYER";
            Assert.That(Notice(lobbyA), Is.EqualTo((size == 1 ? "DUEL CANCELLED: " : "CANNOT START: ") + why));
            Assert.That(ended, Does.Contain("room: " + why), "START is given back");
            Run(4.0);
            Assert.That(lobbyA.Loads.Count + lobbyB.Loads.Count, Is.EqualTo(0));
            Assert.That(a.C.RoomStarting(), Is.False);
            Assert.That(a.C.InRoom(), Is.True, "the room is still open");
        }

        [Test]
        public void OneSideIsLeftAfterTheStart_TheHostHearsItAtOnce()
        {
            Room(2);
            Third();
            Start();
            BIn();
            b.C.LeaveJoin();
            Until(() => lobbyA.Dialogs.Modal != null, "nobody is left to play against", 1.0);
            Assert.That(Notice(lobbyA), Is.EqualTo("CANNOT START: BOTH TEAMS NEED A PLAYER"));
            Until(() => !onlineC.RoomBusy(), "C's ticket ends with the owner's room");
            Assert.That(c.C.RoomStarting(), Is.False, "C waits for the host's next START");
            Assert.That(Notice(lobbyC) + c.C.RoomNotice, Is.EqualTo(""));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneOfThreeIsGoneAfterTheStart_TheOthersMatchDoesNotWaitForIt(bool kicked)
        {
            // (_multi_member_left: "no wait for one that will not come")
            Room(2);
            Third();
            Start();
            BIn();
            if (kicked)
                a.C.KickFromGroup(c.Id);
            else
                c.C.LeaveJoin();
            Until(() => lobbyA.Loads.Count > 0 && lobbyB.Loads.Count > 0, "the match of the two who stayed", 8.0);
            Run(2.0);
            Assert.That(lobbyC.Loads, Is.Empty);
            NobodyReadsAnything();
        }

        [TestCase(1)]
        [TestCase(2)]
        public void AFrameOfTheHostsWaitForItsPlayersAllocatesNothing(long size)
        {
            Room(size);
            b.Stopped = true;                                   // (B asks for nothing meanwhile)
            Start();
            Until(() => onlineA.Room.Code.Length != 0, "the match server's room");
            Run(0.2);
            QuietFrame.AllocatesNothing(() => onlineA.Process(0.0), "the host's wait");
            Assert.That(onlineA.RoomBusy(), Is.True, "it still waits");
        }

        [Test]
        public void OneOfThreeIsGoneAndAnotherIsAway_TheMatchWaitsForTheOneAway()
        {
            Room(2);
            Third();
            b.Stopped = true;                                   // (the app in the background: none of its frames run)
            Start();
            Until(() => onlineC.RoomBusy(), "the room's code reaches C");
            c.C.LeaveJoin();
            Run(9.0);
            Assert.That(lobbyA.Loads, Is.Empty, "the host waits for B (JOIN_S)");
            Assert.That(Notice(lobbyA), Is.EqualTo(""));
            b.Stopped = false;
            Until(() => lobbyA.Loads.Count > 0 && lobbyB.Loads.Count > 0, "both load the match");
            Assert.That(lobbyC.Loads, Is.Empty);
        }

        [Test]
        public void AKickedPlayerIsNotTakenIntoTheMatchAndReadsWhy()
        {
            Room(2);
            Start();
            BIn();
            a.C.KickFromGroup(b.Id);
            Until(() => !b.C.InRoom(), "B is out");
            Run(4.0);
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + id));
            Assert.That(onlineB.RoomBusy(), Is.False);
            Assert.That(lobbyB.Loads, Is.Empty);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void AHostWhoClosesItsRoomRightAfterTheStart_NobodyLoadsAMatchAndThePlayerReadsThatTheRoomIsClosed(long size)
        {
            Room(size);
            Start();
            BIn();
            a.C.CloseRoom();
            Frame();
            Assert.That(onlineA.RoomBusy(), Is.False, "its ticket stops with its room");
            Assert.That(ended[0], Is.EqualTo("room: "), "START is given back");
            Until(() => !b.C.InRoom(), "B hears the room is closed");
            Assert.That(b.C.RoomNotice, Is.EqualTo(""), "not while B's match may still come");
            Until(() => b.C.RoomNotice != "", "B reads it once the match server has no such room any more");
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST CLOSED ROOM " + id));
            Run(3.0);
            Assert.That(ended, Is.EqualTo(new[] { "room: ", "room: " }), "each phone's ticket ended, once");
            Assert.That(lobbyA.Loads.Count + lobbyB.Loads.Count, Is.EqualTo(0));
            Assert.That(Notice(lobbyA) + Notice(lobbyB) + a.C.RoomNotice, Is.EqualTo(""));
            Assert.That(a.C.RoomStarting() || b.C.RoomStarting(), Is.False);
        }

        [Test]
        public void AHostWhosePhoneIsGoneRightAfterTheStart_ThePlayerIsBackInTheRoomThenHearsTheHostLeft()
        {
            Room(2);
            Start();
            BIn();
            a.Stopped = true;                                   // (killed: no frame, no goodbye)
            relay.Cut(a);
            Until(() => !onlineB.RoomBusy(), "B's ticket ends with the owner's room", 15.0);
            Assert.That(b.C.RoomStarting(), Is.False, "the room page waits for its host again");
            NobodyReadsAnything();
            Until(() => b.C.RoomNotice != "", "B hears of its host", 45.0);
            Assert.That(b.C.RoomNotice, Is.EqualTo("THE HOST OF ROOM " + id + " LEFT"));
            Assert.That(lobbyB.Loads, Is.Empty);
        }

        [Test]
        public void APaidRoomsPlayerAsksItsChallengeOnceAStart_AndAgainAtTheNextOne()
        {
            Room(2);
            var api = new ServerApi(null, new FakeClock(), new FakeFiles(), null, new FakeLog());
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[]
                { new GDict { { "tid", "t1" }, { "role", "player" }, { "code", id }, { "fee", 20L }, { "size", 2L } } });
            Services.Register(api);
            int Asks() => desk.Said.FindAll(s => s == "B t1").Count;
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""), "the host's START (its own ticket is not this test's)");
            Until(() => Asks() == 1, "B's phone asks for its paid match");
            Until(() => !onlineB.RoomBusy(), "(refused here)");
            Run(3.0);
            Assert.That(Asks(), Is.EqualTo(1), "once a START");
            LobbyOnlineOver(a.C);
            Until(() => b.C.RoomStartedCode() == "", "the host's roster: that START is over");
            Run(1.5);
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""), "START again");
            Until(() => Asks() == 2, "B's phone asks again");
            Until(() => !onlineB.RoomBusy(), "(refused here)");
            NobodyReadsAnything();
        }

        [Test]
        public void APaidRoomsPlayerWhoseHostWasSeatedFirstPlaysByTheRoomsRules()
        {
            Room(1, new GDict { { "rounds", 7L } });
            var api = new ServerApi(null, new FakeClock(), new FakeFiles(), null, new FakeLog());
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[]
                { new GDict { { "tid", "t1" }, { "role", "player" }, { "code", id }, { "fee", 20L }, { "size", 1L } } });
            Services.Register(api);
            desk.Paid = "t1";
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""), "the host's START");
            Frame();
            a.C.CloseRoom();                                    // (its seat came with its first ask: LobbyOnline.OnRoomFound)
            Until(() => lobbyB.Loads.Count > 0, "B's phone asks with the challenge and loads its match");
            Assert.That(api.PaidMatchNow() && GV.Truthy(api.Paid.Get("started")), Is.True, "the challenge's match");
            var game = Services.Get<GameState>();
            Assert.That(GV.Int(game.RoomRules.Get("rounds", 0L)), Is.EqualTo(7), "FIRST TO 7");
            Assert.That(GV.Str(game.TeamMatch.Get("vs", "")), Is.EqualTo("LEADA"));
            Assert.That(GV.Int(b.C.RoomAgain.Get("team", -1L)), Is.EqualTo(1));
            Run(2.0);
            NobodyReadsAnything();
        }

        /// B paid the room's fee: the challenge its phone is in, this room's (ServerApi.Paid as the server's JOIN left it).
        ServerApi PaidPlayer(long size)
        {
            var api = new ServerApi(null, new FakeClock(), new FakeFiles(), null, new FakeLog());
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[]
                { new GDict { { "tid", "t1" }, { "role", "player" }, { "code", id }, { "fee", 20L }, { "size", size } } });
            Services.Register(api);
            return api;
        }

        [TestCase("with the START")]
        [TestCase("while it asks")]
        [TestCase("after a refusal")]
        public void APaidRoomsPlayerAsksWithItsChallengeAlone(string when)
        {
            // A paid room's match is its challenge's: the server's roster, its sides, its fees. A free match's code said in that
            // room (this game's hosts say none there) is not taken, least of all in place of the challenge's own ask.
            Room(2);
            PaidPlayer(2);
            if (when == "while it asks")
                desk.Held = "B";
            Assert.That(a.C.RoomStartWith(() => ""), Is.EqualTo(""), "the host's START (its own ticket is not this test's)");
            if (when == "while it asks")
            {
                Until(() => onlineB.RoomBusy(), "B's phone asks with the challenge");
                Assert.That(onlineB.JoinRoom("challenge", "654321", 1, "LEADA"), Is.EqualTo(TeamSearch.STARTING_TEXT), "one match at a time");
            }
            else if (when == "after a refusal")
                Until(() => desk.Said.Contains("B t1") && !onlineB.RoomBusy(), "B's phone asked with the challenge");
            Assert.That(a.C.SendMatchCode("room", "100001"), Is.True);
            Run(1.0);
            desk.Held = "";
            Run(1.0);
            Assert.That(desk.Said.FindAll(s => s != "B leave"), Is.EqualTo(new[] { "B t1" }), "(refused here: this desk has no such challenge)");
            NobodyReadsAnything();
        }

        [Test]
        public void AFriendsMatchTakenInAPaidRoomIsNotThePaidOne()
        {
            // The challenge is not started by it: the fee comes back as the phone leaves the room (ServerApi.FollowPaid), and
            // nothing that match decides is the challenge's.
            Room(1);
            ServerApi api = PaidPlayer(1);
            var friend = new LobbyOnline(() => desk.NewSearch("F"), () => null);     // (not in the room, nor on this test's relay)
            friend.Attach(new FakeLobby());
            Assert.That(friend.StartChallenge("JOINB"), Is.EqualTo(""));
            void With(Func<bool> done, string what) => Until(() =>
            {
                friend.Process(0.02);
                return done();
            }, what);
            With(() => desk.Code.Length != 0, "the friend's 1 VS 1 on the match server");
            Assert.That(onlineB.JoinRoom("challenge", desk.Code, 1, "FRIEND"), Is.EqualTo(""));
            With(() => lobbyB.Loads.Count > 0, "B's lobby loads it");
            Assert.That(api.PaidMatchNow() || GV.Truthy(api.Paid.Get("started")), Is.False);
            Assert.That(b.C.InRoom(), Is.False, "out of the paid room, before its START");
        }

        /// The host's lobby after a START that did not go (LobbyOnline.GroupMatchOver).
        static void LobbyOnlineOver(Cloud host)
        {
            host.Group["status"] = "idle";
            host.SendGroupRoster();
            host.RaiseGroupChanged();
        }

        [Test]
        public void ACodeThatComesLateOrAgainStartsNothing()
        {
            Room(2);
            Start();
            BIn();
            string code = onlineB.Room.Code;
            int asks = desk.Said.FindAll(s => s == "B " + code).Count;
            Run(1.5);
            Assert.That(desk.Said.FindAll(s => s == "B " + code).Count, Is.LessThanOrEqualTo(asks + 1), "the code again each second: one ticket, its own asks");
            Until(() => lobbyA.Loads.Count > 0 && lobbyB.Loads.Count > 0, "both load the match");
            Assert.That(onlineB.CodeHeard(b.C, "room", code, "LEADA"), Is.EqualTo(""), "the same code once more");
            Assert.That(onlineB.CodeHeard(b.C, "room", "654321", "LEADA"), Is.EqualTo(""), "another one: this phone sits in no room");
            Assert.That(desk.Said.FindAll(t => t == "B 654321"), Is.Empty);
            Assert.That(onlineB.RoomBusy(), Is.False);
            Run(1.0);
            NobodyReadsAnything();
        }
    }
}
