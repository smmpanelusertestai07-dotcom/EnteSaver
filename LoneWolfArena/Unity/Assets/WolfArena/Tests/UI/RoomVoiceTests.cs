// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomVoiceTests.cs (EditMode, WolfArena.UI.Tests).
// The voice on a CUSTOM ROOM's page (room_page.gd _voice_glyph): the speaker and the mic show their modes as the lobby's pill
// does, the mic this phone's own voice; a tap opens the lobby's own popup over the mark, with the room's other players and MUTE;
// Android back closes it before the room is asked about, and it goes with the page. Over the game's own Cloud (RoomPhones) and a
// voice in memory: no microphone.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public sealed class RoomVoiceTests
    {
        /// The voice of a phone in a room: the modes and who talks as the test sets them; the mutes are the game's own (NetVoice).
        sealed class RoomVoiceFake : IVoiceLink
        {
            public int Mic = NetVoice.OFF, Speaker = NetVoice.ALL;
            public bool Ptt, Talking;

            public int MicMode() => Mic;
            public int SpeakerMode() => Speaker;
            public bool PushToTalk() => Ptt;
            public void SetMicMode(int m) => Mic = m;
            public void SetSpeakerMode(int m) => Speaker = m;
            public void SetPushToTalk(bool on) => Ptt = on;
            public bool AskMic() => true;
            public bool PttHeld { get; set; }
            public string Channel() => "group";
            public bool IsMuted(string id) => NetVoice.MutedThisSession(id);
            public void SetMuted(string id, bool on) => NetVoice.SetMuted(id, on);
            public bool Speaking(string id) => id == NetVoice.ME && Talking;
#pragma warning disable 67
            public event Action Changed;
            public event Action MicRefused;
#pragma warning restore 67
        }

        RoomPhones room;
        RoomVoiceFake voice;

        [SetUp]
        public void SetUp()
        {
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
            room = new RoomPhones();
            VoiceButtons.Voice = voice = new RoomVoiceFake();
            CalmMotion.Forced = false;
        }

        [TearDown]
        public void TearDown()
        {
            CalmMotion.Forced = null;
            VoiceButtons.Voice = null;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            room.Dispose();
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
        }

        static string[] Drawn(Action<ICanvas2D> paint)
        {
            var ci = new RecordingCanvas { Size = new Vector2(56f, 56f) };
            paint(ci);
            var calls = new string[ci.Calls.Count];
            for (int i = 0; i < calls.Length; i++)
                calls[i] = ci.Calls[i].ToString();
            return calls;
        }

        static readonly Vector2 MIDDLE = new Vector2(28f, 28f);

        [Test]
        public void TheMarksShowTheModes()
        {
            var marks = new RoomVoiceMarks((_, __) => { });
            foreach (int m in new[] { NetVoice.OFF, NetVoice.ALL, NetVoice.GROUP })
            {
                voice.Mic = voice.Speaker = m;
                Assert.That(Drawn(marks.PaintSpeaker), Is.EqualTo(Drawn(ci => VoiceButtons.DrawSpeaker(ci, MIDDLE, 19f, UiKit.TEXT, m == NetVoice.OFF, m == NetVoice.GROUP))));
                Assert.That(Drawn(marks.PaintMic), Is.EqualTo(Drawn(ci => VoiceButtons.DrawMic(ci, MIDDLE, 19f, UiKit.TEXT, m == NetVoice.OFF, m == NetVoice.GROUP))));
            }
        }

        /// Whoever talks shows it: the mic is yellow, and moves with the voice as the lobby's pill does; still again after it.
        [Test]
        public void TheMicShowsThisPhonesOwnVoice()
        {
            var marks = new RoomVoiceMarks((_, __) => { });
            voice.Mic = NetVoice.ALL;
            string[] quiet = Drawn(marks.PaintMic);
            voice.Talking = true;
            Assert.That(Drawn(marks.PaintMic), Is.EqualTo(Drawn(ci => VoiceButtons.DrawMic(ci, MIDDLE, 19f, UiKit.ACCENT))), "yellow at once");
            for (int i = 0; i < 10; i++)
                marks.Tick(0.016);
            string[] loud = Drawn(marks.PaintMic);
            Assert.That(loud.Length, Is.GreaterThan(quiet.Length), "with the sound rings");
            Assert.That(string.Join("\n", loud), Does.Contain("draw_set_transform"), "and it buzzes");
            voice.Talking = false;
            for (int i = 0; i < 60; i++)
                marks.Tick(0.016);
            Assert.That(Drawn(marks.PaintMic), Is.EqualTo(quiet));
        }

        [Test]
        public void LookingAtTheVoiceEachFrameAllocatesNothing()
        {
            var marks = new RoomVoiceMarks((_, __) => { });
            voice.Talking = true;
            for (int i = 0; i < 10; i++)
                marks.Tick(0.016);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                marks.Tick(0.016);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
        }

        static readonly object[] SCREENS =
        {
            new object[] { 1280, 720, 0f, 0f }, new object[] { 1600, 720, 0f, 0f }, new object[] { 1600, 720, 58f, 0f },
            new object[] { 1600, 720, 0f, 58f }, new object[] { 1280, 960, 0f, 0f },
        };

        /// The popup stands over the mark that was tapped, on the screen; a mode picked in it is the phone's and closes it.
        [TestCaseSource(nameof(SCREENS))]
        public void ATapOpensItsModesOverTheMark(int w, int h, float left, float right)
        {
            UiKit.MarginsForTest = new Vector2(left, right);
            room.OpenRoom(1);
            PhoneLobby b = room.LobbyOf(room.B, ready: true);
            VisualElement root = b.Dialogs.Root;
            room.Window(root, w, h);
            foreach (string kind in new[] { "RoomSpeaker", "RoomMic" })
            {
                b.Tap(kind);
                ScreenTree.LayOut(root);
                ScreenTree.LayOut(root);
                VisualElement box = root.Q(kind == "RoomMic" ? "MicModeBox" : "SpeakerBox");
                Assert.That(box, Is.Not.Null, kind);
                Rect mark = root.Q(kind).worldBound, at = box.worldBound;
                Assert.That(at.width > 200f && at.height > 80f, Is.True, "laid out: " + at);
                Assert.That(box.style.visibility.value, Is.EqualTo(Visibility.Visible));
                Assert.That(at.yMax, Is.EqualTo(mark.yMin - 10f).Within(1f), kind + "'s modes stand over it");
                Assert.That(at.center.x, Is.EqualTo(mark.center.x).Within(1f));
                Assert.That(at.xMin >= 8f - 0.6f && at.xMax <= w - 8f + 0.6f && at.yMin >= 8f - 0.6f, Is.True, at + " is on the screen");
                Assert.That(Press.Picked(root, mark.center), Is.SameAs(root.Q("VoicePopup")), "one at a time: the rest of the page takes no tap");
                b.Tap(kind == "RoomMic" ? "Mic_GROUP" : "Speaker_OFF");
                Assert.That(root.Q("VoicePopup"), Is.Null, "a mode picked closes it");
            }
            Assert.That((voice.Speaker, voice.Mic), Is.EqualTo((NetVoice.OFF, NetVoice.GROUP)));
        }

        /// The popup lists the room's other players; MUTE there is the seat's MUTE and the match's: their chat lines go too.
        [Test]
        public void MuteInThePopupIsTheOneMute()
        {
            room.OpenRoom(2);
            room.Join(room.Third(), 3);
            PhoneLobby a = room.LobbyOf(room.A, ready: true);
            NetChat.GroupAdd(GV.Str(room.A.C.Group.Get("gid", "")), 1001, false, "THIRDC", "HELLO", room.C.Id);
            room.Follow();
            Assert.That(a.Rooms.Q<Label>("RoomChatLine"), Is.Not.Null);
            a.Tap("RoomSpeaker");
            VisualElement pop = a.Dialogs.Root.Q("VoicePopup");
            Assert.That(pop.Query<UiButton>("Mute").ToList().Count, Is.EqualTo(2), "JOINB and THIRDC");
            var row = pop.Q("Voice_" + GStr.Left(room.C.Id, 8));
            Assert.That(row.Query<Label>().ToList().Exists(l => l.text == "THIRDC"), Is.True);
            row.Q<UiButton>("Mute").EmitPressed();
            Assert.That(HudNetRules.IsMuted(room.C.Id, room.A.Game), Is.True, "what the match's HUD asks");
            room.Follow();
            Assert.That(a.Rooms.Q<Label>("RoomChatLine"), Is.Null);
        }

        [Test]
        public void BackClosesTheModesBeforeItAsksAboutTheRoom()
        {
            room.OpenRoom(1);
            PhoneLobby b = room.LobbyOf(room.B, ready: true);
            b.Tap("RoomMic");
            Assert.That(b.Find<VisualElement>("VoicePopup"), Is.Not.Null);
            b.Dialogs.Back();
            Assert.That(b.Find<VisualElement>("VoicePopup"), Is.Null);
            Assert.That((b.Rooms.Page, b.Rooms.PopupOpen), Is.EqualTo(("room", false)), "the room's page is as it was");
            b.Dialogs.Back();
            Assert.That(b.Rooms.PopupOpen, Is.True, "LEAVE THIS ROOM?");
        }

        /// The popup is the page's: it goes when the page does (Godot's is a child of the page).
        [Test]
        public void TheModesGoWithThePage()
        {
            room.OpenRoom(1);
            PhoneLobby b = room.LobbyOf(room.B, ready: true);
            b.Tap("RoomSpeaker");
            b.Rooms.Open("rooms");
            Assert.That(b.Find<VisualElement>("VoicePopup"), Is.Null);
            b.Open("room");
            b.Tap("RoomSpeaker");
            b.Rooms.Drop();
            Assert.That(b.Find<VisualElement>("VoicePopup"), Is.Null);
        }
    }
}
