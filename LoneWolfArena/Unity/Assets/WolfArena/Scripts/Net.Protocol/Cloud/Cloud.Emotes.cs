// The emotes the players make for each other to see (not in the Godot game): one number (Core.Rules/Character/Emotes.cs; -1: he
// stops), on the line a match's room and a team have anyway: "em" {"i"} to everyone in the match, "gem" {"i"} to the team in
// the lobby. No words travel with it, nothing a player wrote, so everybody in the match sees it, the other team too. An app
// without emotes lets both kinds pass (CloudEmoteTests, first half): no new protocol number.
// It is a picture only: a phone that gets one plays it on that player's figure as soon as he stands (OnlineFighters), and it
// changes nothing else. A number that is no emote's, one from a player muted or blocked here, and more than one in
// Emotes.GAP seconds from the same player are dropped.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        internal const string EMOTE_KIND = "em", GROUP_EMOTE_KIND = "gem";

        /// One in Emotes.GAP seconds from a player over any time; one that comes a little early (the way it took) counts too.
        const double EMOTE_RATE = 1.0 / Emotes.GAP, EMOTE_BURST = 1.25;

        long emoteOutMs = -1, groupEmoteOutMs = -1;

        /// Player `id` of this match makes emote `e` (Emotes.None: he stops the one that goes on).
        public event Action<int, string> EmoteFrom;

        /// Member `id` of this phone's team, or of its room, makes emote `e` in the lobby.
        public event Action<int, string> GroupEmoteFrom;

        /// This phone's player makes emote `e` in the match (Emotes.None: he stops). "" when it went, else why not ("OFF": no
        /// match, "EMPTY": no such emote, "WAIT": the last one went less than Emotes.GAP seconds ago).
        public string SendEmote(long e)
        {
            if (!InSession)
                return "OFF";
            if (!EmoteOk(e))
                return "EMPTY";
            if (!EmoteDue(ref emoteOutMs))
                return "WAIT";
            RoomSend(new GDict { ["k"] = EMOTE_KIND, ["i"] = e });
            return "";
        }

        /// This phone's player makes emote `e` in the lobby, for his team ("NO GROUP", "OFFLINE", "EMPTY", "WAIT" or "").
        public string SendGroupEmote(long e)
        {
            if (Grp.IsEmpty() || GV.Truthy(Grp.Get("joining", false)))
                return "NO GROUP";
            if (!Connected)
                return "OFFLINE";
            if (!EmoteOk(e))
                return "EMPTY";
            if (!EmoteDue(ref groupEmoteOutMs))
                return "WAIT";
            GroupSend(new GDict { ["k"] = GROUP_EMOTE_KIND, ["i"] = e });
            return "";
        }

        bool EmoteDue(ref long lastMs)
        {
            long now = clock.TicksMs;
            if (lastMs >= 0 && now - lastMs < (long)(Emotes.GAP * 1000.0))
                return false;
            lastMs = now;
            return true;
        }

        // a whole number that is an emote's, or Emotes.None
        static bool EmoteOk(object i) => NetGroup.Whole(i) && GV.Float(i) >= Emotes.None && GV.Float(i) < Emotes.Count;

        // an "em" (match) or "gem" (team) from `f`, whose packet its room has let through
        void OnEmote(GDict d, string f, bool group)
        {
            object i = d.Get("i");
            if (f == "" || f == MyId || !EmoteOk(i) || Silenced(f) || !Bucket((group ? "ge" : "em") + f, EMOTE_RATE, EMOTE_BURST))
                return;
            (group ? GroupEmoteFrom : EmoteFrom)?.Invoke((int)GV.Int(i), f);
        }
    }
}
