// duelnet lane (STEP 2): Game.session as the match HUD reads and calls it (scripts/hud_net.gd on main, 50e2852; the
// file's last commit 5015257) in the 1 vs 1 against another phone (PLAY WITHOUT INTERNET): cloud.gd's members by the
// mirror rule over the arena's ISession, as the HUD's IHudNetLink (Game/Contracts/HudNetContracts.cs; Voice is
// NetVoice.hub(): HudNetRules.Hub()). The LAN lobby registers it with the session it starts (App's
// LanHooks.SetSession: Services.Register<IHudNetLink>(new SessionHudLink(session))) and leaves it to the next one.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.Game
{
    /// <summary>
    /// The match HUD's session in a 1 vs 1 over an ISession: the ping of the path the match state takes (match_ping:
    /// grey while it is not measured), its tag ("LOCAL" on the LAN: link_tag), RECONNECTING while this phone is back
    /// from being away (rejoining), the chat lines, the quick chat and the stickers both ways. A 1 vs 1 has no roster and
    /// no teammate (voice_mate is false for the other player unless a co-op team shares the session, which the LAN never
    /// does): no GROUP voice, no TEAM lines and no map markers ("NO TEAM"). The watched player of a spectator
    /// (watched_player_id) stays "" in the 1 vs 1 (Arena.WatchedPlayerId).
    /// </summary>
    public sealed class SessionHudLink : IHudNetLink
    {
        static readonly IReadOnlyList<GDict> NoRoster = Array.Empty<GDict>();

        readonly ISession session;
        long markerOutMs = -100000;     // _marker_out_ms := -100000 (never set in a 1 vs 1: no marker goes out)

        public SessionHudLink(ISession session)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
        }

        /// <summary>The session this link reads.</summary>
        public ISession Session => session;

        /// <summary>in_session.</summary>
        public bool InSession => session.InSession;

        /// <summary>my_id.</summary>
        public string MyId => session.MyId;

        /// <summary>session_multi: never in the 1 vs 1 session.</summary>
        public bool SessionMulti => false;

        /// <summary>session_roster: none in the 1 vs 1 session.</summary>
        public IReadOnlyList<GDict> SessionRoster => NoRoster;

        /// <summary>opponent: the other player {"id", "name", "bundle"}.</summary>
        public GDict Opponent => session.Opponent;

        /// <summary>voice_mate(id): the other player of a 1 vs 1 is nobody's teammate.</summary>
        public bool VoiceMate(string id) => false;

        /// <summary>voice_mates(): none.</summary>
        public long VoiceMates() => 0;

        /// <summary>team_line_mates(): [0, 0].</summary>
        public (long Mates, long Takers) TeamLineMates() => (0, 0);

        /// <summary>match_ping().</summary>
        public long MatchPing() => session.MatchPing();

        /// <summary>link_tag().</summary>
        public string LinkTag() => session.LinkTag();

        /// <summary>rejoining().</summary>
        public bool Rejoining() => session.Rejoining();

        /// <summary>signal chat_from(text, from_id, team_only).</summary>
        public event Action<string, string, bool> ChatFrom
        {
            add => session.ChatFrom += value;
            remove => session.ChatFrom -= value;
        }

        /// <summary>signal sticker_from(id, from_id).</summary>
        public event Action<long, string> StickerFrom
        {
            add => session.StickerFrom += value;
            remove => session.StickerFrom -= value;
        }

        /// <summary>send_chat(text, team_only).</summary>
        public string SendChat(string text, bool teamOnly = false) => session.SendChat(text, teamOnly);

        /// <summary>send_quick(id, team_only).</summary>
        public string SendQuick(long id, bool teamOnly = false) => session.SendQuick(id, teamOnly);

        /// <summary>send_sticker(id).</summary>
        public string SendSticker(long id) => session.SendSticker(id);

        /// <summary>
        /// send_marker(pos): "OFF" out of the session, "WAIT" within Cloud.MARKER_EVERY_MS of the last marker (in a 1 vs 1
        /// none ever goes out: the clock starts at -100000 ms, so never), else "NO TEAM" (voice_mates() is 0).
        /// </summary>
        public string SendMarker(Vector3 pos)
        {
            if (!session.InSession)
                return "OFF";
            long now = (long)(FighterBase.Clock() * 1000.0);
            if (now - markerOutMs < Cloud.MARKER_EVERY_MS)
                return "WAIT";
            return "NO TEAM";
        }

        /// <summary>live_markers() into `into` (cleared first): none in a 1 vs 1 (only a teammate's or this phone's own).</summary>
        public void LiveMarkers(List<KeyValuePair<string, Vector3>> into)
        {
            into?.Clear();
        }

        /// <summary>
        /// friend_asked(id): Game.cloud_service()'s (hud.gd asks the online service's friends, not this session's): the
        /// game's Cloud as Services holds it once made (NetHost.CloudService), as the online match's OnlineNetView reads
        /// it; false without one or without an id.
        /// </summary>
        public bool FriendAsked(string id)
        {
            Cloud c = GameCloud();
            return c != null && !string.IsNullOrEmpty(id) && c.FriendAsked(id);
        }

        /// <summary>request_friend(id): Game.cloud_service()'s (see FriendAsked); true when the request went out.</summary>
        public bool RequestFriend(string id)
        {
            Cloud c = GameCloud();
            return c != null && !string.IsNullOrEmpty(id) && c.RequestFriend(id);
        }

        /// <summary>Game.cloud: the online service's Cloud once the app made it (null before, and in a test without one).</summary>
        static Cloud GameCloud() => Services.TryGet(out Cloud c) ? c : null;

        /// <summary>NetVoice.hub(): the app's voice (the HUD's TALK / SPEAKER and the hold to talk).</summary>
        public IHudVoice Voice => HudNetRules.Hub();
    }
}
