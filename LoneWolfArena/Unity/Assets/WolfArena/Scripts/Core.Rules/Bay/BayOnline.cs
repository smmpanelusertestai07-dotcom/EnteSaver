// MONSOON BAY against real players: the numbers the phone shares with the match server, which keeps the match (its rules are
// server/match/src/core/bay; the numbers of the water are BayWater's, held to the server's by Goldens/Match/bay_water.json).
using WolfArena.Core.Rules.Map;

namespace WolfArena.Core.Rules.Bay
{
    public static class BayOnline
    {
        /// The big map's number, as an ask, a seat and the room name it (maps.js). It is no map of the hall's modes: Maps does not know it.
        public const int MAP = 3;
        /// The mode as Game.team_match and the profile's records name it.
        public const string MODE_ID = "bay";
        /// The landings, so the most players of a match (match.js PLACES).
        public const int PLACES = 20;
        /// s everybody stands at his landing and looks round before the fight's clock begins (match.js LOOK_S), and the fight's longest
        /// time (water.js LAST_S).
        public const double LOOK_S = 10.0, LAST_S = 660.0;

        /// The maps a search for it names: this one alone.
        public static readonly int[] MAPS = { MAP };

        /// Whether an online match (Game.team_match) is played there.
        public static bool Is(GDict teamMatch) => teamMatch != null && GV.Int(teamMatch.Get(Maps.MATCH_KEY, (long)Maps.First)) == MAP;
    }
}
