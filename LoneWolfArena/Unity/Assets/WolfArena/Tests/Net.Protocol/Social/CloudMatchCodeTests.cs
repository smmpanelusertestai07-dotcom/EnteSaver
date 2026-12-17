// sp-start lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudMatchCodeTests.cs (NUnit; dotnet and Unity).
// Cloud.MatchCodes.cs as two phones play it through a relay in memory (MemRelay, as CloudGroupCodeTests): an online
// challenge accepted tells the challenger's lobby (CodeRelay.ChallengeTaken) and its wait starts again; the match
// server room's code goes in the challenge's own match room, sealed with its keys, and only the phone that accepted
// hears it (CodeRelay.CodeHeard), whose wait ends there; a challenge whose room could not start is called off at once;
// the group leader's code for its own match and its DUEL reaches the members in the group's room, never a member's.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class CloudMatchCodeTests
    {
        static readonly string R = Cloud.ROOT;
        TestSocialLink link;
        readonly List<(Cloud c, string id, string name)> taken = new List<(Cloud, string, string)>();
        readonly List<(Cloud c, string kind, string code, string from)> heard = new List<(Cloud, string, string, string)>();

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            CodeRelay.ResetForTests();
            Cloud.KeyTextsStrict = true;
            link = new TestSocialLink();
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
            taken.Clear();
            heard.Clear();
            CodeRelay.ChallengeTaken += (c, id, name) => taken.Add((c, id, name));
            CodeRelay.CodeHeard += (c, kind, code, from) => heard.Add((c, kind, code, from));
        }

        [TearDown]
        public void Forget()
        {
            CodeRelay.ResetForTests();
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        /// Two phones online that list each other (their names, outfits and keys, as presence lists them).
        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) TwoPhones()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "LEADA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            r.Online();
            a.C.Peers[b.Id] = new GDict { { "name", "JOINB" }, { "bundle", "default" }, { "pk", b.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            b.C.Peers[a.Id] = new GDict { { "name", "LEADA" }, { "bundle", "default" }, { "pk", a.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            return (r, a, b);
        }

        /// A challenges B, B's popup shows it and B accepts: A's lobby hears it.
        void Accepted(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            string shown = "";
            b.C.Invited += who => shown = who;
            Assert.That(a.C.Invite(b.Id), Is.True, "the challenge goes out");
            r.Until(() => shown != "", 0.016, 200);
            Assert.That(shown, Is.EqualTo("LEADA"));
            r.Run(2.0);
            b.C.Answer(true);
            r.Until(() => taken.Count > 0, 0.016, 200);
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
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.True);
            Assert.That(a.C.Outgoing.IsEmpty(), Is.True, "the challenge's wait is over, as the room's joined ended it");
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(room), "the room is held while the code may go again");
            r.Until(() => heard.Count > 0, 0.016, 100);
            Assert.That(heard.Count, Is.EqualTo(1));
            Assert.That(heard[0].c, Is.SameAs(b.C), "only the phone that accepted hears it");
            Assert.That(heard[0].kind, Is.EqualTo("challenge"));
            Assert.That(heard[0].code, Is.EqualTo("123456"));
            Assert.That(heard[0].from, Is.EqualTo("LEADA"));
            Assert.That(b.C.Room, Is.EqualTo(""), "B left the match room: its wait is over");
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

            // The room ticket ended: the challenger lets the match room go.
            a.C.LeaveChallengeRoom(room);
            Assert.That(a.C.ChallengeRoomName(), Is.EqualTo(""));
            r.Run(0.5);
            Assert.That(a.Filters, Does.Not.Contain(R + "/r/" + room));
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.False, "no room: nothing to send in");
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
            Assert.That(heard.Count, Is.EqualTo(1), "the wait is over: no second code");

            // The challenger's own phone never takes a code (it waits for no answer of its own).
            a.C.OnMatchRoomCode(a.C.Seal(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", "666666" } }, b.Id, 1, a.C.Aes, a.C.Mac));
            Assert.That(heard.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheCodeGoesOnlyFromTheChallengersPhone_Online_WithAValidCode()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.False, "no challenge");
            Accepted(r, a, b);
            Assert.That(b.C.SendMatchCode("challenge", "123456"), Is.False, "the one who accepted sends none");
            Assert.That(a.C.SendMatchCode("challenge", "12345a"), Is.False, "6 digits");
            Assert.That(a.C.SendMatchCode("room", "123456"), Is.False, "a custom room's code is the rooms lane's");
            a.C.Connected = false;
            Assert.That(a.C.SendMatchCode("challenge", "123456"), Is.False, "offline: it goes again later");
            a.C.Connected = true;
            Assert.That(a.C.Outgoing.IsEmpty(), Is.False, "nothing went: the challenge still waits");
        }

        [Test]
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
            Assert.That(a.C.SendMatchCode("room", "777777"), Is.False, "a custom room's code is the rooms lane's");

            // A member's GROUP_KIND (a made-up one) is nobody's: the leader hears nothing.
            b.C.GroupSend(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", "duel" }, { "code", "888888" } });
            r.Run(1.0);
            Assert.That(heard.Count, Is.EqualTo(2));
            Assert.That(heard.TrueForAll(h => !ReferenceEquals(h.c, a.C)), Is.True);

            // In a match a code is not taken; an unknown kind or a bad code neither.
            b.C.OnGroupCode(new GDict { { "kind", "room" }, { "code", "999999" } });
            b.C.OnGroupCode(new GDict { { "kind", "group" }, { "code", "99999" } });
            b.C.InSession = true;
            b.C.OnGroupCode(new GDict { { "kind", "group" }, { "code", "999999" } });
            b.C.InSession = false;
            Assert.That(heard.Count, Is.EqualTo(2));
        }

        [Test]
        public void NoGroupNoCode()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Assert.That(a.C.SendMatchCode("group", "123456"), Is.False);
            Assert.That(a.C.SendMatchCode("duel", "123456"), Is.False);
            Assert.That(CodeRelay.Carries("challenge") && CodeRelay.Carries("duel") && CodeRelay.Carries("group"), Is.True);
            Assert.That(CodeRelay.Carries("room") || CodeRelay.Carries("paid") || CodeRelay.Carries(""), Is.False);
        }
    }
}
