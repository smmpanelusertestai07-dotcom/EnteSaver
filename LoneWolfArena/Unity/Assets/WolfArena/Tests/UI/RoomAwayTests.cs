// Tests only: Assets/WolfArena/Tests/UI/RoomAwayTests.cs (EditMode, WolfArena.UI.Tests).
// A CUSTOM ROOM's page while somebody is in another app (Tools/ported_from/gap_away.txt; not in the Godot game). A player who types the
// ID of a room whose host does not answer reads why that may be, with CANCEL and CHANGE CODE always there, and is in as soon as the
// host is back; who sits in the room sees AWAY on the seat and where the host is; and the host's START asks before it goes without a
// player who is away. Over the game's own Cloud on phones joined through a relay in memory (RoomPhones).
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.UI.Tests
{
    public sealed class RoomAwayTests
    {
        const float NEAR = 0.6f;            // (UI Toolkit rounds a place to the pixel)

        RoomPhones room;

        [SetUp]
        public void SetUp()
        {
            room = new RoomPhones();
            room.Relay.SilentS = 10.0;      // (the relay ends the line of a phone that says nothing, and the phone opens a new one)
            room.Relay.Opens = true;
        }

        [TearDown]
        public void TearDown()
        {
            NetRooms.Hub().Stop(room.A.C);
            NetRooms.Hub().Reset();
            room.Dispose();
        }

        /// Shown: it is there, and neither it nor anything it is in is hidden.
        static bool Seen(PhoneLobby l, string name)
        {
            VisualElement e = l.Find<VisualElement>(name);
            if (e == null)
                return false;
            for (; e != null; e = e.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        static string Text(PhoneLobby l, string name)
        {
            Label t = l.Find<Label>(name);
            Assert.That(t, Is.Not.Null, name + " is there");
            return t.text;
        }

        /// The page's two lines of what the room does now: under the players' count, and in the corner where the host has START.
        static (string, string) Lines(PhoneLobby l) => (Text(l, "RoomStatus"), Text(l, "RoomWait"));

        static (string, string) Both(string line) => (line, line);

        /// A long time with fewer frames: the page follows at its end.
        void Pass(double seconds)
        {
            room.Relay.Run(seconds, 0.05);
            room.Follow();
        }

        /// A room of A's that everyone may go into (`pin`: its password, then a PRIVATE one); A is in another app, where he sends its
        /// ID, when B types it into the list's field.
        PhoneLobby BTypesTheId(string pin = "")
        {
            room.OpenAlone(2, pin == "", pin);
            room.Relay.Leave(room.A);
            return TypesTheId();
        }

        PhoneLobby TypesTheId(MemRelay.Phone who = null)
        {
            PhoneLobby b = room.LobbyOf(who ?? room.B);
            b.Open("rooms");
            b.Find<UiLineEdit>("RoomsIdField").Text = room.Code;
            b.Tap("RoomsJoin");
            return b;
        }

        // ---------------------------------------------------------------- who types the ID while the host is away

        [Test]
        public void WhoTypesTheIdReadsWhyNobodyAnswers_AndIsInWithoutATap()
        {
            PhoneLobby b = BTypesTheId();
            Assert.That(b.Rooms.PopupOpen, Is.False, "nobody asks for a password that this room does not have");
            Assert.That(Lines(b), Is.EqualTo(Both("JOINING ROOM " + room.Code + "...")), "at once");
            Assert.That((Seen(b, "JoinCancel"), Seen(b, "JoinChange"), Seen(b, "JoinQuiet")), Is.EqualTo((true, true, false)));
            Assert.That((b.Word("JoinCancel"), b.Word("JoinChange")), Is.EqualTo(("CANCEL", "CHANGE CODE")));
            Pass(9.0);
            Assert.That(Seen(b, "JoinQuiet"), Is.False, "9 s");
            Pass(2.0);
            Assert.That(Seen(b, "JoinQuiet"), Is.True, "11 s");
            Assert.That(Text(b, "JoinQuiet"), Is.EqualTo("NO ANSWER YET. CHECK THE ID, OR ASK THE HOST TO OPEN THE GAME."));
            Assert.That(Lines(b), Is.EqualTo(Both("JOINING ROOM " + room.Code + "...")), "and it goes on");
            Pass(60.0);
            Assert.That((Seen(b, "JoinCancel"), Seen(b, "JoinChange"), Seen(b, "SlotPanel")), Is.EqualTo((true, true, false)), "no seats before he is in");
            room.Relay.Return(room.A);
            room.Until(() => room.B.C.JoinState == "in" && RoomPhones.Count(room.B.C) == 2 && RoomPhones.Count(room.A.C) == 2,
                "B is in with his next ask (every 3 s) once A has a line again", 5.0);
            Assert.That((Seen(b, "RoomJoin"), Seen(b, "SlotPanel")), Is.EqualTo((false, true)), "the seats in its place");
            Assert.That((RoomPhones.Seat(b.Rooms, 0, 0).NameLabel.text, RoomPhones.Seat(b.Rooms, 1, 0).NameLabel.text), Is.EqualTo(("LEADA", "JOINB")));
        }

        /// The ID of a room with a password: only the room itself says that it has one, once its host is there (`away`: he comes back
        /// half a minute later), and the page asks for it then. A wrong one typed is a wrong one, the right one goes in.
        [TestCase(false)]
        [TestCase(true)]
        public void APasswordIsAskedForWhenTheRoomSaysThatItHasOne(bool away)
        {
            PhoneLobby b = BTypesTheId(RoomPhones.PIN);
            Assert.That((b.Rooms.PopupOpen, room.B.C.JoinState), Is.EqualTo((false, "asking")), "it joins first");
            if (away)
                Pass(30.0);
            Assert.That(room.B.C.JoinState, Is.EqualTo("asking"));
            room.Relay.Return(room.A);
            room.Until(() => room.B.C.JoinState == "wrong", "the room says so");
            Assert.That(Text(b, "JoinState"), Is.EqualTo("ROOM " + room.Code + " HAS A PASSWORD: ASK ITS HOST"));
            Assert.That((b.Word("JoinBack"), b.Word("JoinRetry")), Is.EqualTo(("BACK TO THE ROOMS", "TYPE THE PASSWORD")));
            TypeThePassword(b, "9999");
            room.Until(() => room.B.C.JoinState == "wrong", "not that one");
            Assert.That(Text(b, "JoinState"), Is.EqualTo("WRONG PASSWORD FOR ROOM " + room.Code));
            Assert.That(b.Word("JoinRetry"), Is.EqualTo("TRY ANOTHER PASSWORD"));
            TypeThePassword(b, RoomPhones.PIN);
            room.Until(() => room.B.C.JoinState == "in" && RoomPhones.Count(room.B.C) == 2 && RoomPhones.Count(room.A.C) == 2, "B is in");
        }

        static void TypeThePassword(PhoneLobby b, string pin)
        {
            b.Tap("JoinRetry");
            Assert.That(b.Title, Is.EqualTo("ROOM PASSWORD"));
            b.Find<UiLineEdit>("RoomPinAsk").Text = pin;
            b.Tap("RoomPinJoin");
        }

        [Test]
        public void AfterThreeMinutesThereIsNoSuchRoom()
        {
            PhoneLobby b = BTypesTheId();
            Pass(179.0);
            Assert.That(Seen(b, "JoinQuiet"), Is.True, "179 s");
            Pass(2.0);
            Assert.That(Text(b, "JoinState"), Is.EqualTo("NO ROOM " + room.Code + " FOUND (OR ITS HOST LEFT)"), "181 s");
            Assert.That(b.Word("JoinBack"), Is.EqualTo("BACK TO THE ROOMS"));
        }

        /// Two friends type the ID of a 1 vs 1 room, and its host is away for two minutes: one gets the place, the other reads why not.
        [Test]
        public void TwoWaitForTheOnePlace_AndOneReadsThatItIsTaken()
        {
            MemRelay.Phone c = room.Third();
            room.OpenAlone(1, true, "");
            room.Relay.Leave(room.A);
            PhoneLobby b = TypesTheId(), d = TypesTheId(c);
            Pass(120.0);
            Assert.That((room.B.C.JoinState, c.C.JoinState), Is.EqualTo(("asking", "asking")), "both still ask");
            room.Relay.Return(room.A);
            room.Until(() => (room.B.C.InRoom() && c.C.JoinState == "full") || (c.C.InRoom() && room.B.C.JoinState == "full"), "one is in", 8.0);
            Assert.That(Text(room.B.C.InRoom() ? d : b, "JoinState"), Is.EqualTo("ROOM " + room.Code + " IS FULL"));
            Assert.That(RoomPhones.Count(room.A.C), Is.EqualTo(2), "the host and one more");
        }

        [Test]
        public void CancelEndsTheJoin_AndTheHostWhoComesBackLetsNobodyIn()
        {
            PhoneLobby b = BTypesTheId();
            Pass(30.0);
            b.Tap("JoinCancel");
            Assert.That((b.Rooms.Page, room.B.C.JoinState), Is.EqualTo(("rooms", "")), "the list, without a question");
            Assert.That(b.Find<UiLineEdit>("RoomsIdField").Text, Is.EqualTo(""));
            room.Relay.Return(room.A);
            Pass(8.0);
            Assert.That((room.B.C.InRoom(), RoomPhones.Count(room.A.C)), Is.EqualTo((false, 1)));
        }

        /// CHANGE CODE: the list with the ID in its field, to put a digit right.
        [Test]
        public void ChangeCodeHasTheIdInTheField()
        {
            PhoneLobby b = BTypesTheId();
            b.Tap("JoinChange");
            Assert.That((b.Rooms.Page, room.B.C.JoinState), Is.EqualTo(("rooms", "")), "at once, before the ten seconds too");
            Assert.That(b.Find<UiLineEdit>("RoomsIdField").Text, Is.EqualTo(room.Code));
        }

        /// A room picked from the list was not typed: nothing about its ID.
        [Test]
        public void ARoomPickedFromTheListHasNoWrongCode()
        {
            room.OpenAlone(2, true);
            PhoneLobby b = room.LobbyOf(room.B);
            b.Open("rooms");
            room.B.C.StartRooms("lobby");
            GDict card = null;
            room.Until(() =>
            {
                NetRooms.Hub().Process(0.016, room.A.C, room.Relay.Clock.TicksMs);     // (A's phone says his room's card as its lobby does)
                return (card = SocialRooms.Link(room.B.C).CardOf(room.A.Id)).Count > 0;
            }, "A's room is on B's list");
            room.Relay.Leave(room.A);
            b.Rooms.Flow.JoinNow(room.Code, RoomPhones.PIN, card, false);
            Pass(12.0);
            Assert.That((Seen(b, "JoinQuiet"), Seen(b, "JoinCancel")), Is.EqualTo((true, true)));
            Assert.That(Text(b, "JoinQuiet"), Is.EqualTo("NO ANSWER YET. THE HOST MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME."));
        }

        /// C, a friend of B's, invites B into a team, and B takes it (JOIN ME ANYTIME takes it at once, over an open page).
        void BGoesIntoATeam(MemRelay.Phone c)
        {
            RoomPhones.Friends(room.B, c);
            room.B.C.GroupInvited += who => room.B.C.AnswerGroupInvite(true);
            Assert.That(c.C.GroupInvite(room.B.Id), Is.True);
            room.Until(() => room.B.C.InGroup(), "B is in C's team");
        }

        /// A friend's GROUP INVITE taken meanwhile: he waits for the room no more, and its page gives way to the lobby with his team.
        [Test]
        public void WhoGoesIntoATeamMeanwhileWaitsNoMore()
        {
            MemRelay.Phone c = room.Third();
            PhoneLobby b = BTypesTheId();
            Pass(12.0);
            Assert.That(Seen(b, "JoinQuiet"), Is.True);
            BGoesIntoATeam(c);
            Assert.That((room.B.C.JoinState, b.Dialogs.Modal == null), Is.EqualTo(("", true)));
        }

        /// Who types the ID as a player of a team stays in it until the room lets him in: the join's page stays open as well.
        [Test]
        public void WhoIsInATeamWaitsOnTheSamePage()
        {
            BGoesIntoATeam(room.Third());
            PhoneLobby b = BTypesTheId();
            Assert.That(b.Title, Is.EqualTo("LEAVE YOUR GROUP?"));
            b.Tap("ConfirmOk");
            Pass(12.0);
            Assert.That((Seen(b, "JoinQuiet"), Seen(b, "JoinCancel"), room.B.C.InGroup()), Is.EqualTo((true, true, true)));
            room.Relay.Return(room.A);
            room.Until(() => room.B.C.InRoom() && RoomPhones.Count(room.A.C) == 2, "B is in the room");
            Assert.That((Seen(b, "RoomJoin"), Seen(b, "SlotPanel")), Is.EqualTo((false, true)));
        }

        /// The same with a password: that he leaves his team for this room he says once, before the room is asked.
        [Test]
        public void WhoIsInATeamIsAskedOnceWhetherHeLeavesIt()
        {
            BGoesIntoATeam(room.Third());
            PhoneLobby b = BTypesTheId(RoomPhones.PIN);
            Assert.That(b.Title, Is.EqualTo("LEAVE YOUR GROUP?"));
            b.Tap("ConfirmOk");
            room.Relay.Return(room.A);
            room.Until(() => room.B.C.JoinState == "wrong", "the room says that it has a password");
            TypeThePassword(b, RoomPhones.PIN);
            Assert.That((b.Rooms.PopupOpen, room.B.C.JoinState), Is.EqualTo((false, "asking")), "no question any more");
            room.Until(() => room.B.C.InRoom() && RoomPhones.Count(room.A.C) == 2, "B is in the room");
        }

        // ---------------------------------------------------------------- the host is away

        [Test]
        public void WhoSitsInTheRoomSeesWhereTheHostIs()
        {
            room.OpenRoom(2);
            PhoneLobby b = room.LobbyOf(room.B);
            Assert.That(Lines(b), Is.EqualTo(Both("WAITING FOR THE HOST TO START")));
            Assert.That((Seen(b, "SeatAway_1"), Seen(b, "SeatAway_3")), Is.EqualTo((false, false)));
            room.Relay.Leave(room.A);
            room.Run(0.5);
            Assert.That(Lines(b), Is.EqualTo(Both("THE HOST IS IN ANOTHER APP")));
            Assert.That((Seen(b, "SeatAway_1"), Seen(b, "SeatAway_3")), Is.EqualTo((true, false)), "on the host's seat");
            Assert.That(b.Find<VisualElement>("SeatAway_1").Q<Label>().text, Is.EqualTo("AWAY"));
            Pass(120.0);
            Assert.That((Lines(b), Seen(b, "SeatAway_1")), Is.EqualTo((Both("THE HOST IS IN ANOTHER APP"), true)), "his place is kept");
            room.Relay.Return(room.A);
            room.Run(3.0);
            Assert.That((Lines(b), Seen(b, "SeatAway_1")), Is.EqualTo((Both("WAITING FOR THE HOST TO START"), false)), "he is back");
        }

        /// B's own line was gone while the host left: nobody says it again, so B's page says what it knows, that he may be away.
        [Test]
        public void WhereTheHostMayBe_WhenHisWordNeverCame()
        {
            room.OpenRoom(2);
            PhoneLobby b = room.LobbyOf(room.B);
            room.Relay.Leave(room.B);
            Pass(15.0);
            room.Relay.Leave(room.A);
            Pass(15.0);
            room.Relay.Return(room.B);
            Pass(20.0);
            Assert.That((Lines(b), Seen(b, "SeatAway_1"), Seen(b, "SeatAway_3")), Is.EqualTo((Both("THE HOST MAY BE IN ANOTHER APP"), true, false)));
        }

        // ---------------------------------------------------------------- a player is away

        static (bool, bool) Start(PhoneLobby a) => (a.Rooms.PopupOpen, a.Find<UiButton>("RoomStart").Disabled);

        [Test]
        public void TheHostSeesWhoIsAway_AndStartAsksFirst()
        {
            room.OpenRoom(2);
            PhoneLobby a = room.LobbyOf(room.A);
            Assert.That((Text(a, "RoomStatus"), Seen(a, "SeatAway_3")), Is.EqualTo(("READY: TAP START", false)));
            room.Relay.Leave(room.B);
            room.Run(0.5);
            Assert.That((Text(a, "RoomStatus"), Seen(a, "SeatAway_1"), Seen(a, "SeatAway_3")),
                Is.EqualTo(("JOINB IS AWAY: WAIT, OR START WITHOUT THEM", false, true)));
            Assert.That(Start(a), Is.EqualTo((false, false)), "START is not dimmed");

            a.Tap("RoomStart");
            Assert.That((a.Rooms.PopupOpen, a.Title), Is.EqualTo((true, "START WITHOUT JOINB?")));
            Assert.That(Text(a, "ConfirmText"), Is.EqualTo("JOINB is away and may miss the match. Wait until the AWAY mark goes, or tap their seat to KICK them."));
            Assert.That((a.Word("ConfirmCancel"), a.Word("ConfirmOk")), Is.EqualTo(("CANCEL", "START ANYWAY")));
            a.Tap("ConfirmCancel");
            room.Run(1.0);
            Assert.That((a.Rooms.PopupOpen, room.A.C.RoomStarting()), Is.EqualTo((false, false)), "CANCEL starts nothing");

            Pass(40.0);
            Assert.That((RoomPhones.Count(room.A.C), Seen(a, "SeatAway_3")), Is.EqualTo((2, true)), "his place is kept");
            room.Relay.Return(room.B);
            room.Run(3.0);
            Assert.That((Text(a, "RoomStatus"), Seen(a, "SeatAway_3")), Is.EqualTo(("READY: TAP START", false)), "he is back");
        }

        /// The second tap starts, as START alone does once he is back; without him on the seat's card KICK stands, as ever.
        [TestCase(true)]
        [TestCase(false)]
        public void StartGoesAtTheSecondTap_OrAtOnceWhenNobodyIsAway(bool away)
        {
            int starts = 0;
            RoomsHooks.TicketStart = () => { starts++; return ""; };
            room.OpenRoom(2);
            PhoneLobby a = room.LobbyOf(room.A);
            room.Relay.Leave(room.B);
            Pass(20.0);
            if (!away)
            {
                room.Relay.Return(room.B);
                Pass(3.0);
            }
            a.Tap("RoomStart");
            Assert.That((a.Rooms.PopupOpen, starts), Is.EqualTo(away ? (true, 0) : (false, 1)));
            if (away)
                a.Tap("ConfirmOk");
            Assert.That((a.Rooms.PopupOpen, starts), Is.EqualTo((false, 1)));
        }

        [Test]
        public void TheHostCanPutOutWhoIsAway()
        {
            room.OpenRoom(2);
            PhoneLobby a = room.LobbyOf(room.A);
            room.Relay.Leave(room.B);
            Pass(20.0);
            a.Tap("Slot_1_0");
            a.Tap("SeatKick");
            a.Tap("ConfirmOk");
            room.Run(0.5);
            Assert.That((RoomPhones.Count(room.A.C), Seen(a, "SeatAway_3"), Text(a, "RoomStatus")), Is.EqualTo((1, false, "NOT ENOUGH PLAYERS (1/2)")));
            Assert.That(RoomPhones.Seat(a.Rooms, 1, 0), Is.Null, "the seat is free");
        }

        // ---------------------------------------------------------------- where it stands

        /// On the widest and the narrowest page: the join's words and buttons in the players' panel, and AWAY at the end of a seat
        /// whose player has the longest name, beside the name.
        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        [TestCase(1280, 960)]
        public void ItAllFitsWhereItStands(int w, int h)
        {
            PhoneLobby b = BTypesTheId();
            VisualElement root = b.Dialogs.Root;
            room.Window(root, w, h);
            Pass(12.0);
            ScreenTree.LayOut(root);
            Rect panel = root.Q("RoomPlayers").worldBound;
            foreach (string name in new[] { "JoinQuiet", "JoinCancel", "JoinChange" })
                Holds(panel, root.Q(name).worldBound, name);
            Assert.That(root.Q("JoinQuiet").worldBound.Overlaps(root.Q("JoinCancel").worldBound), Is.False);
            Assert.That(root.Q("JoinCancel").worldBound.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN - NEAR));

            room.A.Game.Profile["name"] = new string('W', WolfArena.Save.GameState.NAME_MAX);
            room.Relay.Return(room.A);
            room.Until(() => room.B.C.JoinState == "in" && RoomPhones.Count(room.B.C) == 2, "B is in");
            room.Relay.Leave(room.A);
            Pass(0.5);
            ScreenTree.LayOut(root);
            Rect seat = root.Q("Slot_0_0").worldBound, mark = root.Q("SeatAway_1").worldBound;
            Holds(seat, mark, "AWAY");
            Label word = root.Q("SeatAway_1").Q<Label>();
            Assert.That(word.MeasureTextSize(word.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x,
                Is.LessThanOrEqualTo(mark.width), "the word is not cut");
            Assert.That(root.Q("Slot_0_0").Q<Label>("PlayerBannerName").worldBound.xMax, Is.LessThanOrEqualTo(mark.xMin + NEAR), "beside the name");
        }

        static void Holds(Rect outer, Rect r, string what) =>
            Assert.That(r.xMin >= outer.xMin - NEAR && r.xMax <= outer.xMax + NEAR && r.yMin >= outer.yMin - NEAR && r.yMax <= outer.yMax + NEAR, Is.True,
                what + " " + r + " in " + outer);
    }
}
