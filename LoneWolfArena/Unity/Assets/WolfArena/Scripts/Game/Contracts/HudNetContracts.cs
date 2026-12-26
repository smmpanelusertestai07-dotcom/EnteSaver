// CONTRACT (the hud lane's own): Assets/WolfArena/Scripts/Game/Contracts/HudNetContracts.cs
// What the match HUD's network layer (HudNet: scripts/hud_net.gd) and hud.gd's online parts (_draw_away,
// spectate_friend_state, spectate_add_friend) use of an online match, by the mirror rule (snake_case -> PascalCase,
// the same parameters and answers):
//  - IHudNetLink is Game.session (cloud.gd: the match's session, its chat lines, stickers and map markers, the ping
//    and its DIRECT / RELAY tag, the friends' requests) with NetVoice.hub() (Voice). UI.Hud may not reference Net or
//    Net.Protocol (AGENTS.txt), so whoever brings an online match to the HUD implements it over Cloud and registers
//    it as Godot's autoload is reached: Services.Register<IHudNetLink>(link). Until one is registered the HUD has no
//    session (Godot's Game.session == null): online it shows CHAT and MUTE (their panel says CHAT IS OFF), no voice,
//    a grey ping. (Unity's Cloud has the session's roster, voice_mate(s) and team_line_mates; its match half,
//    match_ping, link_tag, send_chat / send_quick / send_sticker / send_marker, live_markers and rejoining, comes with
//    the online lane's match.)
//  - IHudVoice is the NetVoice hub's instance half (ptt_held, capturing, no_input, mic_refused, toggle_speaker,
//    ask_mic, set_mic_mode, set_speaker_mode, set_push_to_talk; speaking(id), static in Godot, reads the hub):
//    HudNetRules.Hub() makes it over Net.Protocol's NetVoice.Hub.
//  - HudNetRules forwards what is static in net_chat.gd, net_ping.gd, net_voice.gd and cloud.gd (Net.Protocol's
//    NetChat, NetPing, NetVoice and Cloud), so the HUD reads the game's own tables, never a copy.
//  - IAwayFighterView is RemoteFighter.away (hud.gd _draw_away; the arena's watched_player_id is IArenaView's).
// Positions are Unity world space (a link that sends Godot's converts them).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// Game.session (cloud.gd) as the match HUD reads and calls it (hud_net.gd, hud.gd's online parts).
    public interface IHudNetLink
    {
        /// in_session: this phone is in a match session.
        bool InSession { get; }
        /// my_id: this phone's player id.
        string MyId { get; }
        /// session_multi: an all-human DUO / SQUAD match (a roster), not the 1 vs 1 session.
        bool SessionMulti { get; }
        /// session_roster: the all-human match's players, each {"id", "name", "team"} (cloud.gd's dictionaries).
        IReadOnlyList<GDict> SessionRoster { get; }
        /// opponent: the 1 vs 1's other player {"id", "name", "bundle"}.
        GDict Opponent { get; }
        /// voice_mate(id): that player counts as GROUP for voice (a teammate of this match).
        bool VoiceMate(string id);
        /// voice_mates(): how many players count as GROUP in the match.
        long VoiceMates();
        /// team_line_mates(): the live teammates and how many of them take TEAM lines.
        (long Mates, long Takers) TeamLineMates();
        /// match_ping(): the round trip of the path the match state takes, ms (-1: offline or not measured).
        long MatchPing();
        /// link_tag(): "DIRECT", "DIRECT n/m" or "RELAY".
        string LinkTag();
        /// rejoining(): this phone is rejoining its match (RECONNECTING...).
        bool Rejoining();
        /// signal chat_from(text, from_id, team_only): a chat line of another player.
        event Action<string, string, bool> ChatFrom;
        /// signal sticker_from(id, from_id): a sticker (NetChat.STICKERS id) of another player.
        event Action<long, string> StickerFrom;
        /// send_chat(text, team_only): "" when it went out, else why not ("WAIT", "OFF", "EMPTY", "NO TEAM", "OLD TEAM").
        string SendChat(string text, bool teamOnly = false);
        /// send_quick(id, team_only): a quick phrase by id, the same answers.
        string SendQuick(long id, bool teamOnly = false);
        /// send_sticker(id): "" when it went out, else "WAIT", "OFF" or "EMPTY".
        string SendSticker(long id);
        /// send_marker(pos): the player's map marker to the own team; "" when placed, else "WAIT", "OFF", "NO TEAM".
        string SendMarker(Vector3 pos);
        /// live_markers(): the team's markers still live (the expired ones go), each player id with its point, into
        /// `into` (cleared first; the HUD asks every frame: no new list).
        void LiveMarkers(List<KeyValuePair<string, Vector3>> into);
        /// friend_asked(id) (Game.cloud_service()): a friend request to that player is waiting.
        bool FriendAsked(string id);
        /// request_friend(id) (Game.cloud_service()): sends a friend request; true when it went out.
        bool RequestFriend(string id);
        /// NetVoice.hub() while this session has voice (null: none).
        IHudVoice Voice { get; }
    }

    /// NetVoice.hub(): the voice's instance half the match HUD reads and calls (net_voice.gd).
    public interface IHudVoice
    {
        /// ptt_held: PUSH TO TALK's TALK is held (the microphone sends only then).
        bool PttHeld { get; set; }
        /// capturing: the microphone (or the test tone) runs.
        bool Capturing { get; }
        /// no_input: capturing, but the microphone gives nothing (NO_INPUT_NOTE).
        bool NoInput { get; }
        /// signal mic_refused: Android refused the microphone.
        event Action MicRefused;
        /// toggle_speaker(): the match's speaker button: OFF, and back to what it was.
        void ToggleSpeaker();
        /// ask_mic(): true when the microphone may run now, else asks for it.
        bool AskMic();
        /// set_mic_mode(m) (OFF, ALL, GROUP).
        void SetMicMode(int m);
        /// set_speaker_mode(m).
        void SetSpeakerMode(int m);
        /// set_push_to_talk(on).
        void SetPushToTalk(bool on);
        /// speaking(id): that player was heard within SPEAKING_MS (ME: this phone's own voice going out).
        bool Speaking(string id);
    }

    /// [Unity only, lan21] NetVoice.MicNote for the match HUD: a note about the microphone the voice decided on (a LOCAL
    /// match's MIC tap without the permission, PLAY WITHOUT INTERNET's mic check). Optional, as IHudVoiceChannel: a voice
    /// without it (the HUD tests' other fakes) has no such notes. HudNetRules.Hub() gives it over NetVoice (its HubView).
    public interface IHudMicNotes
    {
        event Action<string> MicNote;
    }

    /// RemoteFighter.away: the fighter's player is away (frozen until it is back: RECONNECTING).
    public interface IAwayFighterView
    {
        bool Away { get; }
    }

    /// What is static in net_chat.gd, net_ping.gd, net_voice.gd and cloud.gd, forwarded from Net.Protocol for the HUD.
    public static class HudNetRules
    {
        // ---- NetChat (net_chat.gd)
        public static long MATCH_MAX => NetChat.MATCH_MAX;
        public static double RATE_S => NetChat.RATE_S;
        public static IReadOnlyList<string> QUICK => NetChat.QUICK;
        public static IReadOnlyList<string> TEAM_QUICK => NetChat.TEAM_QUICK;
        public static long TEAM_BASE => NetChat.TEAM_BASE;
        public static IReadOnlyList<string> STICKERS => NetChat.STICKERS;
        public static string Clean(string t, long maxLen) => NetChat.Clean(t, maxLen);
        public static string QuickText(long id) => NetChat.QuickText(id);
        public const long DOWN_HERE = NetChat.DOWN_HERE;
        public static bool StickerOk(long id) => NetChat.StickerOk(id);

        // ---- NetPing (net_ping.gd's rules; its drawing is the HUD's)
        public static GColor PingColor(long ms) => NetPing.Color(ms);
        public static long PingBars(long ms) => NetPing.Bars(ms);
        public static string PingLabel(long ms) => NetPing.Label(ms);
        public static GColor PING_GREEN => NetPing.GREEN;
        public static GColor PING_UNLIT => NetPing.UNLIT;

        // ---- NetVoice (net_voice.gd's statics: the settings, the session's mutes)
        public const int OFF = NetVoice.OFF;
        public const int ALL = NetVoice.ALL;
        public const int GROUP = NetVoice.GROUP;
        public const string ME = NetVoice.ME;
        public const string NO_INPUT_NOTE = NetVoice.NO_INPUT_NOTE;
        public const string NO_INPUT_MARK = NetVoice.NO_INPUT_MARK;    // [lan21] Godot's NO_INPUT_NOTE: the mic's mark
        public static IReadOnlyList<string> MODE_NAMES => NetVoice.MODE_NAMES;
        /// [Unity only] What the player reads for them: the friends of a match are his TEAM.
        public static readonly IReadOnlyList<string> MODE_WORDS = new[] { "OFF", "ALL", "TEAM" };
        public static int MicMode(GameState g) => NetVoice.MicMode(g);
        public static int SpeakerMode(GameState g) => NetVoice.SpeakerMode(g);
        public static bool PushToTalk(GameState g) => NetVoice.PushToTalk(g);
        public static bool IsMuted(string id, GameState g) => NetVoice.IsMuted(id, g);
        public static void SetMuted(string id, bool on) => NetVoice.SetMuted(id, on);

        // ---- Cloud (cloud.gd's marker rules)
        public const long MARKER_EVERY_MS = Cloud.MARKER_EVERY_MS;
        public const double MARKER_MAX_M = Cloud.MARKER_MAX_M;

        /// NetVoice.hub() as IHudVoice: the game's hub (NetVoice.Hub), null while there is none.
        public static IHudVoice Hub()
        {
            NetVoice hub = NetVoice.Hub;
            if (hub == null)
                return null;
            if (hubView == null || hubView.Of != hub)
                hubView = new HubView(hub);
            return hubView;
        }

        static HubView hubView;

        /// [sp-voice] IVoiceLevels too: the HUD's speaking indicators (NetVoice.TalkLevel, TalkHeld, MutedThisSession).
        sealed class HubView : IHudVoice, IVoiceLevels, IHudVoiceChannel,   // [sp-talk] IHudVoiceChannel (HudVoiceChannel.cs)
            IHudMicNotes                                                     // [lan21]
        {
            public readonly NetVoice Of;

            public HubView(NetVoice hub)
            {
                Of = hub;
            }

            public bool PttHeld
            {
                get => Of.PttHeld;
                set => Of.PttHeld = value;
            }

            public bool Capturing => Of.Capturing;
            public bool NoInput => Of.NoInput;

            public event Action MicRefused
            {
                add => Of.MicRefused += value;
                remove => Of.MicRefused -= value;
            }

            public event Action<string> MicNote                              // [lan21]
            {
                add => Of.MicNote += value;
                remove => Of.MicNote -= value;
            }

            public void ToggleSpeaker() => Of.ToggleSpeaker();
            public bool AskMic() => Of.AskMic();
            public void SetMicMode(int m) => Of.SetMicMode(m);
            public void SetSpeakerMode(int m) => Of.SetSpeakerMode(m);
            public void SetPushToTalk(bool on) => Of.SetPushToTalk(on);
            public bool Speaking(string id) => NetVoice.Speaking(id);
            public double TalkLevel(string id) => Of.TalkLevel(id);
            public bool TalkHeld => Of.TalkHeld;
            public bool MutedHere(string id) => NetVoice.MutedThisSession(id);
            public string VoiceChannel => Of.Channel();                                                // [sp-talk]
            public void GroupMates(List<KeyValuePair<string, string>> into) => Of.GroupMates(into);   // [sp-talk]
            public bool TalkToAll => Of.TalkToAll();                                                   // [sp-talk]
        }
    }
}
