// HudNet (hud lane): scripts/hud_net.gd (main), the match HUD's network layer. HUD.Bind attaches it to every match
// (Godot: HudNet.attach(self, a.online)); offline (TRAINING GROUND and every other match against bots: Online false)
// it shows nothing and takes no finger. Online (and LOCAL):
//  - beside the gear (top left, the reference's place; under the weapon panel's right end when the player moved the
//    gear to the right): the round trip of the match's path (Game.session's match_ping as NetPing draws it: a wifi mark
//    and the number), the DIRECT / RELAY tag under it;
//  - SPEAKER (a tap turns it OFF and back at once) and MIC (a tap opens MIC MODE: OFF / ALL, GROUP with teammates,
//    PUSH TO TALK and the players' MUTE: VoiceButtons.open_popup's in-match half) at their layout places (HudLayout
//    "speaker", "mic"), TALK under MIC with PUSH TO TALK (hold to talk), CHAT (the chat panel: quick messages and free
//    text) and MUTE (the feed hides the others' lines) right of them; QUICK CHAT (the quick bubble: phrases, stickers,
//    TEAM / ALL) and MARKER (DUO / SQUAD with teammates: a map marker where the crosshair points) at their own places;
//    the players speaking now under the voice buttons;
//  - the chat's lines right of the score strip (the last FEED_LINES lines for FEED_S seconds) and the team's map markers.
// It reads the match through IHudNetLink (Game.session with NetVoice.hub(): Scripts/Game/Contracts/HudNetContracts.cs;
// HudNetRules forwards net_chat.gd's, net_ping.gd's and net_voice.gd's tables). It is asked about a finger before the
// team layer and the HUD (TouchRouter.AddFirst, claim kind KIND): its buttons take their taps, except where one of the
// HUD's own buttons is nearer (HUD.ButtonDistance: a custom layout that put a control under one of these); while the
// chat panel, the bubble or MIC MODE is open the HUD's own input is off (HUD.SetProcessInput) and their own buttons and
// text field take the taps (UI Toolkit; HudNet.Panels.cs). It draws on its own canvas over the team layer and under the
// weapon pick and the scoreboard; the panels are its children. The HUD editor attaches it as a preview
// (HUD.AttachNetPreview): every button at its place, no touches, no service. Per frame nothing is allocated (the texts
// are made once, the lists kept).
// [lan21, Unity only: VC-RISK-10] The microphone's notes (refused, no input, NetVoice.MicNote's) show MIC_NOTE_S in
// MIC_NOTE_FONT (Godot's _say: NOTE_S in NOTE_FONT, as every other note here); the mark under the mic stays Godot's.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HudNet : ITouchHandler
    {
        /// The touch radius the buttons' spacing is made for (x 1.15: 60 px).
        public const float R = 26f;
        public const float GAP = 12f;
        public const double FEED_S = 9.0;
        public const int FEED_LINES = 3;
        /// The rows of one line of the chat at most, its name's own row with them: under them stand the words of the match.
        const int LINE_ROWS = 4;
        public static readonly string[] IDS = { "speaker", "mic", "talk", "chat", "mute", "quickchat", "marker" };
        /// The speaking list's line height.
        public const float SPEAK_ROW = 22f;
        /// The ping's centre, fractions of the screen (the reference's place).
        public static readonly Vector2 PING_AT = new Vector2(0.278f, 0.031f);
        /// (Cloud OLD TEAM: a 1.9.1 teammate)
        public const string OLD_TEAM_NOTE = "TEAMMATE CANNOT READ TEAM LINES - USE ALL";
        /// The kind of the fingers it takes (the router's claim; Godot's _touch: index -> button id).
        public const string KIND = "net";
        /// _say's note under the buttons: how long it shows (s) and its font size.
        public const double NOTE_S = 1.6;
        public const int NOTE_FONT = 15;
        /// [Unity only, lan21: VC-RISK-10] The microphone's notes (SayMic): longer and bigger, read in a match.
        public const double MIC_NOTE_S = 3.5;
        public const int MIC_NOTE_FONT = 18;

        static readonly Vector2 NoSize = new Vector2(1560f, 720f);
        static readonly string WaitNote = "ONE MESSAGE EVERY " + ((long)HudNetRules.RATE_S).ToString(CultureInfo.InvariantCulture) + " SECONDS";
        static readonly string MarkerWaitNote = "ONE MARKER EVERY " + (HudNetRules.MARKER_EVERY_MS / 1000).ToString(CultureInfo.InvariantCulture) + " SECONDS";
        static readonly string[] Metres = new string[1000];
        static readonly string[] Nums = new string[100];
        static readonly List<string> EmptyLine = new List<string> { "" };
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// A line of the chat feed (add_line's dictionary): who, the text, this phone's own or not, when, the teammate's
        /// number (0: none), an ALL line from the other team, the sticker's id (-1: none).
        public sealed class FeedLine
        {
            public string Who = "", Text = "";
            public bool Mine, All;
            public double T;
            public int Num;
            public long Stk = -1;
            internal string WhoColon = "";
            internal readonly List<string> Lines = new List<string>(2);
            internal double WrapW = double.NaN;
        }

        /// One of its buttons and its centre (button_centers' dictionary, in its order).
        public struct NetButton
        {
            public string Id;
            public Vector2 C;
        }

        /// A player of the voice channel (channel_players' dictionary).
        public struct ChannelPlayer
        {
            public string Id, Name;
        }

        readonly HUD hud;
        readonly bool net, preview;
        readonly IHudNetLink link;
        readonly IHudVoice voice;
        readonly List<FeedLine> feed = new List<FeedLine>(FEED_LINES + 1);
        bool feedMuted;
        string note = "";
        double noteT, time;
        int noteFont = NOTE_FONT;               // [lan21] the note's size (SayMic's: MIC_NOTE_FONT)
        long micNotes;                          // [lan21] SayMic's notes so far
        /// The chat's channel in a DUO / SQUAD with human teammates (TeamTabs): "team" or "all"; a 1 vs 1 has only "all".
        /// It starts on ALL and goes to TEAM by itself once every teammate takes TEAM lines, unless the player picked a
        /// tab first.
        string channel = "all";
        bool channelPicked;
        string bubbleTab = "quick";
        readonly List<NetButton> centers = new List<NetButton>(8);
        readonly List<KeyValuePair<string, Vector3>> markers = new List<KeyValuePair<string, Vector3>>(4);
        readonly List<string> speakingNames = new List<string>(4);
        readonly List<string> speakingIds = new List<string>(4);       // [sp-voice] the rows' players (ME: "YOU")
        readonly TalkPulses pulses = new TalkPulses();                    // [sp-voice] the speaking indicators
        readonly List<ChannelPlayer> players = new List<ChannelPlayer>(4);
        readonly Vector2[] quad = new Vector2[4], quadIn = new Vector2[4], tri = new Vector2[3], tail = new Vector2[3];
        readonly TextWidthFn pingWidth;
        Canvas2D canvas, moving, lines;         // DrawButtons', and over it DrawMoving's and DrawLines'
        ICanvas2D measure;
        IUiFonts fonts;
        VisualElement host;
        long pingLabelMs = long.MinValue;
        string pingLabel = "--";

        /// attach(h, online, as_preview): the network layer of `h` with `session` (Game.session; null: none). Online it
        /// takes the session's chat lines and stickers and its voice (NetVoice.hub()); the HUD adds its element and, but
        /// for a preview, its fingers.
        public HudNet(HUD h, IHudNetLink session, bool online = true, bool asPreview = false)
        {
            hud = h ?? throw new ArgumentNullException(nameof(h));
            link = session;
            net = online;
            preview = asPreview;
            pingWidth = (t, s, k) => TextW(t, s, k);
            if (link == null || !net || preview)
                return;
            link.ChatFrom += OnChatFrom;
            link.StickerFrom += OnSticker;
            channel = "all";
            voice = link.Voice;
            if (voice != null)
                voice.MicRefused += OnMicRefused;
            if (voice is IHudMicNotes notes)
                notes.MicNote += OnMicNote;      // [lan21]
        }

        /// Its element (an absolute full-screen canvas over the HUD and the team layer, under the panels) drawn with
        /// `f`; the chat panel, the bubble and MIC MODE are its children.
        public VisualElement MakeElement(IUiFonts f)
        {
            fonts = f;
            canvas = Canvas2D.ForMatch(f, "HudNet", DrawButtons);
            canvas.Add(moving = Canvas2D.ForMatch(f, "HudNetMoving", DrawMoving));
            canvas.Add(lines = Canvas2D.ForMatch(f, "HudNetLines", DrawLines));
            measure = canvas;
            host = canvas;
            return canvas;
        }

        /// Its element (null until MakeElement).
        public VisualElement Element => canvas;

        /// What its panels are children of: its canvas, or without one (the tests) an element of its own.
        public VisualElement Host => host ??= new VisualElement { name = "HudNet", pickingMode = PickingMode.Ignore };

        /// What text widths are measured on without a canvas (the tests' metrics).
        public ICanvas2D Metrics
        {
            get => measure;
            set => measure = value;
        }

        /// _exit_tree: lets go of the session's signals and the voice (no hidden talking) and closes what is open (the
        /// HUD's input back on).
        public void Detach()
        {
            if (link != null && net && !preview)
            {
                link.ChatFrom -= OnChatFrom;
                link.StickerFrom -= OnSticker;
            }
            if (voice != null)
            {
                voice.PttHeld = false;
                voice.MicRefused -= OnMicRefused;
            }
            if (voice is IHudMicNotes notes)
                notes.MicNote -= OnMicNote;      // [lan21]
            CloseOverlays();
        }

        // ------------------------------------------------------------------ what it reads

        /// An online (or LOCAL) match: chat, voice and the other phone's round trip; false: nothing.
        public bool Online => net;

        /// The HUD editor's copy: every button drawn at its place (TALK with PUSH TO TALK on), nothing else.
        public bool Preview => preview;

        public IHudNetLink Link => link;

        /// NetVoice.hub() in an online match (null: none).
        public IHudVoice Voice => voice;

        /// The chat feed, newest last.
        public IReadOnlyList<FeedLine> Feed => feed;

        public bool FeedMuted => feedMuted;

        /// The note under the buttons while it shows ("" after).
        public string Note => noteT > 0.0 ? note : "";

        public string Channel => channel;

        public string BubbleTab => bubbleTab;

        Vector2 Size
        {
            get
            {
                Vector2 s = hud.Size;
                return s.x > 0f ? s : NoSize;
            }
        }

        GameState Game => hud.Game;

        bool ChatOn => hud.SettingOn("chat", true);

        int MicMode() => Game != null ? HudNetRules.MicMode(Game) : HudNetRules.OFF;

        int SpeakerMode() => Game != null ? HudNetRules.SpeakerMode(Game) : HudNetRules.ALL;

        bool PushToTalk() => Game != null && HudNetRules.PushToTalk(Game);

        bool IsMuted(string id) => Game != null && HudNetRules.IsMuted(id, Game);

        bool Blocked(string id) => Game != null && Game.IsBlocked(id);

        /// NetVoice.speaking(id) (ME: this phone's own voice going out).
        bool Speaking(string id) => voice != null && voice.Speaking(id);

        // ------------------------------------------------------------------ the buttons

        public bool Shown(string id)
        {
            if (!net)
                return false;
            if (preview)
                return id != "talk" || PushToTalk();
            switch (id)
            {
                case "chat":
                case "mute":
                    return ChatOn && TalkHeard();                // [sp-talk] nobody hears it: hidden (HudNet.Talk.cs)
                case "speaker":
                case "mic":
                    return voice != null && TalkHeard();         // [sp-talk]
                case "talk":
                    return voice != null && PushToTalk() && MicMode() != HudNetRules.OFF && TalkHeard();   // [sp-talk]
                case "quickchat":
                    return ChatOn && hud.Layout.Has("quickchat") && TalkHeard();                        // [sp-talk]
                case "marker":
                    return TeamTabs() && hud.Layout.Has("marker");
            }
            return false;
        }

        /// button_centers(): SPEAKER and MIC at their layout places (the reference's column beside the minimap), TALK
        /// under MIC, then CHAT and MUTE in the column right of them (left of the minimap when it was moved to the right
        /// half), QUICK CHAT and MARKER at their own places. The list is the layer's own, filled again each call.
        public IReadOnlyList<NetButton> ButtonCenters()
        {
            centers.Clear();
            Vector2 vs = Size;
            GDict lay = hud.Layout;
            Rect mr = lay.Get("minimap") is GDict mw ? RectOf(HudLayout.MinimapRect(mw, G(vs))) : new Rect(16f, 12f, 190f, 190f);
            var pitch = new Vector2(R * 2.3f + 6f, R * 2f + 26f);
            float colX = mr.xMax + GAP + R * 1.15f;
            float y0 = mr.y + R + 2f;
            if (Shown("speaker"))
            {
                Vector2 sp = lay.Get("speaker") is GDict sw ? V(HudLayout.Center(sw, G(vs))) : new Vector2(colX, y0);
                Vector2 mc = lay.Get("mic") is GDict mcw ? V(HudLayout.Center(mcw, G(vs))) : new Vector2(colX, y0 + pitch.y);
                Add("speaker", sp);
                Add("mic", mc);
                if (Shown("talk"))
                    Add("talk", mc + new Vector2(0f, mc.y > sp.y ? mc.y - sp.y : pitch.y));
                colX = Math.Max(sp.x, mc.x) + pitch.x;
                y0 = sp.y;
            }
            else if (lay.Get("settings") is GDict gear)
            {
                // No voice buttons, and the gear in this column (the reference's place, right of the minimap): CHAT and
                // MUTE go below it.
                Vector2 gc = V(HudLayout.Center(gear, G(vs)));
                if (Math.Abs(gc.x - colX) < R * 2f + pitch.x)
                    y0 = Math.Max(y0, (float)(gc.y + HudLayout.TouchRadius(gear, G(vs)) * 1.15 + R * 1.15 + 6.0));
            }
            float x0 = colX;
            if (x0 + R > hud.Size.x * 0.5f - 10f && mr.x > hud.Size.x * 0.5f)
                x0 = mr.x - GAP - R * 1.15f;
            int i = 0;
            if (Shown("chat"))
                Add("chat", new Vector2(x0, y0 + i++ * pitch.y));
            if (Shown("mute"))
                Add("mute", new Vector2(x0, y0 + i * pitch.y));
            if (Shown("quickchat"))
                Add("quickchat", V(HudLayout.Center(hud.Widget("quickchat"), G(vs))));
            if (Shown("marker"))
                Add("marker", V(HudLayout.Center(hud.Widget("marker"), G(vs))));
            return centers;
        }

        void Add(string id, Vector2 c) => centers.Add(new NetButton { Id = id, C = c });

        /// The centre of the button `id` from the last ButtonCenters(); false when it is not shown.
        bool CenterOf(string id, out Vector2 c)
        {
            for (int i = 0; i < centers.Count; i++)
            {
                if (centers[i].Id == id)
                {
                    c = centers[i].C;
                    return true;
                }
            }
            c = Vector2.zero;
            return false;
        }

        public string ButtonAt(Vector2 pos)
        {
            ButtonCenters();
            for (int i = 0; i < centers.Count; i++)
            {
                if (Vector2.Distance(pos, centers[i].C) <= Reach(centers[i].Id))
                    return centers[i].Id;
            }
            return "";
        }

        /// The layout widget a button takes its size and opacity from: its own (HudLayout.NET), or SPEAKER's for the
        /// ones that follow the voice column (TALK, CHAT, MUTE).
        GDict Widget(string id) => hud.Layout.Get(id) as GDict ?? hud.Layout.Get("speaker") as GDict;

        /// A button's drawn radius (the layout's size).
        public float Radius(string id)
        {
            GDict w = Widget(id);
            return w != null && !w.IsEmpty() ? (float)HudLayout.Radius(w, G(Size)) : R;
        }

        /// How far from its centre a tap is still the button's (a round button's touch radius x 1.15: 60 px across at
        /// least).
        public float Reach(string id)
        {
            GDict w = Widget(id);
            return (w != null && !w.IsEmpty() ? (float)HudLayout.TouchRadius(w, G(Size)) : R) * 1.15f;
        }

        /// A button's opacity (its widget's "o").
        public float Opacity(string id)
        {
            GDict w = Widget(id);
            return w != null ? (float)HUD.Opacity(w) : 1f;
        }

        /// _touch.values().has(id): a finger holds the button.
        internal bool Held(string id)
        {
            TouchRouter router = hud.Router;
            if (router == null)
                return false;
            for (int i = 0; i < router.ClaimCount; i++)
            {
                TouchClaim c = router.ClaimAt(i);
                if (ReferenceEquals(c.Owner, this) && c.Id == id)
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ input

        // hud_net.gd _input's press: a button takes the finger (its lift ends TALK); a tap beside the open chat panel or
        // bubble closes it and takes the finger; anything else goes on to the team layer and the HUD.
        public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
        {
            if (preview || hud.EditorMode)
                return false;
            if (bubble != null && hud.Visible && !hud.Panels.Visible && voicePopup == null && BubbleRect().Contains(position))
            {
                claim.Kind = KIND;         // (its own buttons press by themselves; nothing of the game lies under them)
                claim.Id = "";
                return true;
            }
            if (!hud.Visible || Covered(position))
                return false;              // (what lies over the buttons takes the tap: see Covered)
            string id = Takes(position);
            if (id.Length != 0)
            {
                claim.Kind = KIND;
                claim.Id = id;
                hud.ShowPress(id);
                if (id == "quickchat")
                    CallBegins(position);  // (pushed to one side it says a phrase at once; let go it opens the panel)
                else
                    Press(id);
                return true;
            }
            if (panel != null && !PanelRect().Contains(position))
            {
                ClosePanel();              // a tap beside the open panel closes it
                claim.Kind = KIND;
                claim.Id = "";
                return true;
            }
            if (bubble != null && !hud.Plays(position))
            {
                CloseBubble();             // (beside it; the stick, FIRE and the other buttons go on under the thumbs)
                claim.Kind = KIND;
                claim.Id = "";
                return true;
            }
            return false;
        }

        public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
        {
            if (claim.Id == "quickchat")
                CallMoves(position);
        }

        // (a release counts even after the HUD was hidden)
        public void TouchUp(int index, bool canceled, TouchClaim claim)
        {
            if (claim.Id == "talk")
                SetTalk(false);
            else if (claim.Id == "quickchat")
                CallEnds(canceled);
        }

        /// The button a tap at `pos` presses: "" where there is none, and where one of the HUD's own buttons is nearer (a
        /// custom layout that put a control under one of these: the nearer centre takes the tap, as among the HUD's own;
        /// with the chat panel open the HUD takes no taps).
        public string Takes(Vector2 pos)
        {
            string id = ButtonAt(pos);
            if (id.Length != 0 && panel == null && hud.IsProcessingInput() && CenterOf(id, out Vector2 c)
                && hud.ButtonDistance(pos) < Vector2.Distance(pos, c) / Math.Max(Reach(id) / 1.15f, 1f))
                return "";
            return id;
        }

        /// Whether something open lies over the buttons at `pos`, so a tap there is not a button's: the weapon pick or
        /// the scoreboard (drawn over this layer), MIC MODE (its own catcher takes every tap), the inside of the open
        /// chat panel or of the quick bubble (their own buttons and text field).
        public bool Covered(Vector2 pos)
        {
            if (hud.Panels.Visible)
                return true;
            if (voicePopup != null)
                return true;
            if (panel != null && PanelRect().Contains(pos))
                return true;
            return bubble != null && BubbleRect().Contains(pos);
        }

        /// Closes the chat panel, the quick bubble and MIC MODE (the weapon pick or the scoreboard came over them: the
        /// HUD's own input, off while one of them was open, has to take the pick's taps).
        public void CloseOverlays()
        {
            ClosePanel();
            CloseBubble();
            CloseVoicePopup();
        }

        public void Press(string id)
        {
            HUD.Play("ui_click", -8.0);
            switch (id)
            {
                case "chat":
                    if (panel != null)
                        ClosePanel();
                    else
                        OpenPanel();
                    break;
                case "mute":
                    feedMuted = !feedMuted;
                    Say(feedMuted ? "CHAT MUTED" : "CHAT ON");
                    break;
                case "talk":
                    SetTalk(true);
                    break;
                case "speaker":
                    if (voice != null)
                    {
                        voice.ToggleSpeaker();
                        Say(SpeakerMode() == HudNetRules.OFF ? "SPEAKER OFF" : "SPEAKER ON");
                    }
                    break;
                case "mic":
                    OpenVoicePopup();
                    break;
                case "quickchat":
                    ToggleBubble();
                    break;
                case "marker":
                    PlaceMarker();
                    break;
            }
        }

        /// PUSH TO TALK's TALK: the microphone runs only while it is held (Android asks for it if it was taken back since
        /// the mic was turned on).
        public void SetTalk(bool on)
        {
            if (voice == null)
                return;
            long said = micNotes;
            if (on && !voice.AskMic())
            {
                if (micNotes == said)           // [lan21] (a mic note of this tap stays: the refusal's, a LOCAL match's)
                    Say("ALLOW THE MICROPHONE TO TALK");
                return;
            }
            voice.PttHeld = on;
        }

        void OnMicRefused() => SayMic("MICROPHONE NOT ALLOWED: SEE YOUR PHONE'S SETTINGS");

        /// [Unity only, lan21] NetVoice.MicNote: a note the voice decided on (a LOCAL match's MIC tap without the
        /// permission: NetVoice.LOBBY_FIRST_NOTE; PLAY WITHOUT INTERNET's mic check: MIC_OFF_NOTE; no input:
        /// NO_INPUT_NOTE).
        void OnMicNote(string text) => SayMic(text);

        void Say(string text)
        {
            note = text;
            noteT = NOTE_S;
            noteFont = NOTE_FONT;
        }

        /// [Unity only, lan21: VC-RISK-10] A note about the microphone: MIC_NOTE_S in MIC_NOTE_FONT.
        void SayMic(string text)
        {
            note = text;
            noteT = MIC_NOTE_S;
            noteFont = MIC_NOTE_FONT;
            micNotes += 1;
        }

        // ------------------------------------------------------------------ chat

        /// Whether the chat has TEAM and ALL: a DUO / SQUAD match with human teammates (Cloud.voice_mates: an all-human
        /// match's own side, or the two-phone co-op's other phone).
        public bool TeamTabs() => net && link != null && link.InSession && link.VoiceMates() > 0;

        /// A match chat line with its sender (Cloud.chat_from): never from a muted or blocked player, nor while the feed
        /// is muted. A teammate's line carries its number (the team list's colour), an enemy's (ALL) the enemy orange
        /// and a small ALL tag.
        void OnChatFrom(string text, string fromId, bool teamOnly)
        {
            if (IsMuted(fromId) || Blocked(fromId))
                return;
            if (text == EnemyHere)
                foes.Said(fromId, time);       // (with the chat put away too: his mark is an enemy's)
            else if (text == DownHere)
                Called(MemberNumber(fromId));
            if (feedMuted)
                return;
            string who = "PLAYER";
            int num = 0;
            bool mate = link != null && link.VoiceMate(fromId);
            if (link != null && link.SessionMulti)
            {
                IReadOnlyList<GDict> roster = link.SessionRoster;
                long mineTeam = -1;
                for (int i = 0; i < roster.Count; i++)
                {
                    if (GV.Str(roster[i].Get("id", "")) == link.MyId)
                        mineTeam = GV.Int(roster[i].Get("team", -1L));
                }
                int n = 0;
                for (int i = 0; i < roster.Count; i++)
                {
                    GDict e = roster[i];
                    bool from = GV.Str(e.Get("id", "")) == fromId;
                    if (GV.Int(e.Get("team", -2L)) == mineTeam)
                    {
                        n++;
                        if (from)
                            num = n;
                    }
                    if (from)
                        who = GV.Str(e.Get("name", who));
                }
            }
            else if (link != null)
            {
                who = GV.Str(link.Opponent.Get("name", who));
                num = mate ? 2 : 0;
            }
            AddLine(who, text, false, mate ? num : 0, !teamOnly && TeamTabs());
            HUD.Play("ui_click", -6.0);
        }

        /// A feed line: `num` the teammate's number (0: none), `all` an ALL line from the other team (tagged).
        public void AddLine(string who, string text, bool mine, int num = 0, bool all = false)
        {
            feed.Add(new FeedLine { Who = who ?? "", Text = text ?? "", Mine = mine, T = time, Num = num, All = all, WhoColon = (who ?? "") + ": " });
            while (feed.Count > FEED_LINES)
                feed.RemoveAt(0);
        }

        /// Sends a line (a quick message or the text field's): shown in the feed as YOU, else the panel says why not (too
        /// soon, chat off).
        public bool Send(string text)
        {
            string why = link != null ? link.SendChat(text, TeamTabs() && channel == "team") : "OFF";
            if (why == "")
            {
                AddLine("YOU", HudNetRules.Clean(text, HudNetRules.MATCH_MAX), true);
                ClosePanel();
                return true;
            }
            if (panelNote != null)
                panelNote.text = why == "WAIT" ? WaitNote
                    : why == "EMPTY" ? string.IsNullOrWhiteSpace(text) ? "TYPE A MESSAGE FIRST" : SocialChat.ONLY_LETTERS : why == "NO TEAM" ? "NO TEAMMATE TO READ IT"
                    : why == "OLD TEAM" ? OLD_TEAM_NOTE : "CHAT IS OFF";
            return false;
        }

        /// TEAM or ALL for the next line (the panel's tabs).
        public void SetChannel(string ch, bool byPlayer = true)
        {
            if ((ch != "team" && ch != "all") || (ch == "team" && !TeamTabs()) || (ch == "all" && !AllTab()))
                return;                      // [sp-talk] (no ALL while talk with strangers is off: HudNet.Talk.cs)
            channelPicked = channelPicked || byPlayer;
            channel = ch;
            if (tabTeam != null)
                Restyle(tabTeam, ch == "team" ? "primary" : "dark");
            if (tabAll != null)
                Restyle(tabAll, ch == "all" ? "primary" : "dark");
            if (field != null)
                field.PlaceholderText = ch == "team" ? "MESSAGE TO YOUR TEAM" : "MESSAGE TO EVERYONE";
        }

        // ------------------------------------------------------------------ quick-chat bubble and marker

        /// A sticker from a player (Cloud.sticker_from): a feed line with its name and the sticker's icon.
        void OnSticker(long id, string fromId)
        {
            if (feedMuted || IsMuted(fromId) || Blocked(fromId) || !HudNetRules.StickerOk(id))
                return;
            OnChatFrom(HudNetRules.STICKERS[(int)id], fromId, false);
            if (feed.Count > 0)
                feed[feed.Count - 1].Stk = id;
        }

        /// A quick phrase by id from the bubble (TEAM or ALL as the switch says): shown as YOU in the feed.
        public bool SendQuick(long id) => Quick(id, TeamTabs() && channel == "team");

        bool Quick(long id, bool toTeam)
        {
            string why = link != null ? link.SendQuick(id, toTeam) : "OFF";
            if (why == "")
            {
                saidT = time;
                if (id == waits)
                    waits = -1;              // (he has said it himself: HudNet.Auto.cs)
                AddLine("YOU", HudNetRules.QuickText(id), true);
                CloseBubble();
                return true;
            }
            Say(why == "WAIT" ? WaitNote : why == "NO TEAM" ? "NO TEAMMATE TO READ IT" : why == "OLD TEAM" ? OLD_TEAM_NOTE : "CHAT IS OFF");
            return false;
        }

        public bool SendSticker(long id)
        {
            string why = link != null ? link.SendSticker(id) : "OFF";
            if (why == "")
            {
                AddLine("YOU", HudNetRules.STICKERS[(int)id], true);
                feed[feed.Count - 1].Stk = id;
                CloseBubble();
                return true;
            }
            Say(why == "WAIT" ? WaitNote : "CHAT IS OFF");
            return false;
        }

        /// MARKER: the enemy the crosshair is on (MarkFoe), else the first ground or wall point under it within Cloud.MARKER_MAX_M,
        /// to the team.
        public void PlaceMarker()
        {
            IFighterView foe = FoeInSight();
            if (foe != null)
            {
                MarkFoe(foe);
                return;
            }
            if (!AimPoint(out Vector3 p))
            {
                Say("NOTHING TO MARK THERE");
                return;
            }
            string why = link != null ? link.SendMarker(p) : "OFF";
            if (why == "WAIT")
                Say(MarkerWaitNote);
            else if (why == "")
                Say("MARKED");
        }

        /// The point the crosshair is on (a ray from the camera through the screen's centre to the first body that is
        /// not the player, at most Cloud.MARKER_MAX_M from the player); false when there is none.
        public bool AimPoint(out Vector3 point)
        {
            point = Vector3.zero;
            HudPlayer pl = hud.Player;
            Camera cam = pl?.Camera;
            if (cam == null)
                return false;
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 me = pl.Position;
            float len = (float)(HudNetRules.MARKER_MAX_M + Vector3.Distance(ray.origin, me));
            int n = Physics.RaycastNonAlloc(ray, Hits, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform body = pl.Body;
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                Collider col = Hits[i].collider;
                if (col == null || (body != null && col.transform.IsChildOf(body)))
                    continue;              // (the player's own body)
                if (Hits[i].distance < best)
                {
                    best = Hits[i].distance;
                    point = Hits[i].point;
                }
            }
            return !float.IsPositiveInfinity(best) && Vector3.Distance(point, me) <= HudNetRules.MARKER_MAX_M;
        }

        /// A teammate's number in the team list's order (1..; 0 for anyone else; this phone counts too).
        public int MemberNumber(string id)
        {
            if (link == null)
                return 0;
            if (!link.SessionMulti)
                return id == link.MyId ? 1 : link.VoiceMate(id) ? 2 : 0;
            IReadOnlyList<GDict> roster = link.SessionRoster;
            long mine = -1;
            for (int i = 0; i < roster.Count; i++)
            {
                if (GV.Str(roster[i].Get("id", "")) == link.MyId)
                    mine = GV.Int(roster[i].Get("team", -1L));
            }
            int n = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                if (GV.Int(roster[i].Get("team", -2L)) == mine)
                {
                    n++;
                    if (GV.Str(roster[i].Get("id", "")) == id)
                        return n;
                }
            }
            return 0;
        }

        /// VoiceButtons.channel_players(): the other players of the match's voice channel, into `into`.
        public void ChannelPlayers(List<ChannelPlayer> into)
        {
            into.Clear();
            if (ChannelPlayersOutOfMatch(into))
                return;                      // [sp-talk] the voice's channel is "group" (the group's members) or "" (none)
            if (link == null || !link.InSession)
                return;
            if (link.SessionMulti)
            {
                IReadOnlyList<GDict> roster = link.SessionRoster;
                for (int i = 0; i < roster.Count; i++)
                {
                    string id = GV.Str(roster[i].Get("id", ""));
                    if (id != link.MyId && id != "")
                        into.Add(new ChannelPlayer { Id = id, Name = GV.Str(roster[i].Get("name", "PLAYER")) });
                }
            }
            else
            {
                string id = GV.Str(link.Opponent.Get("id", ""));
                if (id != "")
                    into.Add(new ChannelPlayer { Id = id, Name = GV.Str(link.Opponent.Get("name", "PLAYER")) });
            }
        }

        // ------------------------------------------------------------------ the frame

        /// _process: the note's and the feed's clock, no hidden talking, the panels closed under the weapon pick, the
        /// chat's channel to TEAM once every teammate takes TEAM lines.
        public void Tick(double delta)
        {
            time += delta;
            noteT = Math.Max(noteT - delta, 0.0);
            ReadMarks();
            if (voice != null && voice.PttHeld && !hud.Visible)
                voice.PttHeld = false;       // the pause menu or the results came over the HUD: no hidden talking
            if ((panel != null || bubble != null || voicePopup != null) && hud.Panels.Visible)
                CloseOverlays();             // the weapon pick came over them
            if (!channelPicked && channel == "all" && TeamTabs())
            {
                (long mates, long takers) = link.TeamLineMates();
                if (mates > 0 && takers == mates)
                    SetChannel("team", false);
            }
            KeepTeamChannel();               // [sp-talk] TEAM while ALL is hidden (HudNet.Talk.cs)
            StepTalk(delta);
            StepAuto();                      // (HudNet.Auto.cs)
        }

        /// Its canvases and the speaking marks of its open panel ask for a redraw (the HUD, in every frame: HUD.QueueRedraws).
        public void QueueRedraw()
        {
            canvas?.QueueRedraw();
            moving?.QueueRedraw();
            lines?.QueueRedraw();
            for (int i = 0; i < marks.Count; i++)
                marks[i].QueueRedraw();
        }

        /// [sp-voice, Unity only] The speaking indicators' frame (Core.Rules' TalkPulse): this phone's (the mic button)
        /// and the voice channel's players' (the rows under the voice buttons), from the voice's levels (IVoiceLevels;
        /// a voice without them: speaking or not).
        void StepTalk(double delta)
        {
            if (voice == null || preview)
                return;
            var lv = voice as IVoiceLevels;
            pulses.Step(HudNetRules.ME, delta, lv, Speaking(HudNetRules.ME), lv != null && lv.TalkHeld);
            ChannelPlayers(players);
            for (int i = 0; i < players.Count; i++)
            {
                string id = players[i].Id;
                pulses.Step(id, delta, lv, Speaking(id), false, lv != null && lv.MutedHere(id));
            }
        }

        /// [sp-voice] A player's speaking indicator (HudNetRules.ME: this phone's), null before it ever showed (tests).
        public TalkPulse TalkOf(string id) => pulses.Find(id);

        public long PingMs()
        {
            if (!net || link == null)
                return -1;                   // (an offline match shows no ping: PingShown)
            return link.MatchPing();
        }

        /// The tag under the ping (Cloud.link_tag): "DIRECT" while the state goes straight to the other phone, else
        /// "RELAY".
        public string LinkTag() => link != null && net ? link.LinkTag() ?? "" : "";

        /// Whether the ping chip shows: in an online (or LOCAL) match only, never in a match against bots.
        public bool PingShown() => net;

        /// HudLayout.ping_box beside the gear (not shown when the gear sits in the right half).
        public WolfArena.Save.PingChip PingBox() => HudLayout.PingBox(hud.Widget("settings"), G(Size), G(hud.ScoreRect()), pingWidth);

        // ------------------------------------------------------------------ drawing

        /// hud_net.gd _draw on `ci` (a test's RecordingCanvas): what its canvases show, one over the other.
        public void DrawOn(ICanvas2D ci)
        {
            DrawButtons(ci);
            DrawMoving(ci);
            DrawLines(ci);
        }

        /// The ping and the buttons.
        void DrawButtons(ICanvas2D ci)
        {
            measure = ci;
            if (hud.Layout.IsEmpty())
                return;
            if (PingShown())
                DrawPing(ci);
            ButtonCenters();
            for (int i = 0; i < centers.Count; i++)
                if (centers[i].Id != "marker" || !CallsShow)
                    DrawButton(ci, centers[i].Id, centers[i].C);
        }

        /// What moves while it is there: the marks of the players speaking, the team's markers in the world.
        void DrawMoving(ICanvas2D ci)
        {
            measure = ci;
            if (preview || hud.Layout.IsEmpty())
                return;
            ButtonCenters();
            DrawSpeaking(ci);
            DrawMarkers(ci);
            DrawCalls(ci);
        }

        /// The chat's lines and the note under the buttons.
        void DrawLines(ICanvas2D ci)
        {
            measure = ci;
            if (preview || hud.Layout.IsEmpty())
                return;
            DrawFeed(ci);
            ButtonCenters();
            if (noteT > 0.0 && centers.Count > 0)
            {
                Vector2 first = centers[0].C;
                var at = new Vector2(first.x - R, (centers.Count > 2 ? first.y + R * 2f + 60f : first.y + R + 30f) + speakingNames.Count * (SPEAK_ROW + 4f));
                double fade = Math.Min(noteT * 2.0, 1.0), half = TextW(note, noteFont, "bold") * 0.5, high = noteFont * 1.4;
                hud.WordPlate(ci, at.x + half, half + 4.0, at.y - high * 0.5, high, 8.0, HUD.PLATE * fade);
                HudDraw.Text(ci, note, at, noteFont, A(UiKit.ACCENT_LINE, fade), 0, 3);
            }
        }

        /// Beside the gear when it sits on the left (the default, the reference's place: HudLayout.ping_box); a gear
        /// moved to the right: under the weapon panel's right end. The wifi mark and the number, no plate, the DIRECT /
        /// RELAY tag under it.
        void DrawPing(ICanvas2D ci)
        {
            Vector2 vs = Size;
            long ms = PingMs();
            Color col = C(HudNetRules.PingColor(ms));
            string label = PingLabel(ms);
            WolfArena.Save.PingChip chip = PingBox();
            if (chip.Shown)
            {
                // Beside the gear (the reference's place): clear of the score bar (compact: the number under the mark).
                Vector2 spot = V(chip.Pos);
                float h = (float)chip.H;
                if (chip.Compact)
                {
                    DrawPingMark(ci, spot, h, ms, 12, label, 1f, true);
                    HudDraw.Text(ci, label, new Vector2(spot.x, spot.y + h * 0.5f + 10f), 12, col, 0, 3, "bold");
                    DrawTag(ci, new Vector2(spot.x, spot.y + h * 0.5f + 23f), 0);
                    return;
                }
                DrawPingMark(ci, spot, h, ms, 15, label);
                DrawTag(ci, new Vector2(spot.x, spot.y + h * 0.5f + 9f), 0);
                return;
            }
            // A gear the player moved to the right: under the weapon panel's right end.
            GDict wp = hud.Widget("weapons");
            Rect pr = RectOf(HudLayout.WeaponMain(wp, G(vs)));
            for (int i = 0; i < 3; i++)
                pr = Merge(pr, RectOf(HudLayout.WeaponSlot(wp, G(vs), i)));
            float h2 = Mathf.Clamp(vs.y * 0.025f, 14f, 24f);
            var c = new Vector2(pr.xMax - h2 * 1.6f, pr.yMax + h2);
            DrawPingMark(ci, new Vector2(c.x - h2 * 1.5f, c.y), h2, ms, (int)Math.Round(h2 * 0.9, MidpointRounding.AwayFromZero), label);
            DrawTag(ci, new Vector2(c.x, c.y + h2 * 0.5f + 10f), 1);
        }

        /// NetPing.label(ms), made again only when the number changes.
        string PingLabel(long ms)
        {
            if (ms != pingLabelMs)
            {
                pingLabelMs = ms;
                pingLabel = HudNetRules.PingLabel(ms);
            }
            return pingLabel;
        }

        /// The small DIRECT / RELAY tag under the ping (its left end at `at`, or its centre: align 1).
        void DrawTag(ICanvas2D ci, Vector2 at, int align)
        {
            string tag = LinkTag();
            HudDraw.Text(ci, tag, at, 10, A(tag == "DIRECT" ? C(HudNetRules.PING_GREEN) : UiKit.TEXT, 0.85), align, 3, "bold");
        }

        /// One of the HUD's SMALL utility buttons (HudDraw's button language): a dark disc without a rim, a white glyph
        /// that turns HudDraw.ON_INK while the button is on, and no text label; the speaker and the mic are struck
        /// through when off: CHAT a filled bubble with three dots, MUTE an empty bubble (struck through in red while the
        /// feed is muted), TALK a microphone between sound waves (the MIC mode button is the bare microphone). Under the thumb the
        /// disc is cream and what is drawn on it ink.
        void DrawButton(ICanvas2D ci, string id, Vector2 c)
        {
            if (id == "quickchat" || id == "marker")
            {
                DrawRound(ci, id, c);
                return;
            }
            bool on = false, crossed = false;
            switch (id)
            {
                case "chat":
                    on = panel != null;
                    break;
                case "mute":
                    crossed = feedMuted;
                    break;
                case "talk":
                    on = voice != null && voice.PttHeld;
                    break;
                case "mic":
                    on = voicePopup != null || Speaking(HudNetRules.ME);
                    break;
            }
            float r = Radius(id);
            float o = Opacity(id);
            double press = hud.PressLevel(id);
            HudDraw.SmallDisc(ci, c, r, o, press);
            Color ink = HudDraw.Under(on ? A(HudDraw.ON_INK, o) : new Color(1f, 1f, 1f, 0.95f * o), press);
            switch (id)
            {
                case "chat":
                    DrawBubble(ci, c, r, ink, true, Hole(press, ink.a));
                    break;
                case "mute":
                    DrawBubble(ci, c, r, ink, false);
                    break;
                case "talk":
                    DrawMicGlyph(ci, c, r, ink);
                    for (int s = 0; s < 2; s++)
                    {
                        // (the sound waves: this one talks while it is held)
                        float mid = s == 1 ? 0f : Mathf.PI;
                        for (int k = 0; k < 2; k++)
                            ci.DrawArc(c + new Vector2(0f, -r * 0.1f), r * (0.5f + 0.2f * k), mid - 0.5f, mid + 0.5f, 8,
                                A(ink, ink.a * (0.9 - 0.3 * k)), 2f, true);
                    }
                    break;
                case "speaker":
                    DrawSpeaker(ci, c, r * 0.95f, ink, SpeakerMode() == HudNetRules.OFF, SpeakerMode() == HudNetRules.GROUP);
                    break;
                case "mic":
                    TalkPulse mine = pulses.Showing(HudNetRules.ME);
                    if (mine != null)
                    {
                        // [sp-voice, Unity only] this phone's voice goes out: the mic buzzes with sound rings
                        bool calm = CalmMotion.Calm;
                        TalkLook.Rings(ci, c, r * 0.9f, mine, calm, UiKit.ACCENT, o);
                        TalkLook.BeginShake(ci, c, mine, calm);
                        DrawMic(ci, Vector2.zero, r * 0.95f, ink, MicMode() == HudNetRules.OFF, MicMode() == HudNetRules.GROUP);
                        ci.ResetTransform();
                    }
                    else
                    {
                        DrawMic(ci, c, r * 0.95f, ink, MicMode() == HudNetRules.OFF, MicMode() == HudNetRules.GROUP);
                    }
                    break;
            }
            if (crossed)
            {
                ci.DrawLine(c + new Vector2(-r * 0.55f, -r * 0.55f), c + new Vector2(r * 0.55f, r * 0.55f), new Color(0f, 0f, 0f, 0.7f * o), 5f, true);
                ci.DrawLine(c + new Vector2(-r * 0.55f, -r * 0.55f), c + new Vector2(r * 0.55f, r * 0.55f), A(UiKit.BAD, o), 3f, true);
            }
            if (id == "mic" && voice != null && voice.Capturing && voice.NoInput)   // [lan21] the mark: Godot's text
                HudDraw.Text(ci, HudNetRules.NO_INPUT_MARK, c + new Vector2(0f, R + 10f), 11, UiKit.BAD, 1, 3, "bold");
        }

        /// The quick-chat bubble (a round X in the ON ink while its panel is open) and the marker (the reference's
        /// convention: a white map pin with four small arrowheads round it).
        void DrawRound(ICanvas2D ci, string id, Vector2 c)
        {
            float r = Radius(id);
            float o = Opacity(id);
            bool open = id == "quickchat" && bubble != null;
            double press = hud.PressLevel(id);
            HudDraw.SmallDisc(ci, c, r, o, press);
            Color ink = HudDraw.Under(new Color(1f, 1f, 1f, 0.95f * o), press), hole = Hole(press, o);
            if (open)
            {
                float k = r * 0.36f;
                Color onInk = HudDraw.Under(A(HudDraw.ON_INK, o), press);
                ci.DrawLine(c + new Vector2(-k, -k), c + new Vector2(k, k), onInk, 3f, true);
                ci.DrawLine(c + new Vector2(-k, k), c + new Vector2(k, -k), onInk, 3f, true);
            }
            else if (id == "quickchat")
            {
                var b = new Rect(c + new Vector2(-r * 0.45f, -r * 0.36f), new Vector2(r * 0.9f, r * 0.6f));
                ci.DrawRect(b, ink);
                tri[0] = new Vector2(b.x + r * 0.15f, b.yMax);
                tri[1] = new Vector2(b.x + r * 0.42f, b.yMax);
                tri[2] = new Vector2(b.x + r * 0.08f, b.yMax + r * 0.24f);
                ci.DrawColoredPolygon(tri, ink);
                for (int i = 0; i < 3; i++)
                    ci.DrawCircle(b.center + new Vector2((i - 1) * r * 0.24f, 0f), r * 0.065f, hole, true, -1f, true);
            }
            else
            {
                // The pin: a round head with a dark hole, narrowing to its point below the centre ...
                float hr = r * 0.26f;
                Vector2 hc = c + new Vector2(0f, -r * 0.1f);
                ci.DrawCircle(hc, hr, ink, true, -1f, true);
                tri[0] = hc + new Vector2(-hr * 0.92f, hr * 0.38f);
                tri[1] = hc + new Vector2(hr * 0.92f, hr * 0.38f);
                tri[2] = c + new Vector2(0f, r * 0.42f);
                ci.DrawColoredPolygon(tri, ink);
                ci.DrawCircle(hc, hr * 0.42f, hole, true, -1f, true);
                // ... and four small arrowheads at the disc's edge, pointing out.
                Color arrow = HudDraw.Under(new Color(1f, 1f, 1f, 0.7f * o), press);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI * 0.5f;
                    var d = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));          // Vector2.UP.rotated(a)
                    Vector2 tip = c + d * r * 0.86f;
                    Vector2 side = new Vector2(d.y, -d.x) * r * 0.09f;         // d.orthogonal()
                    tri[0] = tip;
                    tri[1] = tip - d * r * 0.12f + side;
                    tri[2] = tip - d * r * 0.12f - side;
                    ci.DrawColoredPolygon(tri, arrow);
                }
            }
        }

        /// What is cut out of a filled sign: dark in a white one, cream in the ink one of a pressed button.
        internal static Color Hole(double press, double alpha) => press < 0.5 ? new Color(0.06f, 0.06f, 0.07f, (float)alpha) : A(UiKit.TEXT, alpha);

        /// A speech bubble in a disc of radius `k` (filled with three dots in `hole`, or an outline).
        void DrawBubble(ICanvas2D ci, Vector2 c, float k, Color ink, bool filled, Color hole = default)
        {
            var r = new Rect(c + new Vector2(-k * 0.5f, -k * 0.42f), new Vector2(k, k * 0.68f));
            Vector2 t0 = new Vector2(r.x + k * 0.18f, r.yMax - 1f), t1 = new Vector2(r.x + k * 0.46f, r.yMax - 1f),
                t2 = new Vector2(r.x + k * 0.12f, r.yMax + k * 0.26f);
            if (filled)
            {
                ci.DrawRect(r, ink);
                tail[0] = t0;
                tail[1] = t1;
                tail[2] = t2;
                ci.DrawColoredPolygon(tail, ink);
                for (int i = 0; i < 3; i++)
                    ci.DrawCircle(r.center + new Vector2((i - 1) * k * 0.27f, 0f), k * 0.07f, hole, true, -1f, true);
            }
            else
            {
                ci.DrawRect(r, ink, false, 2f);
                tail[0] = t0;
                tail[1] = t2;
                tail[2] = t1;
                ci.DrawPolyline(tail, ink, 2f, true);
            }
        }

        /// TALK's microphone (filled).
        static void DrawMicGlyph(ICanvas2D ci, Vector2 c, float k, Color ink)
        {
            float w = k * 0.34f;
            float top = c.y - k * 0.5f;
            ci.DrawCircle(new Vector2(c.x, top + w * 0.5f), w * 0.5f, ink, true, -1f, true);
            ci.DrawRect(new Rect(c.x - w * 0.5f, top + w * 0.5f, w, k * 0.34f), ink);
            ci.DrawCircle(new Vector2(c.x, top + w * 0.5f + k * 0.34f), w * 0.5f, ink, true, -1f, true);
            ci.DrawArc(new Vector2(c.x, top + w * 0.5f + k * 0.3f), k * 0.33f, 0.15f, Mathf.PI - 0.15f, 16, ink, 2f, true);
            ci.DrawLine(new Vector2(c.x, c.y + k * 0.32f), new Vector2(c.x, c.y + k * 0.5f), ink, 2f);
            ci.DrawLine(new Vector2(c.x - k * 0.2f, c.y + k * 0.5f), new Vector2(c.x + k * 0.2f, c.y + k * 0.5f), ink, 2f);
        }

        /// The players speaking now (NetVoice.speaking), under the voice buttons: a sound mark and the name (the
        /// reference's speaking mark; ours also says who).
        void DrawSpeaking(ICanvas2D ci)
        {
            if (voice == null || !CenterOf("mic", out Vector2 mic))
                return;
            speakingNames.Clear();
            speakingIds.Clear();
            ChannelPlayers(players);
            for (int i = 0; i < players.Count; i++)
            {
                if (Speaking(players[i].Id))
                {
                    speakingNames.Add(players[i].Name);
                    speakingIds.Add(players[i].Id);
                }
            }
            if (Speaking(HudNetRules.ME))
            {
                speakingNames.Insert(0, "YOU");
                speakingIds.Insert(0, HudNetRules.ME);
            }
            Vector2 low = CenterOf("talk", out Vector2 talk) ? talk : mic;
            float y = low.y + R + 26f;
            int beat = (int)(time * 8.0);
            bool calm = CalmMotion.Calm;
            for (int n = 0; n < speakingNames.Count; n++)
            {
                string who = speakingNames[n];
                float w = (float)TextW(who, 14, "bold") + 34f;
                ci.DrawRect(new Rect(low.x - R, y - SPEAK_ROW * 0.5f, w, SPEAK_ROW), A(HUD.PLATE_INK, HUD.PLATE));
                // [sp-voice, Unity only] the row's speaking indicator: its mark and name buzz with the voice, a sound ring
                // round the mark, the bars as loud as the voice. Calm (Android's animation scale 0): the bars stand at
                // Godot's lit height whenever the row shows, also while the row is listed before the voice plays (NetVoice
                // holds a phrase's first frame until START_FRAMES are queued) and in pauses under the threshold, where
                // hud_net.gd _draw_speaking's bars would step with the clock; a steady ring while the voice plays.
                TalkPulse tp = pulses.Showing(speakingIds[n]);
                var buzz = Vector2.zero;
                float k = 1f;
                if (tp != null)
                {
                    tp.Shake(calm, out double bx, out double by);
                    buzz = new Vector2((float)bx, (float)by);
                    k = calm ? 1f : 0.6f + 0.4f * (float)tp.Strength;
                    TalkLook.Rings(ci, new Vector2(low.x - R + 12.5f, y), 8f, tp, calm, UiKit.ACCENT);
                }
                for (int i = 0; i < 3; i++)
                {
                    float h = calm ? 6f + 5f * (i % 2 + 1) : 6f + 4f * ((i + beat) % 3);
                    h = Mathf.Max(h * k, 4f);
                    ci.DrawRect(new Rect(low.x - R + 6f + i * 5f + buzz.x, y - h * 0.5f + buzz.y, 3f, h), UiKit.ACCENT);
                }
                HudDraw.Text(ci, who, new Vector2(low.x - R + 26f, y) + buzz, 14, UiKit.TEXT, 0, 2);
                y += SPEAK_ROW + 4f;
            }
        }

        /// The team's live markers (Cloud.live_markers): a diamond in the player's colour with the distance, pinned to
        /// the screen's edge when off screen or behind.
        void DrawMarkers(ICanvas2D ci)
        {
            HudPlayer pl = hud.Player;
            Camera cam = pl?.Camera;
            if (link == null || cam == null)
                return;
            Vector2 vs = Size;
            ReadMarks();
            for (int i = 0; i < markers.Count; i++)
            {
                Vector3 w = markers[i].Value;
                double solid = foes.Solid(markers[i].Key, time);
                if (solid >= 0.0)
                {
                    if (solid > 0.0)
                        DrawFoeMark(ci, cam, vs, w, pl.Position, Math.Max(MemberNumber(markers[i].Key), 1), (float)solid);
                    continue;
                }
                bool behind = HUD.Behind(cam, w);
                Vector2 c = HudTeam.EdgePoint(HUD.Project(cam, w, vs.y), behind, vs, 48.0, out _);
                Color col = HudTeam.SlotColor(Math.Max(MemberNumber(markers[i].Key), 1));
                const float d = 13f;
                quad[0] = c + new Vector2(0f, -d);
                quad[1] = c + new Vector2(d, 0f);
                quad[2] = c + new Vector2(0f, d);
                quad[3] = c + new Vector2(-d, 0f);
                ci.DrawColoredPolygon(quad, new Color(0f, 0f, 0f, 0.45f));
                for (int k = 0; k < 4; k++)
                    quadIn[k] = c + (quad[k] - c) * 0.72f;
                ci.DrawColoredPolygon(quadIn, col);
                HudDraw.Text(ci, MetresText(Math.Round(Vector3.Distance(pl.Position, w), MidpointRounding.AwayFromZero)), c + new Vector2(0f, d + 11f), 12,
                    UiKit.TEXT, 1, 3, "bold");
            }
        }

        /// The chat's lines right of the score strip, as far as the gun's panel (no other word of the match stands there): who
        /// (orange: the opponent, blue: you, a teammate's colour) and what, wrapped, under the name where that one leaves too
        /// little room, fading out at the end. FEED_LINES rows at most, the newest: an older line goes early where long ones
        /// follow it.
        void DrawFeed(ICanvas2D ci)
        {
            Vector2 vs = Size;
            double u = HudLayout.Unit(G(vs));
            Rect strip = HUD.ScoreStrip(vs, u);
            float left = strip.xMax + (float)(0.015 * u), right = vs.x - 16f, y = strip.y + 5f;
            float gun = RectOf(HudLayout.WeaponMain(hud.Widget("weapons"), G(vs))).x;
            if (gun > left + 160f)
                right = Math.Min(right, gun - 8f);
            float room = right - left - 20f;
            int first = feed.Count;
            for (int n = first - 1, rows = 0; n >= 0 && time - feed[n].T <= FEED_S; n--)
            {
                rows += Rows(feed[n], room);
                if (rows > FEED_LINES && first < feed.Count)
                    break;
                first = n;
            }
            for (int n = first; n < feed.Count; n++)
            {
                FeedLine e = feed[n];
                float a = (float)GMath.Clampf(FEED_S - (time - e.T), 0.0, 1.0);
                int num = e.Num;
                string tag = e.All ? "ALL" : "";
                // [n] (the teammate's number box) or a small ALL tag, then NAME: and the line
                float lead = Lead(e);
                long stk = e.Stk;
                float whoW = lead + (float)TextW(e.WhoColon, 16, "bold");
                bool under = Under(e, room - whoW);
                float beside = under ? 0f : whoW;
                List<string> lines = stk >= 0 ? EmptyLine : Wrapped(e, room - beside, under);
                float h = 24f * (lines.Count + (under && stk < 0 ? 1 : 0));
                float w = whoW;
                for (int i = 0; i < lines.Count; i++)
                    w = Math.Max(w, beside + (float)TextW(lines[i], 16, "semi"));
                var box = new Rect(left, y - 2f, w + 20f, h + 4f);
                ci.DrawRect(box, A(HUD.PLATE_INK, HUD.PLATE * a));
                float x = box.x + 10f;
                var ink0 = new Color(0.05f, 0.05f, 0.06f, a);
                if (num > 0)
                {
                    ci.DrawRect(new Rect(x, y + 1f, 22f, 20f), A(HudTeam.SlotColor(num), a));
                    HudDraw.Text(ci, NumText(num), new Vector2(x + 11f, y + 11f), 14, A(HudTeam.SLOT_INK, a), 1, 0, "bold");
                }
                else if (tag.Length != 0)
                {
                    float tw = (float)TextW(tag, 11, "bold") + 10f;
                    ci.DrawRect(new Rect(x, y + 3f, tw, 16f), A(UiKit.ORANGE, 0.85 * a));
                    HudDraw.Text(ci, tag, new Vector2(x + tw * 0.5f, y + 11f), 11, ink0, 1, 0, "bold");
                }
                Color ink = e.Mine ? HUD.BLUE_TEXT : num > 0 ? HudTeam.SlotWord(num) : HUD.ORANGE_TEXT;
                HudDraw.Text(ci, e.WhoColon, new Vector2(x + lead, y + 11f), 16, A(ink, a), 0, 2);
                if (stk >= 0)
                {
                    // (a sticker: its icon, 0.06 of the screen's height, after the name or under it)
                    float ir = Size.y * 0.03f;
                    float bh = Math.Max(box.height, ir * 2f + 4f);
                    var on = new Rect(under ? box.x : box.xMax, under ? box.yMax : box.y, ir * 2f + 8f, bh);
                    ci.DrawRect(on, A(HUD.PLATE_INK, HUD.PLATE * a));
                    DrawSticker(ci, on.center, ir, stk);
                    h = Math.Max(h, on.yMax - box.y - 4f);
                }
                else
                {
                    for (int i = 0; i < lines.Count; i++)
                        HudDraw.Text(ci, lines[i], new Vector2(box.x + 10f + beside, y + 11f + 24f * (under ? i + 1 : i)), 16, A(UiKit.TEXT, a), 0, 2, "semi");
                }
                y += h + 8f;
            }
        }

        /// What stands before a feed line's name: [n] or the ALL tag, with the gap after it.
        float Lead(FeedLine e) => e.Num > 0 ? 30f : e.All ? (float)TextW("ALL", 11, "bold") + 16f : 0f;

        /// Whether a feed line's words, or its sticker, stand under its name: what is left of the row (`beside`) is too little, or
        /// they would need three rows and more there.
        bool Under(FeedLine e, float beside)
        {
            if (e.Stk >= 0)
                return beside < Size.y * 0.06f + 8f;
            double w = TextW(e.Text, 16, "semi");
            return w > beside && (beside < 100f || w > 2.6 * beside);
        }

        int Rows(FeedLine e, float room)
        {
            float beside = room - Lead(e) - (float)TextW(e.WhoColon, 16, "bold");
            bool under = Under(e, beside);
            return (e.Stk >= 0 ? 2 : Wrapped(e, under ? room : beside, under).Count) + (under ? 1 : 0);
        }

        /// The feed line's words wrapped to `maxW`, beside its name or `under` it (made again only when the width changes); what
        /// does not go on LINE_ROWS is left out, "..." says so.
        List<string> Wrapped(FeedLine e, double maxW, bool under)
        {
            if (!(Math.Abs(e.WrapW - maxW) < 0.01))
            {
                e.WrapW = maxW;
                WrapWords(measure, e.Text, 16, maxW, e.Lines);
                int most = under ? LINE_ROWS - 1 : LINE_ROWS;
                if (e.Lines.Count > most)
                {
                    e.Lines.RemoveRange(most, e.Lines.Count - most);
                    string last = e.Lines[most - 1] + "...";
                    while (last.Length > 3 && TextW(last, 16, "semi") > maxW)
                        last = last.Remove(last.Length - 4, 1);
                    e.Lines[most - 1] = last;
                }
            }
            return e.Lines;
        }

        /// wrap_words(text, font_size, max_w): words on lines no wider than max_w (a word longer than a line goes on in the next),
        /// measured on `m` (null: half an em a letter), into `into`.
        public static void WrapWords(ICanvas2D m, string text, int fontSize, double maxW, List<string> into)
        {
            into.Clear();
            string line = "";
            string[] words = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
            {
                string next = line.Length == 0 ? words[i] : line + " " + words[i];
                if (line.Length != 0 && Width(m, next, fontSize, "semi") > maxW)
                {
                    into.Add(line);
                    next = words[i];
                }
                while (next.Length > 1 && Width(m, next, fontSize, "semi") > maxW)
                {
                    int n = 1;
                    while (Width(m, next.Substring(0, n + 1), fontSize, "semi") <= maxW)
                        n++;
                    into.Add(next.Substring(0, n));
                    next = next.Substring(n);
                }
                line = next;
            }
            if (line.Length != 0 || into.Count == 0)
                into.Add(line);
        }

        // ------------------------------------------------------------------ helpers

        double TextW(string t, int size, string kind) => Width(measure, t, size, kind);

        static double Width(ICanvas2D m, string t, int size, string kind) =>
            m != null ? HudDraw.TextWidth(m, t, size, kind) : 0.5 * Math.Max(size, 6) * (t ?? "").Length;

        static string MetresText(double m)
        {
            long n = (long)m;
            if (n < 0 || n >= Metres.Length)
                return n.ToString(CultureInfo.InvariantCulture) + " M";
            return Metres[n] ??= n.ToString(CultureInfo.InvariantCulture) + " M";
        }

        static string NumText(int n)
        {
            if (n < 0 || n >= Nums.Length)
                return n.ToString(CultureInfo.InvariantCulture);
            return Nums[n] ??= n.ToString(CultureInfo.InvariantCulture);
        }

        static Color C(GColor g) => new Color(g.r, g.g, g.b, g.a);

        /// Color(col, a): `col` with its alpha replaced.
        static Color A(Color col, double a) => new Color(col.r, col.g, col.b, (float)a);

        static Vector2 V(GVec2 g) => new Vector2(g.x, g.y);

        static GVec2 G(Vector2 v) => new GVec2(v.x, v.y);

        static GRect2 G(Rect r) => new GRect2(r.x, r.y, r.width, r.height);

        static Rect RectOf(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        static Rect Merge(Rect a, Rect b) =>
            Rect.MinMaxRect(Math.Min(a.xMin, b.xMin), Math.Min(a.yMin, b.yMin), Math.Max(a.xMax, b.xMax), Math.Max(a.yMax, b.yMax));
    }
}
