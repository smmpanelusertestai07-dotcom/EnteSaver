using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Game
{
    /// <summary>
    /// What is heard of a match's big moments (the game's own: Tools/ported_from/unity_only.txt): a round won or lost, where the end of
    /// the match has its stings; the line MATCH POINT! as the break's band shows it; an enemy knocked down; the second and the third
    /// kill of a round. One for each arena, the one that runs on this phone (Arena) and the one a server runs (OnlineArenaView): it
    /// says what happened, and gives the frame's time to Tick. Nothing here is made in a frame.
    /// </summary>
    public sealed class RoundSounds
    {
        /// <summary>So long after its moment (s) it is heard: a kill has its own two notes first, the round's last one too.</summary>
        public const double STREAK_AFTER = 0.12, ROUND_AFTER = 0.5;

        readonly string[] names = new string[4];
        readonly double[] loud = new double[4], wait = new double[4];
        int waiting, kills, killsRound = -1;

        /// <summary>
        /// A round is over: `won` 1 for the player's side, -1 for the other, 0 a draw. matchOver: and the match with it (`won` is the
        /// match's then): its sting alone. Else a break follows; `line`: its band says that the next round may decide it.
        /// </summary>
        public void RoundOver(int won, bool matchOver, bool line)
        {
            if (matchOver)
            {
                if (won > 0)
                    Play("victory_sting", 0.0);
                else if (won < 0)
                    Play("defeat_sting", 0.0);
                else
                    Play("round_lost", -6.0);
                return;
            }
            if (won > 0)
                Later("round_won", -2.5, ROUND_AFTER);
            else if (won < 0)
                Later("round_lost", -2.5, ROUND_AFTER);
            else
                Later("round_lost", -6.0, ROUND_AFTER);
            if (line)
                Later("match_point", -3.0, RoundRules.BREAK_BAND_AT);
        }

        /// <summary>The player knocked an enemy down (DUO, SQUAD).</summary>
        public void Knock() => Play("knock", -3.0);

        /// <summary>
        /// The player took an enemy out of round `round` (DUO, SQUAD): his second of it and every one after are heard as their badge
        /// says them (HUD.StreakWord: DOUBLE, TRIPLE), with the badges on alone.
        /// </summary>
        public void Kill(int round)
        {
            kills = killsRound == round ? kills + 1 : 1;
            killsRound = round;
            if (kills < 2 || !GV.Truthy(Arena.Setting("kill_badges")))
                return;
            if (kills == 2)
                Later("kill_2", -2.5, STREAK_AFTER);
            else
                Later("kill_3", -2.5, STREAK_AFTER);
        }

        /// <summary>A frame of `delta` s: what is due now is heard.</summary>
        public void Tick(double delta)
        {
            for (int i = waiting - 1; i >= 0; i--)
            {
                wait[i] -= delta;
                if (wait[i] > 0.0)
                    continue;
                string name = names[i];
                double db = loud[i];
                waiting--;
                names[i] = names[waiting];
                loud[i] = loud[waiting];
                wait[i] = wait[waiting];
                Play(name, db);
            }
        }

        void Later(string name, double db, double after)
        {
            if (waiting == names.Length)
                return;
            names[waiting] = name;
            loud[waiting] = db;
            wait[waiting++] = after;
        }

        static void Play(string name, double db)
        {
            if (Services.TryGet(out IAudio audio))
                audio.Play(name, db);
        }
    }
}
