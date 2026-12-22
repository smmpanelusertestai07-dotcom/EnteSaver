// unity/sp-start, tests only: Assets/WolfArena/Tests/UI/Search/LobbyChallengeHeldTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/LobbyOnline.Codes.cs on two online phones: each a whole Cloud on the relay in memory (Net.Protocol's
// MemRelay through ChallengePhones, as CloudMatchCodeTests plays them) with its own lobby search side (LobbyOnline on a
// fake ticket desk and lobby), the Cloud's CodeRelay events handed to both sides as App/MatchmakeHooks.cs hands them to
// the app's one (each side takes only its own Cloud's). A DUEL 1 VS 1 challenge, LEADA (A) to JOINB (B), accepted:
//   held         A's room ticket starts and holds the challenge; its code goes in the challenge's match room
//                (Cloud.SendMatchCode) at once and every CodeRelay.AGAIN_S while the room waits for its players; B's lobby
//                asks once with it (team 1) and takes it (B's wait over, the room left); the ticket's end lets the
//                challenge go, quietly once its code went (no "can"), with "can" before that (DUEL CANCELLED on B)
//   called off   CANCEL or BLOCK while held: A's ticket stops ({leave: true} once) and no code goes after it; B, still
//                waiting in the room before the code went, hears "can"
//   refused      B's lobby busy, or unable to ask: B says "bye" (Cloud.RefuseChallengeCode) and A's ticket stops at
//                once with OPPONENT LEFT (ChallengeLeft with the challenge's own room); A's lobby unable to start the
//                room: A says "bye" (Cloud.RefuseChallengeRoom) and B's lobby says OPPONENT LEFT, never DUEL CANCELLED
//                (lobby_friends.gd _on_net_session's end_session("left"), arena.gd's words)
// Nothing here talks to a network.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyChallengeHeldTests
    {
        const string CODE = "333333";

        MemRelay relay;
        MemRelay.Phone a, b;
        TicketDesk deskA, deskB;
        FakeLobby lobbyA, lobbyB;
        LobbyOnline onlineA, onlineB;
        UiFonts fonts;
        string room = "";                                    // the challenge's match room
        readonly List<string> failedB = new List<string>();  // B's invite_failed: DUEL CANCELLED there (SocialFriends)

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
            deskA = new TicketDesk();
            deskB = new TicketDesk();
            lobbyA = new FakeLobby();
            lobbyB = new FakeLobby();
            onlineA = new LobbyOnline(deskA.NewSearch, () => a.C);
            onlineB = new LobbyOnline(deskB.NewSearch, () => b.C);
            onlineA.Attach(lobbyA);
            onlineB.Attach(lobbyB);
            Hear();
            room = "";
            failedB.Clear();
            b.C.InviteFailed += who => failedB.Add(who);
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

        // the Cloud's CodeRelay events to both phones' search sides (App/MatchmakeHooks.cs: the app's one side)
        void Hear()
        {
            CodeRelay.ResetForTests();
            CodeRelay.ChallengeTaken += (c, id, name) =>
            {
                onlineA.ChallengeTaken(c, id, name);
                onlineB.ChallengeTaken(c, id, name);
            };
            CodeRelay.CodeHeard += (c, kind, code, from) =>
            {
                onlineA.CodeHeard(c, kind, code, from);
                onlineB.CodeHeard(c, kind, code, from);
            };
            CodeRelay.ChallengeLeft += (c, matchRoom, name) =>
            {
                onlineA.ChallengeLeft(c, matchRoom, name);
                onlineB.ChallengeLeft(c, matchRoom, name);
            };
            CodeRelay.OtherVersion += (c, kind, code, id, name) =>
            {
                onlineA.OtherVersion(c, kind, code, id, name);
                onlineB.OtherVersion(c, kind, code, id, name);
            };
        }

        /// One frame as the app runs it: the services' steps (each phone's Cloud, and the relay between them), then
        /// each lobby's search side (MatchmakeHooks.Step).
        void Frame(double dt = 0.016)
        {
            relay.Frame(dt);
            onlineA.Process(dt);
            onlineB.Process(dt);
        }

        void Run(double seconds, double dt = 0.016)
        {
            int n = (int)Math.Ceiling(seconds / dt);
            for (int i = 0; i < n; i++)
                Frame(dt);
        }

        void Until(Func<bool> done, string what, int most = 300)
        {
            for (int i = 0; i < most; i++)
            {
                Frame();
                if (done())
                    return;
            }
            Assert.Fail(what);
        }

        /// A challenges B, B's popup shows it, B accepts; frames until A's lobby heard the "acc" (`heard`: its room
        /// ticket's "new" by default).
        void Accepted(Func<bool> heard = null)
        {
            ChallengePhones.Challenge(relay, a, b);
            Run(2.0);
            b.C.Answer(true);
            room = ChallengePhones.RoomOf(b.C);
            Assert.That(room, Is.Not.Empty, "B waits in the challenge's match room");
            Until(heard ?? (() => deskA.Asks.Count > 0), "A's lobby hears the acc");
        }

        /// wa-api's wait answer to A's oldest open ask: the room's code, A (its owner) on team 0, and B on team 1 once
        /// `bothIn`.
        void RoomWait(bool bothIn)
        {
            var members = new List<object> { Member("LEADA", 0L, true) };
            if (bothIn)
                members.Add(Member("JOINB", 1L, false));
            var d = new GDict();
            d["wait"] = true;
            d["retry_ms"] = 500L;
            d["code"] = CODE;
            d["owner"] = true;
            d["members"] = members;
            deskA.Answer(new ServerReply { Ok = true, Data = d });
        }

        static GDict Member(string name, long team, bool owner)
        {
            var m = new GDict();
            m["name"] = name;
            m["team"] = team;
            m["owner"] = owner;
            return m;
        }

        /// The room's code reached A's ticket and went to B, whose lobby asked with it (and took it).
        void CodeToB()
        {
            RoomWait(false);
            Until(() => deskB.Asks.Count > 0, "B's lobby asks with the code");
        }

        int CodesSent() => ChallengePhones.RoomPackets(a, room);

        static string NoticeTitle(FakeLobby l) => l.Dialogs.Modal?.Q<Label>("Title")?.text;

        static string NoticeText(FakeLobby l) => l.Find("NoticeText")?.text;

        // ------------------------------------------------------------------------------------- a challenge while B searches

        [Test]
        public void AFriendsChallengeHoldsBsQuickMatchUntilItIsAnswered()
        {
            Assert.That(onlineB.Start(lobbyB, "quick", 1), Is.EqualTo(""));
            deskB.Wait(1);
            Run(0.3);
            Assert.That(onlineB.SearchKind(), Is.EqualTo("quick"));
            Assert.That(deskB.Leaves, Is.EqualTo(0));
            ChallengePhones.Challenge(relay, a, b);
            Frame();
            Assert.That(b.C.AnswerWaiting(), Is.True, "B's popup is up");
            Assert.That(deskB.Leaves, Is.EqualTo(1), "nobody is paired with B meanwhile");
            int asks = deskB.Asks.Count;
            Run(5.0);
            Assert.That(deskB.Asks.Count, Is.EqualTo(asks));
            Assert.That(onlineB.SearchKind(), Is.EqualTo("quick"), "the search tab stays");
            b.C.Answer(false);
            Frame();
            Assert.That(deskB.Asks.Count, Is.EqualTo(asks + 1), "DECLINE: the search goes on");
            Assert.That(deskB.Last["mode"], Is.EqualTo((long)MatchMode.Solo));
        }

        [Test]
        public void AnAcceptedChallengeEndsBothSearches_AndNobodyElseIsPairedMeanwhile()
        {
            onlineA.Start(lobbyA, "quick", 1);
            onlineB.Start(lobbyB, "quick", 1);
            deskA.Wait(2);
            deskB.Wait(2);
            ChallengePhones.Challenge(relay, a, b);
            Run(1.0);
            Assert.That(deskA.Leaves, Is.EqualTo(1), "A waits for its own challenge's answer");
            Assert.That(deskB.Leaves, Is.EqualTo(1));
            int asksB = deskB.Asks.Count;
            deskA.Asks.Clear();
            b.C.Answer(true);
            Until(() => deskA.Asks.Count > 0, "A's lobby hears the acc");
            Assert.That(deskA.Asks[0]["code"], Is.EqualTo("new"), "the challenge's room, no quick match in between");
            Assert.That(onlineA.SearchKind(), Is.EqualTo(""));
            Run(1.0);
            Assert.That(deskB.Asks.Count, Is.EqualTo(asksB), "B, its match on the way, searches for nobody else");
            RoomWait(false);
            Until(() => deskB.Asks.Count > asksB, "B's lobby asks with the code");
            Assert.That(deskB.Last["code"], Is.EqualTo(CODE));
            Assert.That(onlineB.SearchKind(), Is.EqualTo(""));
            Assert.That(deskA.Leaves, Is.EqualTo(0));
            Assert.That(deskB.Leaves, Is.EqualTo(1), "each search left once");
        }

        // ------------------------------------------------------------------------------------- held

        [Test]
        public void TheCodeGoesWhileHeld_BTakesItOnce_AndTheSeatLetsTheChallengeGoQuietly()
        {
            Accepted();
            Assert.That(deskA.Asks[0]["code"], Is.EqualTo("new"), "the challenger's room on the match server");
            Assert.That(a.C.HoldsChallenge(room), Is.True, "held for its room ticket (Cloud.HoldChallenge)");
            Assert.That(CodesSent(), Is.EqualTo(0), "no code before the match server gave one");

            CodeToB();
            Assert.That(CodesSent(), Is.EqualTo(1), "the code went in the match room at once");
            Assert.That(deskB.Searches, Is.EqualTo(1));
            Assert.That(deskB.Last["code"], Is.EqualTo(CODE));
            Assert.That(deskB.Last["team"], Is.EqualTo(1L), "the challenge's other side");
            Assert.That(onlineB.Room.Kind, Is.EqualTo("challenge"));
            Assert.That(onlineB.Room.Other, Is.EqualTo("LEADA"), "B's notices name the challenger");
            Assert.That(ChallengePhones.RoomOf(b.C), Is.EqualTo(""), "taken (Cloud.TakeChallengeCode): B left the match room");
            Assert.That(ChallengePhones.AcceptMsOf(b.C), Is.EqualTo(0L), "B's wait is over: no DUEL CANCELLED after JOIN_TIMEOUT_MS");
            Assert.That(ChallengePhones.RoomPackets(b, room), Is.EqualTo(0), "taken: no \"bye\"");
            Assert.That(a.C.HoldsChallenge(room), Is.True);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id), "WAITING FOR JOINB... and its CANCEL stay");

            // While the room waits for its players the code goes again every AGAIN_S; B asked once.
            Run(3.0);
            Assert.That(CodesSent(), Is.InRange(3, 5), "again every CodeRelay.AGAIN_S");
            Assert.That(deskB.Searches, Is.EqualTo(1), "B asked once");

            // B in the room: A's START, then the seat; the ticket's end lets the challenge go, calling nothing off.
            RoomWait(true);
            Frame();
            Assert.That(deskA.Last["start"], Is.EqualTo(true), "A's START: both sides hold a player");
            int sent = CodesSent();
            deskA.Seat((int)MatchMode.Solo);
            Assert.That(lobbyA.Loads, Is.EqualTo(new[] { true }), "A's online match loads");
            Frame();
            Assert.That(a.C.HoldsChallenge(room), Is.False, "the hold let go once the ticket ended");
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(""), "the match room left");
            Run(20.0, 0.1);
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(0), "its code went: quietly, no \"can\"");
            Assert.That(failedB, Is.Empty, "no DUEL CANCELLED on B");
            Assert.That(CodesSent(), Is.EqualTo(sent), "no code after the START");
            Assert.That(deskA.Leaves, Is.EqualTo(0), "a seated ticket is not left");
        }

        // ------------------------------------------------------------------------------------- called off

        [Test]
        public void CancelWhileHeld_AfterTheCodeWent_StopsTheTicketOnce_AndNoCodeGoesAfter()
        {
            Accepted();
            CodeToB();
            Run(0.5);
            Assert.That(deskA.Leaves, Is.EqualTo(0));
            a.C.CancelInvite();                         // (CANCEL on A's WAITING FOR JOINB...)
            int sent = CodesSent();
            Frame();
            Assert.That(deskA.Leaves, Is.EqualTo(1), "the room ticket stops: {leave: true}");
            Assert.That(onlineA.RoomBusy(), Is.False);
            Run(3.0);
            Assert.That(deskA.Leaves, Is.EqualTo(1), "once");
            Assert.That(CodesSent(), Is.EqualTo(sent), "no code after the challenge was called off");

            // B, out of the room already, learns it as A's room goes (its ticket's end: DUEL CANCELLED there).
            deskB.Fail("code");
            Assert.That(NoticeTitle(lobbyB), Is.EqualTo(RoomTickets.DUEL_CANCELLED));
            Assert.That(NoticeText(lobbyB), Is.EqualTo("LEADA could not be reached: the duel did not start."));
        }

        [Test]
        public void CancelWhileHeld_BeforeTheCodeWent_StopsTheTicket_AndBStillWaitingHearsIt()
        {
            Accepted();
            a.C.CancelInvite();
            Frame();
            Assert.That(deskA.Leaves, Is.EqualTo(1), "the room ticket stops");
            Until(() => failedB.Count > 0, "B hears \"can\" in its wait");
            Assert.That(failedB, Is.EqualTo(new[] { "LEADA" }), "DUEL CANCELLED on B");
            Run(2.0);
            Assert.That(deskA.Leaves, Is.EqualTo(1), "once");
            Assert.That(CodesSent(), Is.EqualTo(0));
            Assert.That(deskB.Asks, Is.Empty);
        }

        [Test]
        public void BlockWhileHeld_StopsTheTicketOnce()
        {
            Accepted();
            CodeToB();
            int sent = CodesSent();
            a.C.DropPlayer(b.Id);                       // (BLOCK on JOINB: SocialFriends drops the player, then blocks)
            a.Game.Block(b.Id, "JOINB");
            Frame();
            Assert.That(deskA.Leaves, Is.EqualTo(1), "the room ticket stops");
            Run(3.0);
            Assert.That(deskA.Leaves, Is.EqualTo(1), "once");
            Assert.That(CodesSent(), Is.EqualTo(sent), "no code to a blocked player");
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
        }

        [Test]
        public void TheTicketEndingBeforeTheCodeWent_CallsTheChallengeOff()
        {
            Accepted();
            deskA.Fail("bad");                          // (the match server refused the room)
            Assert.That(NoticeTitle(lobbyA), Is.EqualTo(RoomTickets.DUEL_CANCELLED), "A's own notice");
            Frame();
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""), "the hold let go");
            Until(() => failedB.Count > 0, "B hears \"can\" in its wait");
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(1), "no code went: called off (cancel_invite)");
            Assert.That(failedB, Is.EqualTo(new[] { "LEADA" }), "DUEL CANCELLED on B");
            Assert.That(CodesSent(), Is.EqualTo(0));
        }

        // ------------------------------------------------------------------------------------- refused

        [Test]
        public void BsLobbyBusy_RefusesTheCode_AndAsTicketStopsAtOnceWithOpponentLeft()
        {
            lobbyB.StartDisabled = true;                // (a match loading on B)
            Accepted();
            RoomWait(false);
            Until(() => deskA.Leaves > 0, "A hears B's bye");
            Assert.That(deskB.Asks, Is.Empty, "B asked for nothing");
            Assert.That(ChallengePhones.RoomOf(b.C), Is.EqualTo(""), "refused (Cloud.RefuseChallengeCode): B left the room");
            Assert.That(ChallengePhones.RoomPackets(b, room), Is.EqualTo(1), "B's one \"bye\"");
            Assert.That(onlineA.RoomBusy(), Is.False, "A's room ticket stopped (ChallengeLeft with the challenge's room)");
            Assert.That(NoticeTitle(lobbyA), Is.EqualTo(OnlineEnd.OPPONENT_LEFT));
            Assert.That(NoticeText(lobbyA), Is.EqualTo(LobbyOnline.LEFT_BEFORE));
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""), "A's challenge is over");
            Assert.That(lobbyB.Dialogs.Modal, Is.Null, "nothing over B's loading lobby");
            Run(20.0, 0.1);
            Assert.That(deskA.Leaves, Is.EqualTo(1), "once");
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(0), "B left: no \"can\"");
            Assert.That(failedB, Is.Empty, "B's own match goes on: no DUEL CANCELLED");
        }

        [Test]
        public void ACodeBsLobbyCannotAskWith_IsRefusedToo()
        {
            onlineB = new LobbyOnline(() => null, () => b.C);       // (B's match server client not there)
            onlineB.Attach(lobbyB);
            Hear();
            Accepted();
            RoomWait(false);
            Until(() => deskA.Leaves > 0, "A hears B's bye");
            Assert.That(NoticeTitle(lobbyB), Is.EqualTo(RoomTickets.DUEL_CANCELLED), "B's own notice says why");
            Assert.That(NoticeText(lobbyB), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(NoticeTitle(lobbyA), Is.EqualTo(OnlineEnd.OPPONENT_LEFT));
            Assert.That(ChallengePhones.RoomOf(b.C), Is.EqualTo(""));
        }

        [Test]
        public void ARoomAsLobbyCannotStart_IsOpponentLeftOnB_NeverDuelCancelled()
        {
            lobbyA.StartDisabled = true;                // (a match loading on A while its challenge waited)
            Accepted(() => lobbyB.Dialogs.Modal != null);
            Assert.That(deskA.Asks, Is.Empty, "no room on the match server");
            Assert.That(NoticeTitle(lobbyB), Is.EqualTo(OnlineEnd.OPPONENT_LEFT), "arena.gd's words, as Godot's B read them");
            Assert.That(NoticeText(lobbyB), Is.EqualTo(LobbyOnline.LEFT_BEFORE));
            Assert.That(ChallengePhones.RoomOf(b.C), Is.EqualTo(""), "B's wait is over: the room left");
            Assert.That(ChallengePhones.AcceptMsOf(b.C), Is.EqualTo(0L));
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""), "A's challenge is over (end_session's _outgoing = {})");
            Assert.That(ChallengePhones.RoomOf(a.C), Is.EqualTo(""));
            Assert.That(lobbyA.Dialogs.Modal, Is.Null, "nothing over A's loading lobby");
            Run(20.0, 0.1);                             // (past JOIN_TIMEOUT_MS)
            Assert.That(failedB, Is.Empty, "never DUEL CANCELLED on B");
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(0), "no \"can\"");
            Assert.That(ChallengePhones.RoomPackets(a, room), Is.EqualTo(1), "A's one \"bye\"");
            Assert.That(deskB.Asks, Is.Empty);
        }

        [Test]
        public void ARoomTheMatchServerCannotGiveA_IsItsNoticeOnA_AndOpponentLeftOnB()
        {
            onlineA = new LobbyOnline(() => null, () => a.C);       // (A's match server client not there)
            onlineA.Attach(lobbyA);
            Hear();
            Accepted(() => lobbyB.Dialogs.Modal != null);
            Assert.That(NoticeTitle(lobbyA), Is.EqualTo(RoomTickets.DUEL_CANCELLED), "A's own notice says why");
            Assert.That(NoticeText(lobbyA), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(NoticeTitle(lobbyB), Is.EqualTo(OnlineEnd.OPPONENT_LEFT));
            Run(20.0, 0.1);
            Assert.That(failedB, Is.Empty);
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(0));
        }

        // ------------------------------------------------------------------------------------- another version of the game

        /// `old`'s build has the gun numbers before this one's (cloud.gd numbers_clash).
        static void OlderGame(MemRelay.Phone old) =>
            CodeRelay.NumbersForTest = c => ReferenceEquals(c, old.C) ? Cloud.NumbersV() - 1 : Cloud.NumbersV();

        static string AnotherVersion(string name) =>
            name + " plays another version of the game: the match did not start. Both players need the latest update.";

        [Test]
        public void AChallengeWithAnOlderGame_IsAnotherVersionOnBothPhones_AndNothingElse()
        {
            OlderGame(b);
            Accepted();
            RoomWait(false);
            Until(() => lobbyA.Dialogs.Modal != null && lobbyB.Dialogs.Modal != null, "both phones say it at once");
            Assert.That(NoticeTitle(lobbyA), Is.EqualTo("ANOTHER VERSION"), "lobby_friends.gd _other_version");
            Assert.That(NoticeText(lobbyA), Is.EqualTo(AnotherVersion("JOINB")));
            Assert.That(NoticeTitle(lobbyB), Is.EqualTo("ANOTHER VERSION"));
            Assert.That(NoticeText(lobbyB), Is.EqualTo(AnotherVersion("LEADA")));
            Assert.That(deskB.Asks, Is.Empty, "B does not ask the match server");
            Assert.That(deskA.Leaves, Is.EqualTo(1), "A's room is let go");
            Assert.That(onlineA.RoomBusy(), Is.False);
            Assert.That(ChallengePhones.RoomOf(a.C) + ChallengePhones.RoomOf(b.C) + a.C.WaitingForId(), Is.EqualTo(""));
            lobbyA.Dialogs.CloseModal();
            lobbyB.Dialogs.CloseModal();
            Run(20.0, 0.1);
            Assert.That(failedB, Is.Empty, "no DUEL CANCELLED");
            Assert.That(lobbyA.Dialogs.Modal ?? lobbyB.Dialogs.Modal, Is.Null, "and nothing else later");
        }

        [Test]
        public void AChallengerWithTheOlderGame_ReadsUpdateNeeded_AndTheOtherPhoneAnotherVersion()
        {
            OlderGame(a);
            Accepted();
            deskA.Fail("version");
            Until(() => lobbyB.Dialogs.Modal != null, "B hears it at once");
            Assert.That(NoticeTitle(lobbyB), Is.EqualTo("ANOTHER VERSION"));
            Assert.That(NoticeText(lobbyB), Is.EqualTo(AnotherVersion("LEADA")));
            Assert.That(lobbyA.Texts(), Does.Contain("UPDATE NEEDED"));
            Run(20.0, 0.1);
            Assert.That(failedB, Is.Empty);
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(0));
        }
    }
}
