// Small lane: Assets/WolfArena/Scripts/Core.Rules/BotLadder.cs, assembly WolfArena.Core.Rules (engine-free). Which bot a
// player meets in his first matches (this game's own: the Godot game began everybody at NORMAL). GameState keeps the
// counter in the profile, the arena and the pages ask it; BotLadderTests holds every step.
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// The first steps against bots: BotRules.FIRST until FIRST_ROUNDS rounds are won against bots, then EASY until the
    /// first match is won, then the player's own setting. A level he picks himself ends the ladder at once and always
    /// counts, and nobody who has won a match before is on it. `rounds` is the profile's counter: 0 .. FIRST_ROUNDS, or
    /// PICKED; `wins` the profile's matches won; `setting` the setting difficulty.
    public static class BotLadder
    {
        /// Rounds won against bots until the first bot steps aside for EASY.
        public const long FIRST_ROUNDS = 3;
        /// The counter once the player has picked a bot's level himself.
        public const long PICKED = 4;
        /// The setting difficulty nobody has touched (GameState.DEFAULT_SETTINGS): any other one was picked by the player.
        public const long UNTOUCHED = 1;

        /// The counter from a save: 0 .. PICKED.
        public static long Clean(long rounds) => GMath.Clampi(rounds, 0, PICKED);

        /// He is still on his first steps: no match won, no level picked.
        public static bool On(long setting, long rounds, long wins) =>
            wins <= 0 && rounds < PICKED && setting == UNTOUCHED;

        /// The bot is the first one (BotRules.FIRST).
        public static bool First(long setting, long rounds, long wins) =>
            On(setting, rounds, wins) && rounds < FIRST_ROUNDS;

        /// The bot's level: EASY on the first steps, else the setting (held to EASY .. HARD).
        public static long Level(long setting, long rounds, long wins) =>
            On(setting, rounds, wins) ? 0 : BotRules.Difficulty(setting);

        /// The counter after one more round won against a bot (it stops at FIRST_ROUNDS; PICKED stays).
        public static long Won(long rounds) => rounds < FIRST_ROUNDS ? Clean(rounds) + 1 : Clean(rounds);
    }
}
