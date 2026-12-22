// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomInviteTests.cs (EditMode, WolfArena.UI.Tests).
// INVITE TO THE ROOM (lobby_friends.gd room_invite), a CUSTOM ROOM's page over the game's own Cloud on phones joined through a
// relay in memory (RoomPhones): who is offered (friends online now who are not in the room), what goes to them (the room's
// ID, the host's password with it) and how often, what it says when nobody is online, and that COPY only copies. The longest
// list and the refusals are the fakes' (SocialFakes), whose friends are as many as a test needs.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.UI.Tests
{
    public sealed class RoomInviteTests
    {
        const string NOBODY = "No friend is online right now. Send them the room ID yourself: they type it in CUSTOM ROOM.";

        RoomPhones room;

        [SetUp]
        public void SetUp() => room = new RoomPhones();

        [TearDown]
        public void TearDown() => room.Dispose();

        static string Invite(MemRelay.Phone p) => "RoomInvite_" + SocialTexts.FriendCode(p.Id);

        /// The messages `from` left on the relay for its friend `to` (sealed: only their phone reads them).
        static int SentTo(MemRelay.Phone from, MemRelay.Phone to) => from.SaidOn(Cloud.ROOT + "/fm/" + to.Id + "/" + from.Id).Count;

        /// What a phone reads of its chat with a friend: the lines that came (not its own).
        static List<string> Read(string friend)
        {
            var got = new List<string>();
            foreach (object o in NetChat.Messages(friend))
                if (o is List<object> e && !GV.Truthy(e[1]))
                    got.Add(GV.Str(e[2]));
            return got;
        }

        static List<string> Names(VisualElement popup)
        {
            var names = new List<string>();
            popup.Query<Label>("RoomInviteName").ForEach(l => names.Add(l.text));
            return names;
        }

        [Test]
        public void AFriendWhoIsOnlineGetsTheRoomOnceAndCanJoinWithIt()
        {
            MemRelay.Phone c = room.Third();
            RoomPhones.Friends(room.A, room.B);
            RoomPhones.Friends(room.A, c);
            room.OpenAlone(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("RoomInvite");
            Assert.That(a.Rooms.PopupOpen, Is.True);
            Assert.That(a.Title, Is.EqualTo("INVITE TO THE ROOM"));
            Assert.That(a.Find<Label>("RoomInviteText").text, Is.EqualTo("ROOM ID: " + room.Code + " PASSWORD: " + RoomPhones.PIN));
            Assert.That(a.Find<Label>("RoomInviteHead").text, Is.EqualTo("FRIENDS ONLINE"));
            Assert.That(a.Find<Label>("RoomInviteNone"), Is.Null);
            Assert.That(Names(a.Rooms), Is.EquivalentTo(new[] { "JOINB", "THIRDC" }));
            Assert.That(a.Word(Invite(room.B)), Is.EqualTo("INVITE"));

            a.Tap(Invite(room.B));
            Assert.That(a.Word(Invite(room.B)), Is.EqualTo("SENT"));
            Assert.That(a.Find<UiButton>(Invite(room.B)).Disabled, Is.True, "once");
            a.Tap(Invite(c));
            Assert.That(a.Word(Invite(c)), Is.EqualTo("WAIT"), "one message a second");
            Assert.That(a.Find<UiButton>(Invite(c)).Disabled, Is.False, "to be tapped again");
            room.Run(1.1);
            Assert.That((SentTo(room.A, room.B), SentTo(room.A, c)), Is.EqualTo((1, 0)));
            Assert.That(Read(room.A.Id), Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: " + room.Code + " PASSWORD: " + RoomPhones.PIN }),
                "their phone has it as a message of this friend's");
            a.Tap(Invite(c));
            Assert.That(a.Word(Invite(c)), Is.EqualTo("SENT"));
            room.Run(0.5);
            Assert.That((SentTo(room.A, room.B), SentTo(room.A, c)), Is.EqualTo((1, 1)), "each once");
            Assert.That(a.Rooms.PopupOpen, Is.True);
            a.Tap("Close");
            Assert.That((a.Rooms.PopupOpen, a.Rooms.Page), Is.EqualTo((false, "room")), "back to the room");

            room.Join(room.B, 2);
            Assert.That(room.B.C.InRoom(), Is.True, "with what the message says");
        }

        /// Not offered: a friend in the room, one who is not online, one who is blocked, a player who is no friend. With nobody
        /// left the popup says so, as the game does.
        [Test]
        public void OnlyFriendsWhoAreOnlineAndNotInTheRoomAreOffered()
        {
            MemRelay.Phone c = room.Third();
            RoomPhones.Friends(room.A, room.B);
            room.OpenRoom(2);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("RoomInvite");
            Assert.That(a.Find<Label>("RoomInviteNone").text, Is.EqualTo(NOBODY), "the one friend online is in the room; the other player online is no friend");
            Assert.That(a.Find<Label>("RoomInviteHead"), Is.Null);
            Assert.That(Names(a.Rooms), Is.Empty);
            a.Tap("Close");

            RoomPhones.Friends(room.A, c);
            a.Tap("RoomInvite");
            Assert.That(Names(a.Rooms), Is.EqualTo(new[] { "THIRDC" }));
            a.Tap("Close");
            room.A.Game.Block(c.Id, "THIRDC");
            a.Tap("RoomInvite");
            Assert.That(a.Find<Label>("RoomInviteNone"), Is.Not.Null, "a blocked player");
            a.Tap("Close");
            room.A.Game.Unblock(c.Id);
            RoomPhones.Friends(room.A, c);
            room.A.C.Peers.Erase(c.Id);
            a.Tap("RoomInvite");
            Assert.That(a.Find<Label>("RoomInviteNone"), Is.Not.Null, "a friend who is not online now");
            Assert.That(room.A.Said.FindAll(m => m.topic.Contains("/fm/")), Is.Empty, "nobody was sent anything");
        }

        /// COPY puts the room's invite (its ID, the host's password) on the clipboard and does nothing else.
        [Test]
        public void CopyOnlyCopiesTheRoomsId()
        {
            RoomPhones.Friends(room.A, room.B);
            room.OpenAlone(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("RoomInvite");
            a.Tap("RoomShareCopy");
            Assert.That(a.Copied, Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: " + room.Code + " PASSWORD: " + RoomPhones.PIN }));
            Assert.That(a.Word("RoomShareCopy"), Is.EqualTo("COPIED"));
            room.Run(0.5);
            Assert.That(SentTo(room.A, room.B), Is.EqualTo(0));
            Assert.That(a.Word(Invite(room.B)), Is.EqualTo("INVITE"));
        }

        /// A player of the room invites their own friends: the ID alone (the password is the host's to say).
        [Test]
        public void APlayerOfTheRoomInvitesWithTheIdAlone()
        {
            MemRelay.Phone c = room.Third();
            RoomPhones.Friends(room.B, c);
            room.OpenRoom(2);
            PhoneLobby b = room.LobbyOf(room.B);
            b.Tap("RoomInvite");
            Assert.That(b.Find<Label>("RoomInviteText").text, Is.EqualTo("ROOM ID: " + room.Code));
            b.Tap("RoomShareCopy");
            Assert.That(b.Copied, Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: " + room.Code }));
            b.Tap(Invite(c));
            Assert.That(b.Word(Invite(c)), Is.EqualTo("SENT"));
            room.Run(0.5);
            Assert.That(Read(room.B.Id), Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: " + room.Code }));
        }

        /// A friend whose message cannot go (FRIENDS CHAT off, no key of theirs yet): CANNOT, and it can be tapped again.
        [Test]
        public void AnInviteThatCannotGoSaysCannot()
        {
            RoomPhones.Friends(room.A, room.B);
            room.OpenAlone(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("RoomInvite");
            room.A.Game.Settings["friend_chat"] = false;
            a.Tap(Invite(room.B));
            Assert.That(a.Word(Invite(room.B)), Is.EqualTo("CANNOT"));
            Assert.That(a.Find<UiButton>(Invite(room.B)).Disabled, Is.False);
            room.A.Game.Settings["friend_chat"] = true;
            a.Tap(Invite(room.B));
            Assert.That(a.Word(Invite(room.B)), Is.EqualTo("SENT"));
        }

        /// At most six friends are listed (the popup's height), names cut where they are too long.
        [Test]
        public void AtMostSixFriendsAreListed()
        {
            room.OpenAlone(1);
            PhoneLobby a = room.LobbyOf(room.A);
            for (int i = 0; i < 9; i++)
            {
                string id = SocialTestKit.Id("friend " + i);
                room.A.Game.AddFriend(id, "FRIEND " + i);
                room.A.C.Peers[id] = new GDict { ["name"] = "FRIEND " + i, ["bundle"] = "default", ["pk"] = "", ["seen"] = room.Relay.Clock.TicksMs, ["ts"] = 0L };
            }
            a.Tap("RoomInvite");
            Assert.That(Names(a.Rooms).Count, Is.EqualTo(6));
            Assert.That(a.Rooms.Query<UiButton>().Where(b => b.name.StartsWith("RoomInvite_", System.StringComparison.Ordinal)).ToList().Count, Is.EqualTo(6));
        }

        /// INVITE waits until this phone is in the room: on the way into one there is nothing to invite to.
        [Test]
        public void NoInviteOnTheWayIntoARoom()
        {
            room.OpenAlone(1);
            room.B.C.JoinRoom(room.Code, RoomPhones.PIN);
            Assert.That(room.B.C.InRoom(), Is.False);
            PhoneLobby b = room.LobbyOf(room.B);
            Assert.That(b.Find<UiButton>("RoomInvite").Disabled, Is.True);
            room.Until(() => room.B.C.InRoom() && RoomPhones.Count(room.B.C) == 2, "the host lets it in");
            Assert.That(b.Find<UiButton>("RoomInvite").Disabled, Is.False);
        }

        /// With no lobby around the page (its social side missing) the room's ID can still be copied.
        [Test]
        public void WithNoSocialSideThePopupHasTheIdAndCopy()
        {
            room.OpenAlone(1);
            var copied = new List<string>();
            RoomsScreen s = room.Page(room.A, new RoomsEnv { Social = () => null, ClipboardSet = copied.Add });
            s.Q<UiButton>("RoomInvite").EmitPressed();
            Assert.That(s.Q<Label>("RoomInviteNone").text, Is.EqualTo(NOBODY));
            s.Q<UiButton>("RoomShareCopy").EmitPressed();
            Assert.That(copied.Count, Is.EqualTo(1));
        }
    }
}
