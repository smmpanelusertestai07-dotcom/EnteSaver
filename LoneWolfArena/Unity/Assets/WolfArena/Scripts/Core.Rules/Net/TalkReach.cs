// sp-talk lane (Unity only, no Godot source): who the talk of an online match on the match server reaches. The Godot game's
// match room reaches every player of the match (cloud.gd send_chat, send_quick, send_sticker and send_voice to everyone:
// the other team and a 1 vs 1's opponent too). The owner holds that part back until he answers question Q15 (talk with
// strangers: players who are neither teammates nor group mates, and a 1 vs 1's opponent). Until then STRANGERS is false
// and the match's talk reaches only the player's own team, end to end under each sender's GROUP key: TEAM chat lines
// ("tc"), team quick phrases ("tq"), map markers ("tm") and team voice ("vg"). Nothing goes to everyone: no ALL chat line
// ("chat"), no quick phrase to all ("qc"), no sticker ("stk", which Godot only ever sends to all) and no voice to all
// ("vo": the MIC's ALL sends to the team instead), and nothing of those kinds is taken from anyone. The players' ids
// still go to every seat as in Godot (public lobby data: the results' ADD FRIEND and REPORT need the opponent's): they
// are no talk.
// BEFORE THIS GOES ON: the talk room's keys come from the server match's room id, which the servers know too; the room
// must first be keyed again as OnlineTalk's IMatchTalkRoom says (new random keys from the lowest live slot, wrapped in
// each seat's card key), so that ALL lines are readable by the players alone. CloudMatchTalkTests'
// TalkWithStrangersIsOffUntilTheOwnerAnswers holds the switch off.
namespace WolfArena.Core.Rules.Net
{
    /// <summary>The reach of an online match's talk (see the file's head).</summary>
    public static class TalkReach
    {
        /// <summary>Talk with strangers (ALL chat, quick phrases and stickers to everyone, voice to everyone): off until
        /// the owner answers Q15. The one switch for it: the Cloud's match talk room, the match's talk and the HUD read it.</summary>
        public const bool STRANGERS = false;
    }
}
