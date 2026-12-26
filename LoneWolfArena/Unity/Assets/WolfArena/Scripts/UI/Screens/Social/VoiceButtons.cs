// Social lane: the voice controls of the lobby, ported from scripts/voice_buttons.gd (NetVoice is net_voice.gd's port):
//  - the lobby's pill (LobbyPill, "VoicePill"): a small dark pill [mic | speaker] where the lobby says (SocialEnv.PillPlace:
//    in the group's line-up beside the player's name plate, alone at the left over the chat strip), else under the
//    player's character (SocialEnv.HeroScreenPoint); hidden with the wardrobe or PROFILE open, and while there is nobody to
//    talk to (no lobby group, no custom room). A mic tap opens MIC MODE:
//    OFF / ALL / GROUP and a PUSH TO TALK tick box (unticked by default); a speaker tap opens OFF / ALL / GROUP. The chosen
//    item is yellow, a tap outside closes the popup. Under the modes: the players of the voice channel, each with a MUTE
//    switch (kept until it is lifted; a blocked player is always muted) and a speaking mark. With PUSH TO TALK and the mic on
//    in a lobby group or custom room (NetVoice's channel "group"), TALK beside the pill (LobbyTalk): the mic sends only
//    while it is held; let go when it hides (the pill hidden, the mode changed, the group gone) or the lobby goes.
//  - the icons (DrawMic, DrawSpeaker: ours, outline mic and speaker, a red slash when OFF, a small people mark for GROUP)
//    and the speaking mark (SpeakingMark), which the room page's seats (PlayerBanner) show too.
// The match's buttons and their popup are the HUD's (HudNet), MIC TEST is SETTINGS' (SettingsPanel). What is read and
// changed of the voice goes through VoiceButtons.Voice (IVoiceLink: NetVoice.Hub and the game's settings; tests a fake).
// Node names: VoicePill (LobbyTalk), VoicePopup (MicModeBox | SpeakerBox: Mic_<MODE> / Speaker_<MODE>, PushToTalk,
// Voice_<id8> with Mute).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The voice (net_voice.gd) as the lobby's pill, its popup and the speaking marks use it.</summary>
    public interface IVoiceLink
    {
        /// <summary>NetVoice.mic_mode() / speaker_mode(): OFF, ALL or GROUP; push_to_talk().</summary>
        int MicMode();
        int SpeakerMode();
        bool PushToTalk();
        void SetMicMode(int m);
        void SetSpeakerMode(int m);
        void SetPushToTalk(bool on);

        /// <summary>hub.ask_mic(): true when the microphone may run now (else it is asked for; refused: MicRefused).</summary>
        bool AskMic();

        /// <summary>hub.ptt_held: PUSH TO TALK's TALK is held.</summary>
        bool PttHeld { get; set; }

        /// <summary>NetVoice.channel(): "group" (the lobby group or custom room with someone else in it) or "".</summary>
        string Channel();
        bool IsMuted(string id);
        void SetMuted(string id, bool on);

        /// <summary>NetVoice.speaking(id): heard within SPEAKING_MS (NetVoice.ME: this phone's own voice going out).</summary>
        bool Speaking(string id);

        event Action Changed;
        event Action MicRefused;
    }

    /// <summary>IVoiceLink over the app's NetVoice.Hub (made by its Net step) and, without one, the game's settings.
    /// [sp-voice] IVoiceLevels too: the speaking indicators' levels (NetVoice.TalkLevel, TalkHeld, MutedThisSession).</summary>
    public sealed class HubVoice : IVoiceLink, IVoiceLevels
    {
        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        public int MicMode() => NetVoice.Hub != null ? NetVoice.Hub.MicMode() : Game != null ? NetVoice.MicMode(Game) : NetVoice.OFF;
        public int SpeakerMode() => NetVoice.Hub != null ? NetVoice.Hub.SpeakerMode() : Game != null ? NetVoice.SpeakerMode(Game) : NetVoice.ALL;
        public bool PushToTalk() => NetVoice.Hub != null ? NetVoice.Hub.PushToTalk() : Game != null && NetVoice.PushToTalk(Game);

        public void SetMicMode(int m)
        {
            if (NetVoice.Hub != null)
                NetVoice.Hub.SetMicMode(m);
            else
                Save("mic_mode", (long)Math.Min(Math.Max(m, NetVoice.OFF), NetVoice.GROUP));
        }

        public void SetSpeakerMode(int m)
        {
            if (NetVoice.Hub != null)
                NetVoice.Hub.SetSpeakerMode(m);
            else
                Save("speaker_mode", (long)Math.Min(Math.Max(m, NetVoice.OFF), NetVoice.GROUP));
        }

        public void SetPushToTalk(bool on)
        {
            if (NetVoice.Hub != null)
                NetVoice.Hub.SetPushToTalk(on);
            else
                Save("push_to_talk", on);
        }

        static void Save(string key, object v)
        {
            GameState g = Game;
            if (g == null)
                return;
            g.Settings[key] = v;
            g.SaveSettings();
        }

        public bool AskMic() => NetVoice.Hub != null && NetVoice.Hub.AskMic();

        public bool PttHeld
        {
            get => NetVoice.Hub != null && NetVoice.Hub.PttHeld;
            set
            {
                if (NetVoice.Hub != null)
                    NetVoice.Hub.PttHeld = value;
            }
        }

        public string Channel() => NetVoice.Hub != null ? NetVoice.Hub.Channel() : "";
        public bool IsMuted(string id) => Game != null && NetVoice.IsMuted(id, Game);
        public void SetMuted(string id, bool on) => NetVoice.SetMuted(id, on);
        public bool Speaking(string id) => NetVoice.Speaking(id);

        public double TalkLevel(string id) => NetVoice.Hub != null ? NetVoice.Hub.TalkLevel(id) : 0.0;
        public bool TalkHeld => NetVoice.Hub != null && NetVoice.Hub.TalkHeld;
        public bool MutedHere(string id) => NetVoice.MutedThisSession(id);

        public event Action Changed
        {
            add { if (NetVoice.Hub != null) NetVoice.Hub.Changed += value; }
            remove { if (NetVoice.Hub != null) NetVoice.Hub.Changed -= value; }
        }

        public event Action MicRefused
        {
            add { if (NetVoice.Hub != null) NetVoice.Hub.MicRefused += value; }
            remove { if (NetVoice.Hub != null) NetVoice.Hub.MicRefused -= value; }
        }
    }

    /// <summary>The lobby's voice pill [mic | speaker] with TALK, its popup, the icons and the speaking mark.</summary>
    public sealed class VoiceButtons : VisualElement
    {
        public static readonly Vector2 PILL = new Vector2(112f, 44f);
        public const float LIFT = 0.12f;                  // the pill's height over the character's feet (model units: the lobby's HeroScreenPoint)
        public static readonly Vector2 ITEM = new Vector2(78f, 70f);
        public static readonly Vector2 TALK = new Vector2(84f, 44f);    // the lobby's TALK beside the pill (PUSH TO TALK)
        /// <summary>How long the pill takes to come and to go (s).</summary>
        public const double FADE_S = 0.15;
        public const int OPEN_GRACE_MS = 300;             // a popup ignores the rest of the tap that opened it (phones send a tap twice)

        static readonly string[] FONT_STATES = { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" };
        static readonly List<Vector2> outline = new List<Vector2>(40);   // RoundOutline's scratch (the UI runs on one thread)

        static IVoiceLink voice;

        /// <summary>The voice the pill, the popup and the marks read (HubVoice unless a test set another).</summary>
        public static IVoiceLink Voice
        {
            get => voice ??= new HubVoice();
            set => voice = value;
        }

        readonly SocialLobby s;
        readonly Canvas2D art;
        readonly List<Vector2> speakerPoly = new List<Vector2> { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };
        readonly StyleBox[] talkBoxes = new StyleBox[UiButton.STYLE_NAMES.Length];
        readonly StyleBox[] talkHeldBoxes = new StyleBox[UiButton.STYLE_NAMES.Length];
        readonly Color[] talkFont = new Color[FONT_STATES.Length];
        bool talking;                                   // this pill's TALK holds the hub's ptt_held
        double noteT;
        bool listening;
        bool tinted;
        int drawnMic = -1, drawnSpeaker = -1;
        bool drawnSpeaking;
        readonly TalkPulse talk = new TalkPulse();     // [sp-voice] the own mic's speaking indicator (TalkLook)
        bool drawnTalk;

        /// <summary>Why the mic went OFF (Android refused it), shown under the pill.</summary>
        public string NoteText { get; private set; } = "";

        /// <summary>The note's time left (s).</summary>
        public double NoteLeft => noteT;

        /// <summary>TALK (PUSH TO TALK in a group or room), held = the mic sends.</summary>
        public UiButton Talk { get; }

        /// <summary>This pill's TALK holds the hub's ptt_held.</summary>
        public bool Talking => talking;

        /// <summary>The open popup's full-screen catcher (null: none).</summary>
        public VisualElement Popup { get; private set; }

        VoiceButtons(SocialLobby owner)
        {
            s = owner;
            name = "VoicePill";
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.width = PILL.x;
            style.height = PILL.y;
            pickingMode = PickingMode.Position;       // MOUSE_FILTER_STOP
            // _draw: the dark pill (the game's StyleBoxFlat), then its divider and icons over it
            var box = new UiPanel { name = "VoicePillBox", pickingMode = PickingMode.Ignore };
            box.Panel = UiKit.Box(UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.7f), 22, 1, UiColor.WithAlpha(UiKit.LINE, 0.16f), 0f);
            box.style.position = Position.Absolute;
            box.style.left = 0f;
            box.style.top = 0f;
            box.style.width = PILL.x;
            box.style.height = PILL.y;
            Add(box);
            art = new Canvas2D { name = "VoicePillArt" };
            art.Draw += DrawPill;
            Add(art);
            Talk = UiKit.Button("TALK", 17, "dark", TALK);
            Talk.name = "LobbyTalk";
            Talk.focusable = false;
            Talk.style.position = Position.Absolute;
            Talk.style.left = PILL.x + 6f;
            Talk.style.top = 0f;
            Talk.style.width = TALK.x;
            Talk.style.height = TALK.y;
            UiLayout.SetVisible(Talk, false);
            Talk.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0)
                    SetTalk(true);          // button_down
            }, TrickleDown.TrickleDown);
            Talk.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == 0)
                    SetTalk(false);         // button_up
            }, TrickleDown.TrickleDown);
            Talk.RegisterCallback<PointerCancelEvent>(_ => SetTalk(false), TrickleDown.TrickleDown);
            Add(Talk);
            // talk.modulate = ACCENT while held: its boxes and text through the accent, made once
            for (int i = 0; i < UiButton.STYLE_NAMES.Length; i++)
            {
                StyleBox b = Talk.GetThemeStylebox(UiButton.STYLE_NAMES[i]);
                talkBoxes[i] = b;
                if (b is StyleBoxFlat f)
                {
                    var m = (StyleBoxFlat)f.Duplicate();
                    m.BgColor = f.BgColor * UiKit.ONLINE;
                    m.BorderColor = f.BorderColor * UiKit.ONLINE;
                    talkHeldBoxes[i] = m;
                }
                else
                {
                    talkHeldBoxes[i] = b;
                }
            }
            for (int i = 0; i < FONT_STATES.Length; i++)
                talkFont[i] = Talk.GetThemeColor(FONT_STATES[i]);
            RegisterCallback<PointerDownEvent>(OnPillDown);
        }

        /// <summary>lobby_pill: the lobby's pill, added over the lobby's UI (`root`).</summary>
        public static VoiceButtons LobbyPill(SocialLobby owner, VisualElement root)
        {
            var v = new VoiceButtons(owner);
            root.Add(v);
            v.listening = true;
            Voice.Changed += v.OnVoiceChanged;
            Voice.MicRefused += v.OnMicRefused;
            return v;
        }

        /// <summary>_exit_tree: TALK let go (no talking on behind it), the popup and the hub's links go.</summary>
        public void Drop()
        {
            if (talking)
                SetTalk(false);
            ClosePopup();
            if (listening)
            {
                listening = false;
                Voice.Changed -= OnVoiceChanged;
                Voice.MicRefused -= OnMicRefused;
            }
            RemoveFromHierarchy();
        }

        void OnVoiceChanged() => art.QueueRedraw();

        /// <summary>talk_wanted: TALK shows with PUSH TO TALK and the mic on, in a lobby group or custom room.</summary>
        public static bool TalkWanted() =>
            Voice.PushToTalk() && Voice.MicMode() != NetVoice.OFF && Voice.Channel() == "group";

        /// <summary>Whether the pill is wanted: somebody is there to talk to (a lobby group or a custom room), or the note that the
        /// microphone was refused still runs. A player alone has nothing to do with it (not as in Godot).</summary>
        bool Wanted() => noteT > 0.0 || !string.IsNullOrEmpty(Voice.Channel());

        double seen, drawnSeen = 1.0;       // how much of the pill is there (0 .. 1)

        /// <summary>_set_talk: TALK held (on) or let go.</summary>
        public void SetTalk(bool on)
        {
            if (on && !Voice.AskMic())
                return;                       // (refused: mic_refused puts the note under the pill)
            if (on || talking)
                Voice.PttHeld = on;
            talking = on;
            art.QueueRedraw();
        }

        /// <summary>_on_mic_refused: the note under the pill for 6 s.</summary>
        void OnMicRefused()
        {
            NoteText = NetVoice.REFUSED_NOTE;
            noteT = 6.0;
            art.QueueRedraw();
        }

        /// <summary>_process: the pill under the hero (or where the lobby says), kept on screen over the bottom bar; hidden
        /// with the wardrobe or PROFILE open; TALK shows when wanted and lets go when it hides.</summary>
        public void Process(double delta)
        {
            bool noting = noteT > 0.0;
            noteT = Math.Max(noteT - delta, 0.0);
            Vector2? hero = s.Env.HeroScreenPoint?.Invoke();       // (null: no hero, or behind the camera)
            bool on = hero.HasValue && !(s.Env.WardrobeOpen != null && s.Env.WardrobeOpen());
            if (s.Profile.Layer != null)
                on = false;
            bool wanted = on && Wanted();
            seen = !on ? 0.0 : wanted ? Math.Min(seen + delta / FADE_S, 1.0) : Math.Max(seen - delta / FADE_S, 0.0);
            on = wanted || seen > 0.0;       // (alone again: it fades where it stands)
            if (seen != drawnSeen)
            {
                drawnSeen = seen;
                style.opacity = (float)seen;
            }
            Vector2? beside = on ? s.Env.PillPlace?.Invoke() : null;       // (the group's line-up: beside the hero's name plate)
            if (on && !beside.HasValue && s.Env.PillWaits != null && s.Env.PillWaits())
                on = false;                  // (the lobby's first picture: its place comes with the first layout)
            if (on)
            {
                Vector2 at = beside ?? hero.Value - new Vector2(PILL.x * 0.5f, PILL.y * 0.5f);
                Vector2 vs = parent != null ? parent.layout.size : new Vector2(float.NaN, float.NaN);
                if (!float.IsNaN(vs.x) && !float.IsNaN(vs.y))
                {
                    at.x = Mathf.Clamp(at.x, 8f, vs.x - PILL.x - TALK.x - 14f);
                    at.y = Mathf.Clamp(at.y, 80f, vs.y - 92f - PILL.y);       // over the bottom bar
                }
                at = new Vector2(Mathf.Round(at.x), Mathf.Round(at.y));
                if (style.left.value.value != at.x)
                    style.left = at.x;
                if (style.top.value.value != at.y)
                    style.top = at.y;
            }
            if (UiLayout.IsVisible(this) != on)
                UiLayout.SetVisible(this, on);
            bool talkOn = wanted && on && TalkWanted();
            if (UiLayout.IsVisible(Talk) != talkOn)
                UiLayout.SetVisible(Talk, talkOn);
            if (talking && !talkOn)
                SetTalk(false);              // hidden while held: no talking on behind it
            bool held = talking && Voice.PttHeld;
            if (held != tinted)
                TintTalk(held);
            // queue_redraw: what the pill shows changed (the modes, this phone's voice, the note fading)
            int mic = Voice.MicMode();
            int spk = Voice.SpeakerMode();
            bool speaking = Voice.Speaking(NetVoice.ME);
            TalkVoice.Step(talk, delta, NetVoice.ME);    // [sp-voice] drawn every frame while it shows
            if (mic != drawnMic || spk != drawnSpeaker || speaking != drawnSpeaking || noting || talk.Active || drawnTalk)
                art.QueueRedraw();
        }

        /// <summary>[sp-voice] The own mic's speaking indicator (tests).</summary>
        public TalkPulse TalkPulse => talk;

        /// <summary>talk.modulate: UI.ACCENT while held, else white.</summary>
        void TintTalk(bool held)
        {
            tinted = held;
            for (int i = 0; i < UiButton.STYLE_NAMES.Length; i++)
            {
                StyleBox b = held ? talkHeldBoxes[i] : talkBoxes[i];
                if (b != null)
                    Talk.AddThemeStyleboxOverride(UiButton.STYLE_NAMES[i], b);
            }
            for (int i = 0; i < FONT_STATES.Length; i++)
                Talk.AddThemeColorOverride(FONT_STATES[i], held ? talkFont[i] * UiKit.ONLINE : talkFont[i]);
        }

        /// <summary>TALK shows the accent (held).</summary>
        public bool TalkTinted => tinted;

        /// <summary>_draw (over the pill's box): its divider, the mic (yellow while this phone's voice goes out) and the
        /// speaker, and the note under it while it lasts.</summary>
        void DrawPill(ICanvas2D ci)
        {
            ci.DrawLine(new Vector2(PILL.x * 0.5f, 9f), new Vector2(PILL.x * 0.5f, PILL.y - 9f), UiColor.WithAlpha(UiKit.LINE, 0.22f), 1.5f);
            int mic = Voice.MicMode();
            int spk = Voice.SpeakerMode();
            bool talkingNow = Voice.Speaking(NetVoice.ME);
            drawnMic = mic;
            drawnSpeaker = spk;
            drawnSpeaking = talkingNow;
            drawnTalk = talk.Active;
            var micAt = new Vector2(PILL.x * 0.25f, PILL.y * 0.5f);
            if (drawnTalk)
            {
                // [sp-voice, Unity only] this phone's voice goes out: the mic buzzes with sound rings (TalkPulse)
                bool calm = CalmMotion.Calm;
                TalkLook.Rings(ci, micAt, 13f, talk, calm, UiKit.ONLINE);
                TalkLook.BeginShake(ci, micAt, talk, calm);
                DrawMic(ci, Vector2.zero, 20f, UiKit.ONLINE, mic == NetVoice.OFF, mic == NetVoice.GROUP);
                ci.ResetTransform();
            }
            else
            {
                DrawMic(ci, micAt, 20f, talkingNow ? UiKit.ONLINE : UiKit.TEXT, mic == NetVoice.OFF, mic == NetVoice.GROUP);
            }
            DrawSpeaker(ci, new Vector2(PILL.x * 0.75f, PILL.y * 0.5f), 20f, UiKit.TEXT, spk == NetVoice.OFF, spk == NetVoice.GROUP, speakerPoly);
            if (noteT > 0.0)
                HudDraw.Text(ci, NoteText, new Vector2(PILL.x * 0.5f, PILL.y + 16f), 17, UiColor.WithAlpha(UiKit.BAD, Mathf.Min((float)noteT, 1f)), 1, 3);
        }

        /// <summary>_gui_input: a press on the pill (not on TALK) opens MIC MODE on its left half, the speaker's on its right.</summary>
        void OnPillDown(PointerDownEvent e)
        {
            if (e.button != 0 || Popup != null)
                return;
            if (e.target is VisualElement t && (t == Talk || Talk.Contains(t)))
                return;
            e.StopPropagation();             // accept_event
            Vector2 at = this.WorldToLocal(e.position);
            Tap(at.x < PILL.x * 0.5f ? "mic" : "speaker");
        }

        /// <summary>A press on the pill's half `kind` ("mic" or "speaker"): its popup over the lobby, the box's bottom centre
        /// just above the pill.</summary>
        public void Tap(string kind)
        {
            if (Popup != null)
                return;
            UiKit.Play("ui_click", -6.0);
            if (parent == null)
                return;
            var at = new Vector2(style.left.value.value + PILL.x * 0.5f, style.top.value.value - 10f);
            Popup = OpenPopup(parent, kind, at, this);
        }

        /// <summary>The popup closes (a tap beside it, a mode picked).</summary>
        public void ClosePopup()
        {
            Popup?.RemoveFromHierarchy();
            Popup = null;
        }

        // ---------------------------------------------------------------- the popup

        /// <summary>open_popup(host, kind, at, false): MIC MODE ("mic") or the speaker's ("speaker") over `host`, the box's
        /// bottom centre at `at`, kept on screen. Returns its full-screen catcher: a tap outside the box closes it.</summary>
        static VisualElement OpenPopup(VisualElement host, string kind, Vector2 at, VoiceButtons pill)
        {
            var catcher = new VisualElement { name = "VoicePopup", pickingMode = PickingMode.Position };
            UiKit.FullRect(catcher);
            long openedMs = UiTime.TicksMs;
            void Close()
            {
                if (pill != null && pill.Popup == catcher)
                    pill.ClosePopup();
                else
                    catcher.RemoveFromHierarchy();
            }
            catcher.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target != catcher)
                    return;                // (the box or one of its items)
                e.StopPropagation();
                // On a phone one tap may arrive twice: the half that opened the popup must not close it at once.
                if (UiTime.TicksMs - openedMs < OPEN_GRACE_MS)
                    return;
                Close();
            });
            host.Add(catcher);
            var box = new UiPanel { name = kind == "mic" ? "MicModeBox" : "SpeakerBox" };
            box.Panel = UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.95f), 6, 0, new Color(0f, 0f, 0f, 0f), 10f);
            box.style.position = Position.Absolute;
            box.style.left = at.x;
            box.style.top = at.y;
            box.style.visibility = Visibility.Hidden;     // (shown once placed: its size is known after the layout)
            box.RegisterCallback<GeometryChangedEvent>(_ => Place(box, host, at));
            catcher.Add(box);
            var v = SocialKit.VBox(6);
            box.AddChild(v);
            if (kind == "mic")
                v.AddChild(UiKit.Label("MIC MODE", 17, UiKit.TEXT, "bold"));
            var row = SocialKit.HBox(4);
            v.AddChild(row);
            int current = kind == "mic" ? Voice.MicMode() : Voice.SpeakerMode();
            foreach (int m in new[] { NetVoice.OFF, NetVoice.ALL, NetVoice.GROUP })
            {
                int mode = m;
                UiButton b = Item(kind, mode, mode == current);
                b.Pressed += () =>
                {
                    UiKit.Play("ui_click", -6.0);
                    if (kind == "mic")
                        Voice.SetMicMode(mode);
                    else
                        Voice.SetSpeakerMode(mode);
                    Close();
                };
                row.AddChild(b);
            }
            if (kind == "mic")
                v.AddChild(PushToTalkBox());
            List<GDict> players = ChannelPlayers(pill?.s.Link);
            if (players.Count > 0)
            {
                v.AddChild(UiKit.Label("PLAYERS", 17, UiKit.TEXT_DIM, "bold"));
                GameState game = pill?.s.Game;
                foreach (GDict p in players)
                    v.AddChild(MuteRow(GV.Str(p["id"]), GV.Str(p["name"]), game));
            }
            return catcher;
        }

        /// <summary>The box's bottom centre at `at`, kept 8 px inside the screen (once its size is known).</summary>
        static void Place(VisualElement box, VisualElement host, Vector2 at)
        {
            Vector2 sz = box.layout.size;
            Vector2 vs = host.layout.size;
            if (float.IsNaN(sz.x) || float.IsNaN(sz.y) || float.IsNaN(vs.x) || float.IsNaN(vs.y))
                return;
            Vector2 pos = at - new Vector2(sz.x * 0.5f, sz.y);
            float x = Mathf.Clamp(pos.x, 8f, vs.x - sz.x - 8f);
            float y = Mathf.Clamp(pos.y, 8f, vs.y - sz.y - 8f);
            if (box.style.left.value.value != x)
                box.style.left = x;
            if (box.style.top.value.value != y)
                box.style.top = y;
            if (box.style.visibility != Visibility.Visible)
                box.style.visibility = Visibility.Visible;
        }

        /// <summary>_item: one mode: its icon over its name; the chosen one yellow.</summary>
        static UiButton Item(string kind, int m, bool chosen)
        {
            var b = new UiButton { name = (kind == "mic" ? "Mic_" : "Speaker_") + NetVoice.MODE_NAMES[m], focusable = false };
            b.CustomMinimumSize = ITEM;
            b.Flat = true;
            Color ink = chosen ? UiKit.TEXT : UiKit.TEXT_DIM;
            var poly = new List<Vector2> { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };
            VisualElement icon = SocialTeam.Drawn("ModeIcon", new Vector2(36f, 36f), ci =>
            {
                Vector2 c = ci.Size * 0.5f;
                if (kind == "mic")
                    DrawMic(ci, c, 17f, ink, m == NetVoice.OFF, m == NetVoice.GROUP);
                else
                    DrawSpeaker(ci, c, 17f, ink, m == NetVoice.OFF, m == NetVoice.GROUP, poly);
            });
            icon.pickingMode = PickingMode.Ignore;
            icon.style.position = Position.Absolute;
            icon.style.left = ITEM.x * 0.5f - 18f;
            icon.style.top = 6f;
            b.Add(icon);
            Label l = UiKit.Label(SocialTexts.InTeamWords(NetVoice.MODE_NAMES[m]), 17, ink, "bold");
            l.name = "ModeName";
            l.pickingMode = PickingMode.Ignore;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.position = Position.Absolute;
            l.style.left = 0f;
            l.style.top = 44f;
            l.style.width = ITEM.x;
            l.style.height = 22f;
            b.Add(l);
            return b;
        }

        /// <summary>PUSH TO TALK (Godot's CheckBox: the tick box, then the text; TEXT_DIM, ACCENT while ticked).</summary>
        static UiButton PushToTalkBox()
        {
            var ptt = new UiButton { name = "PushToTalk", text = "PUSH TO TALK", focusable = false, ToggleMode = true };
            foreach (string st in UiButton.STYLE_NAMES)
                ptt.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            ptt.ButtonPressed = Voice.PushToTalk();
            ptt.AddThemeFontOverride("bold");
            ptt.AddThemeFontSizeOverride(17);
            ptt.AddThemeColorOverride("font_color", UiKit.TEXT_DIM);
            ptt.AddThemeColorOverride("font_hover_color", UiKit.TEXT_DIM);
            ptt.AddThemeColorOverride("font_focus_color", UiKit.TEXT_DIM);
            ptt.AddThemeColorOverride("font_pressed_color", UiKit.TEXT);
            ptt.AddThemeColorOverride("font_hover_pressed_color", UiKit.TEXT);
            ptt.style.unityTextAlign = TextAnchor.MiddleLeft;
            ptt.style.paddingLeft = 26f;
            ptt.CustomMinimumSize = new Vector2(0f, 32f);
            VisualElement tick = SocialTeam.Drawn("PushToTalkTick", new Vector2(18f, 18f), ci =>
            {
                var r = new Rect(1f, 1f, 16f, 16f);
                ci.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.08f));
                ci.DrawRect(r, ptt.ButtonPressed ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.LINE, 0.4f), false, 1.5f);
                if (ptt.ButtonPressed)
                    ci.DrawRect(new Rect(4.5f, 4.5f, 9f, 9f), UiKit.ACCENT);
            });
            tick.pickingMode = PickingMode.Ignore;
            tick.style.position = Position.Absolute;
            tick.style.left = 2f;
            tick.style.top = 7f;
            ptt.Add(tick);
            Canvas2D tickArt = tick.Q<Canvas2D>();
            ptt.Toggled += on =>
            {
                Voice.SetPushToTalk(on);
                tickArt?.QueueRedraw();
            };
            return ptt;
        }

        /// <summary>_mute_row: a player of the channel: the speaking mark, the name, MUTE / MUTED (a blocked one stays
        /// MUTED: its switch is off).</summary>
        public static UiBox MuteRow(string id, string who, GameState game)
        {
            var h = SocialKit.HBox(8);
            h.name = "Voice_" + GStr.Left(id, 8);
            var mark = new SpeakingMark(id);
            UiLayout.SetCustomMinimumSize(mark, new Vector2(18f, 30f));
            h.AddChild(mark);
            Label l = UiKit.Label(who, 17, UiKit.TEXT, "semi");
            UiLayout.SetCustomMinimumSize(l, new Vector2(150f, 30f));
            l.style.width = 150f;
            l.style.overflow = Overflow.Hidden;  // (clip_text)
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            h.AddChild(l);
            bool blocked = id != "" && game != null && game.IsBlocked(id);
            UiButton b = UiKit.Button(Voice.IsMuted(id) ? "MUTED" : "MUTE", 17, "dark", new Vector2(86f, 34f));
            b.name = "Mute";
            b.Disabled = blocked;
            b.Pressed += () =>
            {
                Voice.SetMuted(id, !Voice.IsMuted(id));
                b.text = Voice.IsMuted(id) ? "MUTED" : "MUTE";
            };
            h.AddChild(b);
            return h;
        }

        /// <summary>channel_players: the other players of the voice channel now: [{"id", "name"}] (the lobby's "group"
        /// channel: the group's members but this phone; the match's are the HUD's).</summary>
        public static List<GDict> ChannelPlayers(ISocialLink link)
        {
            var outP = new List<GDict>();
            if (Voice.Channel() != "group" || link == null)
                return outP;
            foreach (object o in link.GroupMembers())
            {
                if (o is GDict m && !GV.Truthy(m.Get("me", false)))
                    outP.Add(new GDict { ["id"] = GV.Str(m.Get("id", "")), ["name"] = GV.Str(m.Get("name", "")) });
            }
            return outP;
        }

        // ---------------------------------------------------------------- icons

        /// <summary>draw_mic: a microphone (outline head, stand), a red slash when `off`, a people mark for `group`.</summary>
        public static void DrawMic(ICanvas2D ci, Vector2 c, float r, Color ink, bool off = false, bool group = false)
        {
            float w = r * 0.36f;
            float top = c.y - r * 0.55f;
            RoundOutline(ci, new Rect(c.x - w * 0.5f, top, w, r * 0.62f), (int)(w * 0.5f), ink, 2f);
            ci.DrawArc(new Vector2(c.x, top + r * 0.36f), r * 0.34f, 0.1f, Mathf.PI - 0.1f, 14, ink, 2f, true);
            ci.DrawLine(new Vector2(c.x, top + r * 0.7f), new Vector2(c.x, c.y + r * 0.42f), ink, 2f);
            ci.DrawLine(new Vector2(c.x - r * 0.2f, c.y + r * 0.42f), new Vector2(c.x + r * 0.2f, c.y + r * 0.42f), ink, 2f);
            if (group)
                People(ci, c + new Vector2(r * 0.5f, r * 0.18f), r * 0.3f, ink);
            if (off)
                Slash(ci, c, r);
        }

        /// <summary>draw_speaker: a speaker with two waves, a red slash when `off`, a people mark for `group` (`poly`: six
        /// points of scratch for the cone, or null).</summary>
        public static void DrawSpeaker(ICanvas2D ci, Vector2 c, float r, Color ink, bool off = false, bool group = false, List<Vector2> poly = null)
        {
            float x = c.x - r * 0.48f;
            poly ??= new List<Vector2> { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };
            poly[0] = new Vector2(x, c.y - r * 0.16f);
            poly[1] = new Vector2(x + r * 0.22f, c.y - r * 0.16f);
            poly[2] = new Vector2(x + r * 0.5f, c.y - r * 0.42f);
            poly[3] = new Vector2(x + r * 0.5f, c.y + r * 0.42f);
            poly[4] = new Vector2(x + r * 0.22f, c.y + r * 0.16f);
            poly[5] = new Vector2(x, c.y + r * 0.16f);
            ci.DrawColoredPolygon(poly, ink);
            if (!off)
            {
                for (int i = 0; i < (group ? 1 : 2); i++)
                    ci.DrawArc(new Vector2(x + r * 0.5f, c.y), r * (0.24f + 0.2f * i), -0.9f, 0.9f, 12, ink, 2f, true);
            }
            if (group)
                People(ci, c + new Vector2(r * 0.42f, r * 0.2f), r * 0.3f, ink);
            if (off)
                Slash(ci, c, r);
        }

        static void People(ICanvas2D ci, Vector2 c, float sz, Color ink)
        {
            ci.DrawCircle(c + new Vector2(0f, -sz * 0.55f), sz * 0.38f, ink, true, -1f, true);
            ci.DrawArc(c + new Vector2(0f, sz * 0.55f), sz * 0.7f, Mathf.PI, Mathf.PI * 2f, 10, ink, 2f, true);
        }

        static void Slash(ICanvas2D ci, Vector2 c, float r)
        {
            ci.DrawLine(c + new Vector2(-r * 0.55f, -r * 0.55f), c + new Vector2(r * 0.55f, r * 0.55f), new Color(0f, 0f, 0f, 0.7f), 5f, true);
            ci.DrawLine(c + new Vector2(-r * 0.55f, -r * 0.55f), c + new Vector2(r * 0.55f, r * 0.55f), UiKit.BAD, 2.5f, true);
        }

        /// <summary>draw_style_box(UI.box(clear, radius, `width`, ink, 0), rect): a rounded rect's border, `width` wide inside
        /// it (Godot's 8 segments a corner), as one closed line.</summary>
        static void RoundOutline(ICanvas2D ci, Rect rect, int radius, Color ink, float width)
        {
            float half = width * 0.5f;
            var r = new Rect(rect.x + half, rect.y + half, rect.width - width, rect.height - width);
            float k = Math.Max(Math.Min(radius, Math.Min(rect.width, rect.height) * 0.5f) - half, 0f);
            outline.Clear();
            Corner(new Vector2(r.xMin + k, r.yMin + k), k, Mathf.PI);
            Corner(new Vector2(r.xMax - k, r.yMin + k), k, Mathf.PI * 1.5f);
            Corner(new Vector2(r.xMax - k, r.yMax - k), k, 0f);
            Corner(new Vector2(r.xMin + k, r.yMax - k), k, Mathf.PI * 0.5f);
            outline.Add(outline[0]);
            ci.DrawPolyline(outline, ink, width, true);
        }

        static void Corner(Vector2 c, float k, float start)
        {
            const int SEG = StyleBoxFlat.DEFAULT_CORNER_DETAIL;
            for (int i = 0; i <= SEG; i++)
            {
                float a = start + Mathf.PI * 0.5f * i / SEG;
                outline.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * k);
            }
        }
    }

    /// <summary>VoiceButtons.SpeakingMark: a small sound mark that lights while that player speaks (NetVoice.speaking):
    /// three bars, tall and yellow while on, short and faint otherwise. Drawn again when that changes (looked at every
    /// frame while shown; nothing is allocated). [sp-voice, Unity only] While the player talks the mark also buzzes with
    /// a sound ring, its bars following the voice (TalkPulse, TalkLook), and settles 0.3 s after.</summary>
    public sealed class SpeakingMark : VisualElement
    {
        readonly Canvas2D cv;
        bool drawnOn;
        readonly TalkPulse pulse = new TalkPulse();
        long lastUs = -1;
        bool drawnPulse;

        public SpeakingMark(string id)
        {
            Id = id ?? "";
            name = "SpeakingMark";
            pickingMode = PickingMode.Ignore;
            style.flexShrink = 0f;
            cv = new Canvas2D();
            cv.Draw += Paint;
            Add(cv);
            schedule.Execute(Tick).Every(0);
        }

        public string Id { get; }

        /// <summary>That player speaks now.</summary>
        public bool On => VoiceButtons.Voice.Speaking(Id);

        /// <summary>[sp-voice] The mark's motion (tests).</summary>
        public TalkPulse Pulse => pulse;

        /// <summary>_process: drawn again when the player starts or stops speaking, and every frame while it buzzes.</summary>
        public void Tick() => Tick(TalkVoice.Since(ref lastUs));

        /// <summary>One frame of `dt` seconds (tests).</summary>
        public void Tick(double dt)
        {
            TalkVoice.Step(pulse, dt, Id);
            if (On != drawnOn || pulse.Active || drawnPulse)
                cv.QueueRedraw();
        }

        void Paint(ICanvas2D ci) => Paint(ci, ci.Size);

        /// <summary>The mark on `ci`, `size` big: Godot's bars, buzzing while the player talks (public for the tests).</summary>
        public void Paint(ICanvas2D ci, Vector2 size)
        {
            drawnOn = On;
            drawnPulse = pulse.Active;
            if (!drawnPulse)
            {
                Draw(ci, size, drawnOn);
                return;
            }
            DrawBuzzing(ci, size, pulse, CalmMotion.Calm);
        }

        /// <summary>[sp-voice, Unity only] The mark `size` big while its player talks (`pulse` showing): Godot's lit bars
        /// buzzing in a sound ring, as tall as the voice is loud; `calm` (Android's animation scale 0): Godot's lit bars
        /// standing still in a steady ring, whatever the level. The match HUD's voice popup rows draw it too (HudNet).</summary>
        public static void DrawBuzzing(ICanvas2D ci, Vector2 size, TalkPulse pulse, bool calm)
        {
            Vector2 c = size * 0.5f;
            TalkLook.Rings(ci, c, 9f, pulse, calm, UiKit.ONLINE);
            TalkLook.BeginShake(ci, c, pulse, calm);
            float k = calm ? 1f : 0.55f + 0.45f * (float)pulse.Strength;
            for (int i = 0; i < 3; i++)
            {
                float h = Mathf.Max((6f + 5f * (i % 2 + 1)) * k, 4f);
                ci.DrawRect(new Rect(-7f + i * 5f, -h * 0.5f, 3f, h), UiKit.ONLINE);
            }
            ci.ResetTransform();
        }

        /// <summary>The three bars for a mark `size` big.</summary>
        public static void Draw(ICanvas2D ci, Vector2 size, bool on)
        {
            Color col = on ? UiKit.ONLINE : UiColor.WithAlpha(UiKit.LINE, 0.25f);
            Vector2 c = size * 0.5f;
            for (int i = 0; i < 3; i++)
            {
                float h = on ? 6f + 5f * (i % 2 + 1) : 4f;
                ci.DrawRect(new Rect(c.x - 7f + i * 5f, c.y - h * 0.5f, 3f, h), col);
            }
        }
    }
}
