// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanSession.cs. game.gd's Game.session = lan (lobby_lan.gd
// _on_session) as the arena reads it: the duelnet lane's ISession (Game/Arena/ISession.cs on its branch: cloud.gd's
// members by the mirror rule) over a Lan's Cloud, member for member, with what the LAN changes of Cloud's rules (Local,
// resume_allowed() false, link_tag() "LOCAL"). Its members have ISession's names and signatures, so the Game side only
// adds the interface: App's `sealed class LanArenaSession : LanSession, ISession` (LanHooks.cs), which
// LanHooks.SetSession puts in Arena.GameSession (and the match HUD's SessionHudLink over it).
// STEP 4: send_chat, send_quick and send_sticker are the match room's talk (Cloud.MatchRoom.Talk.cs's sending half), on
// the Lan's connection; the match's voice goes out through the voice hub (NetVoice's "match" channel: Cloud.SendVoice).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// <summary>
    /// The session of a PLAY WITHOUT INTERNET match as the arena and the match HUD use it: its Lan's Cloud (the match
    /// room over the local network: Lan.Cloud) under ISession's names. Events added here are added to the Cloud's own,
    /// so the arena listening here is the Cloud's arena listening (Cloud.ArenaListens).
    /// </summary>
    public class LanSession
    {
        readonly Lan lan;

        public LanSession(Lan lan)
        {
            this.lan = lan ?? throw new ArgumentNullException(nameof(lan));
        }

        /// <summary>The Lan this session is (Game.session is Lan).</summary>
        public Lan Lan => lan;

        Cloud C => lan.Cloud;

        public bool InSession => C.InSession;
        public bool IsHost => C.IsHost;

        /// <summary>Game.local_match(): always (this session is a Lan's).</summary>
        public bool Local => true;

        public string MyId => C.MyId;
        public GDict Opponent => C.Opponent;
        public List<object> Queue => C.Queue;
        public bool Resumed => C.Resumed;
        public GDict ResumeNote => C.ResumeNote;
        public string LastEndReason => C.LastEndReason;
        public List<object> RejoinNotice => C.RejoinNotice;
        public double StateInterval => C.StateInterval;
        public long LastStateSentMs => C.LastStateSentMs;
        public long PeerRtt => C.PeerRtt;
        public long RelayRtt => C.RelayRtt;

        public event Action<string, List<object>> EventReceived
        {
            add => C.EventReceived += value;
            remove => C.EventReceived -= value;
        }

        public event Action<float[]> StateReceived
        {
            add => C.StateReceived += value;
            remove => C.StateReceived -= value;
        }

        public event Action<string> SessionEnded
        {
            add => C.SessionEnded += value;
            remove => C.SessionEnded -= value;
        }

        public event Action<string, bool> PeerAwayChanged
        {
            add => C.PeerAwayChanged += value;
            remove => C.PeerAwayChanged -= value;
        }

        public event Action<string, string, bool> ChatFrom
        {
            add => C.ChatFrom += value;
            remove => C.ChatFrom -= value;
        }

        public event Action<long, string> StickerFrom
        {
            add => C.StickerFrom += value;
            remove => C.StickerFrom -= value;
        }

        /// <summary>An emote of the other player's, and this one's to them (Cloud.Emotes.cs).</summary>
        public event Action<int, string> EmoteFrom
        {
            add => C.EmoteFrom += value;
            remove => C.EmoteFrom -= value;
        }

        public string SendEmote(long emote) => C.SendEmote(emote);

        public void SendEvent(string kind, List<object> data = null) => C.SendEvent(kind, data);
        public bool SendState(float[] state) => C.SendState(state);
        public void EndSession(string reason = "left") => C.EndSession(reason);
        public bool Rejoining() => C.Rejoining();
        public void Rejoined() => C.Rejoined();
        public long MatchSeed(string what) => C.MatchSeed(what);

        public void NoteMatch(bool counted, long mine, long theirs, string mode, long roundOn = 0, string picks = "", string modeId = "lonewolf")
            => C.NoteMatch(counted, mine, theirs, mode, roundOn, picks, modeId);

        public void MatchRecorded() => C.MatchRecorded();
        public bool AppPaused() => C.AppPaused();

        /// <summary>resume_allowed(): never (a local match cannot be entered again after a restart: Lan.ResumeAllowed).</summary>
        public bool ResumeAllowed() => lan.ResumeAllowed();

        public long MatchPing() => C.MatchPing();

        /// <summary>link_tag(): "LOCAL" (Lan.LinkTag).</summary>
        public string LinkTag() => lan.LinkTag();

        /// <summary>send_chat(text, team_only): the match room's chat line ("" sent, else "OFF", "EMPTY", "WAIT", "NO TEAM",
        /// "OLD TEAM").</summary>
        public string SendChat(string text, bool teamOnly = false) => C.SendChat(text, teamOnly);

        /// <summary>send_quick(id, team_only): a quick phrase by its id (the same answers).</summary>
        public string SendQuick(long id, bool teamOnly = false) => C.SendQuick(id, teamOnly);

        /// <summary>send_sticker(id): a sticker by its id (the same answers).</summary>
        public string SendSticker(long id) => C.SendSticker(id);
    }
}
