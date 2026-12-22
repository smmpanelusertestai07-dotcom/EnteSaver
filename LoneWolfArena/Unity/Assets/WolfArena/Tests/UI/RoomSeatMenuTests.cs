// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomSeatMenuTests.cs (EditMode, WolfArena.UI.Tests).
// A tap on another player's seat of a CUSTOM ROOM (room_page.gd card): their banner with PROFILE, ADD FRIEND, MUTE and, for the
// host, KICK, whose question says what a KICK does; and the page's other questions in the game's own words. Over the game's
// own Cloud on phones joined through a relay in memory (RoomPhones), so a request, a kick and a mute are the real ones.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public sealed class RoomSeatMenuTests
    {
        RoomPhones room;

        [SetUp]
        public void SetUp()
        {
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
            VoiceButtons.Voice = null;
            room = new RoomPhones();
            RoomPhones.Look(room.B, "visor", "hive", 7);
        }

        [TearDown]
        public void TearDown()
        {
            room.Dispose();
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
        }

        static string Title(PhoneLobby l) => l.Rooms.Q("RoomsBody").parent.Q("Frame").Q<Label>("Title").text;

        /// The word on a button of what is open now.
        static string Word(PhoneLobby l, string name)
        {
            var b = l.Find<UiButton>(name);
            Assert.That(b, Is.Not.Null, name);
            return b.text;
        }

        static bool IsStyle(UiButton b, string kind)
        {
            var want = (StyleBoxFlat)UiKit.Button("X", 18, kind, new Vector2(100f, 56f)).GetThemeStylebox("normal");
            return b.GetThemeStylebox("normal") is StyleBoxFlat box && box.BgColor == want.BgColor;
        }

        [Test]
        public void AnotherPlayersSeatOpensTheirCardWithProfileAddFriendMuteAndTheHostsKick()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("Slot_1_0");
            Assert.That(a.Rooms.PopupOpen, Is.True);
            Assert.That(Title(a), Is.EqualTo("PLAYER"));
            VisualElement menu = a.Find<VisualElement>("PlayerMenu");
            var card = menu.Q<PlayerBanner>("RoomPlayerCard");
            Assert.That(card, Is.Not.Null, "whose menu it is");
            Assert.That((card.NameLabel.text, card.Look.Avatar, card.Look.Banner, card.Look.Level, card.Seat), Is.EqualTo(("JOINB", "visor", "hive", 7L, false)));
            Assert.That(Word(a, "CardProfile"), Is.EqualTo("PROFILE"));
            Assert.That(Word(a, "CardAddFriend"), Is.EqualTo("ADD FRIEND"));
            Assert.That(Word(a, "CardMute"), Is.EqualTo("MUTE"));
            Assert.That(Word(a, "SeatKick"), Is.EqualTo("KICK"));
            Assert.That(Word(a, "SeatReport"), Is.EqualTo("REPORT"));
            a.Tap("ConfirmCancel");
            Assert.That(a.Rooms.PopupOpen, Is.False);

            PhoneLobby b = room.LobbyOf(room.B);
            b.Tap("Slot_0_0");
            foreach (string n in new[] { "CardProfile", "CardAddFriend", "CardMute", "SeatReport" })
                Assert.That(b.Find<UiButton>(n), Is.Not.Null, n + " on a player's page too");
            Assert.That(b.Find<UiButton>("SeatKick"), Is.Null, "only the host kicks");
            Assert.That(b.Find<PlayerBanner>("RoomPlayerCard").NameLabel.text, Is.EqualTo("LEADA"));
            b.Tap("ConfirmCancel");
            b.Tap("Slot_1_0");
            Assert.That(b.Rooms.PopupOpen, Is.False, "the own seat opens nothing");
        }

        /// KICK PLAYER? used to say that the player could join again: they cannot, as long as the room is open.
        [Test]
        public void TheKickQuestionSaysWhatAKickDoes()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("Slot_1_0");
            a.Tap("SeatKick");
            Assert.That(Title(a), Is.EqualTo("KICK PLAYER?"));
            Assert.That(a.Find<Label>("ConfirmText").text, Is.EqualTo("Put JOINB out of the room? They cannot come back into it."));
            Assert.That((Word(a, "ConfirmCancel"), Word(a, "ConfirmOk")), Is.EqualTo(("CANCEL", "KICK")));
            Assert.That(IsStyle(a.Find<UiButton>("ConfirmOk"), "danger"), Is.True, "a red KICK");
            a.Tap("ConfirmCancel");
            room.Run(1.0);
            Assert.That(room.B.C.InRoom(), Is.True, "CANCEL kicks nobody");

            a.Tap("Slot_1_0");
            a.Tap("SeatKick");
            a.Tap("ConfirmOk");
            room.Until(() => !room.B.C.InRoom() && RoomPhones.Count(room.A.C) == 1, "the kicked player is out");
            Assert.That(RoomPhones.Seat(a.Rooms, 1, 0), Is.Null, "their place is empty");
            room.B.C.JoinRoom(room.Code, RoomPhones.PIN);
            room.Run(8.0);
            Assert.That(room.B.C.InRoom(), Is.False, "as the question says: not back into it");
            Assert.That(RoomPhones.Count(room.A.C), Is.EqualTo(1));
        }

        [Test]
        public void AddFriendSendsOneRequestAndAFriendHasNoAddFriend()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("Slot_1_0");
            Assert.That(IsStyle(a.Find<UiButton>("CardAddFriend"), "light"), Is.True);
            a.Tap("CardAddFriend");
            Assert.That(Word(a, "CardAddFriend"), Is.EqualTo("REQUEST SENT"));
            Assert.That(a.Find<UiButton>("CardAddFriend").Disabled, Is.True, "once");
            Assert.That(a.Rooms.PopupOpen, Is.True, "the card stays open");
            room.Until(() => room.B.C.FriendRequests.Has(room.A.Id), "the request reaches the other phone");
            a.Tap("ConfirmCancel");
            a.Tap("Slot_1_0");
            Assert.That(Word(a, "CardAddFriend"), Is.EqualTo("REQUEST SENT"), "opened again: it waits for its answer");
            Assert.That(a.Find<UiButton>("CardAddFriend").Disabled, Is.True);
            Assert.That(IsStyle(a.Find<UiButton>("CardAddFriend"), "dark"), Is.True);
            a.Tap("ConfirmCancel");

            room.B.C.AnswerFriend(room.A.Id, true);
            room.Until(() => room.A.Game.IsFriend(room.B.Id), "the answer comes");
            a.Tap("Slot_1_0");
            Assert.That(a.Find<UiButton>("CardAddFriend"), Is.Null, "a friend");
            Assert.That(a.Find<UiButton>("CardProfile"), Is.Not.Null);
        }

        /// A request that could not go says so, and can be tried again.
        [Test]
        public void ARequestThatCouldNotGoSaysTryAgain()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("Slot_1_0");
            room.Relay.Cut(room.A);
            room.Relay.Frame();
            Assert.That(room.A.C.Status, Is.Not.EqualTo("online"));
            a.Tap("CardAddFriend");
            Assert.That(Word(a, "CardAddFriend"), Is.EqualTo("TRY AGAIN"));
            Assert.That(a.Find<UiButton>("CardAddFriend").Disabled, Is.False);
            Assert.That(room.A.C.FriendAsked(room.B.Id), Is.False);
        }

        /// MUTE on the seat is the mute the match has: the voice, the match's feed and chat ask the same.
        [Test]
        public void MuteIsTheMatchsOwnMuteAndTheSeatShowsIt()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            Assert.That(RoomPhones.Seat(a.Rooms, 1, 0).Q<SpeakingMark>(), Is.Not.Null, "the talking mark");
            Assert.That(HudNetRules.IsMuted(room.B.Id, room.A.Game), Is.False);
            a.Tap("Slot_1_0");
            a.Tap("CardMute");
            Assert.That(HudNetRules.IsMuted(room.B.Id, room.A.Game), Is.True, "what the match's HUD asks");
            Assert.That(Word(a, "CardMute"), Is.EqualTo("UNMUTE"));
            Assert.That(a.Rooms.PopupOpen, Is.True, "the card stays open");
            Assert.That(RoomPhones.Seat(a.Rooms, 1, 0).Q<SpeakingMark>(), Is.Null, "the seat has the muted speaker in its place, at once");
            a.Tap("ConfirmCancel");
            a.Tap("Slot_1_0");
            Assert.That(Word(a, "CardMute"), Is.EqualTo("UNMUTE"), "opened again");
            a.Tap("CardMute");
            Assert.That(HudNetRules.IsMuted(room.B.Id, room.A.Game), Is.False);
            Assert.That(Word(a, "CardMute"), Is.EqualTo("MUTE"));
            Assert.That(RoomPhones.Seat(a.Rooms, 1, 0).Q<SpeakingMark>(), Is.Not.Null);

            // muted somewhere else (the voice popup), or blocked: the seat follows
            HudNetRules.SetMuted(room.B.Id, true);
            room.Follow();
            Assert.That(RoomPhones.Seat(a.Rooms, 1, 0).Q<SpeakingMark>(), Is.Null);
        }

        /// A blocked player is always muted: their switch is off, as in the voice's own list.
        [Test]
        public void ABlockedPlayersMuteCannotBeTakenBack()
        {
            room.OpenRoom(2);
            room.Join(room.Third(), 3);
            room.B.Game.Block(room.C.Id, "THIRDC");
            Services.Register(room.B.Game);             // (the voice asks the phone's own GameState)
            PhoneLobby b = room.LobbyOf(room.B);
            (int t, int i) = RoomPhones.PlaceOf(b.Rooms, "THIRDC");
            Assert.That(RoomPhones.Seat(b.Rooms, t, i).Q<SpeakingMark>(), Is.Null, "the muted speaker on their seat");
            b.Tap("Slot_" + t + "_" + i);
            Assert.That(Word(b, "CardMute"), Is.EqualTo("UNMUTE"));
            Assert.That(b.Find<UiButton>("CardMute").Disabled, Is.True);
            b.Tap("ConfirmCancel");
            b.Tap("Slot_0_0");
            Assert.That(Word(b, "CardMute"), Is.EqualTo("MUTE"), "another player's is as ever");
            Assert.That(b.Find<UiButton>("CardMute").Disabled, Is.False);
        }

        [Test]
        public void ProfileOpensThePlayersCardAndLeadsBackToTheRoom()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Tap("Slot_1_0");
            a.Tap("CardProfile");
            VisualElement card = a.Find<VisualElement>("PlayerCardPopup");
            Assert.That(card, Is.Not.Null);
            Assert.That(card.Query<Label>().Where(t => t.text == "JOINB").First(), Is.Not.Null, "that player's");
            Assert.That(a.Rooms.parent, Is.Null.Or.Not.SameAs(a.Dialogs.Modal), "the card is in the page's place");
            a.Tap("Close");
            Assert.That(a.Rooms.parent, Is.SameAs(a.Dialogs.Modal), "its X: back to the room");
            Assert.That(a.Rooms.Page, Is.EqualTo("room"));
            Assert.That(a.Rooms.PopupOpen, Is.False);
            Assert.That(a.Find<Label>("RoomCount").text, Is.EqualTo("2/2"));
        }

        /// With no lobby around the page (its social side missing) the card offers what needs none.
        [Test]
        public void WithNoSocialSideTheCardHasMuteReportAndKick()
        {
            room.OpenRoom(1);
            RoomsScreen s = room.Page(room.A, new RoomsEnv { Social = () => null });
            s.SeatTapped(room.B.Id);
            Assert.That(s.Q<UiButton>("CardProfile"), Is.Null);
            Assert.That(s.Q<UiButton>("CardAddFriend"), Is.Null);
            foreach (string n in new[] { "CardMute", "SeatKick", "SeatReport", "ConfirmCancel" })
                Assert.That(s.Q<UiButton>(n), Is.Not.Null, n);
        }

        /// The page's other questions, in the game's own words.
        [Test]
        public void ThePagesQuestionsSayTheGamesOwnWords()
        {
            room.OpenRoom(2);
            PhoneLobby a = room.LobbyOf(room.A), b = room.LobbyOf(room.B);
            a.Tap("Slot_0_1");
            Assert.That(Title(a), Is.EqualTo("CHANGE PLACE?"));
            Assert.That(a.Find<Label>("ConfirmText").text, Is.EqualTo("Move to place 2 (BLUE)?"));
            Assert.That((Word(a, "ConfirmCancel"), Word(a, "ConfirmOk")), Is.EqualTo(("CANCEL", "CONFIRM")));
            a.Tap("ConfirmOk");
            room.Run(0.5);
            Assert.That(RoomPhones.Seat(a.Rooms, 0, 1).NameLabel.text, Is.EqualTo("LEADA"));

            b.Tap("RoomsClose");
            Assert.That(Title(b), Is.EqualTo("LEAVE THIS ROOM?"));
            Assert.That(b.Find<Label>("ConfirmText").text, Is.EqualTo("You leave the room. You can join it again while it is open."));
            Assert.That((Word(b, "ConfirmCancel"), Word(b, "ConfirmOk")), Is.EqualTo(("CANCEL", "OK")));
            b.Tap("ConfirmCancel");
            Assert.That(room.B.C.InRoom(), Is.True);

            a.Tap("RoomsClose");
            Assert.That(Title(a), Is.EqualTo("CLOSE THIS ROOM?"));
            Assert.That(a.Find<Label>("ConfirmText").text, Is.EqualTo("The room closes for everyone in it: they go back to the lobby."));
            Assert.That((Word(a, "ConfirmCancel"), Word(a, "ConfirmOk")), Is.EqualTo(("CANCEL", "OK")));
        }
    }
}
