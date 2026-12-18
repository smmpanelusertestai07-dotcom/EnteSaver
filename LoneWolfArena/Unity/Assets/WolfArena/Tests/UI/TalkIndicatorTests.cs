// sp-voice lane, tests only (EditMode, WolfArena.UI.Tests): the speaking indicator on the screens (UNITY ONLY, an owner
// change: whoever talks on voice shows it with a vibration-like look). TalkIndicator: a talker's mic buzzes with sound
// rings and the element it is given (a name, a picture) buzzes with it, lightly, settling 0.3 s after the voice stops; a
// player muted here (or blocked) shows the muted speaker and never buzzes; Android's animation scale 0 keeps everything
// still with a steady ring; a voice that only says who speaks still shows it. SpeakingMark keeps Godot's bars while
// silent and buzzes while the player talks; the room page's own seat shows this phone's voice; the voice pill's own mic
// buzzes with this phone's voice. Nothing asks the phone to vibrate, and a frame of any of them allocates nothing
// (QuietFrame).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public sealed class TalkIndicatorTests
    {
        const double FRAME = 1.0 / 60.0;
        const string MATE = "0123456789abcdef0123456789abcdef";

        /// <summary>The voice as the screens read it, with the levels (IVoiceLevels) or without them (Levels false: a voice
        /// that only says who speaks).</summary>
        sealed class FakeVoice : IVoiceLink
        {
            public readonly HashSet<string> Muted = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Talking = new HashSet<string>(StringComparer.Ordinal);
            public int MutedAsks;

            public int MicMode() => NetVoice.ALL;
            public int SpeakerMode() => NetVoice.ALL;
            public bool PushToTalk() => false;
            public void SetMicMode(int m) { }
            public void SetSpeakerMode(int m) { }
            public void SetPushToTalk(bool on) { }
            public bool AskMic() => true;
            public bool PttHeld { get; set; }
            public string Channel() => "group";

            public bool IsMuted(string id)
            {
                MutedAsks++;
                return Muted.Contains(id);
            }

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
            public void Fire() => MicRefused?.Invoke();
        }

        sealed class FakeLevelVoice : IVoiceLink, IVoiceLevels
        {
            public readonly FakeVoice Voice = new FakeVoice();
            public readonly Dictionary<string, double> Level = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly HashSet<string> MutedSession = new HashSet<string>(StringComparer.Ordinal);
            public bool Held;

            public int MicMode() => Voice.MicMode();
            public int SpeakerMode() => Voice.SpeakerMode();
            public bool PushToTalk() => true;
            public void SetMicMode(int m) { }
            public void SetSpeakerMode(int m) { }
            public void SetPushToTalk(bool on) { }
            public bool AskMic() => true;
            public bool PttHeld { get; set; }
            public string Channel() => "group";
            public bool IsMuted(string id) => Voice.IsMuted(id);
            public void SetMuted(string id, bool on) => Voice.SetMuted(id, on);
            public bool Speaking(string id) => Level.TryGetValue(id, out double l) && l >= TalkPulse.THRESHOLD;

            public event Action Changed
            {
                add => Voice.Changed += value;
                remove => Voice.Changed -= value;
            }

            public event Action MicRefused
            {
                add => Voice.MicRefused += value;
                remove => Voice.MicRefused -= value;
            }

            public double TalkLevel(string id) => Level.TryGetValue(id, out double l) ? l : 0.0;
            public bool TalkHeld => Held;
            public bool MutedHere(string id) => MutedSession.Contains(id);
        }

        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size { get; set; } = new Vector2(24f, 24f);
            public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color) { }
            public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors) { }
            public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color) { }
            public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color) { }
            public float StringWidth(string fontKind, string text, int fontSize) => 0f;
            public float FontAscent(string fontKind, int fontSize) => 0f;
            public float FontDescent(string fontKind, int fontSize) => 0f;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        FakeLevelVoice voice;
        FakePlatform platform;
        FakeClock clock;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            clock = new FakeClock { Ms = 1000 };
            platform = new FakePlatform();
            Services.Register<IClock>(clock);
            Services.Register<IPlatform>(platform);
            voice = new FakeLevelVoice();
            VoiceButtons.Voice = voice;
            CalmMotion.Forced = false;
        }

        [TearDown]
        public void Drop()
        {
            VoiceButtons.Voice = null;
            CalmMotion.Forced = null;
            Services.Reset();
        }

        static void Run(TalkIndicator t, double seconds)
        {
            int n = (int)Math.Round(seconds / FRAME);
            for (int i = 0; i < n; i++)
                t.Tick(FRAME);
        }

        static RecordingCanvas Drawn(TalkIndicator t, float size = 24f)
        {
            var rc = new RecordingCanvas { Size = new Vector2(size, size) };
            t.Draw(rc);
            return rc;
        }

        static int Count(RecordingCanvas rc, string op) => rc.Calls.Count(c => c.Op == op);

        [Test]
        public void ATalkersMicBuzzesWithRingsAndTheirNameBuzzesWithIt()
        {
            var name = new VisualElement();
            var t = new TalkIndicator(MATE) { Shakes = name };
            Run(t, 0.5);
            Assert.That(t.Pulse.Active, Is.False, "silent: nothing");
            Assert.That(Drawn(t).Calls, Is.Empty, "nothing drawn (Godot leaves the place empty)");
            voice.Level[MATE] = 0.12;
            float most = 0f;
            bool moved = false;
            Vector2 last = Vector2.zero;
            for (int i = 0; i < 60; i++)
            {
                t.Tick(FRAME);
                Vector2 s = t.Shook;
                most = Mathf.Max(most, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y)));
                moved |= i > 0 && s != last;
                last = s;
            }
            Assert.That(t.Pulse.Active && t.Pulse.Talking, Is.True);
            Assert.That(moved, Is.True, "the name buzzes frame to frame");
            Assert.That(most, Is.GreaterThan(0.5f).And.LessThanOrEqualTo((float)TalkPulse.SHAKE_PX), "lightly");
            Assert.That(name.style.left.value.value, Is.EqualTo(t.Shook.x), "moved by its left / top");
            Assert.That(name.style.top.value.value, Is.EqualTo(t.Shook.y));
            RecordingCanvas rc = Drawn(t);
            Assert.That(Count(rc, "draw_arc"), Is.GreaterThanOrEqualTo(1 + TalkPulse.RINGS), "the sound rings (and the mic's arc)");
            Assert.That(rc.Calls.Any(c => c.Op == "draw_set_transform"), Is.True, "the mic drawn shaken");
        }

        [Test]
        public void ItSettlesAboutThreeTenthsOfASecondAfterTheVoiceStops()
        {
            var name = new VisualElement();
            var t = new TalkIndicator(MATE) { Shakes = name };
            voice.Level[MATE] = 0.1;
            Run(t, 1.0);
            voice.Level[MATE] = 0.0;
            Run(t, 0.25);
            Assert.That(t.Pulse.Active, Is.True, "still settling");
            Run(t, 0.05);
            Assert.That(t.Pulse.Active, Is.False, "settled at 0.3 s");
            Assert.That(t.Shook, Is.EqualTo(Vector2.zero), "the name back in its place");
            Assert.That(name.style.left.value.value, Is.EqualTo(0f));
            Assert.That(Drawn(t).Calls, Is.Empty);
        }

        [Test]
        public void AMutedPlayerShowsTheMutedSpeakerAndNeverBuzzes()
        {
            voice.Voice.Muted.Add(MATE);
            var name = new VisualElement();
            var t = new TalkIndicator(MATE) { Shakes = name };
            voice.Level[MATE] = 0.2;
            Run(t, 0.5);
            Assert.That(t.ShowsMuted, Is.True, "muted here (or blocked): IsMuted, read when made");
            Assert.That(t.Pulse.Active, Is.False, "never buzzes");
            Assert.That(t.Shook, Is.EqualTo(Vector2.zero));
            RecordingCanvas rc = Drawn(t);
            Assert.That(Count(rc, "draw_colored_polygon"), Is.EqualTo(1), "the speaker");
            Assert.That(Count(rc, "draw_line"), Is.EqualTo(2), "its slash (shape, not colour alone)");
            Assert.That(Count(rc, "draw_arc"), Is.EqualTo(0), "no rings");

            var other = new TalkIndicator("fedcba9876543210fedcba9876543210");
            voice.Level[other.Id] = 0.2;
            Run(other, 0.2);
            Assert.That(other.Pulse.Active, Is.True);
            voice.MutedSession.Add(other.Id);           // MUTE in the voice popup: the set the voice keeps, every frame
            other.Tick(FRAME);
            Assert.That(other.Pulse.Active, Is.False, "muted while talking: gone at once");
            Assert.That(other.ShowsMuted, Is.True);
        }

        [Test]
        public void CalmKeepsItStillWithASteadyRing()
        {
            CalmMotion.Forced = true;
            var name = new VisualElement();
            var t = new TalkIndicator(MATE) { Shakes = name };
            string first = null;
            for (int i = 0; i < 90; i++)
            {
                voice.Level[MATE] = i % 2 == 0 ? 0.25 : 0.05;
                t.Tick(FRAME);
                Assert.That(t.Shook, Is.EqualTo(Vector2.zero), "nothing moves with the animation scale at 0");
                RecordingCanvas rc = Drawn(t);
                Assert.That(Count(rc, "draw_arc"), Is.EqualTo(2), "one steady ring and the mic's arc");
                string now = string.Join("|", rc.Calls.Select(c => c.ToString()));
                first ??= now;
                Assert.That(now, Is.EqualTo(first), "the same picture every frame: a steady glow");
            }
            Assert.That(CalmMotion.IsCalm(0f), Is.True, "a scale of 0 is calm");
            Assert.That(CalmMotion.IsCalm(1f) || CalmMotion.IsCalm(0.5f), Is.False);
            Assert.That(CalmMotion.IsCalm(float.NaN), Is.True, "(no scale at all: calm)");
        }

        [Test]
        public void AVoiceWithoutLevelsShowsWhoSpeaks()
        {
            var plain = new FakeVoice();
            VoiceButtons.Voice = plain;
            var t = new TalkIndicator(MATE);
            Run(t, 0.2);
            Assert.That(t.Pulse.Active, Is.False);
            plain.Talking.Add(MATE);
            Run(t, 0.2);
            Assert.That(t.Pulse.Active && t.Pulse.Strength > 0.0, Is.True, "NetVoice.speaking: TalkPulse.FALLBACK_LEVEL");
        }

        [Test]
        public void MyOwnShowsWhileMyVoiceGoesOutOrTalkIsHeld()
        {
            var t = new TalkIndicator(NetVoice.ME, 44f) { Idle = true };
            Run(t, 0.2);
            Assert.That(t.Pulse.Active, Is.False);
            RecordingCanvas idle = Drawn(t, 44f);
            Assert.That(idle.Calls, Is.Not.Empty, "Idle (the MIC TEST's): a faint microphone");
            Assert.That(idle.Calls.Any(c => c.Op == "draw_set_transform"), Is.False, "still");
            voice.Held = true;
            Run(t, 0.2);
            Assert.That(t.Pulse.Active && t.Pulse.Talking, Is.True, "TALK held: it shows even in silence");
            voice.Held = false;
            Run(t, 0.3);
            Assert.That(t.Pulse.Active, Is.False);
            voice.Level[NetVoice.ME] = 0.15;
            Run(t, 0.1);
            Assert.That(t.Pulse.Active, Is.True, "this phone's voice going out (or the MIC TEST)");
            voice.Voice.Muted.Add(NetVoice.ME);
            t.Tick(FRAME);
            Assert.That(t.ShowsMuted, Is.False, "this phone is never shown muted");
        }

        [Test]
        public void SpeakingMarkKeepsGodotsBarsWhileSilentAndBuzzesWhileTalking()
        {
            var mark = new SpeakingMark(MATE);
            var size = new Vector2(18f, 30f);
            mark.Tick(FRAME);
            var still = new RecordingCanvas { Size = size };
            mark.Paint(still, size);
            var godot = new RecordingCanvas { Size = size };
            SpeakingMark.Draw(godot, size, false);
            Assert.That(string.Join("|", still.Calls.Select(c => c.ToString())), Is.EqualTo(string.Join("|", godot.Calls.Select(c => c.ToString()))),
                "silent: voice_buttons.gd's three faint bars, as ported");
            voice.Level[MATE] = 0.2;
            for (int i = 0; i < 20; i++)
                mark.Tick(FRAME);
            Assert.That(mark.Pulse.Active, Is.True);
            var talking = new RecordingCanvas { Size = size };
            mark.Paint(talking, size);
            Assert.That(Count(talking, "draw_rect"), Is.EqualTo(3), "the three bars");
            Assert.That(Count(talking, "draw_arc"), Is.GreaterThanOrEqualTo(1), "a sound ring");
            Assert.That(talking.Calls.Any(c => c.Op == "draw_set_transform"), Is.True, "buzzing");
            voice.Level[MATE] = 0.0;
            for (int i = 0; i < 20; i++)
                mark.Tick(FRAME);
            Assert.That(mark.Pulse.Active, Is.False, "settled");
        }

        [Test]
        public void SpeakingMarkStandsStillWhenCalm()
        {
            CalmMotion.Forced = true;
            var mark = new SpeakingMark(MATE);
            var size = new Vector2(18f, 30f);
            string first = null;
            for (int i = 0; i < 60; i++)
            {
                voice.Level[MATE] = i % 2 == 0 ? 0.25 : 0.05;
                mark.Tick(FRAME);
                var rc = new RecordingCanvas { Size = size };
                mark.Paint(rc, size);
                string now = string.Join("|", rc.Calls.Select(c => c.ToString()));
                first ??= now;
                Assert.That(now, Is.EqualTo(first), "the animation scale at 0: the same picture whatever the level");
            }
            var godot = new RecordingCanvas { Size = size };
            SpeakingMark.Draw(godot, size, true);
            var calm = new RecordingCanvas { Size = size };
            mark.Paint(calm, size);
            Assert.That(calm.Calls.Where(c => c.Op == "draw_rect").Select(c => ((Rect)c["rect"]).height),
                Is.EqualTo(godot.Calls.Where(c => c.Op == "draw_rect").Select(c => ((Rect)c["rect"]).height)),
                "Godot's lit bars, standing still");
            Assert.That(Count(calm, "draw_arc"), Is.EqualTo(1), "in one steady ring");
        }

        [Test]
        public void MyOwnSeatShowsMyVoice()
        {
            using (var fonts = new UiFonts())               // a seat's labels use the game's fonts (as the app has them)
            {
                Services.Register<IUiFonts>(fonts);
                OwnSeat();
            }
        }

        void OwnSeat()
        {
            const string myAccount = "00112233445566778899aabbccddeeff";
            PlayerBanner mine = PlayerBanner.Make(new GDict { ["name"] = "ME", ["style"] = "seat", ["id"] = myAccount, ["me"] = true }, 0f, 56f);
            PlayerBanner theirs = PlayerBanner.Make(new GDict { ["name"] = "ANN", ["style"] = "seat", ["id"] = MATE }, 0f, 56f);
            SpeakingMark own = mine.Q<SpeakingMark>(), other = theirs.Q<SpeakingMark>();
            Assert.That(own.Id, Is.EqualTo(NetVoice.ME), "this phone's seat: its own voice (its frames never come back to it)");
            Assert.That(other.Id, Is.EqualTo(MATE), "another player's seat: theirs");
            voice.Level[myAccount] = 0.2;                   // (nothing is ever heard under this phone's account id)
            for (int i = 0; i < 10; i++)
                own.Tick(FRAME);
            Assert.That(own.Pulse.Active, Is.False);
            voice.Level[NetVoice.ME] = 0.12;                // the microphone captures and sends
            for (int i = 0; i < 10; i++)
            {
                own.Tick(FRAME);
                other.Tick(FRAME);
            }
            Assert.That(own.Pulse.Active, Is.True, "my seat buzzes while my voice goes out");
            Assert.That(other.Pulse.Active, Is.False, "not the others' seats");
            var rc = new RecordingCanvas { Size = new Vector2(18f, 30f) };
            own.Paint(rc, rc.Size);
            Assert.That(Count(rc, "draw_arc"), Is.GreaterThanOrEqualTo(1), "a sound ring");
            voice.Level[NetVoice.ME] = 0.0;
            voice.Held = true;                              // PUSH TO TALK's TALK held
            for (int i = 0; i < 30; i++)
                own.Tick(FRAME);
            Assert.That(own.Pulse.Active, Is.True, "TALK held: it shows even in silence");
        }

        [Test]
        public void NothingAsksThePhoneToVibrate()
        {
            var t = new TalkIndicator(MATE) { Shakes = new VisualElement() };
            var mark = new SpeakingMark(MATE);
            var me = new TalkIndicator(NetVoice.ME);
            var canvas = new NullCanvas();
            for (int i = 0; i < 600; i++)
            {
                voice.Level[MATE] = (i / 30) % 2 == 0 ? 0.2 : 0.0;
                voice.Level[NetVoice.ME] = (i / 45) % 2 == 0 ? 0.1 : 0.0;
                voice.Held = i % 200 < 30;
                t.Tick(FRAME);
                mark.Tick(FRAME);
                me.Tick(FRAME);
                t.Draw(canvas);
                mark.Paint(canvas, canvas.Size);
                me.Draw(canvas);
            }
            Assert.That(platform.Buzzes, Is.Empty, "the indicator only shows: the phone never vibrates for a voice");
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            var name = new VisualElement();
            var t = new TalkIndicator(MATE) { Shakes = name };
            var mark = new SpeakingMark(MATE);
            var me = new TalkIndicator(NetVoice.ME, 44f) { Idle = true };
            var canvas = new NullCanvas();
            voice.Level[MATE] = 0.2;
            voice.Level[NetVoice.ME] = 0.1;
            int k = 0;
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 120; i++, k++)
                {
                    voice.Held = k % 90 < 10;
                    t.Tick(FRAME);
                    mark.Tick(FRAME);
                    me.Tick(FRAME);
                    t.Draw(canvas);
                    mark.Paint(canvas, canvas.Size);
                    me.Draw(canvas);
                }
            }, "120 frames of three indicators talking: the step, the buzz moving a name, the drawing");
            Assert.That(t.Pulse.Active && mark.Pulse.Active && me.Pulse.Active, Is.True, "(they were talking)");
        }
    }
}
