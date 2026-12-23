// sp-start lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudMatchCodeTests.cs (NUnit; dotnet and Unity).
// Cloud.MatchCodes.cs as two phones play it through a relay in memory (MemRelay, as CloudGroupCodeTests): an online
// challenge accepted tells the challenger's lobby (CodeRelay.ChallengeTaken) and its wait starts again; the match
// server room's code goes in the challenge's own match room, sealed with its keys, and only the phone that accepted
// hears it (CodeRelay.CodeHeard), whose wait ends once its lobby takes it; a challenge held for its room ticket stays
// the challenger's one challenge (WAITING FOR ..., no other challenge, no timeout) until the ticket ends, then ends
// quietly once its code went; CANCEL meanwhile ends it (the lobby then stops its ticket); a code the other lobby cannot
// take tells the challenger at once ("bye": CodeRelay.ChallengeLeft); a room the challenger's lobby cannot start tells
// the one who accepted at once the same way (OPPONENT LEFT there, never DUEL CANCELLED); a challenge whose room could
// not start is called off at once; the group leader's code for its own match and its DUEL reaches the members in the
// group's room, never a member's. The test plays each phone's lobby where the lobby answers (LobbyOnline: HoldChallenge,
// TakeChallengeCode, RefuseChallengeCode, RefuseChallengeRoom, LeaveChallengeRoom); the UI's LobbyChallengeHeldTests
// play the lobbies themselves on these phones (ChallengePhones, through this assembly's InternalsVisibleTo).
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;
using static WolfArena.Net.Protocol.Tests.Social.ChallengePhones;

