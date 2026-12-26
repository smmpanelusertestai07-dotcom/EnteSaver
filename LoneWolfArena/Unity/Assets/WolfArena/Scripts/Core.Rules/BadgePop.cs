// The badge of the player's own kill: how large it stands `age` seconds after it came, and how long. It drops onto its place, gives
// once and stands still. The HUD draws it (UI.Hud/HUD.Bands.cs). Unity's own: the Godot game's badge only faded in.
using System;

namespace WolfArena.Core.Rules
{
    public static class BadgePop
    {
        /// It comes this much too large and is down on its size after DROP_S; then it gives by GIVE and is still from STILL_S on.
        public const double FROM = 1.7, DROP_S = 0.18, GIVE = 0.06, STILL_S = 0.26;
        /// Whole (not see-through) from here on (s); how long it stands in DUO and SQUAD, where the next man may come at once.
        public const double WHOLE_S = 0.10, TEAM_LIFE = 1.6;
        /// A second man out so soon after the first is the same moment: his badge would only push the first one's away.
        public const double SAME_S = 0.15;

        /// Its size in parts of its rest size.
        public static double Scale(double age)
        {
            if (age < DROP_S)
            {
                double left = 1.0 - Math.Max(age, 0.0) / DROP_S;
                return 1.0 + (FROM - 1.0) * left * left;
            }
            return age < STILL_S ? 1.0 + GIVE * Math.Sin(Math.PI * (age - DROP_S) / (STILL_S - DROP_S)) : 1.0;
        }

        /// How solid it is (`left`: the seconds it still stands).
        public static double Alpha(double age, double left) => Math.Min(Math.Max(age / WHOLE_S, 0.0), 1.0) * Math.Min(Math.Max(left / 0.35, 0.0), 1.0);
    }
}
