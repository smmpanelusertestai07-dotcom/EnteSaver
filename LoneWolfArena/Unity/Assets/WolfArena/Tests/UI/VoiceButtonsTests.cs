using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's voice controls (UI/Screens/Social/VoiceButtons.cs) against voice_buttons.gd on main, over a fake voice
    /// (IVoiceLink, the hub's part the pill uses): the pill under the hero or where the lobby says, kept over the bottom
    /// bar, hidden with the wardrobe or PROFILE; MIC MODE (OFF / ALL / GROUP, the chosen one yellow, PUSH TO TALK) and the
    /// speaker's popup; the channel's players with MUTE / MUTED (a blocked player stays MUTED) and their speaking marks;
    /// TALK with PUSH TO TALK in a group (held: the mic sends; let go when it hides or the lobby goes; a refused mic's
    /// note under the pill for 6 s); the room seats' talking mark or muted speaker (PlayerBanner).
    /// </summary>
    public sealed class VoiceButtonsTests
    {
        /// <summary>The voice as the pill sees it: modes, PUSH TO TALK, the channel, mutes (a blocked player is muted, as
        /// NetVoice.is_muted), who speaks; what the pill asks is recorded.</summary>
        sealed class FakeVoice : IVoiceLink
        {
            readonly GameState game;
            public int Mic = NetVoice.OFF, Speaker = NetVoice.ALL;
            public bool Ptt;
            public bool MicAllowed = true;
            public int MicAsks;
            public string Chan = "";
            public readonly HashSet<string> Muted = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Talking = new HashSet<string>(StringComparer.Ordinal);

            public FakeVoice(GameState game)
            {
                this.game = game;
            }

            public int MicMode() => Mic;
            public int SpeakerMode() => Speaker;
            public bool PushToTalk() => Ptt;

            public void SetMicMode(int m)
            {
                Mic = m;
                Changed?.Invoke();
            }

            public void SetSpeakerMode(int m)
            {
                Speaker = m;
                Changed?.Invoke();
            }

            public void SetPushToTalk(bool on)
            {
                Ptt = on;
                PttHeld = false;
                Changed?.Invoke();
            }

            public bool AskMic()
            {
                MicAsks++;
                return MicAllowed;
            }

            public bool PttHeld { get; set; }
            public string Channel() => Chan;
            public bool IsMuted(string id) => Muted.Contains(id) || (id != "" && game.IsBlocked(id));

            public void SetMuted(string id, bool on)
            {
                if (on)
                    Muted.Add(id);
                else
                    Muted.Remove(id);
                Changed?.Invoke();
            }

            public bool Speaking(string id) => Talking.Contains(id);
            public event Action Changed;
            public event Action MicRefused;
            public void Refuse() => MicRefused?.Invoke();
        }

        SocialTestKit kit;
        VisualElement root;
        SocialDialogs dialogs;
        SocialLobby social;
        FakeVoice voice;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            voice = new FakeVoice(kit.Game);
            VoiceButtons.Voice = voice;
            root = new VisualElement { name = "LobbyUi" };
            dialogs = new SocialDialogs(root);
            social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
        }

        [TearDown]
        public void Drop()
        {
            SocialHooks.Detach(social);
            social.Exit();
            VoiceButtons.Voice = null;
            kit.Dispose();
        }

        static string Id(string seed) => SocialTestKit.Id(seed);

        string Me => kit.Link.MyId;

        VoiceButtons Pill => social.Voice;

        static void Tap(UiButton b, string what)
        {
            Assert.That(b, Is.Not.Null, what);
            Assert.That(b.Disabled, Is.False, what + " can be tapped");
            b.EmitPressed();
        }

        UiButton InPopup(string name) => Pill.Popup?.Q<UiButton>(name);

        // ---------------------------------------------------------------- the pill

        [Test]
        public void Pill_UnderTheHero_OrWhereTheLobbySays_HiddenWithWardrobeOrProfile()
        {
            Assert.That(Pill, Is.Not.Null);
            Assert.That(root.Q<VisualElement>("VoicePill"), Is.SameAs(Pill));
            voice.Chan = "group";
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.True);
            Assert.That(Pill.style.left.value.value, Is.EqualTo(640f - VoiceButtons.PILL.x * 0.5f), "centred under the hero");
            Assert.That(Pill.style.top.value.value, Is.EqualTo(400f - VoiceButtons.PILL.y * 0.5f));
            kit.Env.Pill = new Vector2(120.4f, 300.6f);
            Pill.Process(0.016);
            Assert.That(Pill.style.left.value.value, Is.EqualTo(120f), "the lobby's place (the line-up), rounded");
            Assert.That(Pill.style.top.value.value, Is.EqualTo(301f));
            kit.Env.Wardrobe = true;
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "the wardrobe is open");
            kit.Env.Wardrobe = false;
            kit.Env.Hero = null;
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "no hero (or behind the camera)");
            kit.Env.Hero = new Vector2(640f, 400f);
            social.Profile.Open("career");
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "PROFILE is open");
        }

        [Test]
        public void Pill_NotDrawnUntilTheLobbyKnowsItsPlace()
        {
            // the lobby's first picture, before Unity has laid it out: not at the hero's feet for one picture, then elsewhere
            voice.Chan = "group";
            kit.Env.PillWaits = true;
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "its place is not known yet");
            kit.Env.PillWaits = false;
            kit.Env.Pill = new Vector2(120f, 300f);
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.True);
            Assert.That((Pill.style.left.value.value, Pill.style.top.value.value), Is.EqualTo((120f, 300f)), "drawn at its place from the first");
        }

        // ---------------------------------------------------------------- the popups

        [Test]
        public void MicMode_ThreeModes_TheChosenYellow_APickSetsItAndCloses()
        {
            kit.Audio.Played.Clear();
            Pill.Tap("mic");
            Assert.That(Pill.Popup, Is.Not.Null);
            Assert.That(Pill.Popup.name, Is.EqualTo("VoicePopup"));
            Assert.That(Pill.Popup.Q<VisualElement>("MicModeBox"), Is.Not.Null);
            Assert.That(kit.Audio.Played, Does.Contain(("ui_click", -6.0)));
            foreach (string m in NetVoice.MODE_NAMES)
                Assert.That(InPopup("Mic_" + m), Is.Not.Null, m);
            Assert.That(InPopup("Mic_OFF").Q<Label>("ModeName").style.color.value, Is.EqualTo(UiKit.ACCENT), "the mode now");
            Assert.That(InPopup("Mic_ALL").Q<Label>("ModeName").style.color.value, Is.EqualTo(UiKit.TEXT));
            Assert.That(InPopup("PushToTalk"), Is.Not.Null, "MIC MODE has PUSH TO TALK");
            Assert.That(InPopup("PushToTalk").ButtonPressed, Is.False, "unticked by default");
            Pill.Tap("speaker");
            Assert.That(Pill.Popup.Q<VisualElement>("MicModeBox"), Is.Not.Null, "one popup at a time");
            Tap(InPopup("Mic_GROUP"), "Mic_GROUP");
            Assert.That(voice.Mic, Is.EqualTo(NetVoice.GROUP));
            Assert.That(Pill.Popup, Is.Null, "a pick closes it");
            Assert.That(root.Q<VisualElement>("VoicePopup"), Is.Null);
        }

        [Test]
        public void PushToTalk_TickBox_SetsIt()
        {
            Pill.Tap("mic");
            UiButton ptt = InPopup("PushToTalk");
            Tap(ptt, "PushToTalk");
            Assert.That(voice.Ptt, Is.True);
            Assert.That(ptt.ButtonPressed, Is.True);
            Tap(ptt, "PushToTalk");
            Assert.That(voice.Ptt, Is.False);
            Assert.That(Pill.Popup, Is.Not.Null, "the tick box keeps the popup open");
        }

        [Test]
        public void Speaker_ThreeModes_NoPushToTalk()
        {
            Pill.Tap("speaker");
            Assert.That(Pill.Popup.Q<VisualElement>("SpeakerBox"), Is.Not.Null);
            Assert.That(InPopup("PushToTalk"), Is.Null);
            Assert.That(InPopup("Speaker_ALL").Q<Label>("ModeName").style.color.value, Is.EqualTo(UiKit.ACCENT));
            Tap(InPopup("Speaker_OFF"), "Speaker_OFF");
            Assert.That(voice.Speaker, Is.EqualTo(NetVoice.OFF));
            Assert.That(Pill.Popup, Is.Null);
        }

        [Test]
        public void ATapBeside_ClosesThePopup_NotTheRestOfTheTapThatOpenedIt()
        {
            var host = new GameObject("SceneEntry");
            try
            {
                UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(root);
                Pill.Tap("mic");
                VisualElement catcher = Pill.Popup;
                Assert.That(catcher.panel, Is.Not.Null, "on a live panel");
                kit.Clock.Ms += 100;
                Down(catcher);
                Assert.That(Pill.Popup, Is.SameAs(catcher), "the rest of the opening tap (a phone may send one tap twice)");
                kit.Clock.Ms += VoiceButtons.OPEN_GRACE_MS;
                Down(catcher.Q<VisualElement>("MicModeBox"));
                Assert.That(Pill.Popup, Is.SameAs(catcher), "a press on the box keeps it");
                Down(catcher);
                Assert.That(Pill.Popup, Is.Null, "a tap beside the box closes it");
                Assert.That(catcher.parent, Is.Null);
            }
            finally
            {
                root.RemoveFromHierarchy();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void Down(VisualElement e)
        {
            using (var ev = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(4f, 4f) }))
            {
                ev.target = e;
                e.SendEvent(ev);
            }
        }

        [Test]
        public void Players_MuteSwitch_ABlockedOneStaysMuted_TheirSpeakingMarks()
        {
            string ann = Id("ann"), bob = Id("bob");
            kit.Link.SetGroup("g1", (Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"));
            Pill.Tap("mic");
            Assert.That(Pill.Popup.Q<VisualElement>("Voice_" + GStr.Left(ann, 8)), Is.Null, "no channel: no players");
            Pill.ClosePopup();
            voice.Chan = "group";
            kit.Game.Block(bob, "BOB");
            Pill.Tap("mic");
            VisualElement annRow = Pill.Popup.Q<VisualElement>("Voice_" + GStr.Left(ann, 8));
            VisualElement bobRow = Pill.Popup.Q<VisualElement>("Voice_" + GStr.Left(bob, 8));
            Assert.That(annRow, Is.Not.Null);
            Assert.That(bobRow, Is.Not.Null);
            Assert.That(Pill.Popup.Q<VisualElement>("Voice_" + GStr.Left(Me, 8)), Is.Null, "never this phone");
            UiButton annMute = annRow.Q<UiButton>("Mute");
            Assert.That(annMute.text, Is.EqualTo("MUTE"));
            Tap(annMute, "ANN's MUTE");
            Assert.That(voice.Muted, Does.Contain(ann));
            Assert.That(annMute.text, Is.EqualTo("MUTED"));
            Tap(annMute, "ANN's MUTED");
            Assert.That(voice.Muted, Does.Not.Contain(ann));
            Assert.That(annMute.text, Is.EqualTo("MUTE"));
            UiButton bobMute = bobRow.Q<UiButton>("Mute");
            Assert.That(bobMute.text, Is.EqualTo("MUTED"), "a blocked player is always muted");
            Assert.That(bobMute.Disabled, Is.True);
            SpeakingMark mark = annRow.Q<SpeakingMark>();
            Assert.That(mark.Id, Is.EqualTo(ann));
            Assert.That(mark.On, Is.False);
            voice.Talking.Add(ann);
            Assert.That(mark.On, Is.True, "lit while ANN speaks");
            List<GDict> players = VoiceButtons.ChannelPlayers(kit.Link);
            Assert.That(players.Select(p => GV.Str(p["name"])), Is.EqualTo(new[] { "ANN", "BOB" }));
        }

        [Test]
        public void SpeakingMark_ThreeBars_TallAndYellowWhileOn()
        {
            var ci = new RecordingCanvas { Size = new Vector2(18f, 30f) };
            SpeakingMark.Draw(ci, ci.Size, true);
            List<CanvasCall> bars = ci.Calls.Where(c => c.Op == "draw_rect").ToList();
            Assert.That(bars.Count, Is.EqualTo(3));
            Assert.That(bars.Select(c => ((Rect)c["rect"]).height), Is.EqualTo(new[] { 11f, 16f, 11f }));
            Assert.That(bars.All(c => (Color)c["color"] == UiKit.ACCENT), Is.True);
            ci.Clear();
            SpeakingMark.Draw(ci, ci.Size, false);
            Assert.That(ci.Calls.Select(c => ((Rect)c["rect"]).height), Is.EqualTo(new[] { 4f, 4f, 4f }));
            Assert.That(ci.Calls.All(c => (Color)c["color"] == new Color(1f, 1f, 1f, 0.25f)), Is.True);
        }

        /// A player alone has nobody to talk to: no pill in the lobby. It comes with a group or a custom room and goes with it, softly;
        /// a page over the lobby takes it away at once. The note of a refused microphone is always seen.
        [Test]
        public void Pill_OnlyWithSomebodyToTalkTo_ComesAndGoesSoftly()
        {
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "alone");
            voice.Chan = "group";
            Pill.Process(VoiceButtons.FADE_S * 0.5);
            Assert.That(UiLayout.IsVisible(Pill), Is.True, "a friend is there");
            Assert.That(Pill.style.opacity.value, Is.EqualTo(0.5f).Within(1e-3f), "half way in after half the time");
            Pill.Process(VoiceButtons.FADE_S);
            Assert.That(Pill.style.opacity.value, Is.EqualTo(1f), "all there");
            voice.Chan = "";
            Pill.Process(VoiceButtons.FADE_S * 0.5);
            Assert.That(UiLayout.IsVisible(Pill), Is.True, "the group is gone: it fades where it stands");
            Assert.That(Pill.style.opacity.value, Is.EqualTo(0.5f).Within(1e-3f));
            Pill.Process(VoiceButtons.FADE_S);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "gone");
            voice.Refuse();
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.True, "the microphone was refused: its note is seen");
            Pill.Process(6.0);
            Pill.Process(VoiceButtons.FADE_S);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "and goes with it");
            voice.Chan = "group";
            Pill.Process(1.0);
            kit.Env.Wardrobe = true;
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill), Is.False, "a page over the lobby: at once");
            QuietFrame.AllocatesNothing(() => Pill.Process(0.016), "a frame of it");
        }

        // ---------------------------------------------------------------- TALK

        [Test]
        public void Talk_WithPushToTalkInAGroup_HeldSends_LetGoWhenItHides()
        {
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill.Talk), Is.False, "no PUSH TO TALK: no TALK");
            voice.Ptt = true;
            voice.Mic = NetVoice.ALL;
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill.Talk), Is.False, "no group or room: no TALK");
            voice.Chan = "group";
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill.Talk), Is.True);
            Assert.That(Pill.Talk.name, Is.EqualTo("LobbyTalk"));
            Pill.SetTalk(true);
            Assert.That(voice.PttHeld, Is.True, "held: the mic sends");
            Pill.Process(0.016);
            Assert.That(Pill.TalkTinted, Is.True, "TALK yellow while held");
            Pill.SetTalk(false);
            Assert.That(voice.PttHeld, Is.False);
            Pill.Process(0.016);
            Assert.That(Pill.TalkTinted, Is.False);
            Pill.SetTalk(true);
            voice.Mic = NetVoice.OFF;
            Pill.Process(0.016);
            Assert.That(UiLayout.IsVisible(Pill.Talk), Is.False, "the mode changed: TALK hides");
            Assert.That(voice.PttHeld, Is.False, "and lets go: no talking on behind it");
        }

        [Test]
        public void Talk_AMicRefused_NoteUnderThePill_ForSixSeconds()
        {
            voice.Ptt = true;
            voice.Mic = NetVoice.ALL;
            voice.Chan = "group";
            voice.MicAllowed = false;
            Pill.Process(0.016);
            Pill.SetTalk(true);
            Assert.That(voice.MicAsks, Is.EqualTo(1));
            Assert.That(voice.PttHeld, Is.False, "no microphone: nothing sent");
            Assert.That(Pill.Talking, Is.False);
            voice.Refuse();
            Assert.That(Pill.NoteText, Is.EqualTo(NetVoice.REFUSED_NOTE));
            Assert.That(Pill.NoteLeft, Is.EqualTo(6.0));
            Pill.Process(2.0);
            Assert.That(Pill.NoteLeft, Is.EqualTo(4.0).Within(1e-9));
            Pill.Process(5.0);
            Assert.That(Pill.NoteLeft, Is.EqualTo(0.0));
        }

        [Test]
        public void TheLobbyGoes_TalkLetGo_ThePillGoes()
        {
            voice.Ptt = true;
            voice.Mic = NetVoice.GROUP;
            voice.Chan = "group";
            Pill.Process(0.016);
            Pill.SetTalk(true);
            Pill.Tap("speaker");
            Assert.That(voice.PttHeld, Is.True);
            VoiceButtons pill = Pill;
            social.Exit();
            Assert.That(voice.PttHeld, Is.False, "let go with the lobby");
            Assert.That(pill.parent, Is.Null);
            Assert.That(root.Q<VisualElement>("VoicePopup"), Is.Null);
            Assert.That(social.Voice, Is.Null);
        }

        // ---------------------------------------------------------------- the room seats

        [Test]
        public void RoomSeat_TalkingMark_OrTheMutedSpeaker()
        {
            string ann = Id("ann");
            PlayerBanner seat = PlayerBanner.Make(new GDict { ["name"] = "ANN", ["style"] = "seat", ["id"] = ann, ["level"] = 12L }, 0f, 56f);
            SpeakingMark mark = seat.Q<SpeakingMark>();
            Assert.That(mark, Is.Not.Null, "a seat's talking mark");
            Assert.That(mark.Id, Is.EqualTo(ann));
            PlayerBanner strip = PlayerBanner.Make(new GDict { ["name"] = "ANN", ["id"] = ann }, 300f, 56f);
            Assert.That(strip.Q<SpeakingMark>(), Is.Null, "seats only");
            PlayerBanner noId = PlayerBanner.Make(new GDict { ["name"] = "ANN", ["style"] = "seat" }, 0f, 56f);
            Assert.That(noId.Q<SpeakingMark>(), Is.Null, "no id: no mark");

            var ci = new RecordingCanvas { Size = new Vector2(300f, 56f) };
            PlayerBanner.Paint(ci, ci.Size, seat.Look, seat.Info, true, 4f, 48f);
            Assert.That(ci.Calls.Any(c => c.Op == "draw_colored_polygon" && (Color)c["color"] == new Color(1f, 1f, 1f, 0.75f)), Is.False,
                "not muted: no speaker");
            voice.Muted.Add(ann);
            PlayerBanner muted = PlayerBanner.Make(new GDict { ["name"] = "ANN", ["style"] = "seat", ["id"] = ann, ["level"] = 12L }, 0f, 56f);
            Assert.That(muted.Q<SpeakingMark>(), Is.Null, "muted: no talking mark");
            ci.Clear();
            PlayerBanner.Paint(ci, ci.Size, muted.Look, muted.Info, true, 4f, 48f);
            CanvasCall cone = ci.Calls.FirstOrDefault(c => c.Op == "draw_colored_polygon" && (Color)c["color"] == new Color(1f, 1f, 1f, 0.75f));
            Assert.That(cone, Is.Not.Null, "the speaker where the mark would be");
            var pts = (Vector2[])cone["points"];
            float cx = 300f - 75f;
            Assert.That(pts[0].x, Is.EqualTo(cx - 11f * 0.48f).Within(1e-3f), "left of the level (75 px from the right end)");
            Assert.That(ci.Calls.Any(c => c.Op == "draw_line" && (Color)c["color"] == UiKit.BAD), Is.True, "with its red slash");
        }

        // ---------------------------------------------------------------- the icons

        [Test]
        public void Icons_SlashWhenOff_PeopleForGroup()
        {
            var ci = new RecordingCanvas { Size = new Vector2(44f, 44f) };
            VoiceButtons.DrawMic(ci, new Vector2(22f, 22f), 20f, UiKit.TEXT);
            Assert.That(ci.Calls.Any(c => c.Op == "draw_line" && (Color)c["color"] == UiKit.BAD), Is.False, "on: no slash");
            Assert.That(ci.Calls.Any(c => c.Op == "draw_polyline"), Is.True, "the mic's head");
            ci.Clear();
            VoiceButtons.DrawMic(ci, new Vector2(22f, 22f), 20f, UiKit.TEXT, true);
            Assert.That(ci.Calls.Count(c => c.Op == "draw_line" && (Color)c["color"] == UiKit.BAD), Is.EqualTo(1), "OFF: the red slash");
            ci.Clear();
            VoiceButtons.DrawSpeaker(ci, new Vector2(22f, 22f), 20f, UiKit.TEXT, false, true);
            Assert.That(ci.Calls.Count(c => c.Op == "draw_arc" && (float)c["start_angle"] == -0.9f), Is.EqualTo(1), "GROUP: one wave");
            Assert.That(ci.Calls.Any(c => c.Op == "draw_circle"), Is.True, "GROUP: the people mark");
            ci.Clear();
            VoiceButtons.DrawSpeaker(ci, new Vector2(22f, 22f), 20f, UiKit.TEXT);
            Assert.That(ci.Calls.Count(c => c.Op == "draw_arc"), Is.EqualTo(2), "ALL: two waves");
            Assert.That(ci.Calls.Any(c => c.Op == "draw_circle"), Is.False, "ALL: no people mark");
            ci.Clear();
            VoiceButtons.DrawSpeaker(ci, new Vector2(22f, 22f), 20f, UiKit.TEXT, true);
            Assert.That(ci.Calls.Any(c => c.Op == "draw_arc"), Is.False, "OFF: no waves");
            Assert.That(ci.Calls.Count(c => c.Op == "draw_line" && (Color)c["color"] == UiKit.BAD), Is.EqualTo(1), "OFF: the red slash");
        }
    }
}
