// The bots' emotes (this game's own): once a round is over, one that is still up sometimes makes one of his own, and more
// often he answers the player's. Whether, which and when only; the arena has them play it (Game/Arena/Arena.Emotes.cs). It
// keeps its own dice: no draw of the match's others moves.
namespace WolfArena.Core.Rules.Character
{
    public sealed class BotEmotes
    {
        /// <summary>How often: after a round, and to an emote of the player's.</summary>
        public const double AFTER_ROUND = 0.35, ANSWERS = 0.7;

        /// <summary>He thinks of it after this long (s), or up to SPREAD later.</summary>
        public const double SOONEST = 0.7, SPREAD = 1.3;

        static readonly int[] cheers = { Emotes.Champion, Emotes.Laugh, Emotes.Dhol, Emotes.Clap, Emotes.Wave, Emotes.Salute,
            Emotes.Sixer, Emotes.TaalThok, Emotes.Swag };

        // what he answers to each (two choices)
        static readonly int[,] answers =
        {
            { Emotes.Wave, Emotes.Salute },         // to WAVE
            { Emotes.Laugh, Emotes.ComeOn },        // to COME ON
            { Emotes.Salute, Emotes.Clap },         // to CLAP
            { Emotes.Laugh, Emotes.Clap },          // to LAUGH
            { Emotes.Salute, Emotes.Wave },         // to SALUTE
            { Emotes.Dhol, Emotes.Clap },           // to DHOL
            { Emotes.RainDance, Emotes.Laugh },     // to RAIN DANCE
            { Emotes.Clap, Emotes.Champion },       // to CHAMPION
            { Emotes.Clap, Emotes.Sixer },          // to SIXER
            { Emotes.KickStart, Emotes.Laugh },     // to KICK START
            { Emotes.TaalThok, Emotes.ComeOn },     // to TAAL THOK
            { Emotes.Laugh, Emotes.Swag },          // to SWAG
        };

        uint dice;

        public BotEmotes(uint seed) => dice = seed != 0 ? seed : 1u;

        double Roll()
        {
            dice ^= dice << 13;
            dice ^= dice >> 17;
            dice ^= dice << 5;
            return dice / 4294967296.0;
        }

        /// <summary>A round is over and he is up: the emote he makes, in `s` seconds; Emotes.None: he does nothing.</summary>
        public int AfterRound(out double s) => Maybe(AFTER_ROUND, cheers[(int)(Roll() * cheers.Length)], out s);

        /// <summary>The player made emote `to`: what he answers, in `s` seconds; Emotes.None: nothing.</summary>
        public int Answer(int to, out double s) =>
            Maybe(ANSWERS, Emotes.Known(to) ? answers[to, Roll() < 0.6 ? 0 : 1] : Emotes.None, out s);

        int Maybe(double often, int emote, out double s)
        {
            bool does = Roll() < often;
            s = SOONEST + SPREAD * Roll();
            return does ? emote : Emotes.None;
        }
    }
}
