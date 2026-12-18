// sp-talk lane: Assets/WolfArena/Scripts/UI.Hud/HudNet.Talk.cs, the HUD network layer's part for the voice's channel and
// the match talk's reach (the hud lane's HudNet calls it from a few lines marked [sp-talk]). Both come from the voice's
// optional IHudVoiceChannel (Game/Contracts/HudVoiceChannel.cs); a voice without it keeps HudNet's own answers.
//  - voice_buttons.gd channel_players: while NetVoice's channel is "group" the voice rows under the voice buttons, the
//    speaking names and the voice popup's players are the lobby group's members (Game.cloud.group_members() without this
//    phone's own entry); while it is "" there are none; on "match" HudNet lists the session's roster as before.
//  - Talk with strangers (Unity only, Core.Rules' TalkReach, owner question Q15): while the match's talk does not reach
//    every player, what would reach everyone is hidden, not greyed: the chat's ALL tab and the bubble's TEAM / ALL switch
//    (the chat's channel stays TEAM), the stickers (Godot sends them to everyone), and with no teammate to talk to the
//    chat, quick chat, mute and voice buttons too.
// Wired in HudNet.cs (Shown, ChannelPlayers, SetChannel, Tick) and HudNet.Panels.cs (the chat panel's tabs and hint, the
// bubble's STICK tab and TEAM / ALL switch, MIC MODE's ALL), each line marked [sp-talk].
// Allocates nothing per frame: the group's members go through one list of its own.
using System.Collections.Generic;
using WolfArena.Game;

namespace WolfArena.UI.Hud
{
    public sealed partial class HudNet
    {
        readonly List<KeyValuePair<string, string>> groupMates = new List<KeyValuePair<string, string>>(4);

        /// The voice's channel and the talk's reach (null: a voice without them).
        IHudVoiceChannel VoiceChannelOf => voice as IHudVoiceChannel;

        /// voice_buttons.gd channel_players' "group" and "" branches into `into` (cleared by the caller): true when the
        /// voice's channel is not "match" (`into` then holds the group's other members, or nothing), false when the
        /// session's roster gives the players (the channel is "match", or the voice does not say).
        bool ChannelPlayersOutOfMatch(List<ChannelPlayer> into)
        {
            IHudVoiceChannel vc = VoiceChannelOf;
            if (vc == null || vc.VoiceChannel == "match")
                return false;
            if (vc.VoiceChannel != "group")
                return true;
            vc.GroupMates(groupMates);
            for (int i = 0; i < groupMates.Count; i++)
                into.Add(new ChannelPlayer { Id = groupMates[i].Key, Name = groupMates[i].Value });     // (every member but "me")
            return true;
        }

        /// Whether the match's talk reaches every player (Core.Rules' TalkReach): true out of an online match's talk room,
        /// and for a voice that does not say.
        public bool TalkToAll()
        {
            IHudVoiceChannel vc = VoiceChannelOf;
            return vc == null || vc.TalkToAll;
        }

        /// Whether the chat has the ALL channel: always, but while talk with strangers is off and a stranger plays.
        bool AllTab() => TalkToAll();

        /// Whether anyone hears this phone's talk: everyone, or the teammates (TeamTabs). With nobody (an online 1 vs 1
        /// against a stranger while talk with strangers is off) the talk's buttons are hidden.
        bool TalkHeard() => TalkToAll() || TeamTabs();

        /// The chat's channel while ALL is hidden: TEAM, as soon as there is a teammate.
        void KeepTeamChannel()
        {
            if (channel == "all" && !AllTab() && TeamTabs())
                SetChannel("team", false);
        }

        /// The text field's hint without the TEAM / ALL tabs: where the line goes.
        string LoneHint() => channel == "team" && TeamTabs() ? "MESSAGE TO YOUR TEAM" : "TYPE A MESSAGE";
    }
}
