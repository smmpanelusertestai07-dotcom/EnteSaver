// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineNetView.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// hud_net.gd's session side on the match server: the HUD's IHudNetLink (Game.session, cloud.gd, as hud_net.gd and hud.gd's
// online parts read and call it) over the online match being played (Arena: OnlineArenaView, its MatchView and clock).
// One for the app, as Godot's Game.session is reached from anywhere: NetarenaHooks registers it where the HUD looks it up
// (Services' IHudNetLink) and points it at each match it attaches; with no match (none yet, or its scene gone) it is no
// session.
//   InSession         the match's room welcomed this phone (WELCOME)
//   MyId              this phone's player id (the Cloud's my_id, the friend lists' id; "" without a Cloud)
//   SessionMulti      a DUO / SQUAD match: all-human, as cloud.gd's session_multi (the room runs no bots: every slot is a
//                     player's)
//   SessionRoster     the ROSTER as cloud.gd's dictionaries {"id", "name", "team"}: this phone's id on its own slot, another
//                     player's from OnlineArenaView.PlayerIdOf ("" while not known: the match server never says it); made
//                     again on a ROSTER, a new PlayerIdOf or new ids heard by the talk only
//   Opponent          the 1 vs 1's other player {"id", "name", "bundle": its outfit} ({} in a team match)
//   MatchPing         the round trip to the room (MatchClock's, smoothed over its PONGs), ms; -1 before the first
//   LinkTag           "": the state goes through the room, neither DIRECT nor RELAY, so no tag shows under the ping
//   Rejoining         RECONNECTING... over the HUD: Rejoin (NetarenaHooks: OnlineMatch.Rejoining, the way back of a
//                     lost line)
//   FriendAsked, RequestFriend   the Cloud's (Game.cloud_service()), for the HUD's ADD FRIEND while spectating
// The net marks over the fighters are theirs: AWAY (OnlineFighterView.Away: the ROSTER's player not connected, the HUD's
// "<NAME> RECONNECTING...", team_arena_net.gd _on_peer_away) and LEFT (OnlineTeamView: _on_member_left's "<NAME> LEFT" and
// the feed's LEFT line). stand_in_id has nothing to show here: the room decides every fighter, away or not.
// The talk is the match's OnlineTalk's (Talk: the relay match room keyed by the server match; see OnlineTalk.cs for who
// hears what): voice_mate(s), team_line_mates, send_chat, send_quick, send_sticker, send_marker and live_markers go to it,
// and what its room hears comes back through HearChat and HearSticker. Without one (no match, its scene gone) or out of
// its room, cloud.gd's answers out of a session: no mates for TEAM lines or voice (VoiceMate false, VoiceMates 0,
// TeamLineMates (0, 0)), nothing sent (every send "OFF": the HUD says CHAT IS OFF), no markers. The roster's ids are the
// ones the talk room heard on the seats (OnlineArenaView.PlayerIdOf: OnlineTalk.IdOf), made again when they change.
// Voice: NetVoice.hub(), the app's voice as the HUD reads it (HudNetRules.Hub(): null while the app has none, the HUD's
// no-voice look), as the 1 vs 1's SessionHudLink gives it.
// Allocates nothing per frame: the roster's dictionaries change only with the ROSTER or the ids the talk heard.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// The online match's session for the HUD (see the file's head).
    public sealed class OnlineNetView : IHudNetLink
    {
        /// The answer of a session whose chat is off (cloud.gd's send_chat and the others).
        public const string OFF = "OFF";

        readonly List<GDict> roster = new List<GDict>();
        GDict opponent = new GDict();
        OnlineArenaView builtFor;
        int builtVersion = -1;
        string builtMyId;
        Func<int, string> builtIds;
        OnlineTalk builtTalk;
        int builtHeard;

        /// The online match played now (null: no session).
        public OnlineArenaView Arena { get; set; }

        /// Whether this phone is rejoining its match (NetarenaHooks: OnlineMatch.Rejoining; null: never).
        public Func<bool> Rejoin;

        /// The talk of the match played now (NetarenaHooks; null, or its scene gone: no talk).
        public OnlineTalk Talk { get; set; }

        // the talk while its match's scene is there (Unity's null: a destroyed one is none)
        OnlineTalk TalkNow()
        {
            OnlineTalk t = Talk;
            return t != null ? t : null;
        }

        MatchView View
        {
            get
            {
                OnlineArenaView a = Arena;
                return a != null ? a.View : null;
            }
        }

        static Cloud CloudOf() => Services.TryGet(out Cloud c) ? c : null;

        // ------------------------------------------------------------------ the session

        public bool InSession
        {
            get
            {
                MatchView v = View;
                return v != null && v.HasWelcome;
            }
        }

        public string MyId => CloudOf()?.MyId ?? "";

        public bool SessionMulti
        {
            get
            {
                MatchView v = View;
                return v != null && v.TeamMode;
            }
        }

        public IReadOnlyList<GDict> SessionRoster
        {
            get
            {
                Build();
                return roster;
            }
        }

        public GDict Opponent
        {
            get
            {
                Build();
                return opponent;
            }
        }

        // cloud.gd's roster and opponent again when the ROSTER (or the match, this phone's id, or where the others' ids come
        // from) changed since
        void Build()
        {
            OnlineArenaView a = Arena;
            MatchView v = View;
            int version = a != null ? a.RosterVersion : -1;
            string me = MyId;
            Func<int, string> ids = a != null ? a.PlayerIdOf : null;
            OnlineTalk t = TalkNow();
            int heard = t != null ? t.IdsVersion : 0;
            if (ReferenceEquals(a, builtFor) && version == builtVersion && me == builtMyId && ReferenceEquals(ids, builtIds)
                && ReferenceEquals(t, builtTalk) && heard == builtHeard)
                return;
            builtFor = a;
            builtVersion = version;
            builtMyId = me;
            builtIds = ids;
            builtTalk = t;
            builtHeard = heard;
            roster.Clear();
            opponent = new GDict();
            if (v == null || !v.HasWelcome)
                return;
            for (int i = 0; i < v.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer p = ref v.Player(i);
                string id = p.Slot == v.Slot ? me : (ids?.Invoke(p.Slot) ?? "");
                roster.Add(new GDict { { "id", id }, { "name", p.Name ?? "" }, { "team", (long)p.Team } });
                if (!v.TeamMode && p.Slot != v.Slot && opponent.Count == 0)
                    opponent = new GDict { { "id", id }, { "name", p.Name ?? "" }, { "bundle", p.Outfit ?? "" } };
            }
        }

        public long MatchPing()
        {
            OnlineArenaView a = Arena;
            MatchClient c = a != null && a.Session != null ? a.Session.Client : null;
            if (c == null || !c.View.HasWelcome)
                return -1;
            double rtt = c.Clock.RttMs;
            return rtt > 0 ? GMath.Roundi(rtt) : -1;
        }

        public string LinkTag() => "";

        public bool Rejoining() => Rejoin != null && Rejoin();

        // ------------------------------------------------------------------ talk (OnlineTalk's)

        public bool VoiceMate(string id)
        {
            OnlineTalk t = TalkNow();
            return t != null && t.VoiceMate(id);
        }

        public long VoiceMates()
        {
            OnlineTalk t = TalkNow();
            return t != null ? t.VoiceMates() : 0;
        }

        public (long Mates, long Takers) TeamLineMates()
        {
            OnlineTalk t = TalkNow();
            return t != null ? t.TeamLineMates() : (0, 0);
        }

        public event Action<string, string, bool> ChatFrom;
        public event Action<long, string> StickerFrom;

        /// A chat line of another player heard (cloud.gd chat_from): to the HUD.
        public void HearChat(string text, string fromId, bool teamOnly) => ChatFrom?.Invoke(text, fromId, teamOnly);

        /// A sticker of another player heard (cloud.gd sticker_from): to the HUD.
        public void HearSticker(long id, string fromId) => StickerFrom?.Invoke(id, fromId);

        public string SendChat(string text, bool teamOnly = false)
        {
            OnlineTalk t = TalkNow();
            return t != null ? t.SendChat(text, teamOnly) : OFF;
        }

        public string SendQuick(long id, bool teamOnly = false)
        {
            OnlineTalk t = TalkNow();
            return t != null ? t.SendQuick(id, teamOnly) : OFF;
        }

        public string SendSticker(long id)
        {
            OnlineTalk t = TalkNow();
            return t != null ? t.SendSticker(id) : OFF;
        }

        public string SendMarker(Vector3 pos)
        {
            OnlineTalk t = TalkNow();
            return t != null ? t.SendMarker(pos) : OFF;
        }

        public void LiveMarkers(List<KeyValuePair<string, Vector3>> into)
        {
            OnlineTalk t = TalkNow();
            if (t != null)
                t.LiveMarkers(into);
            else
                into?.Clear();
        }

        // ------------------------------------------------------------------ friends (Game.cloud_service())

        public bool FriendAsked(string id)
        {
            Cloud c = CloudOf();
            return c != null && !string.IsNullOrEmpty(id) && c.FriendAsked(id);
        }

        public bool RequestFriend(string id)
        {
            Cloud c = CloudOf();
            return c != null && !string.IsNullOrEmpty(id) && c.RequestFriend(id);
        }

        /// NetVoice.hub(): the app's voice (HudNetRules.Hub(); null while there is none).
        public IHudVoice Voice => HudNetRules.Hub();
    }
}
