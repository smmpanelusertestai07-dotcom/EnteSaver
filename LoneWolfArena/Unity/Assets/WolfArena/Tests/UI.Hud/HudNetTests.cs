// The HUD's network layer (hud lane): HudNet (hud_net.gd) against a stand-in session and voice (FakeNetLink,
// FakeVoice: what IHudNetLink and IHudVoice say of Game.session and NetVoice.hub()), on a 1280 x 720 HUD with the
// default layout and scripted fingers: nothing offline; online the buttons at their places, their taps (the HUD's
// nearer button still wins), the chat panel, the quick bubble and MIC MODE (the HUD deaf while they are open), the
// feed, the ping chip, the team layer keeping clear of it; hud.gd's online parts (_draw_away, ADD FRIEND), the HUD
// editor's preview (_draw_editor) and CHANGE GUN on an arena that has none.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    /// Game.session as the HUD sees it: its answers set by the test, what is sent logged.
    public sealed class FakeNetLink : IHudNetLink
    {
        public readonly List<string> Log = new List<string>();
        public bool InSessionNow = true;
        public string Me = "me";
        public bool Multi;
        public readonly List<GDict> Roster = new List<GDict>();
        public GDict OpponentNow = new GDict { ["id"] = "op", ["name"] = "Rex" };
        public readonly HashSet<string> MateIds = new HashSet<string>();
        public long Mates;
        public (long Mates, long Takers) LineMates;
        public long Ping = 42;
        public string Tag = "DIRECT";
        public bool RejoiningNow;
        public string Answer = "";
        public readonly List<KeyValuePair<string, Vector3>> Markers = new List<KeyValuePair<string, Vector3>>();
        public readonly HashSet<string> Asked = new HashSet<string>();
        public FakeVoice VoiceNow;
        /// [sp-voice] A voice with the levels (IVoiceLevels, as the HUD's HubView) in VoiceNow's place (null: VoiceNow).
        public IHudVoice VoiceWithLevels;

        public bool InSession => InSessionNow;
        public string MyId => Me;
        public bool SessionMulti => Multi;
        public IReadOnlyList<GDict> SessionRoster => Roster;
        public GDict Opponent => OpponentNow;
        public bool VoiceMate(string id) => MateIds.Contains(id);
        public long VoiceMates() => Mates;
        public (long Mates, long Takers) TeamLineMates() => LineMates;
        public long MatchPing() => Ping;
        public string LinkTag() => Tag;
        public bool Rejoining() => RejoiningNow;
        public event Action<string, string, bool> ChatFrom;
        public event Action<long, string> StickerFrom;
        public void Say(string text, string from, bool teamOnly = false) => ChatFrom?.Invoke(text, from, teamOnly);
        public void Stick(long id, string from) => StickerFrom?.Invoke(id, from);
        public int Listeners => (ChatFrom?.GetInvocationList().Length ?? 0) + (StickerFrom?.GetInvocationList().Length ?? 0);

        public string SendChat(string text, bool teamOnly = false)
        {
            Log.Add("SendChat " + text + (teamOnly ? " TEAM" : ""));
            return Answer;
        }

        public string SendQuick(long id, bool teamOnly = false)
        {
            Log.Add("SendQuick " + GV.Str(id) + (teamOnly ? " TEAM" : ""));
            return Answer;
        }

        public string SendSticker(long id)
        {
            Log.Add("SendSticker " + GV.Str(id));
            return Answer;
        }

        /// Where the last mark was put; what a mark answers where it is not what the rest does (null).
        public Vector3 MarkedAt;
        public string MarkerAnswer;

        public string SendMarker(Vector3 pos)
        {
            Log.Add("SendMarker");
            MarkedAt = pos;
            return MarkerAnswer ?? Answer;
        }

        public void LiveMarkers(List<KeyValuePair<string, Vector3>> into)
        {
            into.Clear();
            into.AddRange(Markers);
        }

        public bool FriendAsked(string id) => Asked.Contains(id);

        public bool RequestFriend(string id)
        {
            Log.Add("RequestFriend " + id);
            Asked.Add(id);
            return true;
        }

        public IHudVoice Voice => VoiceWithLevels ?? VoiceNow;
    }

    /// NetVoice.hub() in small: its modes in the game's settings (as the hub keeps them), what it is asked logged.
    public sealed class FakeVoice : IHudVoice, IHudMicNotes   // [lan21] IHudMicNotes: NetVoice.MicNote
    {
        readonly GameState game;
        public readonly List<string> Log = new List<string>();
        public bool MicAllowed = true;
        public readonly HashSet<string> Talking = new HashSet<string>();

        public FakeVoice(GameState g)
        {
            game = g;
        }

        public bool PttHeld { get; set; }
        public bool Capturing { get; set; }
        public bool NoInput { get; set; }
        public event Action MicRefused;
        public void Refuse() => MicRefused?.Invoke();
        public event Action<string> MicNote;
        public void Note(string text) => MicNote?.Invoke(text);
        public int NoteListeners => MicNote?.GetInvocationList().Length ?? 0;

        public void ToggleSpeaker()
        {
            Log.Add("ToggleSpeaker");
            game.Settings["speaker_mode"] = HudNetRules.SpeakerMode(game) == HudNetRules.OFF ? (long)HudNetRules.ALL : (long)HudNetRules.OFF;
        }

        public Action Asking;                    // [lan21] what the voice says while it is asked (a refusal, a note)

        public bool AskMic()
        {
            Asking?.Invoke();
            return MicAllowed;
        }

        public void SetMicMode(int m)
        {
            Log.Add("SetMicMode " + GV.Str(m));
            game.Settings["mic_mode"] = (long)m;
        }

        public void SetSpeakerMode(int m) => Log.Add("SetSpeakerMode " + GV.Str(m));

        public void SetPushToTalk(bool on)
        {
            Log.Add("SetPushToTalk " + on);
            game.Settings["push_to_talk"] = on;
        }

        public bool Speaking(string id) => Talking.Contains(id);
    }

    public sealed class HudNetTests
    {
        /// Half an em a letter: widths without fonts.
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// The player out of the round, watching `Watching` (IHudPlayerView).
        sealed class WatchingControls : FakeControls, IHudPlayerView
        {
            public IFighterView Watching;
            public IFighterView SpectatingNow() => Watching;
            public GDict KitAtDeath => new GDict();
            public double LastShotTime => -99.0;
            public bool CanSee(Vector3 point) => true;
            public Vector3[] GrenadeArc() => new Vector3[0];
            public Vector3 ArcNormal => Vector3.up;
        }

        /// A remote fighter whose player is away.
        sealed class AwayFighter : IFighterView, IAwayFighterView
        {
            public string Name = "Rex";
            public bool AwayNow = true;
            public Vector3 At;
            public string DisplayName => Name;
            public bool IsPlayer => false;
            public bool Alive => true;
            public float Hp => 200f;
            public int Team => -1;
            public string PlayerId => "p9";
            public Vector3 Position => At;
            public float DrawnYawGodot => 0f;
            public bool Away => AwayNow;
        }

        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        static readonly GVec2 Vs = new GVec2(1280f, 720f);
        const float Frame60 = 1f / 60f;

        ScriptedTouchSource source;
        HUD hud;
        GameState game;
        FakeControls player;
        FakeArena arena;
        FakeNetLink link;
        FakeVoice voice;
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<RenderTexture> textures = new List<RenderTexture>();
        UiFonts fonts;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);          // (the chat panel, the bubble and MIC MODE are UI kit controls)
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            voice = new FakeVoice(game);
            link = new FakeNetLink { VoiceNow = voice };
            hud.NetLink = link;
            player = new FakeControls();
            arena = new FakeArena { OnlineNow = true };
            Bind(player, arena);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            foreach (GameObject go in made)
            {
                Camera cam = go.GetComponent<Camera>();
                if (cam != null)
                    cam.targetTexture = null;
                Object.DestroyImmediate(go);
            }
            made.Clear();
            foreach (RenderTexture rt in textures)
            {
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            textures.Clear();
            HudNetRules.SetMuted("op", false);
            HudLayout.Inset = GVec2.ZERO;
            Services.Reset();
            fonts.Dispose();
        }

        // ------------------------------------------------------------------ helpers

        HudNet Net => hud.Net;

        void Bind(IPlayerControls p, IArenaView a)
        {
            hud.Bind(p, a);
            hud.Net.Metrics = new RecordingCanvas(new HalfEm());
        }

        void Frame(float delta = Frame60)
        {
            hud.PollTouches(Space);
            hud.Process(delta);
        }

        void Down(int finger, Vector2 at) => source.Down(finger, Space.ToScreen(at));
        void Move(int finger, Vector2 to) => source.Move(finger, Space.ToScreen(to));

        void Tap(Vector2 at, int finger = 0)
        {
            Down(finger, at);
            Frame();
            source.Up(finger);
            Frame();
        }

        Vector2 At(string id)
        {
            foreach (HudNet.NetButton b in Net.ButtonCenters())
                if (b.Id == id)
                    return b.C;
            Assert.Fail(id + " is not shown");
            return Vector2.zero;
        }

        List<string> Ids()
        {
            var ids = new List<string>();
            foreach (HudNet.NetButton b in Net.ButtonCenters())
                ids.Add(b.Id);
            return ids;
        }

        Vector2 LayoutCenter(string id)
        {
            GVec2 c = HudLayout.Center((GDict)hud.Layout[id], Vs);
            return new Vector2(c.x, c.y);
        }

        static List<string> Texts(Action<ICanvas2D> draw)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            draw(canvas);
            var texts = new List<string>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string")
                    texts.Add((string)c["text"]);
            return texts;
        }

        /// [lan21] The font size `text` is drawn in now (0: not drawn).
        int SizeOf(string text)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            Net.DrawOn(canvas);
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string" && (string)c["text"] == text)
                    return (int)c["font_size"];
            return 0;
        }

        T Find<T>(string name) where T : VisualElement => Net.Host.Q<T>(name);

        /// A camera rendering 1280 x 720 at the origin, looking along Unity's +z, as the player's.
        Camera MakeCamera()
        {
            var go = new GameObject("HudNetTestsCamera");
            made.Add(go);
            var cam = go.AddComponent<Camera>();
            var rt = new RenderTexture(1280, 720, 16);
            textures.Add(rt);
            cam.targetTexture = rt;
            return cam;
        }

        // ------------------------------------------------------------------ offline, places

        [Test]
        public void OfflineItShowsNothingAndTakesNoFinger()
        {
            Assert.That(link.Listeners, Is.EqualTo(2), "online it takes the session's lines and stickers");
            arena.OnlineNow = false;
            Bind(player, arena);
            Assert.That(Net, Is.Not.Null, "attached to every match (HudNet.attach)");
            Assert.That(link.Listeners, Is.EqualTo(0), "the online layer let go of the session when the HUD was bound again");
            Assert.That(Net.Online, Is.False);
            Assert.That(Net.ButtonCenters(), Is.Empty);
            Assert.That(Net.PingShown(), Is.False);
            Assert.That(Net.PingMs(), Is.EqualTo(-1));
            Assert.That(Net.LinkTag(), Is.EqualTo(""));
            Assert.That(Texts(Net.DrawOn), Is.Empty, "no ping, no buttons, no feed");
            Tap(LayoutCenter("speaker"));
            Assert.That(player.Log, Does.Contain("LookBegin"), "the HUD's finger: the look");
        }

        [Test]
        public void OnlineTheVoiceAndChatButtonsSitAtTheirPlaces()
        {
            Assert.That(Ids(), Is.EqualTo(new[] { "speaker", "mic", "chat", "mute", "quickchat" }), "no TALK without PUSH TO TALK, no MARKER alone");
            Vector2 sp = At("speaker"), mc = At("mic");
            Assert.That(sp, Is.EqualTo(LayoutCenter("speaker")));
            Assert.That(mc, Is.EqualTo(LayoutCenter("mic")));
            Assert.That(At("quickchat"), Is.EqualTo(LayoutCenter("quickchat")));
            float pitchX = HudNet.R * 2.3f + 6f, pitchY = HudNet.R * 2f + 26f;
            Assert.That(At("chat"), Is.EqualTo(new Vector2(Math.Max(sp.x, mc.x) + pitchX, sp.y)), "CHAT right of the voice column");
            Assert.That(At("mute"), Is.EqualTo(new Vector2(Math.Max(sp.x, mc.x) + pitchX, sp.y + pitchY)), "MUTE under CHAT");
            game.Settings["push_to_talk"] = true;
            game.Settings["mic_mode"] = (long)HudNetRules.ALL;
            Assert.That(Ids(), Does.Contain("talk"));
            Assert.That(At("talk"), Is.EqualTo(mc + new Vector2(0f, mc.y > sp.y ? mc.y - sp.y : pitchY)), "TALK under MIC");
            game.Settings["mic_mode"] = (long)HudNetRules.OFF;
            Assert.That(Ids(), Does.Not.Contain("talk"), "no TALK with the mic off");
            link.Mates = 1;
            Assert.That(Ids(), Does.Contain("marker"), "MARKER with a teammate");
            Assert.That(At("marker"), Is.EqualTo(LayoutCenter("marker")));
            game.Settings["chat"] = false;
            Assert.That(Ids(), Is.EqualTo(new[] { "speaker", "mic", "marker" }), "chat off: no CHAT, MUTE, QUICK CHAT");
            link.VoiceNow = null;
            game.Settings["chat"] = true;
            Bind(player, arena);
            Assert.That(Ids(), Does.Not.Contain("speaker").And.Not.Contain("mic"), "no voice: no SPEAKER, no MIC");
        }

        /// This player's gun page has the screen: SPEAKER, MIC and CHAT, which its upper edge would cut, are neither drawn nor pressed; the
        /// ping stays beside the gear. Who waits for the other's pick keeps them all.
        [Test]
        public void UnderTheGunPageOnlyThePingIsLeft()
        {
            int Calls()
            {
                var canvas = new RecordingCanvas(new HalfEm());
                Net.DrawOn(canvas);
                return canvas.Calls.Count;
            }
            arena.PhaseNow = 0;
            Frame();
            int all = Calls();
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            Frame();
            Assert.That(Calls(), Is.EqualTo(all), "the strip hides none");
            hud.CloseWeaponPick();
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, null);
            Frame();
            Rect page = hud.Panels.PickRect();
            var cut = new List<string>();
            foreach (string id in Ids())
                if (At(id).y - HudNet.R < page.y && At(id).y + HudNet.R > page.y)
                    cut.Add(id);
            Assert.That(cut, Is.Not.Empty, "the page's edge does run through some");
            var canvas = new RecordingCanvas(new HalfEm());
            Net.DrawOn(canvas);
            Assert.That(canvas.Calls.Count, Is.InRange(1, all - Ids().Count));
            foreach (CanvasCall c in canvas.Calls)
                if (c.Has("rect") || c.Has("pos"))
                    Assert.That((c.Has("rect") ? ((Rect)c["rect"]).yMax : ((Vector2)c["pos"]).y), Is.LessThan(page.y), "over the page: " + c);
            int asked = voice.Log.Count;
            Tap(At("speaker"));
            Tap(At("chat"));
            Assert.That(voice.Log.Count, Is.EqualTo(asked), "nor pressed");
            Assert.That(Net.Host.childCount, Is.EqualTo(0), "no window of the chat opened");
            hud.CloseWeaponPick();
            Frame();
            Assert.That(Calls(), Is.EqualTo(all), "back with the page's end");
        }

        [Test]
        public void TheButtonsAreLayoutWidgetsDrawnAtTheirSizeWithAFullTouchArea()
        {
            // run_tests.gd _test_hud_net_buttons
            foreach (string id in HudLayout.NET)
            {
                Assert.That(HudLayout.DEFAULTS.Has(id) && HudLayout.LABELS.Has(id), Is.True, id + " is a layout widget with a name");
                Assert.That(HudLayout.ORDER, Does.Not.Contain(id), "listed after the HUD's own");
                Assert.That(HudLayout.Kind(id), Is.EqualTo("button"));
            }
            Assert.That(HudLayout.NET.Count, Is.EqualTo(4));
            HudNet net = hud.AttachNetPreview();             // (the editor's preview: every button, no service)
            GDict lay = hud.Layout;
            var c = new List<HudNet.NetButton>(net.ButtonCenters());
            Assert.That(c.Count, Is.GreaterThanOrEqualTo(6));
            Vector2 mc = Vector2.zero;
            foreach (HudNet.NetButton b in c)
            {
                GDict w = lay.Get(b.Id) as GDict ?? (GDict)lay["speaker"];
                Assert.That(net.Radius(b.Id), Is.EqualTo((float)HudLayout.Radius(w, Vs)).Within(1e-4f), b.Id + " at its layout size");
                Assert.That(net.Reach(b.Id) * 2f, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), b.Id + " with a full touch area");
                Assert.That(net.ButtonAt(b.C + new Vector2(net.Reach(b.Id) - 1f, 0f)), Is.EqualTo(b.Id));
                if (b.Id == "marker")
                    mc = b.C;
            }
            Assert.That(net.Radius("chat"), Is.EqualTo(net.Radius("speaker")));
            var sp = (GDict)lay["speaker"];
            sp["s"] = 0.1;
            sp["o"] = 0.5;
            Assert.That(net.Radius("speaker"), Is.EqualTo((float)(0.05 * HudLayout.Unit(Vs))).Within(1e-4f), "a size set in the HUD editor");
            Assert.That(net.Radius("mute"), Is.EqualTo(net.Radius("speaker")), "CHAT and MUTE follow SPEAKER");
            Assert.That(net.Opacity("chat"), Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(net.Opacity("marker"), Is.EqualTo((float)GV.Float(((GDict)lay["marker"]).Get("o"))).Within(1e-6f));
            // A custom layout with PRONE 23 px beside MARKER (the audit's case): each centre keeps its taps.
            HudLayout.Place((GDict)lay["prone"], new GVec2(mc.x + 23f, mc.y), Vs);
            GVec2 pg = HudLayout.Center((GDict)lay["prone"], Vs);
            var pc = new Vector2(pg.x, pg.y);
            Assert.That(net.ButtonAt(pc), Is.EqualTo("marker"));
            Assert.That(net.Takes(pc), Is.EqualTo(""), "at PRONE's centre PRONE");
            Assert.That(hud.WidgetAt(pc), Is.EqualTo("prone"));
            Assert.That(net.Takes(mc), Is.EqualTo("marker"), "at MARKER's centre MARKER");
            Assert.That(net.Takes(mc - new Vector2(20f, 0f)), Is.EqualTo("marker"));
            hud.MatchOver = true;
            Assert.That(net.Takes(pc), Is.EqualTo("marker"), "with the HUD's controls off the network button keeps its whole circle");
        }

        [Test]
        public void AHudButtonNearerThanTheNetButtonTakesTheTap()
        {
            // A custom layout put SPEAKER right beside JUMP: the nearer centre takes the tap (hud.gd button_distance).
            Vector2 jump = LayoutCenter("jump");
            HudLayout.Place((GDict)hud.Layout["speaker"], new GVec2(jump.x - Net.Reach("speaker") * 0.5f, jump.y), Vs);
            Vector2 sp = At("speaker");
            Assert.That(Vector2.Distance(sp, jump), Is.LessThan(Net.Reach("speaker")));
            Assert.That(Net.ButtonAt(jump), Is.EqualTo("speaker"), "JUMP's centre is in SPEAKER's reach");
            Assert.That(Net.Takes(jump), Is.EqualTo(""), "... but JUMP is nearer");
            Tap(jump);
            Assert.That(player.Log, Does.Contain("DoJump"));
            Assert.That(voice.Log, Is.Empty);
            Tap(sp);
            Assert.That(voice.Log, Is.EqualTo(new[] { "ToggleSpeaker" }), "on SPEAKER's centre SPEAKER wins");
        }

        // ------------------------------------------------------------------ chat

        [Test]
        public void ChatOpensItsPanelAndTheHudTakesNoTapMeanwhile()
        {
            Tap(At("chat"));
            Assert.That(Net.ChatPanel, Is.Not.Null);
            Assert.That(hud.IsProcessingInput(), Is.False, "the panel's buttons and text field get the touches");
            Assert.That(Find<UiButton>("ChatSend"), Is.Not.Null);
            Assert.That(Find<UiLineEdit>("ChatField").PlaceholderText, Is.EqualTo("TYPE A MESSAGE"));
            Assert.That(Find<VisualElement>("ChatTabs"), Is.Null, "a 1 vs 1 has no TEAM / ALL");
            Find<UiButton>("Quick_0").EmitPressed();
            Assert.That(link.Log, Is.EqualTo(new[] { "SendChat " + HudNetRules.QUICK[0] }));
            Assert.That(Net.ChatPanel, Is.Null, "sent: the panel closes");
            Assert.That(hud.IsProcessingInput(), Is.True);
            Assert.That(Net.Feed[Net.Feed.Count - 1].Who, Is.EqualTo("YOU"));
            Assert.That(Net.Feed[Net.Feed.Count - 1].Text, Is.EqualTo(HudNetRules.Clean(HudNetRules.QUICK[0], HudNetRules.MATCH_MAX)));
            Tap(At("chat"));
            link.Answer = "WAIT";
            Find<UiButton>("Quick_1").EmitPressed();
            var notes = new List<string>();
            Net.ChatPanel.Query<Label>().ForEach(l => notes.Add(l.text));
            Assert.That(notes, Does.Contain("ONE MESSAGE EVERY " + GV.Str((long)HudNetRules.RATE_S) + " SECONDS"), "too soon: the panel says why");
            link.Answer = "EMPTY";
            foreach (var (typed, says) in new[] { ("  ", "TYPE A MESSAGE FIRST"), ("\u0928\u092E\u0938\u094D\u0924\u0947", SocialChat.ONLY_LETTERS) })
            {
                Assert.That(Net.Send(typed), Is.False);
                notes.Clear();
                Net.ChatPanel.Query<Label>().ForEach(l => notes.Add(l.text));
                Assert.That(notes, Does.Contain(says));
            }
            Assert.That(Net.ChatPanel, Is.Not.Null);
            var beside = new Vector2(640f, 650f);
            Assert.That(hud.WidgetAt(beside), Is.EqualTo(""));
            Assert.That(Net.PanelRect().Contains(beside), Is.False);
            player.Log.Clear();
            Tap(beside);
            Assert.That(Net.ChatPanel, Is.Null, "a tap beside the panel closes it");
            Assert.That(hud.IsProcessingInput(), Is.True);
            Assert.That(player.Log, Does.Not.Contain("LookBegin"), "that tap was the network layer's");
            Tap(beside);
            Assert.That(player.Log, Does.Contain("LookBegin"), "the next one turns the view again");
        }

        [Test]
        public void MuteHidesTheOthersLinesAndSpeakerTurnsOff()
        {
            link.Say("hi", "op");
            Assert.That(Net.Feed.Count, Is.EqualTo(1));
            Assert.That(Net.Feed[0].Who, Is.EqualTo("Rex"));
            Assert.That(Net.Feed[0].All, Is.False, "a 1 vs 1's line has no ALL tag");
            Tap(At("mute"));
            Assert.That(Net.FeedMuted, Is.True);
            Assert.That(Net.Note, Is.EqualTo("CHAT MUTED"));
            link.Say("again", "op");
            Assert.That(Net.Feed.Count, Is.EqualTo(1), "muted: no line");
            Tap(At("mute"));
            Assert.That(Net.Note, Is.EqualTo("CHAT ON"));
            HudNetRules.SetMuted("op", true);
            link.Say("still", "op");
            Assert.That(Net.Feed.Count, Is.EqualTo(1), "a muted player's lines never show");
            HudNetRules.SetMuted("op", false);
            Tap(At("speaker"));
            Assert.That(voice.Log, Is.EqualTo(new[] { "ToggleSpeaker" }));
            Assert.That(Net.Note, Is.EqualTo("SPEAKER OFF"));
            voice.Refuse();
            Assert.That(Net.Note, Is.EqualTo("MICROPHONE NOT ALLOWED: SEE YOUR PHONE'S SETTINGS"));
        }

        [Test]
        public void ATeammatesLineCarriesItsNumberAndAnEnemysAnAllTag()
        {
            link.Multi = true;
            link.Mates = 1;
            link.MateIds.Add("m2");
            link.Roster.Add(new GDict { ["id"] = "me", ["name"] = "Me", ["team"] = 0L });
            link.Roster.Add(new GDict { ["id"] = "m2", ["name"] = "Ann", ["team"] = 0L });
            link.Roster.Add(new GDict { ["id"] = "e1", ["name"] = "Zed", ["team"] = 1L });
            link.Say("go", "m2", true);
            link.Say("gg", "e1");
            Assert.That(Net.Feed[0].Who, Is.EqualTo("Ann"));
            Assert.That(Net.Feed[0].Num, Is.EqualTo(2), "the teammate's number in the team list");
            Assert.That(Net.Feed[1].Who, Is.EqualTo("Zed"));
            Assert.That(Net.Feed[1].Num, Is.EqualTo(0));
            Assert.That(Net.Feed[1].All, Is.True, "the other team's line is tagged ALL");
            Assert.That(Net.MemberNumber("me"), Is.EqualTo(1));
            Assert.That(Net.MemberNumber("m2"), Is.EqualTo(2));
            Assert.That(Net.MemberNumber("e1"), Is.EqualTo(0));
            Assert.That(Net.Channel, Is.EqualTo("all"));
            link.LineMates = (1, 1);
            Frame();
            Assert.That(Net.Channel, Is.EqualTo("team"), "every teammate takes TEAM lines: TEAM by itself");
            Tap(At("chat"));
            Assert.That(Find<UiButton>("Tab_team"), Is.Not.Null);
            Assert.That(Find<UiLineEdit>("ChatField").PlaceholderText, Is.EqualTo("MESSAGE TO YOUR TEAM"));
            Find<UiButton>("Tab_all").EmitPressed();
            Assert.That(Net.Channel, Is.EqualTo("all"));
            Assert.That(Find<UiLineEdit>("ChatField").PlaceholderText, Is.EqualTo("MESSAGE TO EVERYONE"));
            Find<UiButton>("Tab_team").EmitPressed();
            Find<UiButton>("Quick_2").EmitPressed();
            Assert.That(link.Log, Is.EqualTo(new[] { "SendChat " + HudNetRules.QUICK[2] + " TEAM" }));
            for (int i = 0; i < 4; i++)
                link.Say("line " + GV.Str(i), "m2");
            Assert.That(Net.Feed.Count, Is.EqualTo(HudNet.FEED_LINES), "the feed keeps its last lines");
        }

        [Test]
        public void TalkHoldsTheMicOnlyWhileItIsHeld()
        {
            game.Settings["push_to_talk"] = true;
            game.Settings["mic_mode"] = (long)HudNetRules.ALL;
            Vector2 talk = At("talk");
            Down(0, talk);
            Frame();
            Assert.That(voice.PttHeld, Is.True);
            source.Up(0);
            Frame();
            Assert.That(voice.PttHeld, Is.False, "let go: the mic stops");
            Down(0, talk);
            Frame();
            hud.Visible = false;
            Frame();
            Assert.That(voice.PttHeld, Is.False, "the HUD hidden (pause, results): no hidden talking");
            source.Up(0);
            Frame();
            hud.Visible = true;
            voice.MicAllowed = false;
            Tap(talk);
            Assert.That(voice.PttHeld, Is.False);
            Assert.That(Net.Note, Is.EqualTo("ALLOW THE MICROPHONE TO TALK"));
        }

        [Test]
        public void TheVoicesMicNotesShowUnderTheButtons()
        {
            // [lan21, Unity only] NetVoice.MicNote: a LOCAL match's MIC tap without the permission asks nothing and says so
            Assert.That(voice.NoteListeners, Is.EqualTo(1), "the layer hears the voice's notes");
            voice.Note("ALLOW THE MIC IN THE LOBBY FIRST");
            Assert.That(Net.Note, Is.EqualTo("ALLOW THE MIC IN THE LOBBY FIRST"));
            Assert.That(Texts(Net.DrawOn), Does.Contain("ALLOW THE MIC IN THE LOBBY FIRST"), "drawn under the voice buttons");
            Bind(player, arena);
            Assert.That(voice.NoteListeners, Is.EqualTo(1), "bound again: the old layer let go of the voice's notes");
            arena.OnlineNow = false;
            Bind(player, arena);
            Assert.That(voice.NoteListeners, Is.EqualTo(0), "offline: no note heard");
        }

        [Test]
        public void TheMicsNotesStayLongerInABiggerFont()
        {
            // [lan21, Unity only: VC-RISK-10] Godot's _say shows every note 1.6 s in 15; the microphone's (the refusal,
            // the voice's MicNote: no input, a LOCAL match's, the mic check's) stay 3.5 s in 18, read in a fight
            Assert.That(HudNet.MIC_NOTE_S, Is.InRange(3.0, 4.0));
            Assert.That(HudNet.MIC_NOTE_FONT, Is.GreaterThan(HudNet.NOTE_FONT));
            Tap(At("mute"));
            Assert.That(SizeOf("CHAT MUTED"), Is.EqualTo(15), "a note of the chat: Godot's size");
            Net.Tick(1.5);
            Assert.That(Net.Note, Is.EqualTo("CHAT MUTED"));
            Net.Tick(0.1);
            Assert.That(Net.Note, Is.Empty, "and Godot's 1.6 s");
            const string refused = "MICROPHONE NOT ALLOWED: SEE YOUR PHONE'S SETTINGS";
            voice.Refuse();
            Assert.That(SizeOf(refused), Is.EqualTo(18), "the refusal: bigger");
            Net.Tick(3.4);
            Assert.That(Net.Note, Is.EqualTo(refused), "and still there after 3.4 s");
            Net.Tick(0.2);
            Assert.That(Net.Note, Is.Empty, "gone after 3.5 s");
            voice.Note(HudNetRules.NO_INPUT_NOTE);
            Assert.That(Net.Note, Is.EqualTo("NO MIC INPUT - MIC ACCESS OFF? (QUICK SETTINGS) / A CALL?"));
            Assert.That(SizeOf(HudNetRules.NO_INPUT_NOTE), Is.EqualTo(18), "no input and why: as big");
            Net.Tick(3.4);
            Assert.That(Net.Note, Is.EqualTo(HudNetRules.NO_INPUT_NOTE), "and as long");
            Tap(At("mute"));
            Assert.That(SizeOf("CHAT ON"), Is.EqualTo(15), "a later note of the chat takes its place, in Godot's size");
        }

        [Test]
        public void TalksOwnNoteLeavesTheMicNoteOfItsTap()
        {
            // [lan21, Unity only] set_talk's ALLOW THE MICROPHONE TO TALK came over the note its AskMic made: the
            // refusal's (in Godot too), a LOCAL match's
            game.Settings["push_to_talk"] = true;
            game.Settings["mic_mode"] = (long)HudNetRules.ALL;
            voice.MicAllowed = false;
            voice.Asking = voice.Refuse;
            Tap(At("talk"));
            Assert.That(Net.Note, Is.EqualTo("MICROPHONE NOT ALLOWED: SEE YOUR PHONE'S SETTINGS"), "the refusal stays");
            voice.Asking = () => voice.Note("ALLOW THE MIC IN THE LOBBY FIRST");
            Tap(At("talk"));
            Assert.That(Net.Note, Is.EqualTo("ALLOW THE MIC IN THE LOBBY FIRST"), "a LOCAL match's note stays");
            voice.Asking = null;
            Tap(At("talk"));
            Assert.That(Net.Note, Is.EqualTo("ALLOW THE MICROPHONE TO TALK"), "no note of the voice's: TALK's own");
            Assert.That(voice.PttHeld, Is.False);
        }

        [Test]
        public void NoMicInputMarksTheMicInGodotsWordsAndSize()
        {
            // [lan21] the mark under the mic stays Godot's (its NO_INPUT_NOTE, in 11); why is the voice's note
            voice.Capturing = true;
            Assert.That(SizeOf(HudNetRules.NO_INPUT_MARK), Is.EqualTo(0), "the microphone heard: no mark");
            voice.NoInput = true;
            Assert.That(HudNetRules.NO_INPUT_MARK, Is.EqualTo("NO MIC INPUT"));
            Assert.That(SizeOf(HudNetRules.NO_INPUT_MARK), Is.EqualTo(11), "no input: Godot's mark under the mic");
            Assert.That(Texts(Net.DrawOn), Does.Not.Contain(HudNetRules.NO_INPUT_NOTE), "the long note is not the mark");
        }

        [Test]
        public void MicOpensMicModeWithGroupOnlyWithTeammates()
        {
            Tap(At("mic"));
            Assert.That(Net.VoicePopup, Is.Not.Null);
            Assert.That(hud.IsProcessingInput(), Is.False);
            Assert.That(Find<UiButton>("Mic_OFF"), Is.Not.Null);
            Assert.That(Find<UiButton>("Mic_ALL"), Is.Not.Null);
            Assert.That(Find<UiButton>("Mic_GROUP"), Is.Null, "no GROUP without teammates");
            Assert.That(Find<VisualElement>("Voice_op"), Is.Not.Null, "the opponent's MUTE row");
            Assert.That(Find<UiButton>("PushToTalk").ButtonPressed, Is.False);
            Net.TapBeside();
            Assert.That(Net.VoicePopup, Is.Not.Null, "the rest of the tap that opened it does not close it");
            Net.Tick(0.5);
            Net.TapBeside();
            Assert.That(Net.VoicePopup, Is.Null, "a later tap beside it does");
            Assert.That(hud.IsProcessingInput(), Is.True);
            Tap(At("mic"));
            Find<UiButton>("PushToTalk").EmitPressed();
            Assert.That(voice.Log, Is.EqualTo(new[] { "SetPushToTalk True" }));
            Find<UiButton>("Mic_ALL").EmitPressed();
            Assert.That(voice.Log, Does.Contain("SetMicMode 1"));
            Assert.That(Net.VoicePopup, Is.Null, "a mode picked: closed");
            link.Mates = 1;
            Tap(At("mic"));
            Assert.That(Find<UiButton>("Mic_GROUP"), Is.Not.Null, "GROUP with a teammate");
        }

        [Test]
        public void TheQuickBubbleSendsPhrasesAndStickers()
        {
            Down(5, new Vector2(200f, 560f));
            Frame();
            Tap(At("quickchat"));
            Assert.That(Net.QuickBubble, Is.Not.Null);
            Assert.That(hud.IsProcessingInput() && hud.StickHeld, Is.True, "the stick stays under its thumb");
            Tap(CenterOf("fire_r"));
            Assert.That(player.Log, Does.Contain("SetFiring True"), "and FIRE shoots");
            Assert.That(Net.QuickBubble, Is.Not.Null, "without closing it");
            source.Up(5);
            Frame();
            Assert.That(Find<UiButton>("BubbleChannel"), Is.Null, "no TEAM / ALL alone");
            Find<UiButton>("BubbleQuick_0").EmitPressed();
            Assert.That(link.Log, Is.EqualTo(new[] { "SendQuick 0" }));
            Assert.That(Net.QuickBubble, Is.Null);
            Assert.That(Net.Feed[Net.Feed.Count - 1].Text, Is.EqualTo(HudNetRules.QuickText(0)));
            Tap(At("quickchat"));
            Find<UiButton>("BubbleTab_stickers").EmitPressed();
            Assert.That(Net.BubbleTab, Is.EqualTo("stickers"));
            Find<UiButton>("Sticker_5").EmitPressed();
            Assert.That(link.Log[link.Log.Count - 1], Is.EqualTo("SendSticker 5"));
            Assert.That(Net.Feed[Net.Feed.Count - 1].Stk, Is.EqualTo(5));
            link.Stick(1, "op");
            Assert.That(Net.Feed[Net.Feed.Count - 1].Who, Is.EqualTo("Rex"));
            Assert.That(Net.Feed[Net.Feed.Count - 1].Stk, Is.EqualTo(1));
            Assert.That(Texts(Net.DrawOn), Does.Contain("Rex: "), "a sticker line: the name, then its icon");
            link.Mates = 1;
            Tap(At("quickchat"));
            Find<UiButton>("BubbleTab_quick").EmitPressed();
            Assert.That(Find<UiButton>("BubbleChannel"), Is.Not.Null, "TEAM / ALL with a teammate");
            Assert.That(Find<UiButton>("BubbleQuick_" + GV.Str(HudNetRules.TEAM_BASE)), Is.Not.Null, "the team set first");
            link.Answer = "WAIT";
            Find<UiButton>("BubbleQuick_1").EmitPressed();
            Assert.That(Net.Note, Is.EqualTo("ONE MESSAGE EVERY " + GV.Str((long)HudNetRules.RATE_S) + " SECONDS"));
            Assert.That(Net.QuickBubble, Is.Not.Null);
            hud.Panels.OpenPick(HudKit.PICKABLE, "ar", 14.0, null);
            Frame();
            Assert.That(Net.QuickBubble, Is.Null, "the weapon pick came over it: closed");
            Assert.That(hud.IsProcessingInput(), Is.True);
        }

        [Test]
        public void WithTeamMatesTheCallsOfAFightAreTheBubblesFirstRows()
        {
            Mates();
            link.LineMates = (2, 2);                             // (both take the team's own lines)
            Frame();
            Tap(At("quickchat"));
            var rows = new List<string>();
            foreach (UiButton b in Net.Host.Query<UiButton>().ToList())
                if (b.name != null && b.name.StartsWith("BubbleQuick_", StringComparison.Ordinal))
                {
                    rows.Add(b.text);
                    Assert.That(b.CustomMinimumSize.y, Is.EqualTo(64f), b.text + ": a thumb hits it");
                }
            Assert.That(rows.GetRange(0, 8), Is.EqualTo(new[]
                { "ENEMY HERE", "PUSH NOW", "FALL BACK", "NEED BACKUP", "COVER ME", "ON MY WAY", "HOLD", "THANKS" }));
            Assert.That(rows.Count, Is.EqualTo(HudNetRules.TEAM_QUICK.Count + HudNetRules.QUICK.Count), "every phrase once");
            Assert.That(rows, Is.Unique);
            Find<UiButton>("BubbleQuick_108").EmitPressed();
            Assert.That(link.Log, Is.EqualTo(new[] { "SendQuick 108 TEAM" }));
        }

        // ------------------------------------------------------------------ the calls that go out by themselves (HudNet.Auto.cs)

        FakeTeamFighter meInTeam;
        FakeTeamArena squad;

        /// An online SQUAD in its fight, the player's man in it.
        void Squad(long mates = 1)
        {
            meInTeam = new FakeTeamFighter { Name = "ME", Me = true };
            squad = new FakeTeamArena { TeamSizeNow = 4, OnlineNow = true };
            squad.Blue.Add(meInTeam);
            squad.FightersNow.Add(meInTeam);
            player = new FakeControls { FighterNow = meInTeam };
            link.Mates = mates;
            Bind(player, squad);
            Pass(3.0);
            link.Log.Clear();
        }

        void Pass(double s)
        {
            for (double t = 0.0; t < s - 1e-6; t += 0.05)
                Net.Tick(0.05);
        }

        static readonly string[] Nothing = new string[0];

        /// Knocked himself he calls with CALL (HUD.Down.cs, HudDownTests): none of these besides, and one that waits is dropped for it.
        [Test]
        public void KnockedHimselfHeHasCallAlone()
        {
            Squad();
            Net.SendQuick(104);
            link.Log.Clear();
            hud.KnockBanner("Rex");
            Pass(0.5);
            meInTeam.KnockedNow = true;
            Pass(20.0);
            Assert.That(link.Log, Is.EqualTo(Nothing));
        }

        [Test]
        public void WhoHelpedHimUpIsThanked()
        {
            Squad();
            meInTeam.KnockedNow = true;
            Pass(0.5);
            link.Log.Clear();
            Pass(5.0);
            squad.ReviveNow[meInTeam] = 0.1f;
            Pass(4.5);
            Assert.That(link.Log, Is.EqualTo(Nothing), "somebody is at it: no second call");
            squad.ReviveNow.Clear();
            meInTeam.KnockedNow = false;
            Pass(0.1);
            Assert.That(link.Log, Is.EqualTo(new[] { "SendQuick 108 TEAM" }), "THANKS");
            link.Log.Clear();

            // up again with the next round, or out: nobody to thank
            meInTeam.KnockedNow = true;
            Pass(3.0);
            link.Log.Clear();
            meInTeam.KnockedNow = false;
            Pass(4.0);
            Assert.That(link.Log, Is.EqualTo(Nothing));
            meInTeam.KnockedNow = true;
            Pass(0.1);
            meInTeam.AliveNow = false;
            Pass(4.0);
            Assert.That(link.Log, Is.EqualTo(Nothing), "out before the call was due");
        }

        [Test]
        public void OneDownGoesOutForAKnockOfHis_AtMostOnceInSixSeconds()
        {
            Squad();
            hud.KnockBanner("Rex");
            Pass(0.1);
            Assert.That(link.Log, Is.EqualTo(new[] { "SendQuick 110 TEAM" }));
            Pass(3.0);
            hud.KnockBanner("Leo");
            Pass(5.0);
            Assert.That(link.Log.Count, Is.EqualTo(1), "the second in six seconds is not said, now or later");
            hud.KnockBanner("Leo");
            Pass(0.1);
            Assert.That(link.Log.Count, Is.EqualTo(2));
        }

        [Test]
        public void WhatHeSaysHimselfGoesFirst()
        {
            Squad();
            Assert.That(Net.SendQuick(104), Is.True);
            hud.KnockBanner("Rex");
            Pass(1.9);
            Assert.That(link.Log.Count, Is.EqualTo(1), "2 s after his own call");
            Pass(0.2);
            Assert.That(link.Log[1], Is.EqualTo("SendQuick 110 TEAM"));

            // his next calls keep it from its turn for 3 s: it is dropped
            Pass(6.0);
            link.Log.Clear();
            Net.SendQuick(104);
            hud.KnockBanner("Leo");
            Pass(1.95);
            Net.SendQuick(103);
            Pass(10.0);
            Assert.That(link.Log, Is.EqualTo(new[] { "SendQuick 104", "SendQuick 103" }).Or.EqualTo(new[] { "SendQuick 104 TEAM", "SendQuick 103 TEAM" }));

            // he calls for help faster than it does
            link.Log.Clear();
            meInTeam.KnockedNow = true;
            Pass(0.2);
            Net.SendQuick(100);
            Pass(5.0);
            Assert.That(link.Log.Count, Is.EqualTo(1), "not a second time");

            // the link holds it back: tried again, not in every frame
            Squad();
            link.Answer = "WAIT";
            hud.KnockBanner("Rex");
            Pass(1.0);
            Assert.That(link.Log.Count, Is.InRange(2, 5));
            Assert.That(Net.Note, Is.EqualTo(""), "and no word of it on the screen");
            link.Answer = "";
            Pass(0.3);
            link.Log.Clear();
            Pass(5.0);
            Assert.That(link.Log, Is.EqualTo(Nothing));
        }

        [TestCase(0, true)]
        [TestCase(1, false)]
        public void NothingGoesOutByItselfAlone_OrWithTheSwitchOff(long mates, bool on)
        {
            game.Settings["auto_calls"] = on;
            Squad(mates);
            hud.KnockBanner("Rex");
            Pass(1.0);
            meInTeam.KnockedNow = true;
            Pass(9.0);
            squad.ReviveNow[meInTeam] = 0.9f;
            Pass(0.2);
            squad.ReviveNow.Clear();
            meInTeam.KnockedNow = false;
            Pass(5.0);
            Assert.That(link.Log, Is.EqualTo(Nothing));
        }

        /// The first point of `r` (a 6 px grid) in the hit circle of a network button, or (-1, -1).
        Vector2 PointOnButton(Rect r)
        {
            for (float y = r.y + 6f; y < r.yMax - 5f; y += 6f)
            {
                for (float x = r.x + 6f; x < r.xMax - 5f; x += 6f)
                {
                    if (Net.ButtonAt(new Vector2(x, y)) != "")
                        return new Vector2(x, y);
                }
            }
            return new Vector2(-1f, -1f);
        }

        [Test]
        public void WhatOpensOverTheButtonsKeepsItsTaps()
        {
            // anim_check.gd _check_net_layer_taps with scripted fingers. The chat panel: a tap inside it, on MUTE's
            // circle, is the panel's.
            Tap(At("chat"));
            Vector2 spot = PointOnButton(Net.PanelRect());
            Assert.That(spot.x, Is.GreaterThanOrEqualTo(0f), "a button lies under the open chat panel");
            Tap(spot);
            Assert.That(Net.ChatPanel, Is.Not.Null);
            Assert.That(Net.FeedMuted, Is.False);
            Assert.That(Net.Covered(spot), Is.True, "a tap inside the open chat panel is not the button's under it");
            Net.ClosePanel();
            // MIC MODE: its catcher takes every tap.
            Tap(At("mic"));
            Tap(At("mute"));
            Assert.That(Net.VoicePopup, Is.Not.Null);
            Assert.That(Net.FeedMuted, Is.False, "a tap on MUTE's place while MIC MODE is open is not MUTE's");
            Net.CloseVoicePopup();
            // The quick bubble: its inside is its own; MIC closes it, and with MIC MODE gone the HUD takes touches again.
            Tap(At("quickchat"));
            Tap(Net.BubbleRect().center);
            Assert.That(Net.QuickBubble, Is.Not.Null, "a tap inside the quick bubble keeps it");
            Tap(At("mic"));
            Assert.That(Net.VoicePopup, Is.Not.Null);
            Assert.That(Net.QuickBubble, Is.Null, "MIC closes the bubble");
            Net.Tick(0.45);
            Net.TapBeside();
            Assert.That(Net.VoicePopup, Is.Null);
            Assert.That(hud.IsProcessingInput(), Is.True, "the HUD takes touches again after MIC MODE");
            // The weapon pick lies over the buttons: a tap on QUICK CHAT's place is the pick's.
            var picked = new List<string>();
            hud.Panels.OpenPick(HudKit.PICKABLE, "ar", 30.0, picked.Add);
            Vector2 qc = At("quickchat");
            Assert.That(Net.Covered(qc), Is.True);
            Tap(qc);
            Assert.That(Net.QuickBubble, Is.Null, "the weapon pick's tap");
            hud.Panels.ClosePick();
            // A pick that opens while the chat panel is open closes the panel: the pick takes the taps.
            Net.OpenPanel();
            Assert.That(hud.IsProcessingInput(), Is.False);
            hud.Panels.OpenPick(HudKit.PICKABLE, "ar", 30.0, picked.Add);
            Frame();
            Assert.That(Net.ChatPanel, Is.Null);
            Assert.That(hud.IsProcessingInput(), Is.True);
            hud.Panels.ClosePick();
        }

        // ------------------------------------------------------------------ drawing

        [Test]
        public void TheFeedShowsUnderTheScoreBarAndGoes()
        {
            Net.AddLine("YOU", "hello there", true);
            List<string> texts = Texts(Net.DrawOn);
            Assert.That(texts, Does.Contain("YOU: ").And.Contain("hello there"));
            Net.Tick(HudNet.FEED_S + 0.1);
            texts = Texts(Net.DrawOn);
            Assert.That(texts, Does.Not.Contain("hello there"), "after FEED_S the line is gone");
            var lines = new List<string>();
            HudNet.WrapWords(null, "aaa bbb ccc", 16, 60.0, lines);
            Assert.That(lines, Is.EqualTo(new[] { "aaa bbb", "ccc" }), "wrapped to the width (half an em a letter)");
            HudNet.WrapWords(null, "", 16, 60.0, lines);
            Assert.That(lines, Is.EqualTo(new[] { "" }));
            // net_feature_check.gd's wrap_words
            var m = new RecordingCanvas(new HalfEm());
            HudNet.WrapWords(m, "ONE TWO THREE FOUR", 16, HudDraw.TextWidth(m, "THREE FOUR", 16, "semi") + 1.0, lines);
            Assert.That(lines, Is.EqualTo(new[] { "ONE TWO", "THREE FOUR" }));
            HudNet.WrapWords(null, "aaa bbbbbbbbbbb c", 16, 60.0, lines);
            Assert.That(lines, Is.EqualTo(new[] { "aaa", "bbbbbbb", "bbbb c" }), "a word longer than a line goes on in the next");
        }

        [Test]
        public void ThePingAndItsTagShowBesideTheGear()
        {
            List<string> texts = Texts(Net.DrawOn);
            Assert.That(texts, Does.Contain("42").And.Contain("DIRECT"));
            link.Ping = -1;
            link.Tag = "RELAY";
            texts = Texts(Net.DrawOn);
            Assert.That(texts, Does.Contain("--").And.Contain("RELAY"), "not measured yet: grey --");
            WolfArena.Save.PingChip chip = Net.PingBox();
            Assert.That(chip.Shown, Is.True, "the default gear sits on the left");
            Assert.That(R(chip.Rect).Overlaps(hud.ScoreRect()), Is.False, "clear of the score bar");
        }

        [Test]
        public void MarkersAndAwayPlayersAreNamedOnScreen()
        {
            Camera cam = MakeCamera();
            player.CameraNow = cam;
            Bind(player, arena);
            link.Markers.Add(new KeyValuePair<string, Vector3>("me", new Vector3(0f, 0f, 10f)));
            Assert.That(Texts(Net.DrawOn), Does.Contain("10 M"), "the marker with its distance");
            var front = new AwayFighter { Name = "Rex", At = new Vector3(0f, 0f, 12f) };
            var behind = new AwayFighter { Name = "Ann", At = new Vector3(0f, 0f, -12f) };
            arena.FightersNow.Add(front);
            arena.FightersNow.Add(behind);
            link.RejoiningNow = true;
            List<string> texts = Texts(hud.DrawOn);
            Assert.That(texts, Does.Contain("Rex RECONNECTING...").And.Contain("Ann RECONNECTING..."));
            Assert.That(texts, Does.Contain("RECONNECTING..."), "this phone rejoining");
            front.AwayNow = false;
            link.RejoiningNow = false;
            texts = Texts(hud.DrawOn);
            Assert.That(texts, Does.Not.Contain("Rex RECONNECTING...").And.Not.Contain("RECONNECTING..."));
        }

        Vector2 CenterOf(string id)
        {
            GVec2 c = HudLayout.Center((GDict)hud.Layout[id], Vs);
            return new Vector2(c.x, c.y);
        }

        void Mates()
        {
            link.Mates = 2;
            link.MateIds.Add("m2");
            Bind(player, arena);
            Frame();
            link.Log.Clear();
        }

        /// QUICK CHAT pushed to one side says that side's phrase to the team at once, without a panel; a small push is a tap.
        [TestCase(0f, -31f, "SendQuick 101 TEAM")]
        [TestCase(31f, 4f, "SendQuick 107 TEAM")]
        [TestCase(-3f, 31f, "SendQuick 103 TEAM")]
        [TestCase(-31f, 0f, "SendQuick 100 TEAM")]
        [TestCase(20f, 20f, "")]
        public void QuickChatPushedToOneSideCallsTheTeam(float x, float y, string sent)
        {
            Mates();
            Vector2 at = At("quickchat");
            Down(3, at);
            Frame();
            Move(3, at + new Vector2(x, y));
            Frame();
            Assert.That(link.Log, Is.EqualTo(sent == "" ? new string[0] : new[] { sent }), "as soon as it is 40 of 960 away");
            Move(3, at + new Vector2(x, y) * 1.4f);
            if (sent != "")
                Frame();
            source.Up(3);
            Frame();
            if (sent == "")
                return;
            Assert.That(link.Log.Count, Is.EqualTo(1), "once");
            Assert.That(Net.QuickBubble, Is.Null);
        }

        /// Under the thumb a button of the chat is yellow, for as long as the thumb stays. (TALK is on meanwhile, and what is on is yellow
        /// as well: Tools/ported_from/look.txt, THE MATCH SCREEN'S MARKS.)
        [TestCase("marker")]
        [TestCase("talk")]
        public void AButtonOfTheChatIsYellowUnderTheThumb(string id)
        {
            Mates();
            game.Settings["push_to_talk"] = true;
            game.Settings["mic_mode"] = (long)HudNetRules.ALL;
            Vector2 at = At(id);
            bool Yellow()
            {
                var canvas = new RecordingCanvas(new HalfEm());
                Net.DrawOn(canvas);
                return canvas.Calls.Exists(k => (k.Op == "draw_circle" && ((Vector2)k["position"] - at).magnitude < Net.Radius(id)
                    || k.Op == "draw_arc" && ((Vector2)k["center"] - at).magnitude < Net.Radius(id)) && Mathf.Abs(((Color)k["color"]).b - HudDraw.ON_INK.b) < 0.001f);
            }
            Assert.That(Yellow(), Is.False);
            Down(3, at);
            Frame();
            Assert.That(Yellow(), Is.True, "at once");
            for (int i = 0; i < 30; i++)
                Frame();
            Assert.That(Yellow(), Is.True, "held");
            source.Up(3);
            for (int i = 0; i < 15; i++)
                Frame();
            Assert.That(Yellow(), Is.False, "let go");
        }

        [Test]
        public void TheFourCallsStandRoundQuickChatWhileItIsHeld()
        {
            Mates();
            Assert.That(Texts(Net.DrawOn), Does.Not.Contain("PUSH NOW"));
            Down(3, At("quickchat"));
            Frame();
            Assert.That(Texts(Net.DrawOn), Does.Not.Contain("PUSH NOW"), "a short tap does not show them");
            Assert.That(DiscsAt(At("marker")), Is.GreaterThan(0));
            Net.Tick(0.2);
            Assert.That(DiscsAt(At("marker")), Is.EqualTo(0), "MARKER is away for the word that stands on its place");
            Assert.That(Texts(Net.DrawOn), Does.Contain("ENEMY HERE").And.Contain("PUSH NOW").And.Contain("FALL BACK").And.Contain("NEED BACKUP"));
            source.Up(3);
            Frame();
            Assert.That(Net.QuickBubble, Is.Not.Null, "let go without a push: the panel");
            Assert.That(Texts(Net.DrawOn), Does.Not.Contain("PUSH NOW"));
            Assert.That(DiscsAt(At("marker")), Is.GreaterThan(0), "back again");
        }

        /// How many discs are drawn round `c` now.
        int DiscsAt(Vector2 c)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            Net.DrawOn(canvas);
            int n = 0;
            foreach (CanvasCall k in canvas.Calls)
                if (k.Op == "draw_circle" && ((Vector2)k["position"] - c).magnitude < 0.5f)
                    n++;
            return n;
        }

        sealed class Seer : FakeControls, IHudPlayerView
        {
            public bool Wall;
            public IFighterView SpectatingNow() => null;
            public GDict KitAtDeath => new GDict();
            public bool CanSee(Vector3 point) => !Wall;
            public double LastShotTime => -99.0;
            public Vector3[] GrenadeArc() => new Vector3[0];
            public Vector3 ArcNormal => Vector3.up;
        }

        /// MARKER on an enemy marks him, and says ENEMY HERE with it; behind a wall he is not marked, and somebody else's mark with the
        /// phrase within a second is an enemy's too: gone after 8 seconds, where a place's mark stays.
        [Test]
        public void MarkerOnAnEnemyMarksHim()
        {
            var me = new Seer { FighterNow = new FakeFighter { Name = "Me" } };
            Camera cam = MakeCamera();
            cam.transform.position = new Vector3(0f, 1.5f, -3f);
            me.CameraNow = cam;
            var foe = new FakeFighter { Name = "Rex", At = new Vector3(0.6f, 0f, 20f) };
            arena.FightersNow.Add(foe);
            player = me;
            Mates();
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(Net.FoeInSight(), Is.SameAs(foe), "a little beside the crosshair");
            Net.PlaceMarker();
            Assert.That(link.Log, Is.EqualTo(new[] { "SendMarker", "SendQuick 101 TEAM" }), "two messages that exist already");
            link.Markers.Add(new KeyValuePair<string, Vector3>("me", link.MarkedAt));
            Frame();
            Assert.That(Net.Marks, Is.EqualTo(1));
            Assert.That(Net.Mark(0, out Vector3 at, out Color col), Is.EqualTo(1.0));
            Assert.That(at, Is.EqualTo(foe.At));
            Assert.That(col, Is.EqualTo(UiKit.DANGER));
            Net.Tick(8.1);
            Assert.That(Net.Mark(0, out _, out _), Is.EqualTo(0.0), "he is long gone from there");
            // he is not: marked again where he lies, twice
            for (int i = 0; i < 2; i++)
            {
                Net.PlaceMarker();
                link.Markers[0] = new KeyValuePair<string, Vector3>("me", link.MarkedAt);
                Frame();
                Assert.That(Net.Mark(0, out at, out col), Is.EqualTo(1.0), "the same place, marked again");
                Assert.That(Vector3.Distance(at, foe.At), Is.LessThan(0.03f));
                Net.Tick(8.1);
                Assert.That(Net.Mark(0, out _, out _), Is.EqualTo(0.0));
            }
            // a mate's: the phrase first, then the mark; another's mark alone is a place's
            link.Say(HudNetRules.QuickText(HudNet.ENEMY_HERE), "m2", true);
            link.Markers.Clear();
            link.Markers.Add(new KeyValuePair<string, Vector3>("m2", new Vector3(4f, 0f, 9f)));
            link.Markers.Add(new KeyValuePair<string, Vector3>("m3", new Vector3(-4f, 0f, 9f)));
            Net.Tick(0.4);
            Net.Mark(0, out _, out Color his);
            Net.Mark(1, out _, out Color place);
            Assert.That(his, Is.EqualTo(UiKit.DANGER));
            Assert.That(place, Is.Not.EqualTo(UiKit.DANGER));
            // both limits: the marker's wait sends nothing
            link.Log.Clear();
            link.Answer = "WAIT";
            Net.PlaceMarker();
            Assert.That(link.Log, Is.EqualTo(new[] { "SendMarker" }));
            link.Answer = "";
            me.Wall = true;
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(Net.FoeInSight(), Is.Null, "behind a wall");
            me.Wall = false;
            foe.At = new Vector3(9f, 0f, 20f);
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(Net.FoeInSight(), Is.Null, "far beside it");
        }

        [Test]
        public void AddFriendOnTheSpectatingCardSendsTheRequest()
        {
            var me = new WatchingControls { AliveNow = false };
            var foe = new FakeFighter();
            me.Watching = foe;
            arena.Watched = f => f == foe ? "p9" : "";
            Bind(me, arena);
            Assert.That(hud.SpectateFriendState(foe), Is.EqualTo("add"));
            Assert.That(Texts(hud.DrawOn), Does.Contain("ADD FRIEND"));
            Rect br = hud.SpectateFriendRect;
            Assert.That(br.width, Is.GreaterThan(0f));
            Tap(br.center);
            Assert.That(link.Log, Is.EqualTo(new[] { "RequestFriend p9" }));
            Assert.That(hud.SpectateFriendState(foe), Is.EqualTo("sent"));
            Assert.That(Texts(hud.DrawOn), Does.Contain("REQUEST SENT"));
            Assert.That(hud.SpectateFriendRect.width, Is.EqualTo(0f), "sent: no button to tap");
            arena.Watched = null;
            Assert.That(hud.SpectateFriendState(foe), Is.EqualTo(""), "a bot: no button");
        }

        [Test]
        public void TheTeamLayerKeepsClearOfTheNetButtons()
        {
            var team = new FakeTeamArena { TeamSizeNow = 2, OnlineNow = true };
            var mine = new FakeTeamFighter { Name = "ME", Me = true };
            team.Blue.Add(mine);
            team.Blue.Add(new FakeTeamFighter { Name = "ANN" });
            team.Orange.Add(new FakeTeamFighter { Name = "ZED", TeamNow = 1 });
            team.Orange.Add(new FakeTeamFighter { Name = "BOB", TeamNow = 1 });
            link.Mates = 1;
            Bind(new FakeKitControls { FighterNow = mine }, team);
            IReadOnlyList<HudNet.NetButton> cs = Net.ButtonCenters();
            Assert.That(cs.Count, Is.EqualTo(6), "SPEAKER, MIC, CHAT, MUTE, QUICK CHAT, MARKER");
            var buttons = new List<Rect>();
            foreach (HudNet.NetButton b in cs)
                buttons.Add(new Rect(b.C - new Vector2(HudNet.R, HudNet.R) * 1.15f, new Vector2(HudNet.R * 2.3f, HudNet.R * 2.3f + 22f)));
            IReadOnlyList<Rect> blocked = hud.Team.BlockedRects();
            foreach (Rect r in buttons)
                Assert.That(blocked, Does.Contain(r), "each network button is kept clear");
            Rect list = hud.Team.PanelRect();
            foreach (Rect r in buttons)
                Assert.That(list.Overlaps(r), Is.False, "the team list is on no network button");
            Tap(At("chat"));
            Assert.That(Net.ChatPanel, Is.Not.Null, "asked before the team layer and the HUD");
        }

        [Test]
        public void TheEditorDrawsItsPreviewWithTheLabels()
        {
            HUD ed = HUD.Create(null, new ScriptedTouchSource(), false);
            try
            {
                ed.Size = new Vector2(1280f, 720f);
                ed.Game = game;
                ed.ReloadLayout();
                ed.EditorMode = true;
                HudNet preview = ed.AttachNetPreview();
                Assert.That(preview.Preview, Is.True);
                Assert.That(preview.ButtonCenters().Count, Is.EqualTo(6), "every network button but TALK at its place");
                List<string> texts = Texts(ed.DrawOn);
                Assert.That(texts, Does.Contain("MENU").And.Contain("CHANGE GUN").And.Contain("PLAYER  "), "the gear's short label, CHANGE GUN, the sample feed");
                Assert.That(texts, Does.Not.Contain("SPEAKER"), "the network buttons' names only once picked up");
                ed.SelectedId = "speaker";
                Assert.That(Texts(ed.DrawOn), Does.Contain("SPEAKER"));
                Assert.That(Texts(preview.DrawOn), Does.Contain("--"), "the preview's grey ping");
                var c = new TouchClaim();
                Assert.That(preview.TouchDown(0, preview.ButtonCenters()[0].C, ref c), Is.False, "the preview takes no finger");
            }
            finally
            {
                Object.DestroyImmediate(ed.gameObject);
            }
        }

        [Test]
        public void ChangeGunGoesWhereTheArenaHasNone()
        {
            arena.PracticeNow = true;
            arena.RepickUnsupported = true;
            Vector2 rc = LayoutCenter("repick");
            Assert.That(hud.WidgetAt(rc), Is.EqualTo("repick"));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("CHANGE GUN is not supported"));
            Assert.DoesNotThrow(() => Tap(rc));
            Assert.That(hud.WidgetAt(rc), Is.Not.EqualTo("repick"), "the button is gone from then on");
        }

        static Rect R(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);
    }
}
