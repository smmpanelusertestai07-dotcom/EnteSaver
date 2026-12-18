// sp-talk lane: Assets/WolfArena/Scripts/Game/Contracts/HudVoiceChannel.cs, a CONTRACT beside IHudNetLink
// (HudNetContracts.cs), assembly WolfArena.Game.
// What the match HUD reads of the voice's channel and of the match's talk, besides IHudNetLink and IHudVoice:
//  - VoiceChannel is NetVoice.channel() (net_voice.gd channel): "match" while Game.session is in a session, "group" while
//    the lobby group's or custom room's voice is ready (Game.cloud.voice_group_ready()), else "".
//  - GroupMates is voice_buttons.gd channel_players' "group" branch: Game.cloud.group_members() without this phone's own
//    entry, for the voice rows under the voice buttons, the speaking names and the voice popup's players while the channel
//    is "group".
//  - TalkToAll says whether the match's talk reaches every player of the match: false in an online match while talk with
//    strangers is off (Core.Rules' TalkReach) and a stranger plays in it; the HUD then hides what would reach everyone.
// It is optional: a voice without it (the HUD tests' fakes) keeps the session roster's rows and every tab. HudNetRules.Hub()
// gives it over NetVoice (its HubView).
using System.Collections.Generic;

namespace WolfArena.Game
{
    /// NetVoice's channel, the GROUP channel's players and the match talk's reach for the match HUD (see the file's head).
    public interface IHudVoiceChannel
    {
        /// NetVoice.channel(): "match", "group" or "".
        string VoiceChannel { get; }

        /// Game.cloud.group_members() without this phone's own entry, each (id, name), into `into` (cleared first; nothing
        /// while the channel is not "group"). The HUD asks every frame: it allocates nothing.
        void GroupMates(List<KeyValuePair<string, string>> into);

        /// Whether the match session's talk reaches every player of the match (true out of a session).
        bool TalkToAll { get; }
    }
}
