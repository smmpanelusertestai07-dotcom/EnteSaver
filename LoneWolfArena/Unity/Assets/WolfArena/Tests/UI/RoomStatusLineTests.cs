// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomStatusLineTests.cs (EditMode, WolfArena.UI.Tests).
// The one status line of the CUSTOM ROOM pages (lobby_friends.gd _refresh_friends' _net_status): while the phone is offline what
// it waits for, else whose answer its challenge waits for, else the page's note, else what the room itself says; and LOOKING FOR
// ROOMS..., said only while the list is still being heard. Over the REAL link (RoomPhones); the order also over the fake.
using NUnit.Framework;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public sealed class RoomStatusLineTests
    {
        const string LOOKING = "LOOKING FOR ROOMS...";

        RoomPhones room;

        [SetUp]
        public void SetUp() => room = new RoomPhones();

        [TearDown]
        public void TearDown() => room.Dispose();

        static bool Seen(PhoneLobby l, string name)
        {
            var e = l.Find<Label>(name);
            return e != null && UiLayout.IsVisible(e) && e.text != "";
        }

        /// A friend was challenged from his card, and the player looks at CUSTOM ROOM until he answers.
        [Test]
        public void AChallengeThatWaitsIsSaidOnTheListAndTheCreatePage()
        {
            PhoneLobby b = room.LobbyOf(room.B);
            b.Open("rooms");
            room.Run(0.5);
            Assert.That(Seen(b, "RoomsNote"), Is.False);
            room.A.C.Invited += _ => { };                   // (his lobby shows it: a phone with no lobby says no at once)
            Assert.That(room.B.C.Invite(room.A.Id), Is.True, "the challenge goes out");
            room.Run(0.5);
            Assert.That(b.Rooms.NoteText, Is.EqualTo("WAITING FOR LEADA TO ACCEPT..."));
            Assert.That(Seen(b, "RoomsNote"), Is.True);
            b.Tap("RoomsCreate");
            Assert.That(b.Find<UiButton>("RoomCreate"), Is.Not.Null, "the create page");
            Assert.That(b.Rooms.NoteText, Is.EqualTo("WAITING FOR LEADA TO ACCEPT..."), "at once, on each page");
            b.Rooms.Note("ENTRY FEE: A NOTE");
            Assert.That(b.Rooms.NoteText, Is.EqualTo("WAITING FOR LEADA TO ACCEPT..."), "before the page's note");
            room.B.C.CancelInvite();
            room.Run(0.5);
            Assert.That(b.Rooms.NoteText, Is.EqualTo("ENTRY FEE: A NOTE"));
        }

        /// The friend says yes: until the match is there the page says so, and no more that it waits for his answer.
        [Test]
        public void AnAcceptedChallengeSaysThatTheMatchIsBeingStarted()
        {
            PhoneLobby b = room.LobbyOf(room.B);
            b.Open("rooms");
            room.A.C.Invited += _ => { };
            Assert.That(room.B.C.Invite(room.A.Id), Is.True);
            room.Until(() => room.A.C.AnswerWaiting(), "the challenge is there", 3.0);
            Assert.That(b.Rooms.NoteText, Is.EqualTo("WAITING FOR LEADA TO ACCEPT..."));
            Assert.That(room.B.C.ChallengeAccepted(), Is.False);
            room.A.C.Answer(true);
            room.Until(() => room.B.C.ChallengeAccepted(), "his yes is there", 3.0);
            room.Run(0.5);
            Assert.That(b.Rooms.NoteText, Is.EqualTo("LEADA ACCEPTED. STARTING THE MATCH..."));
            Assert.That(room.B.C.WaitingFor(), Is.EqualTo("LEADA"), "still this phone's one challenge");
            room.B.C.CancelInvite();
            room.Run(0.5);
            Assert.That(room.B.C.ChallengeAccepted(), Is.False);
            Assert.That(b.Rooms.NoteText, Is.EqualTo(""));
        }

        /// The same on the room's own page, over what the room says while its host is alone in it.
        [Test]
        public void AChallengeThatWaitsIsSaidOnTheRoomsPage()
        {
            room.OpenAlone(2);
            PhoneLobby a = room.LobbyOf(room.A);
            room.Run(0.5);
            Assert.That(a.Find<Label>("RoomNote").text, Is.EqualTo("PRIVATE ROOM: SEND ITS ID AND PASSWORD TO YOUR FRIENDS"));
            Assert.That(Seen(a, "RoomNote"), Is.True);
            room.B.C.Invited += _ => { };
            Assert.That(room.A.C.Invite(room.B.Id), Is.True, "the challenge goes out");
            room.Run(0.5);
            Assert.That(a.Rooms.NoteText, Is.EqualTo("WAITING FOR JOINB TO ACCEPT..."));
            Assert.That(Seen(a, "RoomsNote"), Is.True);
            Assert.That(Seen(a, "RoomNote"), Is.False, "one line at a time");
            room.A.C.CancelInvite();
            room.Run(0.5);
            Assert.That(Seen(a, "RoomsNote"), Is.False);
            Assert.That(Seen(a, "RoomNote"), Is.True);
        }

        /// Offline comes first: why the phone is not online says more than whom it waits for.
        [Test]
        public void OfflineComesBeforeAChallengeThatWaits()
        {
            var link = new FakeRoomsLink { Waiting = "NEO", Online = false, OfflineLine = "NO INTERNET: TRYING AGAIN" };
            var page = new RoomsScreen(link, room.Server, new RoomsEnv());
            page.Open("room");
            Assert.That(page.NoteText, Is.EqualTo("NO INTERNET: TRYING AGAIN"));
            link.Online = true;
            page.Tick();
            Assert.That(page.NoteText, Is.EqualTo("WAITING FOR NEO TO ACCEPT..."));
            link.Waiting = "";
            page.Tick();
            Assert.That(page.NoteText, Is.EqualTo(""));
            page.Drop();
        }

        /// LOOKING FOR ROOMS... is said while the list is still being heard (its first two seconds), not again at each side tab.
        [Test]
        public void ASideTabDoesNotLookForRoomsAnew()
        {
            PhoneLobby b = room.LobbyOf(room.B);
            b.Open("rooms");
            room.B.C.StartRooms("lobby");           // (the lobby listens to the cards while the list is open: SocialRooms.Follow)
            room.Run(0.3);
            string Line() => b.Rooms.Q("RoomsEmpty").Q<Label>("EmptyText").text;
            Assert.That(Line(), Is.EqualTo(LOOKING));
            room.Run(2.5);
            Assert.That(Line(), Is.Not.EqualTo(LOOKING), "heard, and empty");
            b.Tap("RoomsTab_2");
            Assert.That(Line(), Is.Not.EqualTo(LOOKING));
            room.Run(0.5);
            Assert.That(Line(), Is.Not.EqualTo(LOOKING));
        }
    }
}
