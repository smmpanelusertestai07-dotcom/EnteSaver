// sp-voice lane, tests only (EditMode, WolfArena.UI.Hud.Tests): the speaking indicator in the match HUD (UNITY ONLY,
// an owner change: whoever talks on voice shows it with a vibration-like look). The online HUD's mic button buzzes with
// sound rings while this phone's voice goes out; the rows of the players speaking under the voice buttons buzz with
// theirs (Godot's rows and bars as ported while nobody talks), and so do the voice popup's player rows; the team list's
// row of a member talking buzzes (its number box and name, rings round the box): this phone's own row with its voice, a
// teammate's with theirs, found by the match's seat ids (ITeamVoiceIds: the fighter views carry no player id), and a
// teammate muted here or blocked shows the muted speaker, never the rings. Android's animation scale 0: nothing moves.
// A frame allocates nothing (the online HUD's frames, and the team list's frames drawn with the voice going).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using WolfArena.Game;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudTalkTests
    {
        const float FRAME = 1f / 60f;

        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// Player ids as the game has them (32 hex digits).
        const string MATE_ID = "0123456789abcdef0123456789abcdef";
        const string OTHER_ID = "fedcba9876543210fedcba9876543210";

        /// NetVoice.hub() with the levels (IVoiceLevels, as the HUD's HubView reads NetVoice): each player's level as it
        /// plays here, TALK held, the session's MUTE set (a muted player's voice never plays: no level, not speaking).
        sealed class LevelVoice : IHudVoice, IVoiceLevels
        {
            public readonly Dictionary<string, double> Level = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly HashSet<string> Muted = new HashSet<string>(StringComparer.Ordinal);
            /// Players whose phrase has begun but plays no frame yet (NetVoice holds a talker's first frame until
            /// START_FRAMES are queued): speaking already, no level yet.
            public readonly HashSet<string> Queued = new HashSet<string>(StringComparer.Ordinal);
            public bool Held;

            public bool PttHeld { get; set; }
            public bool Capturing => true;
            public bool NoInput => false;
            public event Action MicRefused { add { } remove { } }
            public void ToggleSpeaker() { }
            public bool AskMic() => true;
            public void SetMicMode(int m) { }
            public void SetSpeakerMode(int m) { }
            public void SetPushToTalk(bool on) { }
            public bool Speaking(string id) => TalkLevel(id) >= TalkPulse.THRESHOLD || Queued.Contains(id) && !Muted.Contains(id);
            public double TalkLevel(string id) => !Muted.Contains(id) && Level.TryGetValue(id, out double l) ? l : 0.0;
            public bool TalkHeld => Held;
            public bool MutedHere(string id) => Muted.Contains(id);
        }

        /// A canvas that keeps nothing: what a frame of the drawing itself costs (a RecordingCanvas allocates its records).
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size { get; set; } = new Vector2(1280f, 720f);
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
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * (text?.Length ?? 0);
            public float FontAscent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float FontDescent(string fontKind, int fontSize) => 0.25f * fontSize;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        HUD hud;
        GameState game;
        FakeVoice voice;
        FakeNetLink link;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Services.Register<IUiFonts>(new UiFonts());
            HudLayout.Inset = GVec2.ZERO;
            CalmMotion.Forced = false;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            CalmMotion.Forced = null;
            HudLayout.Inset = GVec2.ZERO;
            Services.Reset();
        }

        /// The online HUD of a squad match: this phone "me", a mate "m2" (Ann) and an enemy "e1" (Zed) on the voice.
        HudNet OnlineHud() => OnlineHud(null);

        /// The same, its voice `levels` (a voice with the levels, IVoiceLevels) when given.
        HudNet OnlineHud(IHudVoice levels)
        {
            voice = new FakeVoice(game);
            link = new FakeNetLink { VoiceNow = voice, VoiceWithLevels = levels, Multi = true };
            link.Roster.Add(new GDict { ["id"] = "me", ["name"] = "Me", ["team"] = 0L });
            link.Roster.Add(new GDict { ["id"] = "m2", ["name"] = "Ann", ["team"] = 0L });
            link.Roster.Add(new GDict { ["id"] = "e1", ["name"] = "Zed", ["team"] = 1L });
            hud.NetLink = link;
            hud.Bind(new FakeControls(), new FakeArena { OnlineNow = true });
            hud.Net.Metrics = new RecordingCanvas(new HalfEm());
            return hud.Net;
        }

        static RecordingCanvas Drawn(Action<ICanvas2D> draw)
        {
            var rc = new RecordingCanvas(new HalfEm());
            draw(rc);
            return rc;
        }

        static int Count(RecordingCanvas rc, string op) => rc.Calls.Count(c => c.Op == op);

        /// What the speaking indicators draw of a picture: its rings and shaken icons (the rest of the HUD has its own
        /// clocks).
        static string Indicators(RecordingCanvas rc) =>
            string.Join("|", rc.Calls.Where(c => c.Op == "draw_arc" || c.Op == "draw_set_transform").Select(c => c.ToString()));

        /// The speaking rows' sound bars as drawn (hud_net.gd _draw_speaking's: 3 px wide, in the accent colour; nothing
        /// else of the online HUD draws such a rect).
        static List<Rect> Bars(RecordingCanvas rc) =>
            rc.Calls.Where(c => c.Op == "draw_rect" && (Color)c["color"] == UiKit.ACCENT && Mathf.Approximately(((Rect)c["rect"]).width, 3f))
                .Select(c => (Rect)c["rect"]).ToList();

        static string Texts(RecordingCanvas rc) =>
            string.Join("|", rc.Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]));

        static void Run(HudNet net, double seconds)
        {
            int n = (int)Math.Round(seconds / FRAME);
            for (int i = 0; i < n; i++)
                net.Tick(FRAME);
        }

        [Test]
        public void TheMicButtonBuzzesWithMyVoiceAndSettles()
        {
            HudNet net = OnlineHud();
            Run(net, 0.2);
            RecordingCanvas silent = Drawn(net.DrawOn);
            Assert.That(net.TalkOf(HudNetRules.ME)?.Active ?? false, Is.False);
            voice.Talking.Add(HudNetRules.ME);
            Run(net, 0.2);
            Assert.That(net.TalkOf(HudNetRules.ME).Active, Is.True, "this phone's voice goes out (a voice without levels: speaking)");
            RecordingCanvas talking = Drawn(net.DrawOn);
            Assert.That(Count(talking, "draw_set_transform"), Is.GreaterThan(Count(silent, "draw_set_transform")), "the mic drawn buzzing");
            Assert.That(Count(talking, "draw_arc"), Is.GreaterThan(Count(silent, "draw_arc")), "sound rings round it (and the YOU row's)");
            Assert.That(Drawn(net.DrawOn).Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]), Does.Contain("YOU"),
                "Godot's row of the players speaking: YOU first");
            voice.Talking.Clear();
            Run(net, 0.35);
            Assert.That(net.TalkOf(HudNetRules.ME).Active, Is.False, "settled 0.3 s after the voice stopped");
            Assert.That(Count(Drawn(net.DrawOn), "draw_set_transform"), Is.EqualTo(Count(silent, "draw_set_transform")));
        }

        [Test]
        public void ASpeakersRowBuzzesAndNobodysLooksAsPorted()
        {
            HudNet net = OnlineHud();
            Run(net, 0.1);
            string still = Indicators(Drawn(net.DrawOn));
            voice.Talking.Add("m2");
            Run(net, 0.2);
            Assert.That(net.TalkOf("m2").Active, Is.True);
            Assert.That(net.TalkOf("e1").Active, Is.False, "only who talks");
            RecordingCanvas rc = Drawn(net.DrawOn);
            Assert.That(rc.Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]), Does.Contain("Ann"));
            Assert.That(Count(rc, "draw_arc"), Is.GreaterThanOrEqualTo(1), "a sound ring round the row's mark");
            voice.Talking.Clear();
            Run(net, 0.35);
            Assert.That(Indicators(Drawn(net.DrawOn)), Is.EqualTo(still), "nobody talking: the HUD as before (hud_net.gd's rows, the mic button)");
        }

        [Test]
        public void CalmKeepsTheHudStill()
        {
            CalmMotion.Forced = true;
            HudNet net = OnlineHud();
            voice.Talking.Add(HudNetRules.ME);
            voice.Talking.Add("m2");
            Run(net, 0.2);
            RecordingCanvas rc = Drawn(net.DrawOn);
            string first = Indicators(rc);
            List<Rect> bars = Bars(rc);
            Assert.That(first, Is.Not.Empty, "(they show)");
            Assert.That(bars.Count, Is.EqualTo(6), "(the rows of YOU and Ann: three bars each)");
            for (int i = 0; i < 30; i++)
            {
                net.Tick(FRAME);
                RecordingCanvas now = Drawn(net.DrawOn);
                Assert.That(Indicators(now), Is.EqualTo(first), "the animation scale at 0: the same picture every frame (a steady ring, nothing shaken)");
                Assert.That(Bars(now), Is.EqualTo(bars), "the rows' bars stand still too");
            }
        }

        /// A row is listed while its player speaks (a frame came within SPEAKING_MS), and that starts before the voice
        /// plays here: NetVoice holds a phrase's first frame until START_FRAMES are queued, so the level is still 0 (as in
        /// a pause under the threshold) and no pulse shows. Calm (Android's animation scale 0): the row's bars stand at
        /// Godot's lit height (11, 16, 11) from its first frame, before the voice plays as after; never hud_net.gd's bars
        /// stepping with the clock.
        [Test]
        public void CalmHoldsTheRowsBarsStillBeforeTheVoicePlays()
        {
            CalmMotion.Forced = true;
            var lv = new LevelVoice();
            HudNet net = OnlineHud(lv);
            lv.Queued.Add("m2");
            Run(net, 0.1);
            Assert.That(net.TalkOf("m2")?.Active ?? false, Is.False, "(listed, nothing plays yet: no pulse)");
            RecordingCanvas rc = Drawn(net.DrawOn);
            Assert.That(Texts(rc), Does.Contain("Ann"), "(Ann's row is listed)");
            List<Rect> bars = Bars(rc);
            Assert.That(bars.Select(b => b.height), Is.EqualTo(new[] { 11f, 16f, 11f }), "Godot's lit bars");
            for (int i = 0; i < 30; i++)
            {
                net.Tick(FRAME);
                Assert.That(Bars(Drawn(net.DrawOn)), Is.EqualTo(bars), "the same bars every frame while nothing plays");
            }
            lv.Level["m2"] = 0.6;
            Run(net, 0.1);
            Assert.That(net.TalkOf("m2").Active, Is.True, "(the voice plays)");
            RecordingCanvas playing = Drawn(net.DrawOn);
            Assert.That(Count(playing, "draw_arc"), Is.GreaterThan(Count(rc, "draw_arc")), "(a steady ring joins the bars)");
            string ring = Indicators(playing);
            for (int i = 0; i < 30; i++)
            {
                net.Tick(FRAME);
                RecordingCanvas now = Drawn(net.DrawOn);
                Assert.That(Bars(now), Is.EqualTo(bars), "the same bars once the voice plays");
                Assert.That(Indicators(now), Is.EqualTo(ring), "and the ring stands still");
            }
        }

        /// Not calm: a row listed before its voice plays keeps hud_net.gd _draw_speaking's bars as ported, stepping with
        /// the clock (6, 10 and 14 px high, eight steps a second).
        [Test]
        public void NotCalmAQueuedRowsBarsStepAsGodots()
        {
            var lv = new LevelVoice();
            HudNet net = OnlineHud(lv);
            lv.Queued.Add("m2");
            var firstBar = new HashSet<float>();
            for (int i = 0; i < 30; i++)
            {
                net.Tick(FRAME);
                List<Rect> bars = Bars(Drawn(net.DrawOn));
                Assert.That(bars.Count, Is.EqualTo(3), "(Ann's row)");
                foreach (Rect b in bars)
                    Assert.That(new[] { 6f, 10f, 14f }, Does.Contain(b.height), "Godot's heights");
                firstBar.Add(bars[0].height);
            }
            Assert.That(firstBar.Count, Is.GreaterThan(1), "they step with the clock");
        }

        /// A squad's team list on the HUD: this phone's fighter P0 and its teammate P1, whose fighter carries no player id
        /// (PlayerId "", as every fighter view of the game: the match server never says whose account plays a seat). P1's
        /// voice id is the match's (the arena's ITeamVoiceIds, as OnlineArenaView's: the id its talk heard on the seat)
        /// `mateId` ("": not known); the HUD's net link has `v` as its voice. The list's first frame drawn.
        void Squad(string mateId, IHudVoice v)
        {
            var arena = new FakeTeamArena { TeamSizeNow = 4 };
            var me = new FakeTeamFighter { Name = "P0", TeamNow = 0, Me = true, HpNow = 100f };
            var mate = new FakeTeamFighter { Name = "P1", TeamNow = 0 };
            arena.Blue.Add(me);
            arena.Blue.Add(mate);
            if (mateId != "")
                arena.VoiceIds[mate] = mateId;
            Assert.That(mate.PlayerId, Is.Empty, "(the fighter view knows no player id)");
            hud.Bind(new FakeKitControls { FighterNow = me }, arena);
            hud.Team.Metrics = new RecordingCanvas(new HalfEm());
            hud.NetLink = v is FakeVoice fv ? new FakeNetLink { VoiceNow = fv } : new FakeNetLink { VoiceWithLevels = v };
            Frame();
        }

        /// One frame of the team list as the HUD runs it: its tick, then its canvas drawn (the rows' indicators step there).
        RecordingCanvas Frame()
        {
            hud.Team.Tick(FRAME);
            return Drawn(hud.Team.DrawOn);
        }

        static string Everything(RecordingCanvas rc) => string.Join("|", rc.Calls.Select(c => c.ToString()));

        /// The number box of the team list's member number `n` as drawn (in its colour: HudTeam.SlotColor).
        static Rect NumberBox(RecordingCanvas rc, int n) =>
            (Rect)rc.Calls.First(c => c.Op == "draw_rect" && (Color)c["color"] == HudTeam.SlotColor(n))["rect"];

        /// How many sound rings the picture has; each one round member `n`'s number box (none round another's: the rows
        /// are a box and more apart).
        static int RingsRound(RecordingCanvas rc, int n)
        {
            Rect box = NumberBox(rc, n);
            int count = 0;
            foreach (CanvasCall c in rc.Calls.Where(c => c.Op == "draw_arc"))
            {
                Assert.That(Vector2.Distance((Vector2)c["center"], box.center), Is.LessThan(box.height * 0.25f),
                    "a ring round member " + n + "'s number box");
                count++;
            }
            return count;
        }

        /// The muted speaker on a row's number box (TalkLook.Muted: the cone in TEXT_DIM), null when none.
        static CanvasCall MutedSpeaker(RecordingCanvas rc) =>
            rc.Calls.FirstOrDefault(c => c.Op == "draw_colored_polygon" && (Color)c["color"] == UiKit.TEXT_DIM);

        /// The middle of a drawn polygon.
        static Vector2 Middle(CanvasCall polygon)
        {
            var pts = (Vector2[])polygon["points"];
            Vector2 sum = Vector2.zero;
            foreach (Vector2 q in pts)
                sum += q;
            return sum / pts.Length;
        }

        [Test]
        public void MyTeamRowBuzzesWhileMyVoiceGoesOut()
        {
            var arena = new FakeTeamArena { TeamSizeNow = 4 };
            var me = new FakeTeamFighter { Name = "P0", TeamNow = 0, Me = true, HpNow = 100f };
            arena.Blue.Add(me);
            arena.Blue.Add(new FakeTeamFighter { Name = "P1", TeamNow = 0 });
            hud.Bind(new FakeKitControls { FighterNow = me }, arena);
            hud.Team.Metrics = new RecordingCanvas(new HalfEm());
            string before = Everything(Frame());
            voice = new FakeVoice(game);
            hud.NetLink = new FakeNetLink { VoiceNow = voice };
            Assert.That(Everything(Frame()), Is.EqualTo(before), "with the voice on and nobody talking: the list as before");
            voice.Talking.Add(HudNetRules.ME);              // (P1's row never: its seat's id is not known here)
            int arcs = 0, moved = 0;
            for (int i = 0; i < 20; i++)
            {
                RecordingCanvas rc = Frame();
                arcs += RingsRound(rc, 1);
                if (Everything(rc) != before)
                    moved++;
            }
            Assert.That(arcs, Is.GreaterThanOrEqualTo(1), "sound rings round the number box");
            Assert.That(moved, Is.GreaterThan(10), "the row buzzes");
            voice.Talking.Clear();
            for (int i = 0; i < 19; i++)
                Frame();
            Assert.That(Everything(Frame()), Is.EqualTo(before), "settled 0.3 s after the voice stopped");
        }

        [Test]
        public void ATeammatesRowBuzzesWhileTheyTalk()
        {
            var v = new LevelVoice();
            Squad(MATE_ID, v);
            string before = Everything(Frame());
            Assert.That(Count(Drawn(hud.Team.DrawOn), "draw_arc"), Is.EqualTo(0), "nobody talks: no rings");
            v.Level[MATE_ID] = 0.15;                       // their voice plays here (NetVoice.TalkLevel)
            int arcs = 0, moved = 0;
            for (int i = 0; i < 20; i++)
            {
                RecordingCanvas rc = Frame();
                arcs += RingsRound(rc, 2);
                if (Everything(rc) != before)
                    moved++;
            }
            Assert.That(arcs, Is.GreaterThanOrEqualTo(1), "sound rings round the teammate's number box");
            Assert.That(moved, Is.GreaterThan(10), "the teammate's row buzzes (their number box and name)");
            Assert.That(MutedSpeaker(Frame()), Is.Null, "not muted: no speaker");
            v.Level.Remove(MATE_ID);
            for (int i = 0; i < 19; i++)
                Frame();
            Assert.That(Everything(Frame()), Is.EqualTo(before), "settled 0.3 s after they stopped");
        }

        [Test]
        public void AnUnknownSeatsRowStaysStill()
        {
            var v = new LevelVoice();
            Squad("", v);
            string before = Everything(Frame());
            v.Level[MATE_ID] = 0.2;                        // somebody talks whose seat the match has not heard
            for (int i = 0; i < 10; i++)
                Assert.That(Everything(Frame()), Is.EqualTo(before), "no seat id: the row as before");
        }

        [Test]
        public void AMutedTeammateShowsTheMutedSpeakerAndNoRings()
        {
            var v = new LevelVoice();
            Squad(MATE_ID, v);
            v.Level[MATE_ID] = 0.2;
            for (int i = 0; i < 10; i++)
                Frame();
            Assert.That(Count(Frame(), "draw_arc"), Is.GreaterThan(0), "(they talk)");
            v.Muted.Add(MATE_ID);                          // MUTE in the voice popup: the session's mutes
            RecordingCanvas rc = Frame();
            Assert.That(Count(rc, "draw_arc"), Is.EqualTo(0), "muted while talking: the rings gone at once");
            for (int i = 0; i < 20; i++)
                rc = Frame();
            Assert.That(Count(rc, "draw_arc"), Is.EqualTo(0), "never rings while muted");
            CanvasCall cone = MutedSpeaker(rc);
            Assert.That(cone, Is.Not.Null, "the muted speaker instead");
            Assert.That(rc.Calls.Any(c => c.Op == "draw_line" && (Color)c["color"] == UiKit.BAD), Is.True, "with its slash (shape, not colour alone)");
            Rect box = NumberBox(rc, 2);
            Assert.That(Vector2.Distance(Middle(cone), new Vector2(box.xMax, box.yMin)), Is.LessThan(box.height * 0.25f),
                "on the corner of the teammate's number box");
            v.Muted.Clear();
            for (int i = 0; i < 10; i++)
                rc = Frame();
            Assert.That(MutedSpeaker(rc), Is.Null);
            Assert.That(Count(rc, "draw_arc"), Is.GreaterThan(0), "unmuted: their voice shows again");
        }

        [Test]
        public void ABlockedTeammateShowsTheMutedSpeaker()
        {
            game.Profile["blocked"] = new List<object> { new GDict { ["id"] = MATE_ID, ["name"] = "P1" } };
            var v = new LevelVoice();
            Squad(MATE_ID, v);
            v.Level[MATE_ID] = 0.2;                        // (a blocked player's voice never plays: shown muted all the same)
            RecordingCanvas rc = null;
            for (int i = 0; i < 10; i++)
                rc = Frame();
            Assert.That(Count(rc, "draw_arc"), Is.EqualTo(0), "never rings");
            Assert.That(MutedSpeaker(rc), Is.Not.Null, "blocked: the muted speaker");
        }

        [Test]
        public void AStallDoesNotJumpTheLook()
        {
            var v = new LevelVoice();
            Squad(MATE_ID, v);
            v.Level[MATE_ID] = 0.2;
            for (int i = 0; i < 10; i++)
                Frame();
            v.Level.Remove(MATE_ID);
            for (int i = 0; i < 30; i++)
                hud.Team.Tick(FRAME);                      // half a second without a frame drawn (the app was away)
            Assert.That(Count(Drawn(hud.Team.DrawOn), "draw_arc"), Is.GreaterThan(0),
                "the next frame steps at most TALK_STEP_MAX: still settling, no jump");
            for (int i = 0; i < 19; i++)
                Frame();
            Assert.That(Count(Frame(), "draw_arc"), Is.EqualTo(0), "then settled");
        }

        [Test]
        public void TheVoicePopupsRowsBuzzWithTheirPlayer()
        {
            HudNet net = OnlineHud();
            Run(net, 0.1);
            var size = new Vector2(18f, 30f);
            RecordingCanvas Mark(string id)
            {
                var rc = new RecordingCanvas(new HalfEm()) { Size = size };
                net.DrawSpeakingMark(rc, id);
                return rc;
            }
            var godot = new RecordingCanvas { Size = size };
            SpeakingMark.Draw(godot, size, false);
            Assert.That(Everything(Mark("m2")), Is.EqualTo(Everything(godot)), "silent: voice_buttons.gd's three faint bars, as ported");
            voice.Talking.Add("m2");
            Run(net, 0.2);
            RecordingCanvas talking = Mark("m2");
            Assert.That(Count(talking, "draw_rect"), Is.EqualTo(3), "the three bars");
            Assert.That(Count(talking, "draw_arc"), Is.GreaterThanOrEqualTo(1), "a sound ring");
            Assert.That(talking.Calls.Any(c => c.Op == "draw_set_transform"), Is.True, "buzzing");
            Assert.That(Everything(Mark("e1")), Is.EqualTo(Everything(godot)), "only who talks");
            CalmMotion.Forced = true;
            string calm = Everything(Mark("m2"));
            for (int i = 0; i < 10; i++)
            {
                net.Tick(FRAME);
                Assert.That(Everything(Mark("m2")), Is.EqualTo(calm), "the animation scale at 0: the lit bars stand still in a steady ring");
            }
            CalmMotion.Forced = false;
            voice.Talking.Clear();
            Run(net, 0.35);
            Assert.That(Everything(Mark("m2")), Is.EqualTo(Everything(godot)), "settled: Godot's bars again");
        }

        [Test]
        public void ATeamFrameWithTheVoiceGoingAllocatesNothing()
        {
            var v = new LevelVoice();
            Squad(MATE_ID, v);
            v.Level[MATE_ID] = 0.15;
            v.Level[HudNetRules.ME] = 0.1;
            v.Held = true;
            var canvas = new NullCanvas();
            for (int i = 0; i < 10; i++)
            {
                hud.Team.Tick(FRAME);                      // (the first frames make each player's pulse once)
                hud.Team.DrawOn(canvas);
            }
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                {
                    hud.Team.Tick(FRAME);
                    hud.Team.DrawOn(canvas);
                }
            }, Is.Not.AllocatingGCMemory(), "60 frames of the team list, this phone and a teammate talking: the step, the buzz, the rings");
            v.Muted.Add(MATE_ID);
            hud.Team.Tick(FRAME);
            hud.Team.DrawOn(canvas);
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                {
                    hud.Team.Tick(FRAME);
                    hud.Team.DrawOn(canvas);
                }
            }, Is.Not.AllocatingGCMemory(), "60 frames with the teammate muted: the muted speaker");
            hud.Team.Metrics = new RecordingCanvas(new HalfEm());
            Assert.That(Count(Drawn(hud.Team.DrawOn), "draw_arc"), Is.GreaterThan(0), "(this phone was talking)");
        }

        [Test]
        public void AFrameWithTheVoiceGoingAllocatesNothing()
        {
            HudNet net = OnlineHud();
            voice.Talking.Add(HudNetRules.ME);
            voice.Talking.Add("m2");
            var canvas = new RecordingCanvas(new HalfEm());
            Run(net, 0.2);
            net.DrawOn(canvas);
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                    net.Tick(FRAME);
            }, Is.Not.AllocatingGCMemory(), "60 frames of the online HUD's speaking indicators (the drawing is the canvas's)");
            Assert.That(net.TalkOf("m2").Active && net.TalkOf(HudNetRules.ME).Active, Is.True);
        }

        // ---------------------------------------------------------------- [sp-talk] the voice's channel, the talk's reach

        /// [sp-talk] NetVoice.hub() as the HUD's HubView gives it: the levels, and the voice's channel with the group's
        /// members (IHudVoiceChannel): "group" (the lobby group's voice: its members but this phone), "match" (the match's
        /// talk room) or ""; whether the match's talk reaches everyone (TalkReach: off while a stranger plays).
        sealed class ChannelVoice : IHudVoice, IVoiceLevels, IHudVoiceChannel
        {
            public readonly Dictionary<string, double> Level = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly List<KeyValuePair<string, string>> Group = new List<KeyValuePair<string, string>>();
            public string Ch = "match";
            public bool ToAll = true;
            public readonly List<string> Log = new List<string>();
            public GameState Game;

            public bool PttHeld { get; set; }
            public bool Capturing => true;
            public bool NoInput => false;
            public event Action MicRefused { add { } remove { } }
            public void ToggleSpeaker() { }
            public bool AskMic() => true;
            public void SetMicMode(int m)
            {
                Log.Add("SetMicMode " + GV.Str(m));
                Game.Settings["mic_mode"] = (long)m;
            }
            public void SetSpeakerMode(int m) { }
            public void SetPushToTalk(bool on) { }
            public bool Speaking(string id) => TalkLevel(id) >= TalkPulse.THRESHOLD;
            public double TalkLevel(string id) => Level.TryGetValue(id, out double l) ? l : 0.0;
            public bool TalkHeld => false;
            public bool MutedHere(string id) => false;
            public string VoiceChannel => Ch;
            public void GroupMates(List<KeyValuePair<string, string>> into)
            {
                into.Clear();
                if (Ch == "group")
                    into.AddRange(Group);
            }
            public bool TalkToAll => ToAll;
        }

        ChannelVoice chVoice;

        /// [sp-talk] The online HUD with a ChannelVoice: `multi` a squad (this phone "me", its mate "m2" Ann, an enemy "e1"
        /// Zed), else a 1 vs 1 against "op" (Rex); `mates` the teammates the talk knows.
        HudNet ChannelHud(string ch, bool multi = true, long mates = 1, bool toAll = true)
        {
            chVoice = new ChannelVoice { Ch = ch, ToAll = toAll, Game = game };
            link = new FakeNetLink { VoiceWithLevels = chVoice, Multi = multi, Mates = mates };
            if (multi)
            {
                link.Roster.Add(new GDict { ["id"] = "me", ["name"] = "Me", ["team"] = 0L });
                link.Roster.Add(new GDict { ["id"] = "m2", ["name"] = "Ann", ["team"] = 0L });
                link.Roster.Add(new GDict { ["id"] = "e1", ["name"] = "Zed", ["team"] = 1L });
                if (mates > 0)
                    link.MateIds.Add("m2");
            }
            hud.NetLink = link;
            hud.Bind(new FakeControls(), new FakeArena { OnlineNow = true });
            hud.Net.Metrics = new RecordingCanvas(new HalfEm());
            return hud.Net;
        }

        static List<string> Ids(HudNet net)
        {
            var into = new List<HudNet.ChannelPlayer>();
            net.ChannelPlayers(into);
            return into.Select(p => p.Id + "=" + p.Name).ToList();
        }

        [Test]
        public void OnTheGroupChannelAGroupMatesRowListsAndBuzzes()
        {
            HudNet net = ChannelHud("group");
            link.InSessionNow = false;           // (no match session yet: the group's voice, voice_buttons.gd's "group" branch)
            chVoice.Group.Add(new KeyValuePair<string, string>("g1", "Gia"));
            chVoice.Group.Add(new KeyValuePair<string, string>("g2", "Bo"));
            Assert.That(Ids(net), Is.EqualTo(new[] { "g1=Gia", "g2=Bo" }), "the group's members but this phone, not the session's roster");
            chVoice.Level["g1"] = 0.6;
            Run(net, 0.2);
            Assert.That(net.TalkOf("g1").Active, Is.True, "the group mate talking buzzes");
            Assert.That(net.TalkOf("g2")?.Active ?? false, Is.False);
            Assert.That(Texts(Drawn(net.DrawOn)), Does.Contain("Gia"), "its row under the voice buttons");
            Assert.That(net.TalkOf("m2")?.Active ?? false, Is.False, "(no seat of the match on the GROUP channel)");
        }

        [Test]
        public void OnTheMatchChannelTheMatchsSeatsListAndBuzz()
        {
            HudNet net = ChannelHud("match");
            chVoice.Group.Add(new KeyValuePair<string, string>("g1", "Gia"));
            Assert.That(Ids(net), Is.EqualTo(new[] { "m2=Ann", "e1=Zed" }), "the match's seats but this phone (its talk room's ids)");
            chVoice.Level["m2"] = 0.6;
            Run(net, 0.2);
            Assert.That(net.TalkOf("m2").Active, Is.True);
            Assert.That(Texts(Drawn(net.DrawOn)), Does.Contain("Ann"));
            chVoice.Ch = "";
            Assert.That(Ids(net), Is.Empty, "no channel: nobody (voice_buttons.gd channel_players)");
        }

        [Test]
        public void WhileTalkWithStrangersIsOffTheHudHidesWhatReachesEveryone()
        {
            HudNet net = ChannelHud("match", toAll: false);
            Run(net, FRAME);
            Assert.That(net.TalkToAll(), Is.False);
            Assert.That(net.Channel, Is.EqualTo("team"), "the chat's channel is TEAM: ALL is hidden");
            foreach (string id in new[] { "chat", "mute", "speaker", "mic", "quickchat" })
                Assert.That(net.Shown(id), Is.True, id + ": the teammate hears it");
            net.OpenPanel();
            Assert.That(net.Host.Q<VisualElement>("ChatTabs"), Is.Null, "no TEAM / ALL tabs");
            Assert.That(net.Host.Q<UiLineEdit>("ChatField").PlaceholderText, Is.EqualTo("MESSAGE TO YOUR TEAM"));
            net.SetChannel("all");
            Assert.That(net.Channel, Is.EqualTo("team"), "ALL cannot be picked");
            Assert.That(net.Send("PUSH"), Is.True);
            Assert.That(link.Log, Is.EqualTo(new[] { "SendChat PUSH TEAM" }), "the line goes to the team");
            net.OpenBubble();
            Assert.That(net.Host.Q<UiButton>("BubbleTab_stickers"), Is.Null, "stickers reach everyone: hidden");
            Assert.That(net.Host.Q<UiButton>("BubbleChannel"), Is.Null, "no TEAM / ALL switch");
            Assert.That(net.Host.Q<UiButton>("BubbleQuick_" + GV.Str(HudNetRules.TEAM_BASE)), Is.Not.Null, "the team's phrases");
            net.CloseBubble();
            game.Settings["mic_mode"] = (long)HudNetRules.ALL;
            net.OpenVoicePopup();
            Assert.That(net.Host.Q<UiButton>("Mic_ALL"), Is.Null, "no voice to everyone");
            Assert.That(net.Host.Q<UiButton>("Mic_OFF"), Is.Not.Null);
            Assert.That(net.Host.Q<UiButton>("Mic_GROUP"), Is.Not.Null, "the mic on ALL reaches the teammates as GROUP does");
            net.CloseVoicePopup();

            HudNet duel = ChannelHud("match", multi: false, mates: 0, toAll: false);
            foreach (string id in new[] { "chat", "mute", "speaker", "mic", "talk", "quickchat", "marker" })
                Assert.That(duel.Shown(id), Is.False, id + ": a 1 vs 1 against a stranger has nobody to talk to");

            HudNet open = ChannelHud("match", toAll: true);
            Assert.That(open.TalkToAll(), Is.True);
            open.OpenPanel();
            Assert.That(open.Host.Q<VisualElement>("ChatTabs"), Is.Not.Null, "talk to everyone on: TEAM / ALL as Godot's");
        }
    }
}
