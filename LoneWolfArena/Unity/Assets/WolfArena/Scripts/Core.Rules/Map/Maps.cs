// The mapslot lane: every map this game has, by its number. The match server has the same list (server/match/src/core/
// rules.js MAPS); the phone tells it which maps it has with every ask for a seat (MatchSearch), so a match is only ever
// played on a map that all its phones have.
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules.Map
{
    /// The game's maps: their numbers never change (WELCOME's map byte), and a new one gets the next.
    public static class Maps
    {
        /// CARGO CAGE (map_builder.gd): the first arena, which every phone and every match server has.
        public const int CargoCage = 1;
        /// COACH SHED: the game's own arena, for the short matches (Core.Rules.Map.CoachShed).
        public const int CoachShed = 2;

        /// The map where nothing names one.
        public const int First = CargoCage;

        static readonly MapData[] KNOWN =
        {
            // map_builder.gd's constants (HX, HZ, ZONE_START_R) and what it makes of them (spawn_a, spawn_b, map_rect)
            new MapData(CargoCage, MapColliders.MAP_NAME, 21f, 15f,
                new GVec3(-23f, 0f, 0f), -Math.PI * 0.5, new GVec3(23f, 0f, 0f), Math.PI * 0.5,
                new GVec3(0f, 0f, 0f), 47f, new GRect2(-27.6f, -15.6f, 55.2f, 31.2f), MapColliders.Boxes,
                ways: new[] { new GVec3(0f, 0f, -10f), new GVec3(0f, 0f, -3.6f), new GVec3(0f, 0f, 3.6f), new GVec3(0f, 0f, 10f) }),
            Map.CoachShed.Data,
        };

        static MapData[] known = KNOWN;
        static int[] ids = IdsOf(KNOWN);

        /// The numbers of the maps this game has, the first arena's first.
        public static IReadOnlyList<int> Ids => ids;

        /// Whether this game has map `id`.
        public static bool Has(int id) => Of(id) != null;

        /// Map `id`; null when this game has not got it.
        public static MapData Of(int id)
        {
            foreach (MapData map in known)
                if (map.Id == id)
                    return map;
            return null;
        }

        /// Map `id`, or the first arena when this game has not got it.
        public static MapData OrFirst(int id) => Of(id) ?? Of(First);

        /// game.gd's team_match as the scenes read it: the key of the map it is played on, its number.
        public const string MATCH_KEY = "map";

        /// The map of the team match `match` (GameState.TeamMatch): the one it names, else (none named, or one this game has
        /// not got) the first arena's.
        public static int OfMatch(GDict match)
        {
            object id = match?.Get(MATCH_KEY);
            return GV.IsNum(id) && Has((int)GV.Int(id)) ? (int)GV.Int(id) : First;
        }

        /// The map a custom room is played on, as its rules name it (RoomRules.MAP): the one its host picked, when this game
        /// has it, else the first arena.
        public static int OfRoom(GDict rules) => OfMatch(rules);

        /// Tests: this game has `map` too, until the result is disposed.
        public static IDisposable WithForTests(MapData map)
        {
            MapData[] before = known;
            known = new MapData[before.Length + 1];
            before.CopyTo(known, 0);
            known[before.Length] = map ?? throw new ArgumentNullException(nameof(map));
            ids = IdsOf(known);
            return new Back(before);
        }

        static int[] IdsOf(MapData[] maps)
        {
            var list = new int[maps.Length];
            for (int i = 0; i < maps.Length; i++)
                list[i] = maps[i].Id;
            return list;
        }

        sealed class Back : IDisposable
        {
            readonly MapData[] maps;
            public Back(MapData[] maps) => this.maps = maps;
            public void Dispose()
            {
                known = maps;
                ids = IdsOf(maps);
            }
        }
    }
}
