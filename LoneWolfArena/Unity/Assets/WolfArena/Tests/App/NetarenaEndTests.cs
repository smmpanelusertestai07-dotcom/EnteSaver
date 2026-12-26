// netarena lane, tests only: Assets/WolfArena/Tests/App/NetarenaEndTests.cs (PlayMode, WolfArena.App.Tests).
// The end of an online match and the ways back (OnlineEnd, OnlineMatch.Reconnect.cs) as NetarenaHooks attaches them, on
// an OnlineMatch whose seat the test gives (its search's asks kept and answered here) and whose sockets are the test's
// (ScriptedNet: each socket the match makes is a peer the test opens, speaks the room's messages on through
// MatchCodec.EncodeRoom, and closes with the room's codes: 1006 a drop, 1000 the end, 4000 + a KICK's reason), with the
// game's GameState over files in memory and the frames run by hand on the test's clock (the session, the match, the end,
// then the view, as their execution orders run them). The results' screen is a fake here (the local stack's test opens
// flow's own):
// - the line lost and the way back: a new socket with the seat's ticket at once, another a second after one that ended
//   without its WELCOME, the HUD's RECONNECTING... meanwhile, back with the new socket's WELCOME (nothing said, nothing
//   recorded, the match on), and not before it (the match Over while the socket is under way: the view keeps the first
//   socket's WELCOME); QUIT MATCH then leaves the socket under way (LEAVE, closed here);
// - a ticket refused on the way back (TICKET_USED): a fresh one asked for the same q (MatchSearch.Again: a second ask),
//   the next socket's HELLO with it; refused again: the way back given up: CONNECTION LOST;
// - the room's 30 s gone by: CONNECTION LOST / THE MATCH COUNTS AS LEFT, the LEFT record (record_left), cloud.gd's
//   rejoin notice, back to the lobby 2.6 s later, Done never told (the scene is the app's to leave);
// - the word 'restart' (1012: the room's host starts again): the way back stays open 90 s from it, as long as a room that
//   starts again holds the slot (60 s to be back + its 30 s), whether the first line or a socket of the way back read it;
//   the seconds left counted down in the middle of the screen after 2 s of a lost line, and taken away with the way back;
//   in the phase before a round, which has the middle of the screen for itself, on the HUD's own RECONNECTING... line;
// - the room's KICKs: RESTARTED (MATCH CALLED OFF, a counted match ENDED), BAD_VERSION (UPDATE NEEDED, nothing
//   recorded, no way back), FLOOD (INTEGRITY CHECK FAILED, the results INVALID after 3.2 s, nothing recorded),
//   ROOM_FULL before the match (ROOM FULL, THE MATCH DID NOT START);
// - this phone's guard finding something (arena.gd _on_tampered): in the fight INTEGRITY CHECK FAILED with its reason, the
//   room left at once (LEAVE, {leave: true}, no way back), the results INVALID after 3.2 s, nothing recorded; found before
//   the match, the same at once and back to the lobby after the words; after the RESULT only the record stays out; heard no
//   more once the scene is gone;
// - the other side gone before the first fight (the room's RESULT from its first PREP): OPPONENT LEFT / THE MATCH DID
//   NOT START, the notice naming the other team, nothing recorded, the old room left and back 2.6 s later;
// - the RESULT: the band, the results after results_delay with the decided match recorded once (HISTORY won), the scene
//   kept after the room closes the socket (Done not told, no way back);
// - PLAY AGAIN's way out (OnlineRematch.LeaveSession): LEAVE in the 10 s after RESULT, {leave: true} to wa-api;
// - QUIT MATCH while the line is lost: the way back closed, {leave: true}, no more sockets, LEFT recorded once;
// - the entry's back (OnlineMatch.Leave) and no seat at all: Done told at once (TeamArenaNetEntry's way back);
// - the match's talk (OnlineTalk, over a stand-in for the Cloud's relay match room: TODO(lan)): its room keyed by the
//   seat's server room from the WELCOME, kept through the way back of a lost line, left on the way back to the lobby;
// - sp-net, the seat's file (OnlineMatch.Resume.cs, on the game's files in memory): kept while the way back is open, gone
//   once it closes (the room's 30 s, or the fresh ticket refused too: cloud.gd end_session's clear_resume), so the next
//   start's lobby (MatchRejoin.Begin) offers nothing and records no second LEFT; gone with QUIT MATCH's LEFT and with the
//   decided match's record (cloud.gd match_recorded: the app closed at the END rejoins nothing, no LEFT on top); a match
//   not counted keeps it until the way out.
// Nothing here leaves the machine: the sockets are the test's, the asks never leave it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App.Tests
{
    public class NetarenaEndTests
    {
        const string Url = "ws://127.0.0.1:47861/v1/match/q-end-test";
        const string Ticket = "TEST-TICKET-ONLY.eyJyIjoiZW5kIn0.c2ln";
        const string FreshTicket = "TEST-TICKET-ONLY.eyJyIjoiYWdhaW4ifQ.c2ln";
        const double StepMs = 100;

        GameObject entryGo, matchGo;
        OnlineMatch match;
        OnlineArenaView arena;
        OnlineEnd end;
        GameState game;
        NetarenaHooksTests.MatchHud hud;
        ScriptedNet net;
        EndScreens screens;
        ScriptedPeer talk;              // the socket the room speaks on now (its PINGs each second)
        double now, pingAt;
        int done;
        readonly List<GDict> asks = new List<GDict>();
        readonly List<Action<ServerReply>> replies = new List<Action<ServerReply>>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void AMatchOnTheTestsSockets()
        {
            FileJobs.AtOnce = true;             // (the seat's time in the file when Touch comes back: its store has no lock)
            Services.Reset();
            OnlineEnd.MatchNotice = new List<object>();
            game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            game.TeamMatch = new GDict { { "size", 2L }, { "online", true }, { "mode_id", "duo" } };
            Services.Register<GameState>(game);
            entryGo = new GameObject("Team arena net entry (test)");
            matchGo = new GameObject("Online match (test)");
            match = matchGo.AddComponent<OnlineMatch>();
            net = new ScriptedNet();
            asks.Clear();
            replies.Clear();
            now = 0;
            pingAt = 0;
            done = 0;
            talk = null;
            match.Begin(new MatchSearch((body, reply) =>
            {
                asks.Add(body);
                replies.Add(reply);
            }), net, (int)MatchMode.Duo, true);
            match.Session.Clock = () => now;
            match.Done += _ => done++;
            hud = new NetarenaHooksTests.MatchHud();
            NetarenaHooks.NewHud = _ => hud;
            arena = NetarenaHooks.Attach(entryGo.transform, match, null, null, null);
            end = matchGo.GetComponent<OnlineEnd>();
            Assert.That(end, Is.Not.Null, "the end on the match");
            Assert.That(end.Match, Is.SameAs(match));
            Assert.That(match.EndHeld, Is.True, "Done held for the end (OnlineMatch.HoldEnd)");
            screens = new EndScreens();
            arena.Screens = screens;
        }

        [TearDown]
        public void NothingLeft()
        {
            FileJobs.Wait();
            FileJobs.AtOnce = false;
            NetarenaHooks.NewHud = null;
            OnlineEnd.MatchNotice = new List<object>();
            if (matchGo != null)
                UnityEngine.Object.DestroyImmediate(matchGo);
            if (entryGo != null)
                UnityEngine.Object.DestroyImmediate(entryGo);
            Services.Reset();
        }

        // ------------------------------------------------------------------ the frames, the seat, the room

        // one frame of StepMs: the room's PING each second on the socket it speaks on, then the session, the match, the
        // end and the view in their execution order
        void Frame()
        {
            now += StepMs;
            if (talk != null && talk.State == WsState.Open && now >= pingAt)
            {
                pingAt = now + 1000;
                msg.Clear();
                msg.Type = RoomMsg.Ping;
                msg.Time = (uint)now;
                talk.Say(msg);
            }
            arena.Bind();
            match.Session.Step(now);
            match.Step(StepMs / 1000.0);
            end.Step(StepMs / 1000.0);
            arena.Step((float)(StepMs / 1000.0));
        }

        void Run(double ms)
        {
            int frames = (int)Math.Round(ms / StepMs);
            for (int i = 0; i < frames; i++)
                Frame();
        }

        // wa-api's answer to the search's ask `ask`: a seat in the test's room
        void Seat(string ticket = Ticket, int ask = 0)
        {
            var data = new GDict
            {
                { "room", "q-end-test" }, { "slot", 0L }, { "team", 0L }, { "mode", (long)MatchMode.Duo }, { "url", Url }, { "ticket", ticket },
            };
            replies[ask](new ServerReply { Ok = true, Data = data });
        }

        void Say(ScriptedPeer p, Action<MatchRoomMessage> fill)
        {
            msg.Clear();
            fill(msg);
            p.Say(msg);
        }

        // the room lets the socket in: open (HELLO goes), then WELCOME, ROSTER and the ROUND as it stands (and `more`, in the
        // same frame)
        void Join(ScriptedPeer p, MatchPhase phase, int round, uint start, uint endTick, uint fightStart = 0, Action more = null)
        {
            p.Open();
            Frame();
            Assert.That(p.Out.Count, Is.GreaterThan(0), "HELLO sent on the open socket");
            Assert.That(p.Out[0][0], Is.EqualTo(ClientMsg.Hello));
            Say(p, m =>
            {
                m.Type = RoomMsg.Welcome;
                m.Welcome = new MatchWelcome
                {
                    Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Duo,
                    Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 4,
                    Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                    GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
                };
            });
            Say(p, m =>
            {
                m.Type = RoomMsg.Roster;
                string[] names = { "WOLF", "MATE", "FOE1", "FOE2" };
                for (int i = 0; i < names.Length; i++)
                    m.Roster.Players[m.Roster.Count++] = new MatchRosterPlayer
                    {
                        Slot = (byte)i, Team = (byte)(i / 2), Flags = RosterFlags.Connected, Name = names[i], Outfit = "default",
                    };
            });
            Round(p, phase, round, start, endTick, fightStart);
            more?.Invoke();
            talk = p;
            pingAt = now;
            Frame();
        }

        void Round(ScriptedPeer p, MatchPhase phase, int round, uint start, uint endTick, uint fightStart = 0, byte winner = MatchProtocol.None,
            int score0 = 0, int score1 = 0)
        {
            Say(p, m =>
            {
                m.Type = RoomMsg.Round;
                m.Round.Phase = (byte)phase;
                m.Round.Round = (byte)round;
                m.Round.PhaseStart = start;
                m.Round.PhaseEnd = endTick;
                m.Round.Teams = 2;
                m.Round.Scores[0] = (byte)score0;
                m.Round.Scores[1] = (byte)score1;
                m.Round.LastWinner = winner;
                m.Round.Flags = RoundFlags.Zone;
                m.Round.Gun = MatchProtocol.None;
                m.Round.Picker = MatchProtocol.None;
                m.Round.ZoneStartR = MatchQuant.ZoneR16(40);
                m.Round.Stage2 = 90;
                m.Round.FightStart = fightStart;
            });
        }

        // the seat, the join in the LOBBY, round 1's PREP and its fight: the match counted (game.gd count_match)
        ScriptedPeer InRoundOnesFight()
        {
            Seat();
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Joining), "seated: the socket is being made");
            Assert.That(net.Peers.Count, Is.EqualTo(1));
            ScriptedPeer p = net.Last;
            Assert.That(p.Url, Is.EqualTo(Url));
            Join(p, MatchPhase.Lobby, 0, 0, 0);
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            Round(p, MatchPhase.Prep, 1, 0, 600);
            Frame();
            Round(p, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Frame();
            Assert.That(arena.Counted, Is.True, "round 1's fight seen from its PREP");
            return p;
        }

        // the room closes the socket: 1006 a drop, 1000 the match's end, 4000 + a KICK's reason
        void Close(ScriptedPeer p, int code)
        {
            p.Gone(code);
            if (talk == p)
                talk = null;
        }

        static int Kick(MatchKick reason) => 4000 + (int)reason;

        IList History() => (IList)game.Profile.Get("history");

        string Notice() => OnlineEnd.MatchNotice.Count == 2 ? OnlineEnd.MatchNotice[0] + " / " + OnlineEnd.MatchNotice[1] : "";

        // ------------------------------------------------------------------ the way back

        [Test]
        public void ALostLineComesBackWithTheSeatsTicket()
        {
            ScriptedPeer first = InRoundOnesFight();
            Close(first, 1006);
            Frame();
            Assert.That(match.LinesLost, Is.EqualTo(1), "the line lost");
            Assert.That(match.Rejoining, Is.True);
            Assert.That(NetarenaHooks.Net.Rejoining(), Is.True, "the HUD's RECONNECTING...");
            Assert.That(match.RejoinSockets, Is.EqualTo(1), "a new socket at once");
            Assert.That(net.Peers.Count, Is.EqualTo(2));
            Assert.That(net.Last.Url, Is.EqualTo(Url), "the seat's url");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "no end while the way back is open");

            // that socket ends without its WELCOME: the next one a second after it was made
            Close(net.Last, 1006);
            Frame();
            Assert.That(net.Peers.Count, Is.EqualTo(2), "not at once");
            Run(1000);
            Assert.That(net.Peers.Count, Is.EqualTo(3), "REJOIN_RETRY_MS later");
            Assert.That(match.Rejoining, Is.True);

            ScriptedPeer back = net.Last;
            Join(back, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(Encoding.ASCII.GetString(back.Out[0]), Does.EndWith(Ticket), "the same ticket's HELLO");
            Assert.That(match.Rejoined, Is.EqualTo(1), "back with the new socket's WELCOME");
            Assert.That(match.Rejoining, Is.False);
            Assert.That(NetarenaHooks.Net.Rejoining(), Is.False);
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            Assert.That(match.Session.Client.Socket.Connects, Is.EqualTo(3), "the same client, its third socket");
            Run(2000);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "the match on");
            Assert.That(hud.Words, Is.Empty, "nothing said");
            Assert.That(History().Count, Is.EqualTo(0), "nothing recorded");
            Assert.That(done, Is.EqualTo(0));
            Assert.That(asks.Count, Is.EqualTo(1), "the seat's ticket: no fresh one asked");
        }

        [Test]
        public void TheWayBackIsNotBackBeforeTheNewSocketsOwnWelcomeAndQuitClosesASocketUnderWay()
        {
            ScriptedPeer first = InRoundOnesFight();
            Close(first, 1006);
            Frame();
            ScriptedPeer back = net.Last;
            back.Open();
            Run(1500);                          // HELLO sent; the room says nothing yet
            Assert.That(back.Out.Count, Is.GreaterThan(0));
            Assert.That(back.Out[0][0], Is.EqualTo(ClientMsg.Hello));
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over), "the view's WELCOME is the first socket's: not back yet");
            Assert.That(match.Rejoining, Is.True, "RECONNECTING... still");
            Assert.That(match.Rejoined, Is.EqualTo(0));
            Assert.That(net.Peers.Count, Is.EqualTo(2), "no other socket while this one is under way");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None));
            Join(back, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(match.Rejoined, Is.EqualTo(1), "back with its own WELCOME");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));

            // the line lost again; QUIT MATCH while the way back's socket is in (HELLO sent, no WELCOME)
            Close(back, 1006);
            Frame();
            ScriptedPeer third = net.Last;
            Assert.That(net.Peers.Count, Is.EqualTo(3));
            third.Open();
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over));
            arena.RecordLeft();
            match.Quit();
            Assert.That(match.Left, Is.True);
            Assert.That(match.Rejoining, Is.False);
            Assert.That(third.Out[third.Out.Count - 1][0], Is.EqualTo(ClientMsg.Leave), "LEAVE on the socket under way");
            Assert.That(third.ClosedHere, Is.True, "and it closed here");
            int sockets = net.Peers.Count;
            Run(3000);
            Assert.That(net.Peers.Count, Is.EqualTo(sockets), "no more sockets");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over), "never back");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Left));
            Assert.That(History().Count, Is.EqualTo(1), "LEFT once");
        }

        [Test]
        public void ATicketRefusedOnTheWayBackTakesAFreshOneOnce()
        {
            ScriptedPeer first = InRoundOnesFight();
            Close(first, 1006);
            Frame();
            ScriptedPeer second = net.Last;
            second.Open();
            Frame();
            Close(second, Kick(MatchKick.TicketUsed));
            Frame();
            Assert.That(match.FreshTickets, Is.EqualTo(1), "a fresh ticket asked");
            Assert.That(asks.Count, Is.EqualTo(2), "MatchSearch.Again: the same q asked again");
            Assert.That(asks[1].Get("q"), Is.EqualTo(asks[0].Get("q")));
            Assert.That(match.Rejoining, Is.True);
            Run(1500);
            Assert.That(net.Peers.Count, Is.EqualTo(2), "no socket while the fresh ticket is asked for");

            Seat(FreshTicket, 1);
            Run(1000);
            Assert.That(net.Peers.Count, Is.EqualTo(3), "the next socket with the fresh ticket");
            Assert.That(match.Search.Seat.Ticket, Is.EqualTo(FreshTicket));
            ScriptedPeer third = net.Last;
            third.Open();
            Frame();
            Assert.That(Encoding.ASCII.GetString(third.Out[0]), Does.EndWith(FreshTicket), "its HELLO");
            Close(third, Kick(MatchKick.TicketUsed));
            Frame();
            Assert.That(match.Rejoining, Is.False, "refused again: the way back given up");
            Assert.That(match.OverForGood, Is.True);
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost));
            Assert.That(hud.Words, Has.Member("ShowCenter CONNECTION LOST|THE MATCH COUNTS AS LEFT"));
            Assert.That(asks.Count, Is.EqualTo(2), "one fresh ticket a lost line");
        }

        [Test]
        public void TheRoomsThirtySecondsGoneTheMatchCountsAsLeft()
        {
            ScriptedPeer first = InRoundOnesFight();
            net.RefuseNew = true;                   // every new socket is refused (the line is down)
            Close(first, 1006);
            Run(29000);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "within the room's 30 s");
            Assert.That(match.RejoinSockets, Is.GreaterThanOrEqualTo(25), "a socket each second");
            Run(1500);
            Assert.That(match.Rejoining, Is.False);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost), "not back within 30 s");
            int sockets = net.Peers.Count;
            Assert.That(hud.Words, Has.Member("ShowCenter CONNECTION LOST|THE MATCH COUNTS AS LEFT"), "arena.gd _on_net_ended");
            Assert.That(hud.MatchOver, Is.True);
            Assert.That(arena.CalledOff, Is.True);
            Assert.That(History().Count, Is.EqualTo(1), "record_left");
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
            Assert.That(Notice(), Is.EqualTo("CONNECTION LOST / The match could not be rejoined in time: it counts as LEFT (a defeat)."),
                "cloud.gd rejoin_notice");
            Assert.That(end.WentBack, Is.False);
            Run(2700);
            Assert.That(end.WentBack, Is.True, "back to the lobby after the words");
            Assert.That(net.Peers.Count, Is.EqualTo(sockets), "no more sockets");
            Assert.That(done, Is.EqualTo(0), "Done never told: the scene is the app's to leave");
            Assert.That(History().Count, Is.EqualTo(1), "once");
        }

        // The count on the screen: each second's words once, one second less each time, down from `from` to `to` (the round's
        // own ZONE SHRINKING may come between two of them: the next second's words take its place).
        void Counted(int from, int to, string under)
        {
            var count = hud.Words.FindAll(w => w.EndsWith("|" + under, StringComparison.Ordinal));
            int at = count.IndexOf("ShowCenter " + from + "|" + under);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), "ShowCenter " + from + "|" + under + " in: " + string.Join(", ", hud.Words));
            for (int left = from; left >= to; left--, at++)
                Assert.That(at < count.Count ? count[at] : "(nothing)", Is.EqualTo("ShowCenter " + left + "|" + under));
        }

        [Test]
        public void AfterTheWordRestartTheWayBackIsOpenNinetySecondsAndTheScreenCountsThem()
        {
            // The room waits 60 s for its host to be back and then 30 s for each player; the phone gave up after 30 s: LEFT.
            ScriptedPeer first = InRoundOnesFight();
            net.RefuseNew = true;                   // the server is starting again: nobody answers
            Close(first, 1012);
            Run(1900);
            Assert.That(match.RejoinLeft, Is.EqualTo(89));
            Assert.That(hud.Words, Is.Empty, "a line that is back this soon says nothing over the fight");
            Run(87000);
            Assert.That(match.Rejoining, Is.True, "88.9 s: the room may still hold the slot");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None));
            Assert.That(match.RejoinSockets, Is.GreaterThanOrEqualTo(80), "a socket each second");
            Counted(88, 2, "THE SERVER IS STARTING AGAIN: THE MATCH WAITS FOR YOU");
            Run(2000);
            Assert.That(match.Rejoining, Is.False);
            Assert.That(match.RejoinLeft, Is.EqualTo(0));
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost), "not back within 90 s");
            Assert.That(hud.Words[hud.Words.Count - 1], Is.EqualTo("ShowCenter CONNECTION LOST|THE MATCH COUNTS AS LEFT"), "the end's words, not the count's");
        }

        // what the game's HUD writes on the screen now
        static List<string> Written(HUD on)
        {
            var canvas = new RecordingCanvas();
            on.DrawOn(canvas);
            var texts = new List<string>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string")
                    texts.Add((string)c["text"]);
            return texts;
        }

        [Test]
        public void ALineLostBeforeARoundShowsItsSecondsOnTheHudsOwnLine()
        {
            // In the PREP the middle of the screen is the prep's own block (hud.gd show_center drops words there), so the
            // count of the fight never showed: RECONNECTING... stood there for up to a minute and a half, without a number.
            Seat();
            Frame();
            ScriptedPeer p = net.Last;
            Join(p, MatchPhase.Prep, 1, 0, 100 * 60);
            Assert.That(arena.Phase, Is.EqualTo(0), "the phase before round 1");
            var eye = new GameObject("eye").AddComponent<Camera>();
            matchGo.GetComponent<MatchControls>().ViewCamera = eye;
            HUD screen = HUD.Create(null, null, false);
            try
            {
                screen.Bind(hud.BoundControls, hud.BoundArena);
                Assert.That(Written(screen).FindAll(t => t.StartsWith("RECONNECTING", StringComparison.Ordinal)), Is.Empty, "the line is up");
                net.RefuseNew = true;
                Close(p, 1012);
                Run(1900);
                Assert.That(match.RejoinLeft, Is.EqualTo(89));
                Assert.That(Written(screen), Does.Contain("RECONNECTING... 89"));
                Run(60000);
                Assert.That(Written(screen), Does.Contain("RECONNECTING... 29"), "it counts down");
                Assert.That(Written(screen), Does.Not.Contain("RECONNECTING..."), "one line");
                Assert.That(match.Rejoining, Is.True);

                // back in, and the line lost once more in the fight: the seconds are in the middle of the screen there
                net.RefuseNew = false;
                Run(1100);
                p = net.Last;
                Join(p, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
                Assert.That(match.Rejoined, Is.EqualTo(1));
                Assert.That(Written(screen).FindAll(t => t.StartsWith("RECONNECTING", StringComparison.Ordinal)), Is.Empty);
                net.RefuseNew = true;
                Close(p, 1006);
                Run(3000);
                Assert.That(match.RejoinLeft, Is.InRange(27, 28));
                Assert.That(arena.Phase, Is.EqualTo(1));
                Assert.That(Written(screen), Does.Contain("RECONNECTING...").And.Not.Contain("RECONNECTING... " + match.RejoinLeft));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(screen.gameObject);
                UnityEngine.Object.DestroyImmediate(eye.gameObject);
            }
        }

        [Test]
        public void AServerBackAMinuteAfterTheWordRestartHasThePlayerInTheMatchAgain()
        {
            ScriptedPeer first = InRoundOnesFight();
            net.RefuseNew = true;
            Close(first, 1012);
            Run(60000);
            Assert.That(match.Rejoining, Is.True);
            net.RefuseNew = false;                  // (its process is up: the next socket gets in)
            Run(1100);
            ScriptedPeer back = net.Last;
            Join(back, MatchPhase.Prep, 1, 5000, 5600);
            Assert.That(match.Rejoined, Is.EqualTo(1));
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            Assert.That(match.RejoinLeft, Is.EqualTo(0));
            Assert.That(hud.Words, Has.No.Member("ShowCenter CONNECTION LOST|THE MATCH COUNTS AS LEFT"));
            Assert.That(hud.Words, Has.Member("ShowCenter |"), "the count is taken away");
            Assert.That(hud.Words.FindLastIndex(w => w.EndsWith("THE MATCH WAITS FOR YOU", StringComparison.Ordinal)), Is.LessThan(hud.Words.IndexOf("ShowCenter |")));
            Assert.That(History().Count, Is.EqualTo(0), "nothing recorded");
        }

        [Test]
        public void ALineLostWithoutThatWordCountsTheRoomsThirtySecondsAndTheWordReadLaterStartsNinety()
        {
            ScriptedPeer first = InRoundOnesFight();
            net.RefuseNew = true;
            Close(first, 1006);
            Run(20000);
            Counted(28, 11, "YOUR PLACE IN THE MATCH IS KEPT");      // (the fight goes on meanwhile: nobody waits)
            Assert.That(match.RejoinLeft, Is.EqualTo(11));
            net.RefuseNew = false;                  // the next socket gets in, and is told that the host starts again
            Run(1100);
            ScriptedPeer second = net.Last;
            second.Open();
            Frame();
            net.RefuseNew = true;
            Close(second, 1012);
            Frame();
            Assert.That(match.RejoinLeft, Is.EqualTo(90), "90 s from the word");
            Run(88000);
            Assert.That(match.Rejoining, Is.True);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None));
            Counted(89, 3, "THE SERVER IS STARTING AGAIN: THE MATCH WAITS FOR YOU");
            Run(3000);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost));
        }

        [Test]
        public void WhatTheRoomSaysWithTheWayBackKeepsItsPlaceOnTheScreen()
        {
            // The others leave while the line is lost: the room's WELCOME and its RESULT are read in one frame.
            ScriptedPeer first = InRoundOnesFight();
            net.RefuseNew = true;
            Close(first, 1006);
            Run(5000);
            Assert.That(hud.Words[hud.Words.Count - 1], Does.EndWith("|YOUR PLACE IN THE MATCH IS KEPT"), "the count is on the screen");
            net.RefuseNew = false;
            Run(1100);
            ScriptedPeer back = net.Last;
            Join(back, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600, () => Say(back, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.OtherSideLeft;
                m.Result.Tick = 1000;
            }));
            Run(500);
            Assert.That(match.Rejoining, Is.False);
            Assert.That(match.RejoinLeft, Is.EqualTo(0));
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
            Assert.That(hud.Words, Has.Member("ShowCenter |"), "the count is taken away ...");
            Assert.That(hud.Words[hud.Words.Count - 1], Is.EqualTo("ShowCenter OPPONENT LEFT|YOU WIN"), "... before the end's words, not after them");
        }

        [Test]
        public void AServerThatOnlyEverSaysRestartIsGivenUp()
        {
            // (the room goes on after three restarts in a match, no more)
            ScriptedPeer p = InRoundOnesFight();
            Close(p, 1012);
            double from = now;
            for (int i = 0; i < 4000 && end.Kind == OnlineEndKind.None; i++)
            {
                Frame();
                if (net.Last.State == WsState.Connecting)
                {
                    net.Last.Open();
                    Frame();
                    Close(net.Last, 1012);
                }
            }
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost));
            Assert.That(now - from, Is.LessThan(100000), "90 s from the third word, all read in the first seconds");
        }

        // ------------------------------------------------------------------ sp-net: the seat's file (OnlineMatch.Resume.cs)

        const long FileT0 = 5000000L;   // the seat file's clock (unix ms) at the test's 0

        // the app's own way: the match keeps its seat on the game's files (Services' IFileStore), on the test's clock
        NetarenaHooksTests.MemoryStore SeatFiles()
        {
            var files = new NetarenaHooksTests.MemoryStore();
            Services.Register<IFileStore>(files);
            match.UnixMs = () => FileT0 + (long)now;
            return files;
        }

        // the next start's lobby (NetarenaRejoin.Begin: MatchRejoin.Begin over MatchResume.Offer) `afterMs` from now: what
        // it offers (null: nothing), its asks into `lobbyAsks`
        MatchRejoin NextLobby(NetarenaHooksTests.MemoryStore files, long afterMs, List<GDict> lobbyAsks) =>
            MatchRejoin.Begin(files, game, new MatchSearch((body, reply) => lobbyAsks.Add(body)), FileT0 + (long)now + afterMs,
                MatchProtocol.Numbers);

        [Test]
        public void TheWayBackClosedTakesTheSeatsFileSoTheNextLobbyRecordsNoSecondLeft()
        {
            NetarenaHooksTests.MemoryStore files = SeatFiles();
            ScriptedPeer first = InRoundOnesFight();
            Assert.That(files.Exists(MatchResume.PATH), Is.True, "the seat on disk as it came");
            Assert.That(MatchResume.Load(files).Counted, Is.True, "noted counted at round 1's fight (cloud.gd note_match)");
            net.RefuseNew = true;                   // the line stays down (a lift, a tunnel)
            Close(first, 1006);
            Run(29000);
            Assert.That(match.Rejoining, Is.True);
            Assert.That(files.Exists(MatchResume.PATH), Is.True, "kept while the way back is open: a restart may still take it");
            Run(1500);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost), "not back within 30 s");
            Assert.That(History().Count, Is.EqualTo(1), "LEFT (record_left)");
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "the way back closed: the file goes (cloud.gd end_session)");
            Run(2700);
            Assert.That(end.WentBack, Is.True, "back to the lobby: NetarenaHooks' way out, OnlineMatch.Quit");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);

            var lobbyAsks = new List<GDict>();
            Assert.That(NextLobby(files, 3000, lobbyAsks), Is.Null, "the lobby has no seat to offer");
            Assert.That(lobbyAsks, Is.Empty, "nothing asked");
            Assert.That(History().Count, Is.EqualTo(1), "the match's LEFT once, never a second time from the file");
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
        }

        [Test]
        public void AWayBackGivenUpEarlyTakesTheSeatsFileSoTheLobbyOffersNoMatchThatEnded()
        {
            NetarenaHooksTests.MemoryStore files = SeatFiles();
            ScriptedPeer first = InRoundOnesFight();
            Close(first, 1006);
            Frame();
            ScriptedPeer second = net.Last;
            second.Open();
            Frame();
            Close(second, Kick(MatchKick.TicketUsed));
            Frame();
            Seat(FreshTicket, 1);
            Run(1000);
            ScriptedPeer third = net.Last;
            third.Open();
            Frame();
            Close(third, Kick(MatchKick.TicketUsed));
            Frame();
            Assert.That(match.OverForGood, Is.True, "the fresh ticket refused too: the way back given up, seconds after the line");
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "the file goes with it");
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Lost));
            Assert.That(History().Count, Is.EqualTo(1), "LEFT");

            // the app closed on CONNECTION LOST and opened again well within the room's 30 s
            var lobbyAsks = new List<GDict>();
            Assert.That(NextLobby(files, 1000, lobbyAsks), Is.Null, "no REJOINING MATCH... for a match that ended on screen");
            Assert.That(lobbyAsks, Is.Empty);
            Assert.That(History().Count, Is.EqualTo(1), "never recorded again");
        }

        [Test]
        public void TheRecordTakesTheSeatsFileAtOnceAsMatchRecordedDoes()
        {
            // the decided match: the app sent to the background in the frame its RESULT came, before the match's own frame
            NetarenaHooksTests.MemoryStore files = SeatFiles();
            ScriptedPeer p = InRoundOnesFight();
            Round(p, MatchPhase.End, 1, 1200, 1800, 600, winner: 0, score0: 5);
            Say(p, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.RoundsWon;
                m.Result.Tick = 1200;
            });
            now += StepMs;
            match.Session.Step(now);                // (the session reads the RESULT; the match's frame comes later)
            Assert.That(match.Session.Client.View.HasEnded, Is.True);
            Assert.That(files.Exists(MatchResume.PATH), Is.True, "not yet");
            arena.AppPaused();                      // (_notification APPLICATION_PAUSED at the END: _record_decided)
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("won"));
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "_record_decided: the session file goes with it");
            var lobbyAsks = new List<GDict>();
            Assert.That(NextLobby(files, 2000, lobbyAsks), Is.Null, "the app killed there and opened again: nothing to rejoin");
            Assert.That(History().Count, Is.EqualTo(1), "no LEFT on top of the result");
            Assert.That(lobbyAsks, Is.Empty);
        }

        [Test]
        public void QuitMatchsLeftTakesTheSeatsFileWithItsRecord()
        {
            NetarenaHooksTests.MemoryStore files = SeatFiles();
            InRoundOnesFight();
            Assert.That(files.Exists(MatchResume.PATH), Is.True);
            arena.RecordLeft();                     // QUIT MATCH: the record first (PauseMenu), then out
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "arena.gd record_left: the session file goes with the record");
            match.Quit();
            Assert.That(match.Left, Is.True);
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
        }

        [Test]
        public void AMatchNotCountedKeepsItsFileUntilTheWayOut()
        {
            NetarenaHooksTests.MemoryStore files = SeatFiles();
            Seat();
            Frame();
            ScriptedPeer p = net.Last;
            Join(p, MatchPhase.Lobby, 0, 0, 0);
            Assert.That(arena.Counted, Is.False, "the LOBBY: nothing counted yet");
            Assert.That(files.Exists(MatchResume.PATH), Is.True);
            arena.RecordLeft();
            Assert.That(History().Count, Is.EqualTo(0), "record_left: nothing for a match not counted");
            Assert.That(files.Exists(MatchResume.PATH), Is.True, "nor its match_recorded");
            match.Quit();
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "the way out: out for good");
        }

        // ------------------------------------------------------------------ the room's KICKs

        [Test]
        public void KickRestartedCallsACountedMatchOffAsEnded()
        {
            ScriptedPeer first = InRoundOnesFight();
            Close(first, Kick(MatchKick.Restarted));
            Frame();
            Frame();
            Assert.That(match.LinesLost, Is.EqualTo(0), "no way back from it");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.CalledOff));
            Assert.That(hud.Words, Has.Member("ShowCenter MATCH CALLED OFF|THE MATCH ENDED"), "team_arena_net.gd _end_as_ended");
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("ended"), "no win, no loss");
            Assert.That(Notice(), Is.EqualTo("MATCH CALLED OFF / MATCH CALLED OFF - THE MATCH ENDED. It counts as ENDED: no win, no loss."));
            Run(2700);
            Assert.That(end.WentBack, Is.True);
            Assert.That(net.Peers.Count, Is.EqualTo(1));
        }

        [Test]
        public void ARoomClosedWhileThisPhoneWasAwayIsAnEndAndNoDefeat()
        {
            NetarenaHooksTests.MemoryStore files = SeatFiles();
            ScriptedPeer first = InRoundOnesFight();
            Close(first, Kick(MatchKick.Idle));
            Frame();
            Assert.That(match.Rejoining, Is.True);
            ScriptedPeer back = net.Last;
            back.Open();
            Frame();
            Close(back, Kick(MatchKick.RoomClosed));
            Frame();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.EndedAway));
            Assert.That(hud.Words, Has.Member("ShowCenter THE MATCH ENDED|WHILE YOU WERE AWAY"));
            Assert.That(hud.Words, Has.No.Member("ShowCenter CONNECTION LOST|THE MATCH COUNTS AS LEFT"));
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("ended"), "no win, no loss: this phone was not told who won");
            Assert.That(Notice(), Is.EqualTo("THE MATCH ENDED / " + OnlineEnd.ENDED_AWAY_NOTICE));
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "the seat's file goes with the record");
            Run(2700);
            Assert.That(end.WentBack, Is.True);
            Assert.That(History().Count, Is.EqualTo(1), "once");
        }

        [Test]
        public void APickMadeWhileTheLineWasDownGoesWithTheWayBackOnce()
        {
            Seat();
            Frame();
            ScriptedPeer first = net.Last;
            Join(first, MatchPhase.Lobby, 0, 0, 0);
            Round(first, MatchPhase.Prep, 1, 0, 1200);
            Frame();
            Close(first, 1006);
            Frame();
            Assert.That(arena.SendPick("smg"), Is.False, "the line is down");
            ScriptedPeer back = net.Last;
            Join(back, MatchPhase.Prep, 1, 0, 1200);
            List<byte[]> Picks() => back.Out.FindAll(b => b[0] == ClientMsg.Pick);
            Assert.That(Picks().Count, Is.EqualTo(1), "back in the same PREP: it goes");
            Assert.That(Picks()[0][1], Is.EqualTo((byte)OnlineGuns.IndexOf("smg")));
            Round(back, MatchPhase.Prep, 1, 0, 1200);
            Run(500);
            Assert.That(Picks().Count, Is.EqualTo(1), "once");
        }

        [Test]
        public void KickBadVersionSaysUpdateNeededAndRecordsNothing()
        {
            Seat();
            Frame();
            net.Last.Open();
            Frame();
            Close(net.Last, Kick(MatchKick.BadVersion));
            Frame();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Update));
            Assert.That(hud.Words, Has.Member("ShowCenter " + ServerApi.UPDATE_TITLE + "|THE MATCH DID NOT START"));
            Assert.That(Notice(), Is.EqualTo(ServerApi.UPDATE_TITLE + " / " + ServerApi.UPDATE_TEXT));
            Assert.That(History().Count, Is.EqualTo(0));
            Assert.That(match.LinesLost, Is.EqualTo(0));
            Run(3000);
            Assert.That(net.Peers.Count, Is.EqualTo(1), "no way back");
            Assert.That(end.WentBack, Is.True);
        }

        [Test]
        public void AFloodKickMakesACountedMatchInvalid()
        {
            ScriptedPeer first = InRoundOnesFight();
            Close(first, Kick(MatchKick.Flood));
            Frame();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Banned));
            Assert.That(hud.Words, Has.Member("ShowCenter INTEGRITY CHECK FAILED|this match will not count (flood)"), "arena.gd _on_tampered");
            Assert.That(arena.Invalid, Is.True);
            Run(3000);
            Assert.That(screens.Results.Count, Is.EqualTo(0));
            Run(400);
            Assert.That(screens.Results.Count, Is.EqualTo(1), "the results after RESULTS_DELAY_VOID_S");
            GDict r = screens.Results[0];
            Assert.That(r.Get("invalid"), Is.EqualTo(true));
            Assert.That(r.Get("won"), Is.EqualTo(false));
            Assert.That(r.Get("xp"), Is.EqualTo(0L));
            Assert.That(History().Count, Is.EqualTo(0), "a match that does not count is not recorded");
            Assert.That(end.WentBack, Is.False, "the results' own way out");
        }

        // this phone's guard, registered before the match's first frame, with what it found before
        static Guard GuardWith(params string[] found)
        {
            var guard = new Guard("0123456789abcdef", "", new List<string>(), null, new NetarenaHooksTests.LinesLog());
            foreach (string reason in found)
                guard.Flag(reason);
            Services.Register<Guard>(guard);
            return guard;
        }

        [Test]
        public void TheGuardFindingSomethingInTheFightMakesItInvalidAndLeavesTheRoom()
        {
            Guard guard = GuardWith();
            ScriptedPeer p = InRoundOnesFight();
            guard.Flag("memory");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Tampered));
            Assert.That(hud.Words, Has.Member("ShowCenter INTEGRITY CHECK FAILED|this match will not count (memory)"));
            Assert.That(arena.Invalid, Is.True);
            Frame();
            Assert.That(p.Out[p.Out.Count - 1][0], Is.EqualTo(ClientMsg.Leave), "out of the room at once: the other side wins there");
            Assert.That(asks[asks.Count - 1].Get("leave"), Is.EqualTo(true));
            Run(2900);
            Assert.That(screens.Results.Count, Is.EqualTo(0));
            Run(500);
            Assert.That(screens.Results.Count, Is.EqualTo(1), "the results after RESULTS_DELAY_VOID_S");
            GDict r = screens.Results[0];
            Assert.That(r.Get("invalid"), Is.EqualTo(true));
            Assert.That(r.Get("won"), Is.EqualTo(false));
            Assert.That(r.Get("xp"), Is.EqualTo(0L));
            Run(3000);
            Assert.That(History().Count, Is.EqualTo(0), "a match that does not count is not recorded, not as LEFT either");
            Assert.That(net.Peers.Count, Is.EqualTo(1), "no way back");
            Assert.That(end.WentBack, Is.False, "the results' own way out");
            Assert.That(done, Is.EqualTo(0));
        }

        [Test]
        public void WhatTheGuardFoundBeforeTheMatchEndsItAtOnce()
        {
            GuardWith("speed", "signature");
            Seat();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Tampered));
            Assert.That(hud.Words, Has.Member("ShowCenter INTEGRITY CHECK FAILED|this match will not count (signature)"), "_ready's order");
            Assert.That(asks[asks.Count - 1].Get("leave"), Is.EqualTo(true), "the seat given back");
            Run(2800);
            Assert.That(end.WentBack, Is.False, "the words first");
            Run(400);
            Assert.That(end.WentBack, Is.True, "not counted: back to the lobby");
            Assert.That(screens.Results.Count, Is.EqualTo(0));
            Assert.That(History().Count, Is.EqualTo(0));
        }

        [Test]
        public void TheGuardFindingSomethingAfterTheResultOnlyKeepsItOutOfTheRecord()
        {
            Guard guard = GuardWith();
            ScriptedPeer p = InRoundOnesFight();
            Say(p, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.RoundsWon;
                m.Result.Tick = 1200;
            });
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
            guard.Flag("speed");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result), "decided already");
            Assert.That(arena.Invalid, Is.True);
            Assert.That(hud.Words, Has.No.Member("ShowCenter INTEGRITY CHECK FAILED|this match will not count (speed)"));
            Run(3500);
            Assert.That(screens.Results.Count, Is.EqualTo(1));
            Assert.That(screens.Results[0].Get("invalid"), Is.EqualTo(true));
            Assert.That(History().Count, Is.EqualTo(0));
        }

        [Test]
        public void TheGuardIsHeardNoMoreOnceTheMatchsSceneIsGone()
        {
            Guard guard = GuardWith();
            InRoundOnesFight();
            UnityEngine.Object.DestroyImmediate(matchGo);
            int said = hud.Words.Count;
            guard.Flag("memory");
            Assert.That(hud.Words.Count, Is.EqualTo(said));
        }

        [Test]
        public void RoomFullBeforeTheMatchSaysRoomFull()
        {
            Seat();
            Frame();
            net.Last.Open();
            Frame();
            Close(net.Last, Kick(MatchKick.RoomFull));
            Frame();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.RoomFull));
            Assert.That(hud.Words, Has.Member("ShowCenter ROOM FULL|THE MATCH DID NOT START"));
            Assert.That(Notice(), Is.EqualTo("ROOM FULL / " + OnlineEnd.NOT_STARTED_NOTICE));
            Assert.That(History().Count, Is.EqualTo(0));
            Run(2700);
            Assert.That(end.WentBack, Is.True);
        }

        [Test]
        public void WhoLeavesAMatchWithAMateInItLeavesHisTeamToPlayOn()
        {
            Seat();
            Frame();
            ScriptedPeer p = net.Last;
            Assert.That(NetarenaHooks.Mates(arena.View), Is.False, "nobody is there yet");
            Join(p, MatchPhase.Lobby, 0, 0, 0);
            Assert.That(NetarenaHooks.Mates(arena.View), Is.True);
            Say(p, m =>
            {
                m.Type = RoomMsg.Roster;
                for (int i = 0; i < 4; i++)
                    m.Roster.Players[m.Roster.Count++] = new MatchRosterPlayer
                    {
                        Slot = (byte)i, Team = (byte)(i / 2), Flags = i == 1 ? RosterFlags.Left : RosterFlags.Connected, Name = "P" + i, Outfit = "default",
                    };
            });
            Frame();
            Assert.That(NetarenaHooks.Mates(arena.View), Is.False, "the mate has left: the match ends with him");
        }

        [TestCase(true, "THE CUP DECIDES THIS MATCH", "THE CUP DECIDES THIS MATCH. LOOK AT YOUR CUP.")]
        [TestCase(false, "THE MATCH DID NOT START", "ORANGE TEAM left before the match began.")]
        public void AnEarlyEndOfACupsMatchAndOfAPaidRoomsNeverSaysThatNothingWasCounted(bool cup, string sub, string said)
        {
            Seat();
            end.Stake = () => cup ? MatchStake.Cup : MatchStake.Entry;
            Frame();
            ScriptedPeer p = net.Last;
            Join(p, MatchPhase.Lobby, 0, 0, 0);
            Assert.That(NetarenaHooks.Begun(arena.View), Is.False, "the room waits for its players");
            Round(p, MatchPhase.Prep, 1, 0, 600);
            Frame();
            Assert.That(NetarenaHooks.Begun(arena.View), Is.True, "from the first preparation on the room counts it");
            Say(p, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.OtherSideLeft;
                m.Result.Tick = 300;
            });
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.OtherLeft));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|" + sub));
            Assert.That(Notice(), Is.EqualTo("OPPONENT LEFT / " + said));
            foreach (string text in new[] { OnlineEnd.NOT_STARTED_NOTICE, "The connection was lost before the match began. Nothing was counted." })
            {
                Assert.That(OnlineEnd.Settled(text, MatchStake.Cup), Is.EqualTo(OnlineEnd.CUP_NOTICE));
                Assert.That(OnlineEnd.Settled(text, MatchStake.Entry), Is.EqualTo(text.Replace(" Nothing was counted.", "")));
                Assert.That(OnlineEnd.Settled(text, MatchStake.None), Is.EqualTo(text));
            }
        }

        [Test]
        public void TheOtherSideLeavingBeforeTheFirstFightCountsNothingAndGoesBack()
        {
            Seat();
            Frame();
            ScriptedPeer p = net.Last;
            Join(p, MatchPhase.Lobby, 0, 0, 0);
            Round(p, MatchPhase.Prep, 1, 0, 600);
            Frame();
            Assert.That(arena.Counted, Is.False, "round 1's PREP");
            // the room ends the match from its first PREP once a side has nobody left (rules.js leave)
            Say(p, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.OtherSideLeft;
                m.Result.Tick = 300;
            });
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.OtherLeft));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|THE MATCH DID NOT START"), "team_arena_net.gd _on_net_ended before _counted");
            Assert.That(hud.Words, Has.No.Member("ShowCenter OPPONENT LEFT|YOU WIN"), "no forfeit win: the match never began here");
            Assert.That(Notice(), Is.EqualTo("OPPONENT LEFT / ORANGE TEAM left before the match began. Nothing was counted."));
            Assert.That(arena.CalledOff, Is.True);
            Run(2500);
            Assert.That(end.WentBack, Is.False, "the words for 2.6 s");
            Run(200);
            Assert.That(end.WentBack, Is.True, "then back to the lobby");
            Assert.That(match.Left, Is.True, "the old room left on the way out");
            Assert.That(p.ClosedHere, Is.True);
            Assert.That(screens.Results.Count, Is.EqualTo(0), "no results");
            Assert.That(History().Count, Is.EqualTo(0), "nothing recorded");
            Assert.That(done, Is.EqualTo(0), "Done held: the way back is the app's (NetarenaHooks)");
        }

        // ------------------------------------------------------------------ the RESULT

        [Test]
        public void TheResultOpensTheResultsAfterTheBandAndRecordsTheWinOnce()
        {
            ScriptedPeer p = InRoundOnesFight();
            Round(p, MatchPhase.End, 1, 1200, 1800, 600, winner: 0, score0: 5);
            Say(p, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.RoundsWon;
                m.Result.Tick = 1200;
                m.Result.Count = 2;
                m.Result.Players[0] = new MatchResultPlayer { Slot = 0, Team = 0, Kills = 4, Deaths = 1, Damage = 640, Headshots = 3 };
                m.Result.Players[1] = new MatchResultPlayer { Slot = 2, Team = 1, Kills = 1, Deaths = 3, Damage = 200 };
            });
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result), "RESULT read, the socket still open");
            Assert.That(hud.Words, Has.Member("ShowResult VICTORY!|5  -  0"));
            Run(4000);
            Assert.That(screens.Results.Count, Is.EqualTo(0), "results_delay: RoundRules.results_at of the band");
            Run(300);
            Assert.That(screens.Results.Count, Is.EqualTo(1));
            GDict r = screens.Results[0];
            Assert.That(r.Get("won"), Is.EqualTo(true));
            Assert.That(r.Get("kills"), Is.EqualTo(4L), "the room's numbers");
            Assert.That(r.Get("damage"), Is.EqualTo(640L));
            Assert.That(History().Count, Is.EqualTo(1), "_record_decided");
            var h = (GDict)History()[0];
            Assert.That(h.Get("result"), Is.EqualTo("won"));
            Assert.That(h.Get("mode"), Is.EqualTo("duo"));

            // the room closes the socket 10 s after its RESULT: the scene stays for the results
            Close(p, 1000);
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over));
            Assert.That(match.OverForGood, Is.True);
            Run(3000);
            Assert.That(done, Is.EqualTo(0), "Done held: the results' LOBBY or PLAY AGAIN leave the scene");
            Assert.That(match.EndHeld, Is.True);
            Assert.That(net.Peers.Count, Is.EqualTo(1), "no way back after the RESULT");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
            Assert.That(screens.Results.Count, Is.EqualTo(1));
            Assert.That(History().Count, Is.EqualTo(1), "recorded once");
            Assert.That(end.WentBack, Is.False);
        }

        [Test]
        public void PlayAgainLeavesTheOldRoomFirst()
        {
            ScriptedPeer p = InRoundOnesFight();
            Say(p, m =>
            {
                m.Type = RoomMsg.Result;
                m.Result.Winner = 0;
                m.Result.Reason = (byte)ResultReason.OtherSideLeft;
                m.Result.Tick = 900;
            });
            Frame();
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"));
            var again = new OnlineRematch(match);
            again.LeaveSession();
            again.LeaveSession();
            Assert.That(match.Left, Is.True);
            Assert.That(p.Out[p.Out.Count - 1][0], Is.EqualTo(ClientMsg.Leave), "LEAVE in the 10 s the socket is still open");
            Assert.That(p.ClosedHere, Is.True);
            Assert.That(GV.Truthy(asks[asks.Count - 1].Get("leave", false)), Is.True, "{leave: true} to wa-api");
            int sent = asks.Count;
            Run(1000);
            Assert.That(asks.Count, Is.EqualTo(sent), "once");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result), "the RESULT's end stays");
            Assert.That(net.Peers.Count, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ leaving

        [Test]
        public void QuitMatchWhileTheLineIsLostClosesTheWayBack()
        {
            ScriptedPeer first = InRoundOnesFight();
            Close(first, 1006);
            Frame();
            Close(net.Last, 1006);              // the way back's first socket fails: the match is Over until the next
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Over));
            Assert.That(match.Rejoining, Is.True);
            arena.RecordLeft();                 // QUIT MATCH: the record first (PauseMenu), then out
            match.Quit();
            Assert.That(match.Left, Is.True);
            Assert.That(match.Rejoining, Is.False);
            Assert.That(GV.Truthy(asks[asks.Count - 1].Get("leave", false)), Is.True, "{leave: true} to wa-api");
            int sockets = net.Peers.Count;
            Run(3000);
            Assert.That(net.Peers.Count, Is.EqualTo(sockets), "no more sockets");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Left));
            Assert.That(History().Count, Is.EqualTo(1), "LEFT once");
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
            Assert.That(done, Is.EqualTo(1), "Done told: TeamArenaNetEntry's way back");
        }

        [Test]
        public void TheEntrysBackLeavesForGoodAndTellsDone()
        {
            ScriptedPeer first = InRoundOnesFight();
            match.Leave();
            Assert.That(first.Out[first.Out.Count - 1][0], Is.EqualTo(ClientMsg.Leave));
            Frame();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Left));
            Assert.That(done, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"), "a counted match left counts as LEFT");
            Run(3000);
            Assert.That(net.Peers.Count, Is.EqualTo(1), "no way back for a player who left");
            Assert.That(done, Is.EqualTo(1), "once");
        }

        [TestCase("nobody", "NO MATCH FOUND", QuickSearch.NOBODY_TEXT)]
        [TestCase("banned", "NO MATCH FOUND", Searches.BANNED_FOR_GOOD)]
        [TestCase("version", ServerApi.UPDATE_TITLE, ServerApi.UPDATE_TEXT)]
        public void NoSeatTellsDoneAtOnceAndSaysWhy(string err, string title, string text)
        {
            replies[0](new ServerReply { Ok = false, Err = err });
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Failed));
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.NoSeat));
            Assert.That(done, Is.EqualTo(1));
            Assert.That(hud.Words, Is.EqualTo(new[] { "ShowCenter " + title + "|THE MATCH DID NOT START" }));
            Assert.That(OnlineEnd.MatchNotice, Is.EqualTo(new List<object> { title, text }), "the lobby says why");
            Assert.That(History().Count, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ the match's talk

        [Test]
        public void TheTalkRoomIsTheSeatsServerRoomsKeptThroughTheWayBackAndLeftOnTheWayOut()
        {
            var room = new TalkRoomStub();
            Services.Register<IMatchTalkRoom>(room);   // (the Cloud's, at the merge: TODO(lan))
            OnlineTalk talkOn = matchGo.GetComponent<OnlineTalk>();
            Assert.That(talkOn, Is.Not.Null);
            talkOn.Step();
            Assert.That(room.Enters, Is.EqualTo(0), "no seat, no WELCOME");
            ScriptedPeer first = InRoundOnesFight();
            talkOn.Step();
            Assert.That(room.Enters, Is.EqualTo(1), "in at the WELCOME");
            Assert.That(talkOn.Entered, Is.EqualTo("q-end-test"), "the seat's server room");
            Assert.That(room.Name, Is.EqualTo(MatchTalkKeys.Room("q-end-test")));
            Assert.That(room.Seats.Count, Is.EqualTo(4), "the match's seats");
            Assert.That(NetarenaHooks.Net.SendChat("gl hf"), Is.EqualTo(""), "the HUD's line to the room");
            Assert.That(room.Said, Is.EqualTo(new[] { "gl hf" }));

            Close(first, 1006);                     // the line lost, then back on the seat's ticket
            Frame();
            talkOn.Step();
            Assert.That(match.Rejoining, Is.True);
            Assert.That(talkOn.InSession, Is.True, "the talk room stays while the line comes back");
            Join(net.Last, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            talkOn.Step();
            Assert.That(match.Rejoining, Is.False);
            Assert.That(room.Enters, Is.EqualTo(1), "the same server room: not entered again");
            Assert.That(room.Leaves, Is.EqualTo(0));

            end.Back();                             // the way back to the lobby (NetarenaHooks' way out)
            Assert.That(room.Leaves, Is.EqualTo(1), "arena.gd leave_session: the talk room left first");
            Assert.That(match.Left, Is.True);
            talkOn.Step();
            Assert.That(room.Enters, Is.EqualTo(1), "never in again in this scene");
            Assert.That(NetarenaHooks.Net.SendChat("bye"), Is.EqualTo(OnlineNetView.OFF));
        }

        // ------------------------------------------------------------------ the fakes

        /// The Cloud's relay match room as the talk uses it (IMatchTalkRoom; TODO(lan)): what it was told, chat lines kept.
        sealed class TalkRoomStub : IMatchTalkRoom
        {
            public int Enters, Rosters, Leaves;
            public string Name = "";
            public List<object> Seats = new List<object>();
            public readonly List<string> Said = new List<string>();
            bool inRoom;

            public event Action<string, string, bool> ChatFrom { add { } remove { } }
            public event Action<long, string> StickerFrom { add { } remove { } }

            public void Enter(string room, byte[] aes, byte[] mac, long size, List<object> roster)
            {
                Enters++;
                Name = room;
                Seats = roster;
                inRoom = true;
            }

            public void Roster(List<object> roster)
            {
                Rosters++;
                Seats = roster;
            }

            public void Leave()
            {
                Leaves++;
                inRoom = false;
            }

            public bool InSession => inRoom;
            public string IdOf(long slot) => "";

            public string SendChat(string text, bool teamOnly = false)
            {
                Said.Add(text);
                return "";
            }

            public string SendQuick(long id, bool teamOnly = false) => "";
            public string SendSticker(long id) => "";
            public string SendMarker(GVec3 pos) => "";
            public void LiveMarkers(List<KeyValuePair<string, GVec3>> into) => into.Clear();
            public bool VoiceMate(string id) => false;
            public long VoiceMates() => 0;
            public (long Mates, long Takers) TeamLineMates() => (0, 0);
        }

        /// The match's sockets: each one the match makes is a ScriptedPeer (Last: the newest); RefuseNew: closed as made.
        internal sealed class ScriptedNet : INetFactory
        {
            public readonly List<ScriptedPeer> Peers = new List<ScriptedPeer>();
            public bool RefuseNew;
            public ScriptedPeer Last => Peers.Count > 0 ? Peers[Peers.Count - 1] : null;

            public IWebSocketPeer NewWebSocket()
            {
                var p = new ScriptedPeer();
                if (RefuseNew)
                    p.Gone(1006);
                Peers.Add(p);
                return p;
            }

            public IUdpPeer NewUdp() => throw new InvalidOperationException("WolfArena: the match socket uses no UDP");
        }

        /// One socket, the room's side in the test's hands: Open, Say (a room message, encoded), Gone (the room closes it
        /// with a code); what the phone sent (Out) and whether it closed it (ClosedHere).
        internal sealed class ScriptedPeer : IWebSocketPeer
        {
            readonly Queue<byte[]> inbox = new Queue<byte[]>();
            public readonly List<byte[]> Out = new List<byte[]>();
            public string Url = "";
            public WsState State = WsState.Connecting;
            public bool ClosedHere;
            int closeCode = -1;
            string closeReason = "";

            public void Open() => State = WsState.Open;
            public void Say(MatchRoomMessage m) => inbox.Enqueue(MatchCodec.EncodeRoom(m));

            public void Gone(int code)
            {
                closeCode = code;
                State = WsState.Closed;
            }

            public string[] SupportedProtocols { get; set; } = new string[0];
            public string[] HandshakeHeaders { get; set; } = new string[0];
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }

            public int ConnectToUrl(string url)
            {
                Url = url;
                return 0;
            }

            public void Poll() { }
            public WsState GetReadyState() => State;
            public int GetAvailablePacketCount() => State == WsState.Open ? inbox.Count : 0;
            public byte[] GetPacket() => State == WsState.Open && inbox.Count > 0 ? inbox.Dequeue() : new byte[0];

            public int Send(byte[] data)
            {
                if (State != WsState.Open)
                    return 1;
                Out.Add((byte[])data.Clone());
                return 0;
            }

            public int GetCurrentOutboundBufferedAmount() => 0;

            public void Close(int code = 1000, string reason = "")
            {
                if (State != WsState.Closed)
                {
                    ClosedHere = true;
                    closeCode = code;
                    closeReason = reason ?? "";
                }
                State = WsState.Closed;
            }

            public int GetCloseCode() => closeCode;
            public string GetCloseReason() => closeReason;
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }

        /// The screens over the match: the results opened, each with its result.
        sealed class EndScreens : IMatchScreens
        {
            public readonly List<GDict> Results = new List<GDict>();
            public bool PauseOpen => false;
            public void ShowResults(GDict result, Arena arena) => Results.Add(result);
            public void OpenPause(Arena arena, Action closed) { }
            public void ClosePause() { }
            public void AppPaused() { }
            public void Back() { }
        }
    }
}
