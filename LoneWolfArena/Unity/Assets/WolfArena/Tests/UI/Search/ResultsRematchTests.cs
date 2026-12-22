// rematch lane, tests only: Assets/WolfArena/Tests/UI/Search/ResultsRematchTests.cs (EditMode, WolfArena.UI.Tests).
// REMATCH after a 1 vs 1 on the match server, two phones in one process (RematchPhone: LEADA, seat 0, and JOINB, seat 1, each a
// whole Cloud on the relay in memory with its results up, its search side on a fake ticket desk). results_screen.gd's words
// and ways over what Unity has in the place of the Godot game's session: the match's talk room to ask in
// (Cloud.MatchTalk.Rematch.cs, Game/Online/OnlineRematch.cs), the fresh challenge's match on the match server
// (UI RematchLobby.cs). Held:
//   both want it     one challenge goes out, the other phone takes it by itself, both load the match: whoever asked first, or
//                    both at once; from the phone whose challenge the other takes
//   one of them not  he left (LOBBY), declines, blocks, is blocked, went silent, or this phone's net is gone: each screen ends in
//                    a clear line of the Godot game's, REMATCH to tap again, and nobody waits for good
//   no match         the match server does not start it (closed, another version, a ban, the other phone gone meanwhile)
//   not offered      after a forfeit (greyed), with no id of the other player (PLAY AGAIN)
// Nothing here talks to a network.
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class ResultsRematchTests
    {
        const string ROOM = "7f3a9c5e1b2d4f60718293a4b5c6d7e8";      // the match server's room of the first match
        const string ROOM_2 = "8e7d6c5b4a39281706f5e4d3c2b1a095";    // ... and of its rematch

        MemRelay relay;
        MemRelay.Phone pa, pb;
        TicketDesk deskA, deskB;
        RematchPhone a, b;
        UiFonts fonts;
        string code;                           // the code of the rematch's room on the match server

        [SetUp]
        public void SetUp()
        {
            code = "444444";
            Services.Reset();
            WolfArena.Game.Online.Searches.ResetForTests();
            RoomTickets.ResetForTests();
            RematchRelay.ResetForTests();
            ChallengePhones.Fresh();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(new FakeLog());
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
            (relay, pa, pb) = ChallengePhones.TwoPhones();
            Services.Register<IClock>(relay.Clock);
            deskA = new TicketDesk();
            deskB = new TicketDesk();
            a = new RematchPhone(pa, new LobbyOnline(deskA.NewSearch, () => pa.C), 0, fonts);
            b = new RematchPhone(pb, new LobbyOnline(deskB.NewSearch, () => pb.C), 1, fonts);
            relay.Turn = p => (p == pa ? a : b).Use();
            Hear();
        }

        [TearDown]
        public void TearDown()
        {
            a?.Dispose();
            b?.Dispose();
            a = b = null;
            RematchRelay.ResetForTests();
            ChallengePhones.Forget();
            RoomTickets.ResetForTests();
            WolfArena.Game.Online.Searches.ResetForTests();
            ResultsScreen.HeroFactory = () => new CapsuleHeroView();
            Services.Reset();
            fonts.Dispose();
        }

        // the Cloud's CodeRelay events to both phones' search sides (App/MatchmakeHooks.cs: the app's one side)
        void Hear()
        {
            CodeRelay.ChallengeTaken += (c, id, name) =>
            {
                a.Online.ChallengeTaken(c, id, name);
                b.Online.ChallengeTaken(c, id, name);
            };
            CodeRelay.CodeHeard += (c, kind, code, from) =>
            {
                a.Online.CodeHeard(c, kind, code, from);
                b.Online.CodeHeard(c, kind, code, from);
            };
            CodeRelay.ChallengeLeft += (c, matchRoom, name) =>
            {
                a.Online.ChallengeLeft(c, matchRoom, name);
                b.Online.ChallengeLeft(c, matchRoom, name);
            };
            CodeRelay.OtherVersion += (c, kind, code, id, name) =>
            {
                a.Online.OtherVersion(c, kind, code, id, name);
                b.Online.OtherVersion(c, kind, code, id, name);
            };
        }

        void Frame(double dt = 0.05)
        {
            relay.Frame(dt);
            a.Frame(dt);
            b.Frame(dt);
        }

        void Run(double seconds, double dt = 0.05)
        {
            int n = (int)Math.Ceiling(seconds / dt);
            for (int i = 0; i < n; i++)
                Frame(dt);
        }

        void Until(Func<bool> done, string what, double most = 10.0, double dt = 0.05)
        {
            for (double t = 0; t <= most; t += dt)
            {
                Frame(dt);
                if (done())
                    return;
            }
            Assert.Fail(what + " (A '" + Line(a) + "', B '" + Line(b) + "')");
        }

        static string Line(RematchPhone p) => p.Screen == null ? "" : p.Caption + (p.Button.Disabled ? " (off)" : "") + ": " + p.Status;

        // a match (the first; `room`: another), played to its end: both phones in its talk room, A won, both results up
        void MatchOver(ResultReason reason = ResultReason.RoundsWon, bool left = false, string room = ROOM)
        {
            a.View = new MatchView();
            b.View = new MatchView();
            a.EnterMatch(room, b.Name);
            b.EnterMatch(room, a.Name);
            Until(() => pa.C.MatchTalkIdOf(1) == pb.Id && pb.C.MatchTalkIdOf(0) == pa.Id, "each hears the other on its seat", 20.0);
            Run(2.0);
            a.Result(0, reason);
            b.Result(0, reason);
            a.ShowResults(b.Name, left);
            b.ShowResults(a.Name);
            Run(0.5);
        }

        static List<GDict> Challenges(MemRelay.Phone from, MemRelay.Phone to) =>
            from.SaidOn(Cloud.ROOT + "/u/" + to.Id).FindAll(d => GV.Str(d.Get("t", "")) == "inv");

        static void Tap(RematchPhone p)
        {
            p.Use();
            Assert.That(p.Button.Disabled, Is.False, "REMATCH can be tapped");
            p.Button.EmitPressed();
        }

        // the match server's part once a challenge was taken: `host`'s room, its code to the other phone, both seats
        void MatchMade(RematchPhone host, TicketDesk hostDesk, RematchPhone guest, TicketDesk guestDesk)
        {
            Until(() => hostDesk.Open > 0, host.Name + "'s results open the challenge's room");
            Assert.That(hostDesk.Last["code"], Is.EqualTo("new"));
            RoomWait(hostDesk, host.Name, guest.Name, false);
            Until(() => guestDesk.Open > 0, guest.Name + "'s results ask with the code");
            Assert.That(guestDesk.Last["code"], Is.EqualTo(code));
            Assert.That(guestDesk.Last["team"], Is.EqualTo(1L), "the challenge's other side");
            Until(() => hostDesk.Open > 0, "the host's ticket asks on");
            RoomWait(hostDesk, host.Name, guest.Name, true);
            Until(() => hostDesk.Open > 0, "the host's START");
            Assert.That(hostDesk.Last["start"], Is.EqualTo(true));
            host.Use();
            hostDesk.Seat((int)MatchMode.Solo);
            guest.Use();
            guestDesk.Seat((int)MatchMode.Solo);
        }

        void RoomWait(TicketDesk desk, string owner, string other, bool bothIn)
        {
            var members = new List<object> { new GDict { { "name", owner }, { "team", 0L }, { "owner", true } } };
            if (bothIn)
                members.Add(new GDict { { "name", other }, { "team", 1L }, { "owner", false } });
            desk.Answer(new ServerReply
            {
                Ok = true, Data = new GDict { { "wait", true }, { "retry_ms", 500L }, { "code", code }, { "owner", true }, { "members", members } },
            });
        }

        void Loaded(RematchPhone p, string other)
        {
            Assert.That(p.Starts, Is.EqualTo(1), p.Name + " goes into the rematch's match once");
            Assert.That(p.Status, Is.EqualTo("LOADING THE REMATCH..."));
            Assert.That(p.Caption, Is.EqualTo("LOADING"));
            Assert.That(p.Button.Disabled, Is.True);
            Assert.That(p.P.Game.Online, Is.True);
            Assert.That(p.P.Game.TeamMatch.Get("size"), Is.EqualTo(1L));
            Assert.That(p.P.Game.TeamMatch.Get("vs"), Is.EqualTo(other), "the match card's VS");
            Assert.That(p.Rematch.SessionLeft, Is.True, "the old match left");
            Assert.That(p.Lobbies + p.Agains, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------------------------- both want it

        [TestCase("A")]
        [TestCase("B")]
        [TestCase("both")]
        public void BothWantIt_OneChallengeGoesOut_TheOtherPhoneTakesItByItself_AndTheSameTwoPlayAgain(string first)
        {
            MatchOver();
            Assert.That(a.Button.name, Is.EqualTo("Rematch"));
            Assert.That(a.Screen.PlayAgainButton, Is.Null, "REMATCH in PLAY AGAIN's place");
            RematchPhone one = first == "B" ? b : a, two = first == "B" ? a : b;
            Tap(one);
            if (first == "both")
                Tap(two);
            else
            {
                Assert.That(one.Caption, Is.EqualTo("ASKED"));
                Assert.That(one.Button.Disabled, Is.True);
                Assert.That(one.Status, Is.EqualTo("REMATCH ASKED: WAITING FOR " + two.Name));
                Until(() => two.Status.Length > 0, "the other screen says it");
                Assert.That(two.Status, Is.EqualTo(one.Name + " WANTS A REMATCH"));
                Assert.That(two.Caption, Is.EqualTo("REMATCH"));
                Run(5.0);
                Assert.That(Challenges(pa, pb).Count + Challenges(pb, pa).Count, Is.EqualTo(0), "no challenge before both want it");
                Tap(two);
            }
            Until(() => one.Screen.Starting && two.Screen.Starting, "both start");
            Assert.That(one.Status, Is.EqualTo("STARTING THE REMATCH..."));
            Assert.That(two.Status, Is.EqualTo("STARTING THE REMATCH..."));
            Assert.That(one.Caption, Is.EqualTo("STARTING"));
            MatchMade(a, deskA, b, deskB);
            Loaded(a, "JOINB");
            Loaded(b, "LEADA");
            Run(1.0);
            Assert.That(Challenges(pa, pb).Count, Is.EqualTo(1), "one challenge, the old host's (each takes the other's)");
            Assert.That(Challenges(pb, pa).Count, Is.EqualTo(0));
            Assert.That(deskA.Leaves + deskB.Leaves, Is.EqualTo(0), "both keep their seats");
            Assert.That(ResultsStillTold(), Is.EqualTo(0), "the results are gone: nothing of the search side keeps them");
        }

        [Test]
        public void TheRematchsOwnResultsOfferTheNextOne()
        {
            MatchOver();
            Tap(a);
            Until(() => b.Status.Length > 0, "B reads it");
            Tap(b);
            MatchMade(a, deskA, b, deskB);
            Loaded(a, "JOINB");
            Loaded(b, "LEADA");
            MatchOver(room: ROOM_2);
            code = "555555";
            Tap(b);                                    // (now the other one asks first)
            Until(() => a.Status == "JOINB WANTS A REMATCH", "A reads it");
            Tap(a);
            MatchMade(a, deskA, b, deskB);
            Assert.That(a.Starts, Is.EqualTo(2));
            Assert.That(b.Starts, Is.EqualTo(2));
            Assert.That(Challenges(pa, pb).Count, Is.EqualTo(2), "one challenge for each rematch");
            Assert.That(Challenges(pb, pa).Count, Is.EqualTo(0));
            Assert.That(deskA.Leaves + deskB.Leaves, Is.EqualTo(0), "both keep their seats");
            Assert.That(ResultsStillTold(), Is.EqualTo(0));
        }

        [TestCase("A")]
        [TestCase("B")]
        public void TwoOfAGroupAfterTheirDuel_TheRematchIsBetweenThemAlike_AndTheGroupStays(string leads)
        {
            RematchPhone lead = leads == "A" ? a : b, member = leads == "A" ? b : a;
            lead.P.Game.AddFriend(member.P.Id, member.Name);
            member.P.Game.AddFriend(lead.P.Id, lead.Name);
            string by = "";
            member.P.C.GroupInvited += who => by = who;
            lead.Use();
            Assert.That(lead.P.C.GroupInvite(member.P.Id), Is.True, "the GROUP INVITE goes out");
            Until(() => by.Length > 0, "the GROUP INVITE comes");
            member.Use();
            member.P.C.AnswerGroupInvite(true);
            Until(() => lead.P.C.InGroup() && member.P.C.InGroup() && GV.Str(member.P.C.Group.Get("status", "")) != "joining", "one group");
            MatchOver();
            Assert.That(a.Button.name, Is.EqualTo("Rematch"));
            Tap(a);
            Until(() => b.Status == "LEADA WANTS A REMATCH", "B reads it");
            Tap(b);
            MatchMade(a, deskA, b, deskB);
            Loaded(a, "JOINB");
            Loaded(b, "LEADA");
            Assert.That(pa.C.InGroup() && pb.C.InGroup(), Is.True, "their group is there after it");
            Assert.That(ResultsStillTold(), Is.EqualTo(0));
        }

        // the results' stand-in lobbies that the search side still tells of its tickets (RoomTickets.Ended)
        static int ResultsStillTold()
        {
            var told = (Delegate)typeof(RoomTickets).GetField("Ended", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            return told == null ? 0 : Array.FindAll(told.GetInvocationList(), d => d.Target is RematchLobby).Length;
        }

        [TestCase(true, "the host takes only friends' challenges: his own goes out")]
        [TestCase(false, "the guest takes only friends' challenges: his own goes out")]
        public void APlayerWhoTakesOnlyFriendsChallengesStillGetsTheRematchHeAskedFor(bool host, string why)
        {
            MatchOver();
            RematchPhone shy = host ? a : b, open = host ? b : a;
            shy.P.Game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            Tap(shy);
            Until(() => open.Status.Length > 0, "the other screen says it");
            Tap(open);
            MatchMade(shy, shy == a ? deskA : deskB, open, open == a ? deskA : deskB);
            Assert.That(Challenges(shy.P, open.P).Count, Is.EqualTo(1), why);
            Assert.That(Challenges(open.P, shy.P).Count, Is.EqualTo(0), why);
            Loaded(shy, open.Name);
            Loaded(open, shy.Name);
        }

        [Test]
        public void NeitherTakesAChallenge_BothSayWhyThereIsNoRematch()
        {
            MatchOver();
            pa.Game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            pb.Game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            Tap(a);
            Until(() => b.Status.Length > 0, "the other screen says it");
            Tap(b);
            Run(3.0);
            foreach (RematchPhone p in new[] { a, b })
            {
                Assert.That(p.Status, Is.EqualTo("DUEL CHALLENGES ARE OFF ON BOTH PHONES: NO REMATCH"), p.Name);
                Assert.That(p.Button.Disabled, Is.True, p.Name);
                Assert.That(p.Caption, Is.EqualTo("REMATCH"), p.Name);
            }
            Assert.That(Challenges(pa, pb).Count + Challenges(pb, pa).Count, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------------------------- one of them does not

        // B back in its lobby (LOBBY on its results): its search side serves it, a challenge shows there
        List<string> InTheLobby(RematchPhone p)
        {
            var shown = new List<string>();
            p.Online.Attach(new FakeLobby());
            p.P.C.Invited += who => shown.Add(who);
            return shown;
        }

        [Test]
        public void TheOneAskedWentBackToTheLobby_HeGetsAFreshChallengeThere_AndTakesIt()
        {
            MatchOver();
            Tap(a);
            Run(1.0);
            b.Use();
            b.Screen.LobbyButton.EmitPressed();
            Assert.That(b.Lobbies, Is.EqualTo(1));
            List<string> shown = InTheLobby(b);
            Until(() => a.Screen.Starting, "his leaving is heard");
            Assert.That(a.Status, Is.EqualTo("SENDING JOINB A REMATCH CHALLENGE..."));
            Assert.That(a.Caption, Is.EqualTo("STARTING"));
            Until(() => shown.Count > 0, "the fresh challenge reaches his lobby");
            Assert.That(shown, Is.EqualTo(new[] { "LEADA" }));
            Assert.That(a.Status, Is.EqualTo("REMATCH: WAITING FOR JOINB..."));
            pb.C.Answer(true);
            Until(() => deskA.Open > 0, "the challenge's room");
            RoomWait(deskA, "LEADA", "JOINB", false);
            Until(() => deskB.Open > 0, "B's lobby asks with the code");
            Until(() => deskA.Open > 0, "A's ticket asks on");
            a.Use();
            deskA.Seat((int)MatchMode.Solo);
            Loaded(a, "JOINB");
            Assert.That(Challenges(pa, pb).Count, Is.EqualTo(1));
        }

        [Test]
        public void TheOneAskedLeavesAndDeclines_TheAskerReadsIt_AndMayAskAgain()
        {
            MatchOver();
            Tap(b);
            Run(1.0);
            a.Use();
            a.Screen.GoBack();                         // (Android back on page 1: LOBBY)
            Assert.That(a.Lobbies, Is.EqualTo(1));
            List<string> shown = InTheLobby(a);
            Until(() => shown.Count > 0, "the fresh challenge reaches his lobby (after the old guest's GUEST_GRACE_MS)");
            pa.C.Answer(false);
            Until(() => !b.Button.Disabled, "B's screen hears it");
            Assert.That(b.Status, Is.EqualTo("LEADA DID NOT TAKE THE REMATCH"));
            Assert.That(b.Caption, Is.EqualTo("REMATCH"));
            Assert.That(b.Online.CurrentLobby, Is.Null, "no lobby stands in on B's results any more");
            Tap(b);
            Until(() => shown.Count > 1, "asked again: another challenge");
        }

        [Test]
        public void TheOneWhoAskedPressesLobby_NoChallengeGoesOutAfterHim_AndTheOtherStillMayAsk()
        {
            MatchOver();
            a.SceneGoes = false;                       // (the lobby's scene takes a while to load: the results' frames go on)
            Tap(a);
            Until(() => b.Status == "LEADA WANTS A REMATCH", "B reads it");
            a.Use();
            a.Screen.LobbyButton.EmitPressed();
            pa.C.LeaveMatchTalk();                     // (NetarenaHooks.Out: talk.Leave, match.Quit)
            a.Rematch.LeaveSession();
            Run(8.0);
            Assert.That(Challenges(pa, pb).Count, Is.EqualTo(0), "on his way to the lobby he challenges nobody");
            Assert.That(b.Status, Is.EqualTo("LEADA WANTS A REMATCH"));
            List<string> shown = InTheLobby(a);
            Tap(b);
            Assert.That(b.Status, Is.EqualTo("SENDING LEADA A REMATCH CHALLENGE..."), "the match's session is gone");
            Until(() => shown.Count > 0, "B's challenge reaches A's lobby");
        }

        [Test]
        public void TheOneAskedWentSilent_TheAskerIsNotLeftWaiting()
        {
            MatchOver();
            Tap(a);
            Until(() => b.Status.Length > 0, "B reads it");
            pb.Stopped = true;                         // (his app in the background: nothing of it runs)
            Run(30.0);
            Assert.That(a.Caption, Is.EqualTo("ASKED"), "a while away is nothing");
            Until(() => a.Screen.Starting, "gone after Godot's grace", 120.0, 0.1);
            Until(() => !a.Screen.Starting, "the fresh challenge is not answered", 60.0, 0.1);
            Assert.That(a.Status, Is.EqualTo("JOINB DID NOT TAKE THE REMATCH"), "(no answer is a no: cloud.gd _tick_invites)");
            Assert.That(a.Button.Disabled, Is.False);
            Assert.That(a.Caption, Is.EqualTo("REMATCH"));
        }

        [Test]
        public void TheAskersNetIsGone_HeReadsThatTheChallengeCouldNotGo()
        {
            MatchOver();
            Tap(a);
            Run(1.0);
            relay.Cut(pa);
            Until(() => a.Screen.Starting, "the session is given up", 150.0, 0.1);
            Until(() => !a.Screen.Starting, "the challenge cannot go", 60.0, 0.1);
            Assert.That(a.Status, Is.EqualTo("COULD NOT SEND THE CHALLENGE: TAP REMATCH AGAIN").Or.EqualTo("JOINB IS NOT ONLINE NOW"));
            Assert.That(a.Button.Disabled, Is.False);
        }

        [Test]
        public void TheOtherPlayerBlockedWhileARematchWaits_IsNotAskedAnyMore_AndDoesNotWaitForGood()
        {
            MatchOver();
            Tap(b);
            Until(() => a.Status == "JOINB WANTS A REMATCH", "A reads it");
            a.Use();
            pa.C.DropPlayer(pb.Id);                    // (the REPORT sheet's BLOCK: ReportHooks)
            pa.Game.Block(pb.Id, "JOINB");
            Until(() => b.Screen.Starting, "A's phone leaves the talk: B hears it");
            Until(() => !b.Screen.Starting, "B's challenge is not answered", 60.0, 0.1);
            Assert.That(b.Status, Is.EqualTo("LEADA DID NOT TAKE THE REMATCH"), "(no answer is a no: he is never told of a block)");
            Assert.That(b.Button.Disabled, Is.False);
            Assert.That(a.Screen.Starting, Is.False);
            a.Use();
            a.Button.EmitPressed();
            Assert.That(a.Button.Disabled, Is.True, "no rematch with a blocked player");
            Assert.That(a.Status, Is.EqualTo(""));
            Assert.That(Challenges(pa, pb).Count, Is.EqualTo(0));
        }

        [Test]
        public void TheAskerBlocksTheOther_HisAskEnds()
        {
            MatchOver();
            Tap(a);
            Until(() => b.Status == "LEADA WANTS A REMATCH", "B reads it");
            a.Use();
            pa.C.DropPlayer(pb.Id);
            pa.Game.Block(pb.Id, "JOINB");
            Until(() => a.Button.Disabled && a.Caption == "REMATCH", "his REMATCH goes off");
            Assert.That(a.Status, Is.EqualTo(""));
            Run(6.0);
            Assert.That(Challenges(pa, pb).Count, Is.EqualTo(0), "no challenge to a blocked player");
        }

        // ------------------------------------------------------------------------------------- no match

        // both want it and B took A's challenge: A's room ticket is out
        void Challenged()
        {
            MatchOver();
            Tap(a);
            Until(() => b.Status.Length > 0, "B reads it");
            Tap(b);
            Until(() => deskA.Open > 0, "A's results open the challenge's room");
        }

        [TestCase("closed")]
        [TestCase("version")]
        public void TheMatchServerDoesNotStartIt_BothScreensSaySo(string err)
        {
            Challenged();
            a.Use();
            deskA.Fail(err);
            Frame();
            Assert.That(a.Status, Is.EqualTo("COULD NOT START THE REMATCH"));
            Assert.That(a.Button.Disabled, Is.False);
            Assert.That(a.Screen.Q<VisualElement>("Modal"), Is.Null, "no lobby popup over the results");
            Until(() => !b.Screen.Starting, "B hears that it is called off");
            Assert.That(b.Status, Is.EqualTo("COULD NOT REACH LEADA"));
            Assert.That(b.Button.Disabled, Is.False);
            Run(30.0, 0.1);
            Assert.That(a.Starts + b.Starts, Is.EqualTo(0));
            Assert.That(a.Online.CurrentLobby, Is.Null);
            Assert.That(b.Online.CurrentLobby, Is.Null);
        }

        [Test]
        public void ABannedPlayersRematchDoesNotStart_AndTheBansNoticeIsOverTheResults()
        {
            Challenged();
            a.Use();
            deskA.Fail("banned", new GDict { { "until", relay.Clock.UnixMs / 1000L + 3600L }, { "level", 1L } });
            Assert.That(BanNotice.Current, Is.Not.Null, "why and until when");
            Assert.That(BanNotice.Current.parent, Is.SameAs(a.Screen));
            Frame();
            Assert.That(a.Status, Is.EqualTo("COULD NOT START THE REMATCH"));
            Assert.That(BanNotice.Current, Is.Not.Null, "the notice stays");
            a.Screen.GoBack();
            Assert.That(BanNotice.Current, Is.Null, "Android back closes it first");
            Assert.That(a.Lobbies, Is.EqualTo(0));
            Assert.That(a.Button.Disabled, Is.False);
        }

        [Test]
        public void TheChallengerGoesToTheLobbyWhileTheMatchIsMade_HisTicketStops_AndTheOtherReadsIt()
        {
            Challenged();
            a.Use();
            a.Screen.LobbyButton.EmitPressed();
            Frame();
            Assert.That(deskA.Leaves, Is.EqualTo(1), "{leave: true}: no seat waits for him");
            Until(() => !b.Screen.Starting, "B hears it");
            Assert.That(b.Status, Is.EqualTo("COULD NOT REACH LEADA"));
            Assert.That(b.Button.Disabled, Is.False);
        }

        [Test]
        public void TheOneWhoTookTheChallengeGoesToTheLobbyBeforeItsRoomIsThere_HeIsLeftAlone_AndTheChallengerReadsIt()
        {
            Challenged();                              // (B took it: A's room ticket is out, no code yet)
            b.Use();
            b.Screen.LobbyButton.EmitPressed();
            Assert.That(b.Lobbies, Is.EqualTo(1));
            InTheLobby(b);
            RoomWait(deskA, "LEADA", "JOINB", false);  // (the room is there a moment later: its code would come now)
            Until(() => !a.Screen.Starting, "A hears that he left");
            Assert.That(a.Status, Is.EqualTo("COULD NOT REACH JOINB"));
            Assert.That(a.Button.Disabled, Is.False);
            Run(4.0);
            Assert.That(deskA.Leaves, Is.EqualTo(1), "{leave: true}: no seat waits for A");
            Assert.That(deskB.Asks, Is.Empty, "B's lobby is not pulled into the match he left");
            Assert.That(a.Starts + b.Starts, Is.EqualTo(0));
        }

        [Test]
        public void TheOneWhoTookTheChallengeBlocksTheOtherBeforeItsRoomIsThere_NoChallengeStaysTaken()
        {
            Challenged();
            b.Use();
            pb.C.DropPlayer(pa.Id);                    // (the REPORT sheet's BLOCK: ReportHooks)
            pb.Game.Block(pa.Id, "LEADA");
            Until(() => b.Button.Disabled && b.Caption == "REMATCH", "his REMATCH goes off");
            Assert.That(b.Status, Is.EqualTo(""));
            Assert.That(pb.C.ChallengeRoomName(), Is.EqualTo(""), "no DUEL CANCELLED for it in his lobby later");
            Until(() => !a.Screen.Starting, "A is not left waiting", 5.0);
            Assert.That(a.Status, Is.EqualTo("COULD NOT REACH JOINB"), "(he is never told of a block)");
            Assert.That(a.Button.Disabled, Is.False);
            Assert.That(deskA.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void TheOneWhoTookTheChallengeGoesToTheLobbyAsHeAsksForHisPlace_HisTicketStops_AndTheChallengerReadsIt()
        {
            Challenged();
            RoomWait(deskA, "LEADA", "JOINB", false);
            Until(() => deskB.Open > 0, "B's results ask with the code");
            b.Use();
            b.Screen.LobbyButton.EmitPressed();
            Frame();
            Assert.That(deskB.Leaves, Is.EqualTo(1), "{leave: true}: his place is free again");
            InTheLobby(b);
            Until(() => !a.Screen.Starting, "nobody comes", 60.0, 0.1, () =>
            {
                if (deskA.Open > 0 && a.Screen.Starting)
                    RoomWait(deskA, "LEADA", "JOINB", false);
            });
            Assert.That(a.Status, Is.EqualTo("COULD NOT REACH JOINB"));
            Assert.That(a.Button.Disabled, Is.False);
            Assert.That(deskB.Searches, Is.EqualTo(1), "B's lobby does not ask with the code again");
            Assert.That(a.Starts + b.Starts, Is.EqualTo(0));
        }

        [Test]
        public void TheOtherPhoneNeverComesToTheRoom_TheChallengerReadsIt()
        {
            Challenged();
            RoomWait(deskA, "LEADA", "JOINB", false);
            Until(() => deskB.Open > 0, "B's results ask with the code");
            pb.Stopped = true;                         // (gone as its ticket went out)
            Until(() => !a.Screen.Starting, "nobody came", 120.0, 0.1, () =>
            {
                if (deskA.Open > 0 && a.Screen.Starting)
                    RoomWait(deskA, "LEADA", "JOINB", false);
            });
            Assert.That(a.Status, Is.EqualTo("COULD NOT REACH JOINB"));
            Assert.That(a.Button.Disabled, Is.False);
            Assert.That(deskA.Leaves, Is.EqualTo(1));
        }

        void Until(Func<bool> done, string what, double most, double dt, Action each)
        {
            for (double t = 0; t <= most; t += dt)
            {
                Frame(dt);
                each();
                if (done())
                    return;
            }
            Assert.Fail(what + " (A '" + Line(a) + "', B '" + Line(b) + "')");
        }

        // ------------------------------------------------------------------------------------- not offered

        [Test]
        public void AfterAForfeitThereIsNoRematch()
        {
            MatchOver(ResultReason.OtherSideLeft, true);
            Assert.That(a.Button.Disabled, Is.True);
            Assert.That(a.Status, Is.EqualTo("JOINB LEFT: NO REMATCH"));
            Assert.That(a.Screen.PlayAgainButton, Is.Null, "results_screen.gd _build_online: only LOBBY");
            Run(5.2);
            Assert.That(a.Status, Is.EqualTo("OPPONENT LEFT"));
            a.Button.EmitPressed();
            Assert.That(a.Screen.Starting, Is.False);
        }

        [Test]
        public void WithNoIdOfTheOtherPlayerThereIsPlayAgain()
        {
            a.EnterMatch(ROOM, "JOINB");               // (the other phone never came into the talk room)
            Run(1.0);
            a.Result(0, ResultReason.RoundsWon);
            a.ShowResults("JOINB");
            Assert.That(a.Screen.RematchButton, Is.Null);
            Assert.That(a.Screen.PlayAgainButton, Is.Not.Null);
            a.Use();
            a.Screen.PlayAgainButton.EmitPressed();
            Assert.That(a.Agains, Is.EqualTo(1));
            Assert.That(a.Rematch.SessionLeft, Is.True, "the old match left first");
        }
    }
}