// (the UI's two-phone lobby tests, Tests/UI/Search/LobbyChallengeHeldTests.cs, play ChallengePhones on MemRelay)
[assembly: InternalsVisibleTo("WolfArena.UI.Tests")]

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// Phones of an online challenge on MemRelay (CloudMatchCodeTests; the UI's LobbyChallengeHeldTests): the social
    /// lane's links as the App sets them, phones that list each other, and what the tests read of a Cloud that its
    /// public face does not show (cloud.gd's _room, _accept_ms, _outgoing's "took").
    internal static class ChallengePhones
    {
        internal static readonly string R = Cloud.ROOT;

        /// Before a test: the social lane's links on a test link (NetRooms, NetGroup, NetChat, NetMatch), nothing carried
        /// over, nobody hearing CodeRelay, key texts strict.
        internal static void Fresh()
        {
            CarryOver.ResetForTests();
            CodeRelay.ResetForTests();
            Cloud.KeyTextsStrict = true;
            var link = new TestSocialLink();
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
        }

        /// After it: the links and CodeRelay's listeners let go.
        internal static void Forget()
        {
            CodeRelay.ResetForTests();
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        /// Two phones online that list each other (their names, outfits and keys, as presence lists them): A "LEADA",
        /// B "JOINB". `ownKeys`: with keys made for them, so accounts of their own on a server that a test talks to.
        internal static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) TwoPhones(bool ownKeys = false)
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", ownKeys ? 0 : 1, "LEADA");
            MemRelay.Phone b = r.Add("B", ownKeys ? 0 : 2, "JOINB");
            r.Online();
            a.C.Peers[b.Id] = new GDict { { "name", "JOINB" }, { "bundle", "default" }, { "pk", b.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            b.C.Peers[a.Id] = new GDict { { "name", "LEADA" }, { "bundle", "default" }, { "pk", a.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            return (r, a, b);
        }

        /// A third phone C, online, that A and B list too.
        internal static MemRelay.Phone Third(MemRelay r, MemRelay.Phone a, MemRelay.Phone b, bool ownKey = false)
        {
            MemRelay.Phone c = r.Add("C", ownKey ? 0 : 3, "THIRDC");
            c.C.StartLobby();
            c.Ws.State = WsState.Open;
            r.Until(() => c.C.Connected, 0.016, 60);
            r.Run(0.5);
            foreach (MemRelay.Phone p in new[] { a, b })
            {
                p.C.Peers[c.Id] = new GDict { { "name", "THIRDC" }, { "bundle", "default" }, { "pk", c.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
                c.C.Peers[p.Id] = new GDict { { "name", p.Game.Profile["name"] }, { "bundle", "default" }, { "pk", p.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            }
            return c;
        }

        /// A challenges B (DUEL 1 VS 1) and B's popup shows it; B has not answered yet.
        internal static void Challenge(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            string shown = "";
            Action<string> show = who => shown = who;
            b.C.Invited += show;
            Assert.That(a.C.Invite(b.Id), Is.True, "the challenge goes out");
            r.Until(() => shown != "", 0.016, 200);
            b.C.Invited -= show;
            Assert.That(shown, Is.EqualTo("LEADA"));
        }

        /// The "can" messages `p` sent to `to`'s inbox.
        internal static int Cans(MemRelay.Phone p, MemRelay.Phone to)
        {
            int n = 0;
            foreach (GDict d in p.SaidOn(R + "/u/" + to.Id))
                if (GV.Str(d.Get("t", "")) == "can")
                    n++;
            return n;
        }

        /// The packets `p` sent in the match room `room` (sealed: a code, a "bye").
        internal static int RoomPackets(MemRelay.Phone p, string room) => p.SaidOn(R + "/r/" + room).Count;

        /// cloud.gd _room: the challenge's match room this Cloud is in ("" none).
        internal static string RoomOf(Cloud c) => c.Room;

        /// cloud.gd _accept_ms: when this Cloud accepted a challenge whose match it waits for (0 none).
        internal static long AcceptMsOf(Cloud c) => c.AcceptMs;

        /// _outgoing's "took": the challenge this Cloud sent was accepted ("acc").
        internal static bool Took(Cloud c) => GV.Truthy(c.Outgoing.Get("took", false));
    }

    [Category("Golden")]
    public class CloudMatchCodeTests
    {
        readonly List<(Cloud c, string id, string name)> taken = new List<(Cloud, string, string)>();
        readonly List<(Cloud c, string kind, string code, string from)> heard = new List<(Cloud, string, string, string)>();
        readonly List<(Cloud c, string room, string name)> left = new List<(Cloud, string, string)>();
        readonly List<(Cloud c, string kind, string code, string id, string name)> other = new List<(Cloud, string, string, string, string)>();
        string answer = "take";             // the lobby of the phone that hears a challenge's code: "take", "refuse" or ""

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            ChallengePhones.Fresh();
            taken.Clear();
            heard.Clear();
            left.Clear();
            other.Clear();
            answer = "take";
            CodeRelay.ChallengeTaken += (c, id, name) => taken.Add((c, id, name));
            CodeRelay.CodeHeard += (c, kind, code, from) =>
            {
                heard.Add((c, kind, code, from));
                if (kind != "challenge")
                    return;
                if (answer == "take")
                    c.TakeChallengeCode();          // (LobbyOnline.CodeHeard: its room ticket asks with the code)
                else if (answer == "refuse")
                    c.RefuseChallengeCode();        // (no lobby there, or a match loading on it)
            };
            CodeRelay.ChallengeLeft += (c, room, name) => left.Add((c, room, name));
            CodeRelay.OtherVersion += (c, kind, code, id, name) => other.Add((c, kind, code, id, name));
        }

        [TearDown]
        public void TearDown()
        {
            ChallengePhones.Forget();
            Services.Reset();
        }

        /// A challenges B, B's popup shows it and B accepts: A's lobby hears it.
        void Accepted(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            Challenge(r, a, b);
            r.Run(2.0);
            b.C.Answer(true);
            r.Until(() => taken.Count > 0, 0.016, 200);
        }

        /// Accepted, and A's lobby holds the challenge for the room ticket it started (LobbyOnline.ChallengeTaken).
        string Held(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            Accepted(r, a, b);
            a.C.HoldChallenge();
            string room = a.C.ChallengeRoomName();
            Assert.That(a.C.HoldsChallenge(room), Is.True);
            return room;
        }

        // ---------------------------------------------------------------- an accepted challenge

        [Test]
        public void AnAcceptedChallengeTellsTheChallengerAndItsCodeReachesOnlyTheOneWhoAccepted()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            var declined = new List<(bool, string)>();
            a.C.InviteAnswered += (yes, who) => declined.Add((yes, who));
            var failed = new List<string>();
            b.C.InviteFailed += who => failed.Add(who);
            long sentAt = r.Clock.TicksMs;
            Accepted(r, a, b);

            Assert.That(taken.Count, Is.EqualTo(1), "the challenger's lobby hears it once");
            Assert.That(taken[0].c, Is.SameAs(a.C));
            Assert.That(taken[0].id, Is.EqualTo(b.Id));
            Assert.That(taken[0].name, Is.EqualTo("JOINB"));
            Assert.That(GV.Truthy(a.C.Outgoing.Get("took", false)), Is.True, "Godot's own work first: took");
            Assert.That(GV.Int(a.C.Outgoing["t"]), Is.GreaterThan(sentAt + 1000), "its wait starts again at the answer");
            string room = a.C.ChallengeRoomName();
            Assert.That(room, Is.EqualTo(b.C.Room).And.Not.Empty, "both phones are in the challenge's match room");
            Assert.That(b.C.AcceptMs, Is.GreaterThan(0L), "B waits for its match");

            // The challenger's room on the match server has its code: it goes in the match room, sealed.
            a.C.HoldChallenge();
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id), "the challenge waits on until its room ticket ends");
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(room), "the room is held while the code may go again");
            r.Until(() => heard.Count > 0, 0.016, 100);
            Assert.That(heard.Count, Is.EqualTo(1));
            Assert.That(heard[0].c, Is.SameAs(b.C), "only the phone that accepted hears it");
            Assert.That(heard[0].kind, Is.EqualTo("challenge"));
            Assert.That(heard[0].code, Is.EqualTo("123456"));
            Assert.That(heard[0].from, Is.EqualTo("LEADA"));
            Assert.That(b.C.Room, Is.EqualTo(""), "B's lobby took it: its wait is over, the match room left");
            Assert.That(b.C.AcceptMs, Is.EqualTo(0L));
            Assert.That(b.Filters, Does.Not.Contain(R + "/r/" + room));
            foreach ((string topic, byte[] payload, bool _) in a.Said)
            {
                if (topic == R + "/r/" + room)
                    Assert.That(GStr.FromUtf8(payload), Does.Not.Contain("123456"), "the relay never sees the code");
            }

            // Sent again (every AGAIN_S while the room waits): nobody hears it twice.
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            r.Run(1.0);
            Assert.That(heard.Count, Is.EqualTo(1));

            // No wait runs out after that: no DECLINED on A, no DUEL CANCELLED on B.
            r.Run(40.0, 0.1);
            Assert.That(declined, Is.Empty, "never DECLINED");
            Assert.That(failed, Is.Empty, "never DUEL CANCELLED");
            Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id), "held: no INVITE_TIMEOUT_MS while its room ticket runs");

            // The room ticket ended: the challenger lets the challenge and its match room go, calling nothing off.
            a.C.LeaveChallengeRoom(room);
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(""));
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
            r.Run(0.5);
            Assert.That(a.Filters, Does.Not.Contain(R + "/r/" + room));
            Assert.That(Cans(a, b), Is.EqualTo(0), "its code went: no \"can\"");
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.False, "no room: nothing to send in");
            Assert.That(failed, Is.Empty);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AHeldChallengeStaysTheChallengersOneChallengeUntilItsRoomTicketEnds()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            MemRelay.Phone c = Third(r, a, b);
            var answered = new List<(bool, string)>();
            a.C.InviteAnswered += (yes, who) => answered.Add((yes, who));
            string room = Held(r, a, b);
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            r.Until(() => heard.Count > 0, 0.016, 100);

            // While the room ticket runs (the other phone asks for its seat with the code): WAITING FOR JOINB... and its
            // CANCEL stay on A's lists, and no other challenge or invite goes out, however long the ticket takes.
            for (int i = 0; i < 6; i++)
            {
                Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id));
                Assert.That(a.C.WaitingFor(), Is.EqualTo("JOINB"));
                Assert.That(a.C.Invite(c.Id), Is.False, "no second challenge while the first one's match starts");
                Assert.That(a.C.Invite(b.Id), Is.False);
                Assert.That(a.C.TeamInvite(c.Id, 2, true), Is.False);
                Assert.That(a.C.HoldsChallenge(room), Is.True);
                r.Run(10.0, 0.1);
            }
            Assert.That(answered, Is.Empty, "no INVITE_TIMEOUT_MS: the ticket has its own ends");
            Assert.That(c.C.Incoming.IsEmpty(), Is.True, "C was never challenged");

            // B's "acc" handed to A again (a relay's replay) starts nothing new: the lobby holds the challenge already.
            int replayed = 0;
            foreach ((string topic, byte[] payload, bool _) in b.Said)
            {
                if (topic == R + "/u/" + a.Id && GV.Str((GodotJson.ParseString(GStr.FromUtf8(payload)) as GDict ?? new GDict()).Get("t", "")) == "acc")
                {
                    a.Ws.Arrive(RelayLimits.Publish(topic, payload));
                    replayed++;
                }
            }
            Assert.That(replayed, Is.EqualTo(1));
            r.Run(1.0);
            Assert.That(taken.Count, Is.EqualTo(1), "no second ChallengeTaken: the lobby's room ticket would start again");
            Assert.That(a.C.HoldsChallenge(room), Is.True);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id));

            // The ticket ended: the challenge is over and the next one may go.
            a.C.LeaveChallengeRoom(room);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
            Assert.That(a.C.HoldsChallenge(room), Is.False);
            Assert.That(a.C.Invite(c.Id), Is.True, "free again");
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void CancelWhileHeld_EndsTheChallenge_AndTheOtherPhoneStillWaitingHearsItAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            var failed = new List<string>();
            b.C.InviteFailed += who => failed.Add(who);
            string room = Held(r, a, b);

            // CANCEL before the code went (the room's "new" not answered yet): B, still in the match room, hears it.
            a.C.CancelInvite();
            Assert.That(a.C.HoldsChallenge(room), Is.False, "the lobby stops its room ticket on this");
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
            r.Until(() => failed.Count > 0, 0.016, 100);
            Assert.That(failed, Is.EqualTo(new[] { "LEADA" }), "DUEL CANCELLED on B");
            Assert.That(b.C.Room, Is.EqualTo(""));

            // CANCEL after B took the code: A's challenge ends; B, out of the room already, learns it as A's room goes
            // (its room ticket's end: DUEL CANCELLED there, LobbyOnline).
            taken.Clear();
            heard.Clear();
            r.Run(1.0);
            room = Held(r, a, b);
            Assert.That(a.C.SendMatchCode("challenge", "654321"), Is.True);
            r.Until(() => heard.Count > 0, 0.016, 100);
            Assert.That(b.C.Room, Is.EqualTo(""), "B took the code");
            a.C.CancelInvite();
            Assert.That(a.C.HoldsChallenge(room), Is.False);
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(""));
        }

        [Test]
        public void ACodeTheOtherLobbyCannotTake_TellsTheChallengerAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            var failed = new List<string>();
            b.C.InviteFailed += who => failed.Add(who);
            var answered = new List<(bool, string)>();
            a.C.InviteAnswered += (yes, who) => answered.Add((yes, who));
            answer = "refuse";                              // (B's lobby is loading another match)
            string room = Held(r, a, b);
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            r.Until(() => left.Count > 0, 0.016, 100);

            Assert.That(heard.Count, Is.EqualTo(1), "B heard the code once");
            Assert.That(b.C.Room, Is.EqualTo(""), "B left the match room");
            Assert.That(b.C.AcceptMs, Is.EqualTo(0L));
            Assert.That(left.Count, Is.EqualTo(1));
            Assert.That(left[0].c, Is.SameAs(a.C), "the challenger hears it");
            Assert.That(left[0].room, Is.EqualTo(room), "the challenge's room: the lobby stops that room's ticket");
            Assert.That(left[0].name, Is.EqualTo("JOINB"));
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""), "A's challenge is over");
            Assert.That(a.C.HoldsChallenge(room), Is.False);
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(""));
            r.Run(30.0, 0.1);
            Assert.That(Cans(a, b), Is.EqualTo(0), "B left: no \"can\"");
            Assert.That(failed, Is.Empty, "B's own match goes on: no DUEL CANCELLED there");
            Assert.That(answered, Is.Empty, "not DECLINED: A's lobby says OPPONENT LEFT");
            foreach ((string topic, byte[] payload, bool _) in b.Said)
            {
                if (topic == R + "/r/" + room)
                    Assert.That(GStr.FromUtf8(payload), Does.Not.Contain("bye"), "sealed: the relay sees no word of it");
            }

            // A "bye" from anyone but the one who accepted, or once the challenge is over, is nothing.
            a.C.OnMatchRoomCode(new byte[64]);
            Assert.That(left.Count, Is.EqualTo(1));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ARoomTheChallengersLobbyCannotStart_TellsTheOneWhoAcceptedAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            var failed = new List<string>();
            b.C.InviteFailed += who => failed.Add(who);
            Accepted(r, a, b);
            string room = a.C.ChallengeRoomName();
            Assert.That(b.C.AcceptMs, Is.GreaterThan(0L), "B waits in the challenge's match room");

            // A's lobby cannot start the room (a match loading there): end_session("left")'s "bye", A's challenge over.
            a.C.RefuseChallengeRoom();
            Assert.That(a.C.Outgoing.IsEmpty(), Is.True, "_outgoing = {}");
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(""), "_leave_room()");
            Assert.That(a.C.HoldsChallenge(room), Is.False);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
            r.Until(() => left.Count > 0, 0.016, 100);
            Assert.That(left.Count, Is.EqualTo(1));
            Assert.That(left[0].c, Is.SameAs(b.C), "the one who accepted hears it (its lobby: OPPONENT LEFT)");
            Assert.That(left[0].room, Is.EqualTo(room));
            Assert.That(left[0].name, Is.EqualTo("LEADA"));
            Assert.That(b.C.Room, Is.EqualTo(""), "B's wait is over, the match room left");
            Assert.That(b.C.AcceptMs, Is.EqualTo(0L));
            Assert.That(b.Filters, Does.Not.Contain(R + "/r/" + room));
            r.Run(30.0, 0.1);                               // (past JOIN_TIMEOUT_MS)
            Assert.That(failed, Is.Empty, "never DUEL CANCELLED on B");
            Assert.That(Cans(a, b), Is.EqualTo(0), "no \"can\"");
            Assert.That(heard, Is.Empty);
            Assert.That(left.Count, Is.EqualTo(1), "once");
            Assert.That(RoomPackets(a, room), Is.EqualTo(1), "one \"bye\"");
            foreach ((string topic, byte[] payload, bool _) in a.Said)
            {
                if (topic == R + "/r/" + room)
                    Assert.That(GStr.FromUtf8(payload), Does.Not.Contain("bye"), "sealed: the relay sees no word of it");
            }
        }

        [Test]
        public void RefuseChallengeRoom_BeforeTheAcc_CallsTheChallengeOff()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            int gone = 0;
            b.C.InviteCancelled += () => gone++;
            Challenge(r, a, b);
            string room = a.C.ChallengeRoomName();
            Assert.That(room, Is.Not.Empty, "the challenger's phone is in its room from the challenge on");
            a.C.RefuseChallengeRoom();                      // (no "acc" yet: no accepted room to refuse)
            Assert.That(a.C.Outgoing.IsEmpty(), Is.True);
            r.Until(() => gone > 0, 0.016, 100);
            Assert.That(Cans(a, b), Is.EqualTo(1), "cancel_invite's \"can\": B's challenge popup goes");
            Assert.That(RoomPackets(a, room), Is.EqualTo(0), "no \"bye\"");
            Assert.That(left, Is.Empty);
        }

        [Test]
        public void ACodeNobodyAnswers_TheOneWhoAcceptedGivesUpAfterJoinTimeout()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            var failed = new List<string>();
            b.C.InviteFailed += who => failed.Add(who);
            answer = "";                                    // (no lobby side on B: nothing answers the code)
            Held(r, a, b);
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            r.Until(() => heard.Count > 0, 0.016, 100);
            Assert.That(b.C.AcceptMs, Is.GreaterThan(0L), "B waits on: its lobby has not taken the code");
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True, "again (AGAIN_S)");
            r.Until(() => heard.Count > 1, 0.016, 100);
            Assert.That(heard[1].code, Is.EqualTo("123456"), "heard again: the lobby asks once a code (LobbyOnline)");
            r.Until(() => failed.Count > 0, 0.1, 200);
            Assert.That(failed, Is.EqualTo(new[] { "LEADA" }), "JOIN_TIMEOUT_MS: DUEL CANCELLED on B");
            Assert.That(b.C.Room, Is.EqualTo(""));
        }

        [Test]
        public void AChallengeWhoseRoomCouldNotStart_IsCalledOffAtOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            var failed = new List<string>();
            b.C.InviteFailed += who => failed.Add(who);
            Accepted(r, a, b);
            string room = a.C.ChallengeRoomName();

            a.C.LeaveChallengeRoom("not" + room);
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(room), "another room's end leaves this one be");
            a.C.LeaveChallengeRoom(room);
            Assert.That(a.C.Outgoing.IsEmpty() && a.C.ChallengeRoomName() == "", Is.True, "called off, its room left");
            r.Until(() => failed.Count > 0, 0.016, 100);
            Assert.That(failed, Is.EqualTo(new[] { "LEADA" }), "B hears it at once: DUEL CANCELLED there");
            Assert.That(b.C.Room, Is.EqualTo(""));
            Assert.That(heard, Is.Empty);
        }

        [Test]
        public void TheCodeComesOnlyFromTheChallenger_SealedWithTheRoomsKeys_EachCounterOnce()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Accepted(r, a, b);
            byte[] aes = b.C.Aes;
            byte[] mac = b.C.Mac;

            // Not the room's keys, not the challenger, another kind, not a code: nothing.
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "111111" } }, a.Id, 5, new byte[32], mac));
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "111111" } }, "someone", 6, aes, mac));
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", "chat" }, { "code", "111111" } }, a.Id, 7, aes, mac));
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "12345" } }, a.Id, 8, aes, mac));
            Assert.That(heard, Is.Empty);
            // A counter seen already (7 and 8 were): nothing.
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "222222" } }, a.Id, 8, aes, mac));
            Assert.That(heard, Is.Empty, "a counter once");
            Assert.That(b.C.AcceptMs, Is.GreaterThan(0L), "still waiting");

            // A challenger blocked meanwhile: nothing.
            b.Game.Block(a.Id, "LEADA");
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "333333" } }, a.Id, 9, aes, mac));
            Assert.That(heard, Is.Empty, "never from a blocked player");
            b.Game.Unblock(a.Id);

            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "444444" } }, a.Id, 10, aes, mac));
            Assert.That(heard.Count, Is.EqualTo(1));
            Assert.That(heard[0].code, Is.EqualTo("444444"));
            b.C.OnMatchRoomCode(b.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "555555" } }, a.Id, 11, aes, mac));
            Assert.That(heard.Count, Is.EqualTo(1), "taken: the wait is over, no second code");

            // The challenger's own phone never takes a code (it waits for no answer of its own), and only B's sealed
            // "bye" ends its challenge.
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "666666" } }, b.Id, 1, a.C.Aes, a.C.Mac));
            Assert.That(heard.Count, Is.EqualTo(1));
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", "ev" }, { "e", "bye" } }, "someone", 2, a.C.Aes, a.C.Mac));
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", "ev" }, { "e", "bye" } }, b.Id, 3, new byte[32], a.C.Mac));
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", "ev" }, { "e", "hi" } }, b.Id, 4, a.C.Aes, a.C.Mac));
            Assert.That(left, Is.Empty);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id));
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", "ev" }, { "e", "bye" } }, b.Id, 4, a.C.Aes, a.C.Mac));
            Assert.That(left, Is.Empty, "a counter once");
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", "ev" }, { "e", "bye" } }, b.Id, 5, a.C.Aes, a.C.Mac));
            Assert.That(left.Count, Is.EqualTo(1), "B's bye: the challenge is over");
            Assert.That(a.C.WaitingForId(), Is.EqualTo(""));
        }

        [Test]
        public void TheCodeGoesOnlyFromTheChallengersPhone_Online_WithAValidCode()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.False, "no challenge");
            Accepted(r, a, b);
            Assert.That(b.C.SendMatchCode("challenge", "123456"), Is.False, "the one who accepted sends none");
            Assert.That(a.C.SendMatchCode("challenge", "12345a"), Is.False, "6 digits");
            Assert.That(a.C.SendMatchCode("room", "123456"), Is.False, "a custom room's code goes in its room alone");
            a.C.Connected = false;
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.False, "offline: it goes again later");
            a.C.Connected = true;
            Assert.That(a.C.Outgoing.IsEmpty(), Is.False, "nothing went: the challenge still waits");
            Assert.That(a.C.Outgoing.Get("sent"), Is.Null, "no code went: its end calls it off (LeaveChallengeRoom)");
            // The lobby answers on the phone that accepted only: nothing on the challenger's.
            a.C.TakeChallengeCode();
            a.C.RefuseChallengeCode();
            Assert.That(a.C.ChallengeRoomName(), Is.Not.Empty);
            Assert.That(a.C.WaitingForId(), Is.EqualTo(b.Id));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void ADeclinedChallenge_TellsNoLobby()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string shown = "";
            b.C.Invited += who => shown = who;
            var answered = new List<(bool, string)>();
            a.C.InviteAnswered += (yes, who) => answered.Add((yes, who));
            Assert.That(a.C.Invite(b.Id), Is.True);
            r.Until(() => shown != "", 0.016, 200);
            b.C.Answer(false);
            r.Until(() => answered.Count > 0, 0.016, 200);
            Assert.That(answered[0], Is.EqualTo((false, "JOINB")));
            Assert.That(taken, Is.Empty);
        }

        // ---------------------------------------------------------------- the group's match and DUEL

        /// A and B friends; A's GROUP INVITE taken by B: a group of two that A leads (CloudGroupCodeTests.GroupOfTwo).
        static void GroupOfTwo(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            a.Game.AddFriend(b.Id, "JOINB");
            b.Game.AddFriend(a.Id, "LEADA");
            string invitedBy = "";
            b.C.GroupInvited += who => invitedBy = who;
            Assert.That(a.C.GroupInvite(b.Id), Is.True, "the GROUP INVITE goes out");
            r.Until(() => invitedBy != "", 0.016, 200);
            b.C.AnswerGroupInvite(true);
            r.Until(() => b.C.InGroup() && GV.Str(b.C.Group.Get("leader", "")) == a.Id && !GV.Truthy(b.C.Grp.Get("joining", false))
                && a.C.Group.Get("members") is List<object> m && m.Count == 2, 0.016, 400);
        }

        [Test]
        public void TheLeadersCodeReachesTheMembersInTheGroupsRoom()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);

            Assert.That(a.C.SendMatchCode("duel", "654321"), Is.True, "the group's DUEL");
            r.Until(() => heard.Count > 0, 0.016, 100);
            Assert.That(heard[0].c, Is.SameAs(b.C));
            Assert.That(heard[0].kind, Is.EqualTo("duel"));
            Assert.That(heard[0].code, Is.EqualTo("654321"));
            Assert.That(heard[0].from, Is.EqualTo("LEADA"), "the leader's name, for the notices");
            foreach ((string topic, byte[] payload, bool _) in a.Said)
                Assert.That(GStr.FromUtf8(payload), Does.Not.Contain("654321"), "the relay never sees the code");

            Assert.That(a.C.SendMatchCode("group", "111222"), Is.True, "the group's own match");
            r.Until(() => heard.Count > 1, 0.016, 100);
            Assert.That(heard[1].kind, Is.EqualTo("group"));
            Assert.That(heard[1].code, Is.EqualTo("111222"));

            Assert.That(b.C.SendMatchCode("duel", "777777"), Is.False, "a member sends none");
            Assert.That(a.C.SendMatchCode("challenge", "777777"), Is.False, "no challenge");
            Assert.That(a.C.SendMatchCode("room", "777777"), Is.False, "a custom room's code goes in its room alone");

            // A member's GROUP_KIND (a made-up one) is nobody's: the leader hears nothing.
            b.C.GroupSend(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "duel" }, { "code", "888888" } });
            r.Run(1.0);
            Assert.That(heard.Count, Is.EqualTo(2));
            Assert.That(heard.TrueForAll(h => !ReferenceEquals(h.c, a.C)), Is.True);

            // In a match a code is not taken; a bad code neither, nor a custom room's kind outside a room (CloudRoomCodeTests).
            b.C.OnGroupCode(new GDict { { "kind", "room" }, { "code", "999999" } }, true);
            b.C.OnGroupCode(new GDict { { "kind", "group" }, { "code", "99999" } }, true);
            b.C.InSession = true;
            b.C.OnGroupCode(new GDict { { "kind", "group" }, { "code", "999999" } }, true);
            b.C.InSession = false;
            Assert.That(heard.Count, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- another version of the game (numbers_clash)

        /// `old`'s build has the gun numbers before this one's.
        static void OlderGame(MemRelay.Phone old) =>
            CodeRelay.NumbersForTest = c => ReferenceEquals(c, old.C) ? Cloud.NumbersV() - 1 : Cloud.NumbersV();

        [Test]
        public void AChallengesCodeInAnotherVersionIsNotAskedWith_AndBothPhonesHearWhy()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            OlderGame(b);
            Held(r, a, b);
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            r.Until(() => other.Count > 1, 0.016, 100);
            Assert.That(other, Is.EqualTo(new[] { (b.C, "challenge", "123456", a.Id, "LEADA"), (a.C, "challenge", "", b.Id, "JOINB") }));
            Assert.That(heard, Is.Empty, "B's lobby does not ask: the match server refuses its numbers");
            Assert.That(left, Is.Empty, "no OPPONENT LEFT beside it");
            Assert.That(a.C.Room + b.C.Room + a.C.WaitingForId(), Is.EqualTo(""), "the challenge is over on both");
            r.Run(Cloud.JOIN_TIMEOUT_MS / 1000.0 + 2.0, 0.05);
            Assert.That(ChallengePhones.Cans(a, b), Is.EqualTo(0));
            Assert.That(other.Count, Is.EqualTo(2));
        }

        [Test]
        public void AChallengersRoomThatCannotStartInAnotherVersionSaysSo()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            OlderGame(a);
            Held(r, a, b);
            a.C.RefuseChallengeRoom();                      // (the match server refused A's numbers: UPDATE NEEDED there)
            r.Until(() => other.Count > 0, 0.016, 100);
            Assert.That(other, Is.EqualTo(new[] { (b.C, "challenge", "", a.Id, "LEADA") }));
            Assert.That(left, Is.Empty);
            Assert.That(b.C.Room, Is.EqualTo(""));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AMemberOfAnotherVersionTellsItsLeader_AndABuildFromBeforeSaysNone()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            GroupOfTwo(r, a, b);
            OlderGame(b);
            Assert.That(a.C.SendMatchCode("duel", "654321"), Is.True);
            r.Until(() => other.Count > 1, 0.016, 100);
            Assert.That(other, Is.EqualTo(new[] { (b.C, "duel", "654321", a.Id, "LEADA"), (a.C, "", "", b.Id, "JOINB") }));
            Assert.That(heard, Is.Empty);
            other.Clear();
            // the match protocol counts as the numbers do
            CodeRelay.NumbersForTest = null;
            GDict Said(long pv) => new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "duel" }, { "code", "222222" }, { "wv", Cloud.NumbersV() }, { "pv", pv } };
            a.C.GroupSend(Said(global::WolfArena.Net.Protocol.Match.MatchProtocol.Proto + 1));
            r.Until(() => other.Count > 0, 0.016, 100);
            Assert.That(other[0], Is.EqualTo((b.C, "duel", "222222", a.Id, "LEADA")));
            r.Run(0.5);
            Assert.That(other.Count, Is.EqualTo(1), "an answer with this phone's own version is none");
            a.C.GroupSend(Said(global::WolfArena.Net.Protocol.Match.MatchProtocol.Proto));
            // a code that says no version (a build from before): asked with, as before
            a.C.GroupSend(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "duel" }, { "code", "333333" } });
            r.Until(() => heard.Count > 1, 0.016, 100);
            Assert.That(heard.ConvertAll(h => h.code), Is.EqualTo(new[] { "222222", "333333" }));
            Assert.That(other.Count, Is.EqualTo(1));
        }

        [Test]
        public void NoGroupNoCode()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Assert.That(a.C.SendMatchCode("group", "123456"), Is.False);
            Assert.That(a.C.SendMatchCode("duel", "123456"), Is.False);
            Assert.That(CodeRelay.Carries("challenge") && CodeRelay.Carries("duel") && CodeRelay.Carries("group") && CodeRelay.Carries("room"), Is.True);
            Assert.That(CodeRelay.Carries("paid") || CodeRelay.Carries(""), Is.False);
        }
    }
}
