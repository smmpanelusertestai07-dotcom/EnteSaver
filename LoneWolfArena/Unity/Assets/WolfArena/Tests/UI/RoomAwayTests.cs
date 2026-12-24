// Tests only: Assets/WolfArena/Tests/UI/RoomAwayTests.cs (EditMode, WolfArena.UI.Tests).
// A CUSTOM ROOM's page while somebody is in another app (Tools/ported_from/gap_away.txt; not in the Godot game): who sits in the room
// sees AWAY on the seat and where the host is. Over the game's own Cloud on phones joined through a relay in memory (RoomPhones).
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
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
        public void TearDown() => room.Dispose();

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

        // ---------------------------------------------------------------- where it stands

        /// On the widest and the narrowest page: AWAY at the end of a seat whose player has the longest name, beside the name.
        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        [TestCase(1280, 960)]
        public void ItAllFitsWhereItStands(int w, int h)
        {
            room.A.Game.Profile["name"] = new string('W', WolfArena.Save.GameState.NAME_MAX);
            room.OpenRoom(2);
            VisualElement root = room.LobbyOf(room.B).Dialogs.Root;
            room.Window(root, w, h);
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
