// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomChatBoxTests.cs (EditMode, WolfArena.UI.Tests).
// The chat box on a CUSTOM ROOM's page (room_page.gd _chat_box, fill_chat) over the game's own Cloud on phones joined through a
// relay in memory (RoomPhones): the room's last lines with [HOST], how many were not read, TAP TO REPLY and back; that nothing
// a player writes is markup or a line of its own; that a muted or blocked player's lines stay away; and that the box keeps
// its place under a reader and under a finger. The chat keeps one store for the whole process (NetChat), so a line that one
// phone says here is put there as the phone that hears it has it (Hears).
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.UI.Tests
{
    public sealed class RoomChatBoxTests
    {
        RoomPhones room;
        long ts;

        [SetUp]
        public void SetUp()
        {
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
            VoiceButtons.Voice = null;
            room = new RoomPhones();
            ts = 1000;
        }

        [TearDown]
        public void TearDown()
        {
            room.Dispose();
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
        }

        /// What the box's lines say, top to bottom.
        static List<string> Lines(PhoneLobby l)
        {
            var lines = new List<string>();
            l.Rooms.Query<Label>("RoomChatLine").ForEach(t => lines.Add(Words(t)));
            return lines;
        }

        static string Words(Label l) =>
            Regex.Replace(l.text, "</?color[^>]*>", "", RegexOptions.CultureInvariant).Replace("<noparse><</noparse>", "<");

        /// The count on the reply bar ("" hidden: nothing new).
        static string Unread(PhoneLobby l)
        {
            var badge = l.Rooms.Q<Label>("UnreadBadge");
            return badge != null && UiLayout.IsVisible(badge) ? badge.text : "";
        }

        string Gid => GV.Str(room.A.C.Group.Get("gid", ""));

        /// The room's chat as this phone has it now; the way back to it, after another phone of the test put its own lines into the one
        /// store they share.
        Action Kept()
        {
            List<object> had = NetChat.GroupMessages(Gid);
            long unread = NetChat.GroupUnread(Gid);
            return () =>
            {
                NetChat.ResetForTest();
                for (int i = 0; i < had.Count; i++)
                {
                    var e = (List<object>)had[i];
                    NetChat.GroupAdd(Gid, GV.Int(e[0]), GV.Truthy(e[1]), GV.Str(e[2]), GV.Str(e[3]), GV.Str(e[4]));
                    if (i == had.Count - 1 - unread)
                        NetChat.GroupMarkRead(Gid);
                }
            };
        }

        /// `from` says `text` in the room and `to`'s phone has it: over the relay, as that phone alone keeps it.
        void Hears(MemRelay.Phone to, MemRelay.Phone from, string text)
        {
            Action before = Kept();
            int lines = NetChat.GroupMessages(Gid).Count + 1;
            Assert.That(from.C.SendGroupChat(text), Is.EqualTo(""));
            before();
            room.Until(() => NetChat.GroupMessages(Gid).Count == lines, to.Name + " hears " + from.Name);
        }

        /// A line in the room's chat as another player's came to this phone.
        void Line(string who, string text, string from, bool mine = false) => NetChat.GroupAdd(Gid, ++ts, mine, who, text, from);

        [Test]
        public void TheRoomsLinesStandOnItsPageAndAReplyLeadsBackToIt()
        {
            room.OpenRoom(1);
            PhoneLobby b = room.LobbyOf(room.B);
            Assert.That(b.Find<Label>("RoomChatNone").text, Is.EqualTo("NO MESSAGES YET"));
            Assert.That(UiLayout.IsVisible(b.Find<Label>("RoomChatNone")), Is.True);
            Assert.That((Lines(b).Count, Unread(b)), Is.EqualTo((0, "")));

            Hears(room.B, room.A, "hello, ready?");
            Assert.That(Lines(b), Is.EqualTo(new[] { "[HOST]LEADA: HELLO, READY?" }));
            Assert.That(UiLayout.IsVisible(b.Find<Label>("RoomChatNone")), Is.False);
            Assert.That(Unread(b), Is.EqualTo("1"));

            b.Tap("RoomChat");
            Assert.That(b.Social.Chat.IsOpen && b.Social.Chat.IsGroup(), Is.True, "the ROOM chat, in the page's place");
            Assert.That(b.Rooms.parent, Is.Null.Or.Not.SameAs(b.Dialogs.Modal));
            b.Social.Chat.Field.Text = "yes";
            b.Social.Chat.Send();
            Action own = Kept();
            b.Tap("Close");
            Assert.That(b.Rooms.parent, Is.SameAs(b.Dialogs.Modal), "its X: back to the room");
            Assert.That((b.Rooms.Page, b.Rooms.PopupOpen), Is.EqualTo(("room", false)));
            Assert.That(Lines(b), Is.EqualTo(new[] { "[HOST]LEADA: HELLO, READY?", "JOINB: YES" }));
            Assert.That(Unread(b), Is.EqualTo(""), "read");
            room.Run(1.1);
            own();                          // (LEADA's phone heard it as well)
            Hears(room.B, room.A, "go");
            Assert.That(Lines(b), Is.EqualTo(new[] { "[HOST]LEADA: HELLO, READY?", "JOINB: YES", "[HOST]LEADA: GO" }));
            Assert.That(Unread(b), Is.EqualTo("1"));
        }

        /// A line that comes shows at once, not only at the page's next refresh.
        [Test]
        public void ALineShowsWhenItComes()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            Assert.That(room.A.C.SendGroupChat("here"), Is.EqualTo(""));
            Assert.That(Lines(a), Is.EqualTo(new[] { "[HOST]LEADA: HERE" }), "with no frame in between");
        }

        [Test]
        public void TheLastSixLinesAreShown()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            for (int i = 1; i <= 9; i++)
                Line("JOINB", "LINE " + i, room.B.Id);
            room.Follow();
            Assert.That(Lines(a), Is.EqualTo(new[] { "JOINB: LINE 4", "JOINB: LINE 5", "JOINB: LINE 6", "JOINB: LINE 7", "JOINB: LINE 8", "JOINB: LINE 9" }));
            Assert.That(Unread(a), Is.EqualTo("9"));
            Line("JOINB", "LINE 10", room.B.Id);
            room.Follow();
            Assert.That(Lines(a)[5], Is.EqualTo("JOINB: LINE 10"));
            Assert.That(Lines(a).Count, Is.EqualTo(6));
            Assert.That(Unread(a), Is.EqualTo("9+"));
        }

        /// [HOST] goes by who sent the line: a player who takes the host's name is not tagged.
        [Test]
        public void TheHostsMarkGoesByTheSenderNotTheName()
        {
            room.OpenRoom(1);
            PhoneLobby b = room.LobbyOf(room.B);
            Line("LEADA", "I AM THE HOST", room.B.Id + "x");
            Line("LEADA", "NO, I AM", room.A.Id);
            room.Follow();
            Assert.That(Lines(b), Is.EqualTo(new[] { "LEADA: I AM THE HOST", "[HOST]LEADA: NO, I AM" }));
        }

        [Test]
        public void AMutedOrBlockedPlayersLinesStayAway()
        {
            room.OpenRoom(2);
            room.Join(room.Third(), 3);
            PhoneLobby a = room.LobbyOf(room.A);
            Line("JOINB", "ONE", room.B.Id);
            Line("THIRDC", "TWO", room.C.Id);
            Line("LEADA", "THREE", room.A.Id, true);
            Line("THIRDC", "FOUR", room.C.Id);
            room.Follow();
            Assert.That(Lines(a), Is.EqualTo(new[] { "JOINB: ONE", "THIRDC: TWO", "[HOST]LEADA: THREE", "THIRDC: FOUR" }));
            Assert.That(Unread(a), Is.EqualTo("3"));

            (int t, int i) = RoomPhones.PlaceOf(a.Rooms, "THIRDC");
            a.Tap("Slot_" + t + "_" + i);
            a.Tap("CardMute");
            a.Tap("ConfirmCancel");
            Assert.That(Lines(a), Is.EqualTo(new[] { "JOINB: ONE", "[HOST]LEADA: THREE" }), "muted from their seat: gone at once");
            Assert.That(Unread(a), Is.EqualTo("1"), "nor counted");
            Line("THIRDC", "FIVE", room.C.Id);
            room.Follow();
            Assert.That(Lines(a).Count, Is.EqualTo(2));
            Assert.That(Unread(a), Is.EqualTo("1"));

            NetVoice.SetMuted(room.C.Id, false);
            room.Follow();
            Assert.That(Lines(a), Is.EqualTo(new[] { "JOINB: ONE", "THIRDC: TWO", "[HOST]LEADA: THREE", "THIRDC: FOUR", "THIRDC: FIVE" }), "in their places again");
            room.A.Game.Block(room.C.Id, "THIRDC");
            room.Follow();
            Assert.That(Lines(a), Is.EqualTo(new[] { "JOINB: ONE", "[HOST]LEADA: THREE" }));
        }

        /// Whatever a name or a line holds is read as it is: no colour, no size, no line of its own.
        [TestCase("JOINB", "<size=60><color=#f58533>BIG</color></size>")]
        [TestCase("JOINB", "[color=#f58533][HOST][/color]LEADA: LEAVE")]
        [TestCase("JOINB", "</noparse><b>BOLD</b><noparse>")]
        [TestCase("<color=#f58533>[HOST]</color>LEADA", "HI")]
        [TestCase("<sprite=0>X</color></color>", "<br>HI<br><alpha=#00>THERE")]
        public void APlayersTextIsNeverMarkup(string who, string text)
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            room.Window(a.Dialogs.Root);
            Line(who, text, room.B.Id);
            room.Follow();
            ScreenTree.LayOut(a.Dialogs.Root);
            var line = a.Rooms.Q<Label>("RoomChatLine");
            Assert.That(Words(line), Is.EqualTo(who + ": " + text));
            // the engine draws every letter of it: as wide as a label that knows no markup
            Label plain = UiKit.Label(who + ": " + text, 17, UiKit.TEXT, "bold");
            a.Dialogs.Root.Add(plain);
            ScreenTree.LayOut(a.Dialogs.Root);
            Vector2 seen = line.MeasureTextSize(line.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
            Vector2 want = plain.MeasureTextSize(plain.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
            Assert.That(want.x, Is.GreaterThan(50f), "the fonts are there");
            Assert.That(seen.x, Is.EqualTo(want.x).Within(2f));
            Assert.That(seen.y, Is.EqualTo(want.y).Within(1f));
        }

        [Test]
        public void ANewLineInAPlayersTextStartsNoLine()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            Line("JOINB\n", "HI\n[HOST]LEADA: LEAVE\r\u2028\u202eX\t", room.B.Id);
            room.Follow();
            Assert.That(Lines(a), Is.EqualTo(new[] { "JOINB : HI [HOST]LEADA: LEAVE   X " }));
        }

        const string LONG = "A LONG LINE THAT GOES ON OVER MORE THAN ONE ROW OF THE BOX SO THAT IT IS FULL";

        static UiScroll Box(PhoneLobby a) => a.Rooms.Q<UiScroll>("RoomChatScroll");

        static double End(UiScroll s) => s.GetVScrollBar().MaxValue - s.GetVScrollBar().Page;

        void Lay(PhoneLobby a)
        {
            room.Follow();
            ScreenTree.LayOut(a.Dialogs.Root);
            Box(a).UpdateScrollbars();
            ScreenTree.LayOut(a.Dialogs.Root);
        }

        /// The box ends at its last line; read back in it, it keeps its place and its lines while new ones come below; at its end
        /// again it follows the chat and holds the last six.
        [Test]
        public void TheBoxKeepsItsPlaceWhileItIsRead()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            room.Window(a.Dialogs.Root);
            for (int i = 1; i <= 6; i++)
                Line("JOINB", i + " " + LONG, room.B.Id);
            Lay(a);
            UiScroll box = Box(a);
            Assert.That(End(box), Is.GreaterThan(60.0), "more than the box holds");
            Assert.That(box.ScrollVertical, Is.EqualTo(End(box)).Within(1.0), "at its last line");
            Line("JOINB", "7 " + LONG, room.B.Id);
            Lay(a);
            Assert.That(box.ScrollVertical, Is.EqualTo(End(box)).Within(1.0), "it follows the chat");
            Assert.That(Lines(a)[0], Does.StartWith("JOINB: 2 "));

            // a finger pulls the box down to what was said before
            Vector2 at = box.worldBound.center;
            box.Press(0, at);
            box.Move(at + new Vector2(0f, 200f));
            box.Move(at + new Vector2(0f, 1000f));
            box.Release();
            Lay(a);
            Assert.That(box.ScrollVertical, Is.EqualTo(0f).Within(1f));
            var top = a.Rooms.Q<Label>("RoomChatLine");
            float y = top.worldBound.y;
            for (int i = 8; i <= 10; i++)
                Line("JOINB", i + " " + LONG, room.B.Id);
            Lay(a);
            Assert.That(box.ScrollVertical, Is.EqualTo(0f).Within(1f), "new lines do not move it");
            Assert.That(a.Rooms.Q<Label>("RoomChatLine"), Is.SameAs(top), "the line that is read is still there");
            Assert.That(top.worldBound.y, Is.EqualTo(y).Within(0.6f));
            Assert.That(Lines(a).Count, Is.EqualTo(9), "2 to 10");

            box.ScrollVertical = 1e9f;
            Lay(a);
            Lay(a);
            Assert.That(Lines(a).Count, Is.EqualTo(6), "at its end again: the last six");
            Assert.That(Lines(a)[0], Does.StartWith("JOINB: 5 "));
            Assert.That(box.ScrollVertical, Is.EqualTo(End(box)).Within(1.0));
        }

        /// Nothing in the box changes under a finger; what came meanwhile is there once it is up.
        [Test]
        public void NoLineComesOrGoesUnderAFinger()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            room.Window(a.Dialogs.Root);
            for (int i = 1; i <= 6; i++)
                Line("JOINB", i + " " + LONG, room.B.Id);
            Lay(a);
            UiScroll box = Box(a);
            Vector2 at = box.worldBound.center;
            box.Press(0, at);
            box.Move(at + new Vector2(0f, 40f));
            float was = box.ScrollVertical;
            Line("JOINB", "7 " + LONG, room.B.Id);
            Lay(a);
            Assert.That(Lines(a).Count, Is.EqualTo(6));
            Assert.That(Lines(a)[0], Does.StartWith("JOINB: 1 "));
            Assert.That(box.ScrollVertical, Is.EqualTo(was));
            box.Release();
            Lay(a);
            Assert.That(Lines(a).Count, Is.EqualTo(7), "the new one below, the old ones still there");
        }

        /// On the way into a room there is no chat yet: the box is empty and its bar takes no tap; nor without a lobby.
        [Test]
        public void NoChatOnTheWayIntoARoom()
        {
            room.OpenAlone(1);
            room.B.C.JoinRoom(room.Code, RoomPhones.PIN);
            PhoneLobby b = room.LobbyOf(room.B);
            Assert.That(b.Find<UiButton>("RoomChat").Disabled, Is.True);
            Assert.That(UiLayout.IsVisible(b.Find<Label>("RoomChatNone")), Is.True);
            room.Until(() => room.B.C.InRoom() && RoomPhones.Count(room.B.C) == 2, "the host lets it in");
            Assert.That(b.Find<UiButton>("RoomChat").Disabled, Is.False);

            RoomsScreen alone = room.Page(room.B, new RoomsEnv { Social = () => null });
            Assert.That(alone.Q<UiButton>("RoomChat").Disabled, Is.True);
            Assert.That(alone.Q<Label>("RoomChatLine"), Is.Null);
        }

        /// A page that is let go hears the chat no more.
        [Test]
        public void APageLetGoIsNotFilledAnyMore()
        {
            room.OpenRoom(1);
            PhoneLobby a = room.LobbyOf(room.A);
            a.Rooms.Drop();
            Assert.That(room.A.C.SendGroupChat("late"), Is.EqualTo(""));
            Assert.That(Lines(a), Is.Empty);
        }
    }
}
