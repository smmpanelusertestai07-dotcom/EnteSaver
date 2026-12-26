// The emote after a win (this game's own: WARDROBE > EMOTES, PLAY AFTER A WIN): the profile's "victory_emote".
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Save
{
    public sealed partial class GameState
    {
        /// [Unity only] The profile's "victory_emote": the id of the emote the player makes when he has won a match, "" for the cheer.
        /// It is there only when he chose otherwise than the game does (WinnersEmote.FIRST).
        internal const string VICTORY_EMOTE_KEY = "victory_emote";

        /// [Unity only] The emote he makes after a win (Emotes.None: the cheer).
        public int VictoryEmoteNow() => WinnersEmote.Read(Profile.Get(VICTORY_EMOTE_KEY));

        /// [Unity only] WARDROBE > EMOTES: `emote` after a win from now on (Emotes.None: the cheer), and saves. False: it is so already.
        public bool SetVictoryEmote(int emote)
        {
            int e = Emotes.Known(emote) ? emote : Emotes.None;
            if (VictoryEmoteNow() == e)
                return false;
            KeepVictoryEmote(Profile, e);
            SaveProfile();
            return true;
        }

        static void KeepVictoryEmote(GDict p, int e)
        {
            if (e == WinnersEmote.FIRST)
                p.Erase(VICTORY_EMOTE_KEY);
            else
                p[VICTORY_EMOTE_KEY] = WinnersEmote.Write(e);
        }
    }
}
