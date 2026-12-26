// The emote after a win (this game's own: WARDROBE > EMOTES, PLAY AFTER A WIN): the profile's "victory_emote".
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Save
{
    public sealed partial class GameState
    {
        /// [Unity only] The profile's "victory_emote": "" when the player does not want the wheel's first emote after a win but the cheer; else
        /// it is not there.
        internal const string VICTORY_EMOTE_KEY = "victory_emote";

        /// [Unity only] He makes the wheel's first emote by himself after a win.
        public bool EmoteAfterWin => WinnersEmote.On(Profile.Get(VICTORY_EMOTE_KEY));

        /// [Unity only] The emote he makes after a win (Emotes.None: the cheer).
        public int VictoryEmoteNow() => EmoteAfterWin ? EmoteWheelNow()[0] : Emotes.None;

        /// [Unity only] The tick on WARDROBE's page EMOTE, and saves. False: it is so already.
        public bool SetEmoteAfterWin(bool on)
        {
            if (EmoteAfterWin == on)
                return false;
            KeepEmoteAfterWin(Profile, on);
            SaveProfile();
            return true;
        }

        static void KeepEmoteAfterWin(GDict p, bool on)
        {
            if (on)
                p.Erase(VICTORY_EMOTE_KEY);
            else
                p[VICTORY_EMOTE_KEY] = "";
        }
    }
}
