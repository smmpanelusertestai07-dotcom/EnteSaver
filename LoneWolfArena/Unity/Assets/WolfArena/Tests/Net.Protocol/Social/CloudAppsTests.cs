// sp-e2e lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudAppsTests.cs (NUnit; dotnet and Unity).
// Net.Protocol/Cloud/Cloud.Apps.cs, MIXED APPS IN ONE GROUP: phones of this port and a phone of the Godot game (a Cloud
// whose group messages say no "app": AppsHeard.Says off, as the Godot game 1.14.x sends them) in one relay group
// (MemRelay, as CloudGroupCodeTests), and in a custom room (the room's join as CloudRoomsUnitTests.RoomSigned_MenusUnit
// makes it):
// - two phones of this port: every message says "app": "unity" inside what the leader signs (the member checks the
//   leader's signature and stays), each writes the other down as this port's, nobody is refused;
// - a member of the Godot game: the leader writes it down as another app's and names it (OtherAppMember: what its
//   START refuses with, LobbyOnline); that member's phone stays (its leader is this port's);
// - a leader of the Godot game: this port's member leaves at its first roster ("gleave": the leader drops it), with the
//   notice that names the leader (AppsHeard.Notice, GroupApps.OTHER_APP_LEADER);
// - a room host of the Godot game: this port's player leaves the room ("gleave", then the room's notice
//   GroupApps.ROOM_OTHER_APP), a host of this port keeps it;
// - the table's rules: a member never heard is not refused, one heard again as this port's is no longer, the table goes
//   with its group.
// Unity-only behaviour, no Godot values.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudAppsTests
    {
        static readonly string R = Cloud.ROOT;
        TestSocialLink link;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            link = new TestSocialLink();
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
        }

        [TearDown]
        public void Forget()
        {
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) TwoPhones()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "LEADA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            r.Online();
            return (r, a, b);
        }

        static int Members(Cloud c) => c.Group.Get("members") is List<object> m ? m.Count : 0;

        static bool InGroupOf(MemRelay.Phone p, MemRelay.Phone leader) =>
            p.C.InGroup() && GV.Str(p.C.Group.Get("leader", "")) == leader.Id && !GV.Truthy(p.C.Grp.Get("joining", false));

        /// A and B friends who see each other online; A's GROUP INVITE goes out and B takes it (CloudGroupCodeTests'
        /// GroupOfTwo, without its wait for the group of two).
        static void Invite(MemRelay r, MemRelay.Phone a, MemRelay.Phone b)
        {
            a.Game.AddFriend(b.Id, "JOINB");
            b.Game.AddFriend(a.Id, "LEADA");
            a.C.Peers[b.Id] = new GDict { { "name", "JOINB" }, { "bundle", "default" }, { "pk", b.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            b.C.Peers[a.Id] = new GDict { { "name", "LEADA" }, { "bundle", "default" }, { "pk", a.C.PkPem }, { "seen", r.Clock.TicksMs }, { "ts", 0L } };
            string invitedBy = "";
            b.C.GroupInvited += who => invitedBy = who;
            Assert.That(a.C.GroupInvite(b.Id), Is.True, "the GROUP INVITE goes out");
            r.Until(() => invitedBy != "", 0.016, 200);
            b.C.AnswerGroupInvite(true);
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void TwoPhonesOfThisPort_EveryMessageSaysTheApp_AndNobodyIsRefused()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            Invite(r, a, b);
            r.Until(() => InGroupOf(b, a) && Members(a.C) == 2, 0.016, 400);
            r.Run(Cloud.GROUP_SLOW_BEAT_S + 1.0);          // (beats and rosters: the group stays as it is)

            Assert.That(InGroupOf(b, a) && Members(a.C) == 2 && Members(b.C) == 2, Is.True, "the group of two stays");
            Assert.That(GV.Str(b.C.Grp.Get("lpk", "")), Is.EqualTo(a.C.PkPem),
                "B checks what its leader says under A's key: the marker is inside the signed text (else B hears no roster)");
            Assert.That(a.C.AppOf(b.Id), Is.True, "the leader heard B as this port's (its gjoin, its beats)");
            Assert.That(b.C.AppOf(a.Id), Is.True, "B heard its leader as this port's (the rosters)");
            Assert.That(a.C.OtherAppMember(), Is.EqualTo(""), "nobody to refuse START for");
            Assert.That(b.C.OtherAppMember(), Is.EqualTo(""));
            Assert.That(b.C.AppsHeard.Notice, Is.EqualTo(""));
            Assert.That(a.C.AppsHeard.Notice, Is.EqualTo(""));
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void AMemberOfTheGodotGame_TheLeaderNamesIt_AndThatMemberStays()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            b.C.AppsHeard.Says = false;                     // (B plays the Godot game: its messages say no "app")
            Invite(r, a, b);
            r.Until(() => InGroupOf(b, a) && Members(a.C) == 2, 0.016, 400);
            r.Run(Cloud.GROUP_SLOW_BEAT_S + 1.0);

            Assert.That(a.C.AppOf(b.Id), Is.False, "the leader heard B without the marker");
            Assert.That(a.C.OtherAppMember(), Is.EqualTo("JOINB"), "the leader's START names B (LobbyOnline refuses with it)");
            Assert.That(GStr.Format(GroupApps.OTHER_APP_MEMBER, a.C.OtherAppMember()), Is.EqualTo(
                "JOINB plays another version of the game: the match cannot start. Ask them to install the latest update, then press START again."));
            Assert.That(InGroupOf(b, a) && Members(a.C) == 2, Is.True, "B's phone stays: its leader is this port's (a Godot phone would too)");
            Assert.That(b.C.AppOf(a.Id), Is.True);
            Assert.That(b.C.AppsHeard.Notice, Is.EqualTo(""));
        }

        [Test]
        public void ALeaderOfTheGodotGame_ThisPortsMemberLeavesAtItsFirstRoster_WithTheNotice()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            a.C.AppsHeard.Says = false;                     // (A plays the Godot game and leads)
            int changed = 0;
            b.C.GroupChanged += () => changed++;
            Invite(r, a, b);
            Assert.That(b.C.Group.IsEmpty(), Is.False, "B took the invite: in A's group, joining");
            r.Until(() => b.C.AppsHeard.Notice != "", 0.016, 400);

            Assert.That(b.C.Group.IsEmpty(), Is.True, "B left the group at A's first roster");
            Assert.That(b.C.InGroup(), Is.False);
            Assert.That(b.C.AppsHeard.Notice, Is.EqualTo(
                "Your group's leader LEADA plays another version of the game, so you left the group. Ask them to install the latest update."));
            Assert.That(changed, Is.GreaterThanOrEqualTo(1), "group_changed: the lobby redraws the TEAM box");
            r.Until(() => !a.C.InGroup(), 0.016, 200);          // (dropped; then a group of one closes at its next tick)
            Assert.That(a.C.InGroup(), Is.False, "A heard B's gleave and dropped it at once (no wait for its silence)");
            r.Run(Cloud.GROUP_SLOW_BEAT_S + 1.0);
            Assert.That(b.C.Group.IsEmpty(), Is.True, "B stays out (A's rosters no longer reach it)");
            Assert.That(b.C.AppOf(a.Id), Is.Null, "the table went with the group");
        }

        [Test]
        public void TheTable_AMemberNeverHeardIsNotRefused_AndTheTableGoesWithItsGroup()
        {
            var c = new Cloud(null, null, null, null, null, null) { MyId = "a" };
            Assert.That(c.OtherAppMember(), Is.EqualTo(""), "no group");
            c.HeardApp("b", false);
            Assert.That(c.AppOf("b"), Is.Null, "nothing written down out of a group");
            c.Group = new GDict
            {
                { "gid", "g1" }, { "leader", "a" },
                {
                    "members", new List<object>
                    {
                        new GDict { { "id", "a" }, { "name", "ME" } }, new GDict { { "id", "b" }, { "name", "PLAYER B" } },
                        new GDict { { "id", "c" }, { "name", "" } },
                    }
                },
            };
            Assert.That(c.OtherAppMember(), Is.EqualTo(""), "members never heard are not refused");
            c.HeardApp("a", false);
            Assert.That(c.OtherAppMember(), Is.EqualTo(""), "this phone is never its own other app");
            c.HeardApp("c", false);
            Assert.That(c.OtherAppMember(), Is.EqualTo(GroupApps.APP_SOMEONE), "a member without a name");
            c.HeardApp("b", false);
            Assert.That(c.OtherAppMember(), Is.EqualTo("PLAYER B"), "the first in the roster's order");
            c.HeardApp("b", true);
            c.HeardApp("c", true);
            Assert.That(c.OtherAppMember(), Is.EqualTo(""), "heard again as this port's: no longer refused");
            Assert.That(c.AppOf("b"), Is.True);
            c.Group = new GDict { { "gid", "g2" }, { "leader", "a" }, { "members", new List<object> { new GDict { { "id", "b" }, { "name", "B" } } } } };
            Assert.That(c.AppOf("b"), Is.Null, "a new group: a new table");
            Assert.That(GroupApps.IsUnityApp(new GDict { { "app", "unity" } }), Is.True);
            Assert.That(GroupApps.IsUnityApp(new GDict { { "app", "UNITY" } }), Is.False, "the marker as it is sent, nothing else");
            Assert.That(GroupApps.IsUnityApp(new GDict { { "app", 1L } }), Is.False);
            Assert.That(GroupApps.IsUnityApp(new GDict()), Is.False);
        }

        // ---------------------------------------------------------------- a custom room

        /// The guest let into the host's room (CloudRoomsUnitTests.RoomSigned_MenusUnit's join: the host's signed YES),
        /// its "gjoin" heard by the host: the host's roster packet, which the test hands to the guest.
        static byte[] RoomOfTwo(LobbyPhone host, LobbyPhone guest, out string code)
        {
            code = host.C.OpenRoom("", new GDict { { "name", "MINE" } }, "654321", 2, true);
            byte[] key = Cloud.RoomKey(code, "");
            guest.C.JoinRoom(code, "", new GDict { { "id", host.Id }, { "pk", host.C.PkPem } });
            string an = GV.Str(guest.C.Join["an"]);
            host.C.RoomLetIn(guest.Id);
            string sec = host.C.RoomSec(guest.C.PkPem);
            var yes = new GDict
            {
                { "t", "rin" }, { "from", host.Id }, { "code", code }, { "sec", sec }, { "rt", Cloud.RoomTag(key, "rin" + sec, host.Id) },
                { "wv", Cloud.NumbersV() },
            };
            host.C.RoomAnswer(guest.Id, yes, an);
            guest.C.OnRoomAnswer(host.Id, yes);
            Assert.That(guest.C.InRoom() && guest.C.JoinState == "in", Is.True, "the host's signed YES lets the guest in");
            host.C.OnGroup(guest.C.GroupPacket(new GDict { { "k", "gjoin" }, { "name", "GUEST" }, { "bundle", "default" } }));
            Assert.That(Members(host.C), Is.EqualTo(2), "the host let the guest take a place");
            return host.C.GroupPacket(host.C.RosterMsg());
        }

        [Test]
        public void ARoomOfAHostOfTheGodotGame_ThisPortsPlayerLeavesIt_AndOfThisPortsHostStays()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            Services.Register<IClock>(clock);
            var host = new LobbyPhone(clock, 1, lobby: false);
            var guest = new LobbyPhone(clock, 2, lobby: false);
            host.C.AppsHeard.Says = false;                  // (the host plays the Godot game)
            byte[] roster = RoomOfTwo(host, guest, out string code);
            string gid = GV.Str(guest.C.Group.Get("gid", ""));
            int sentBefore = guest.Writes(R + "/g/" + gid).Count;
            guest.C.OnGroup(roster);

            Assert.That(guest.C.InRoom(), Is.False, "out of the room of a host of the Godot game");
            Assert.That(guest.C.Group.IsEmpty(), Is.True);
            Assert.That(guest.C.RoomNotice, Is.EqualTo("ROOM " + code + ": ITS HOST PLAYS ANOTHER VERSION"), "the room's notice");
            Assert.That(guest.C.AppsHeard.Notice, Is.EqualTo(""), "a room says its own notice (CUSTOM ROOM), not the group's");
            List<(bool retained, byte[] payload)> said = guest.Writes(R + "/g/" + gid);
            Assert.That(said.Count, Is.EqualTo(sentBefore + 1), "one message on the way out: its gleave");
            host.C.OnGroup(said[said.Count - 1].payload);
            Assert.That(Members(host.C), Is.EqualTo(1), "the host dropped the guest at once (gleave)");
            host.C.CloseRoom();

            // the same with a host of this port: the guest stays in the room
            var host2 = new LobbyPhone(clock, 3, lobby: false);
            var guest2 = new LobbyPhone(clock, 2, lobby: false);
            byte[] roster2 = RoomOfTwo(host2, guest2, out string code2);
            guest2.C.OnGroup(roster2);
            Assert.That(guest2.C.InRoom(), Is.True, "a host of this port: the guest stays (" + code2 + ")");
            Assert.That(Members(guest2.C), Is.EqualTo(2));
            Assert.That(guest2.C.RoomNotice, Is.EqualTo(""));
            Assert.That(guest2.C.AppOf(host2.Id), Is.True);
            Assert.That(host2.C.AppOf(guest2.Id), Is.True, "the host heard the guest's gjoin as this port's");
            Assert.That(host2.C.OtherAppMember(), Is.EqualTo(""), "the host's START is not refused");
            host2.C.CloseRoom();
            guest2.C.CloseRoom();
        }
    }
    /// The group notice for the UI tests (Cloud's port field AppsHeard.Notice is internal to Net.Protocol and its tests).
    internal static class GroupNoticeFor
    {
        internal static string Of(Cloud c) => c.AppsHeard.Notice;
        internal static void Set(Cloud c, string why) => c.AppsHeard.Notice = why;
    }
}
