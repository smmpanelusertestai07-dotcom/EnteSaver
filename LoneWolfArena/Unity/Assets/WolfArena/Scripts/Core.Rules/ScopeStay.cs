// A bolt rifle's scope after a shot through it: it stays up a moment, so that the player sees in the lens whom he hit, comes down
// while the bolt works and, where SCOPE had opened it, goes up again as the gun gets ready. The offline player and the online match's
// controls both run it (Game/Fighters/Player.cs, Game/Online/MatchControls.cs). Unity's own: the Godot game's scope dropped with the shot.
using System;

namespace WolfArena.Core.Rules
{
    public struct ScopeStay
    {
        /// So long the scope stays up after the shot (s).
        public const double STAY_S = 0.70;

        double left, back;

        /// It is up because of the shot just fired.
        public bool Up => left > 0.0;
        /// It will go up again by itself.
        public bool Returns => back > 0.0;

        /// So long before the gun is ready it goes up again (s): the eye finds the man first, then the shot is there.
        public static double Early(string gun) => gun == "kar98k" ? 0.20 : 0.30;

        /// A shot went through the open scope of `gun`, whose next one is ready after `interval` s; `again`: it goes up again.
        public void Shot(string gun, double interval, bool again)
        {
            left = STAY_S;
            back = again ? Math.Max(interval - Early(gun), STAY_S) : 0.0;
        }

        /// `delta` seconds later: -1 the scope comes down now, 1 it goes up again, 0 nothing changes.
        public int Step(double delta)
        {
            bool up = left > 0.0;
            left = Math.Max(left - delta, 0.0);
            if (back > 0.0)
            {
                back = Math.Max(back - delta, 0.0);
                if (back <= 0.0)
                {
                    left = 0.0;
                    return 1;
                }
            }
            return up && left <= 0.0 ? -1 : 0;
        }

        /// The player does something else: it stays as he leaves it.
        public void Drop() => left = back = 0.0;
    }
}
